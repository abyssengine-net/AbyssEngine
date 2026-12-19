using System.Collections.Concurrent;
using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Where a game is with Git.</summary>
public enum GitPresence
{
    /// <summary>Not looked at yet, or no game open.</summary>
    Unknown,

    /// <summary>The computer has no <c>git</c> the editor can run.</summary>
    NoGit,

    /// <summary>The game's folder is in no repository.</summary>
    NoRepository,

    /// <summary>The game's folder is in a repository, its own or a larger one's.</summary>
    Repository,

    /// <summary><c>settings/project.json</c> says the game uses no version control, and Git is not run.</summary>
    Off,

    /// <summary><c>settings/project.json</c> names a version control this editor does not work with.</summary>
    Unsupported,
}

/// <summary>A changed file as the Version Control panel lists it.</summary>
/// <param name="Change">What changed, from the game's folder: the file, changed itself or by its sidecar alone.</param>
/// <param name="Ticked">Whether the next commit takes it.</param>
/// <param name="With">What changed with it that goes where it goes: its sidecar, by its path from the game's folder.</param>
public sealed record VersionControlRow(GitChange Change, bool Ticked, IReadOnlyList<GitChange> With)
{
    /// <summary>Every path the row stands for: the file, its sidecar, and where either was before a rename.</summary>
    public IEnumerable<string> Paths =>
        new[] { Change }.Concat(With).SelectMany(change => change.Was is { } was ? [change.Path, was] : (IEnumerable<string>)[change.Path]);
}

/// <summary>
/// Window > Version Control: Git in the editor. The files changed since the last commit, each with
/// a tick for the next commit, its message and Commit; the branch, switched or made; Fetch, Pull and
/// Push; and each file's state for the Project panel.
/// </summary>
/// <remarks>
/// <para>
/// It runs the computer's own Git (<see cref="GitClient"/>), so the identity, remotes and sign-ins
/// are the person's. A game inside a larger repository (a sample in the engine's) shows only its own
/// files, by their paths from its folder.
/// </para>
/// <para>
/// The tick is all there is to staging: every file starts ticked, and Commit commits exactly the
/// ticked files (<c>git commit --only</c>), whatever another tool staged. A sidecar has no row: it is
/// ticked, committed and discarded with its file, so no other computer gets one without the other,
/// and a file whose sidecar alone changed (import settings, identity) is listed as changed.
/// </para>
/// <para>
/// It rereads when the project's files change (<see cref="Changed"/>), every few seconds and after
/// each action, and fetches every few minutes so Pull's count is current.
/// </para>
/// <para>Interface thread; Git runs on its own thread, one command at a time, and results land at <see cref="Pump"/>.</para>
/// </remarks>
public sealed partial class VersionControlViewModel
{
    /// <summary>How long after the last read the status is read again by itself.</summary>
    public static readonly TimeSpan StatusEvery = TimeSpan.FromSeconds(5);

    /// <summary>How long after the last fetch the remote is fetched again by itself.</summary>
    public static readonly TimeSpan FetchEvery = TimeSpan.FromMinutes(5);

    /// <summary>A sidecar's ending: its file's state is the sidecar's where the file has none of its own.</summary>
    private const string Sidecar = ".abyss";

    private readonly Func<Action<string>?> _trash;
    private readonly string _program;
    private readonly ConcurrentQueue<Action> _landed = new();
    private readonly Dictionary<string, bool> _ticks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GitState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stopwatch _sinceStatus = new();
    private readonly Stopwatch _sinceFetch = new();
    private GitClient? _git;
    private bool _look = true;
    private Task _tail = Task.CompletedTask;
    private int _queued;
    private bool _due;
    private string _message = string.Empty;
    private string _description = string.Empty;

    /// <param name="trash">What puts a file in the platform's trash, as the Project panel has it; null for none, as a test has.</param>
    /// <param name="git">The program to run: <c>git</c>, found on the PATH.</param>
    public VersionControlViewModel(Func<Action<string>?> trash, string git = "git")
    {
        ArgumentNullException.ThrowIfNull(trash);
        ArgumentException.ThrowIfNullOrEmpty(git);
        _trash = trash;
        _program = git;
    }

    /// <summary>The game's folder; empty with no game open.</summary>
    public string Home { get; private set; } = string.Empty;

    /// <summary>
    /// What <c>settings/project.json</c> says keeps the game's history: <see cref="ProjectStamp.Git"/>
    /// where it names none, <see cref="ProjectStamp.NoVersionControl"/>, or what a newer editor names;
    /// empty with no game open. Changed with <see cref="Use"/>.
    /// </summary>
    public string Mode { get; private set; } = string.Empty;

    /// <summary>Where the game is with Git.</summary>
    public GitPresence Presence { get; private set; }

    /// <summary>The status as last read: its branch, its upstream and how far apart they are; null before one has been.</summary>
    public GitStatus? Status { get; private set; }

    /// <summary>The changed files, in path order, each with its tick.</summary>
    public IReadOnlyList<VersionControlRow> Rows { get; private set; } = [];

    /// <summary>The repository's local branches, in order.</summary>
    public IReadOnlyList<string> Branches { get; private set; } = [];

    /// <summary>Whether the repository has a remote to fetch from and push to.</summary>
    public bool HasRemote { get; private set; }

    /// <summary>What Git is doing now - <c>Pushing...</c> - or null while it is doing nothing it says.</summary>
    public string? Doing { get; private set; }

    /// <summary>How far a fetch, pull or push is, as Git and git-lfs say; null while none runs, or before they said.</summary>
    public GitProgress? Progress { get; private set; }

    /// <summary>What went wrong the last time Git was asked to do something, as it said it; null when nothing did.</summary>
    public string? Problem { get; private set; }

    /// <summary>A number that changes whenever anything here does, for a panel to see it has.</summary>
    public int Version { get; private set; }

    /// <summary>Whether Git is doing something now.</summary>
    public bool Busy => Volatile.Read(ref _queued) > 0;

    /// <summary>The next commit's message: its first line.</summary>
    public string Message
    {
        get => _message;
        set => _message = value ?? string.Empty;
    }

    /// <summary>What the next commit says under its first line; empty for nothing.</summary>
    public string Description
    {
        get => _description;
        set => _description = value ?? string.Empty;
    }

    /// <summary>How many files the next commit takes.</summary>
    public int TickedCount => Rows.Count(row => row.Ticked);

    /// <summary>Why Commit cannot be pressed now, or null when it can.</summary>
    public string? WhyNotCommit =>
        Presence != GitPresence.Repository ? "There is no repository"
        : Doing is not null ? "Git is busy"
        : TickedCount == 0 ? "No file is ticked"
        : Message.Trim().Length == 0 ? "A commit needs a message"
        : Rows.Any(row => row.Ticked && row.Change.State == GitState.Conflicted) ? "A ticked file is in conflict: settle it first"
        : null;

    /// <summary>What Commit says it does: <c>Commit 5 files to main</c>.</summary>
    public string CommitLabel
    {
        get
        {
            int count = TickedCount;
            string files = count == 1 ? "1 file" : $"{count} files";
            return Status is { Branch.Length: > 0 } status ? $"Commit {files} to {status.Branch}" : $"Commit {files}";
        }
    }

    /// <summary>
    /// Opens the game in <paramref name="home"/>, its folder, reads what keeps its history
    /// (<see cref="Mode"/>), and looks at it with Git where that is Git; empty for none.
    /// </summary>
    /// <param name="home">The game's folder; empty for none.</param>
    /// <param name="look">Whether to run Git at all: not in a test of something else, whose folder Git would hold.</param>
    public void Open(string home, bool look = true)
    {
        ArgumentNullException.ThrowIfNull(home);

        string mode = home.Length > 0 ? ModeOf(home) : string.Empty;
        if (home == Home && mode == Mode && look == _look && Presence != GitPresence.Unknown)
        {
            return;
        }

        Home = home;
        Mode = mode;
        _look = look;
        _git = look && mode == ProjectStamp.Git ? new GitClient(home, _program) : null;
        Presence = mode.Length == 0 || mode == ProjectStamp.Git ? GitPresence.Unknown
            : mode == ProjectStamp.NoVersionControl ? GitPresence.Off
            : GitPresence.Unsupported;
        Status = null;
        Rows = [];
        Branches = [];
        HasRemote = false;
        Problem = null;
        _ticks.Clear();
        _states.Clear();
        _folders.Clear();
        _sinceFetch.Reset();
        _lfsInstalled = null;
        _lfsOn = false;
        _lfsServer = null;
        _lfsKinds = new HashSet<LfsKind>();
        Bump();
        if (_git is not null)
        {
            Refresh();
        }
    }

    /// <summary>
    /// Says in <c>settings/project.json</c> what keeps the game's history - <see cref="ProjectStamp.Git"/>
    /// or <see cref="ProjectStamp.NoVersionControl"/> - and opens the game again with it.
    /// </summary>
    public void Use(string mode)
    {
        ArgumentException.ThrowIfNullOrEmpty(mode);

        if (Home.Length == 0 || mode == Mode || Busy)
        {
            return;
        }

        try
        {
            ((ProjectStamp.Read(Home) ?? ProjectStamp.Now) with { VersionControl = mode }).Write(Home);
        }
        catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
        {
            Problem = $"{ProjectStamp.PathName} could not be written: {refused.Message}";
            Bump();
            return;
        }

        Open(Home, _look);
    }

    /// <summary>What a game's <c>settings/project.json</c> says keeps its history: Git where it says nothing, or cannot be read.</summary>
    private static string ModeOf(string home)
    {
        try
        {
            return ProjectStamp.Read(home)?.VersionControl ?? ProjectStamp.Git;
        }
        catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
        {
            // Said in the log as the editor stamps the project, and written again.
            return ProjectStamp.Git;
        }
    }

    /// <summary>Says the project's files changed, for the status to be read again soon.</summary>
    public void Changed() => _due = true;

    /// <summary>Reads the status again now.</summary>
    public void Refresh()
    {
        if (_git is not { } git)
        {
            return;
        }

        Queue(null, async () => await Look(git).ConfigureAwait(false));
    }

    /// <summary>What Git says a file is, by its path from the game's folder: its own state, or its sidecar's; null for unchanged.</summary>
    public GitState? StateOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _states.TryGetValue(path, out GitState state) ? state
            : _states.TryGetValue(path + Sidecar, out GitState sidecar) ? (sidecar == GitState.Untracked && !_states.ContainsKey(path) ? GitState.Untracked : GitState.Modified)
            : null;
    }

    /// <summary>Whether anything under a folder changed, by its path from the game's folder.</summary>
    public bool HasChangesUnder(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return _folders.Contains(folder.TrimEnd('/'));
    }

    /// <summary>
    /// The changed files among <paramref name="paths"/>, by their rows' paths: each file itself, and
    /// everything changed under a folder; what the Project panel's Discard Changes takes back.
    /// </summary>
    /// <param name="paths">Files and folders, by their paths from the game's folder.</param>
    public IReadOnlyList<string> ChangedIn(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        List<string> asked = [.. paths.Select(path => path.TrimEnd('/'))];
        return [.. Rows.Select(row => row.Change.Path)
            .Where(changed => asked.Any(path => changed == path || changed.StartsWith(path + "/", StringComparison.Ordinal)))];
    }

    /// <summary>Whether the next commit takes the file at <paramref name="path"/>.</summary>
    public bool IsTicked(string path) => Rows.Any(row => row.Ticked && row.Change.Path == path);

    /// <summary>Ticks a file for the next commit, or unticks it.</summary>
    public void Tick(string path, bool ticked)
    {
        ArgumentNullException.ThrowIfNull(path);
        _ticks[path] = ticked;
        Rows = [.. Rows.Select(row => row.Change.Path == path ? row with { Ticked = ticked } : row)];
        Bump();
    }

    /// <summary>Ticks every file, or none.</summary>
    public void TickAll(bool ticked)
    {
        foreach (VersionControlRow row in Rows)
        {
            _ticks[row.Change.Path] = ticked;
        }

        Rows = [.. Rows.Select(row => row with { Ticked = ticked })];
        Bump();
    }

    /// <summary>Commits the ticked files with the message, and nothing else; says whether it started.</summary>
    public bool Commit()
    {
        if (WhyNotCommit is not null || _git is not { } git)
        {
            return false;
        }

        List<VersionControlRow> ticked = [.. Rows.Where(row => row.Ticked)];
        List<string> paths = [.. ticked.SelectMany(row => row.Paths)];

        // Each file where it is now: a rename Git already holds has its old path in neither the folder
        // nor the index, and `git add` refuses a path it finds nowhere. The commit is given the old path
        // too, which records the rename.
        List<string> adding = [.. ticked.SelectMany(row => row.With.Prepend(row.Change)).Select(change => change.Path)];
        string message = Description.Trim().Length > 0 ? $"{Message.Trim()}\n\n{Description.Trim()}\n" : Message.Trim() + "\n";
        Queue("Committing…", async () =>
        {
            GitRun added = await git.RunWithPathsAsync(["add", "--all"], adding).ConfigureAwait(false);
            GitRun committed = added.Succeeded
                ? await git.RunWithPathsAsync(["commit", "--file=-", "--only"], paths, message).ConfigureAwait(false)
                : added;
            Action looked = await Look(git).ConfigureAwait(false);
            return () =>
            {
                looked();
                if (committed.Succeeded)
                {
                    Message = string.Empty;
                    Description = string.Empty;
                }
                else
                {
                    Problem = WhoAreYou(committed) ?? $"Nothing was committed: {committed.Said}";
                }
            };
        });
        return true;
    }

    /// <summary>Fetches the remote, for Pull's count to be current.</summary>
    public void Fetch() => Remote("Fetching…", ["fetch", "--progress", "--prune"], "Nothing was fetched");

    /// <summary>Pulls the upstream's commits into the branch, as the person's Git pulls.</summary>
    public void Pull() => Remote("Pulling…", ["pull", "--progress"], "Nothing was pulled");

    /// <summary>Pushes the branch's commits, setting its upstream where it has none.</summary>
    public void Push()
    {
        if (Status is { Upstream: null, Branch.Length: > 0 })
        {
            Remote("Pushing…", ["push", "--progress", "--set-upstream", "origin", "HEAD"], "Nothing was pushed");
        }
        else
        {
            Remote("Pushing…", ["push", "--progress"], "Nothing was pushed");
        }
    }

    /// <summary>What Publish to GitHub says while it works.</summary>
    public const string Publishing = "Publishing to GitHub…";

    /// <summary>GitHub, for Publish to GitHub: signed in with the computer's git sign-in, unless a test says.</summary>
    public GitHubRepositories? GitHub { get; set; }

    /// <summary>The accounts Publish to GitHub may make the repository for; null until GitHub has said.</summary>
    public GitHubOwners? GitHubOwners { get; private set; }

    /// <summary>What GitHub said went wrong as it was asked whom a repository may be made for; null for nothing.</summary>
    public string? GitHubProblem { get; private set; }

    /// <summary>Whether GitHub is being asked whom a repository may be made for.</summary>
    public bool AskingGitHub { get; private set; }

    /// <summary>The name Publish to GitHub offers: the game's folder's, as GitHub takes it.</summary>
    public string RepositoryName => GitHubRepositories.NameFor(Home);

    /// <summary>Asks GitHub whom a repository may be made for, for Publish to GitHub to offer; nothing while it is asked.</summary>
    public void AskGitHub()
    {
        if (_git is not { } git || AskingGitHub)
        {
            return;
        }

        GitHubRepositories github = GitHub ??= new GitHubRepositories(stop => SignInAsync(git, stop));
        AskingGitHub = true;
        GitHubProblem = null;
        GitHubOwners = null;
        _ = Task.Run(async () =>
        {
            try
            {
                GitHubOwners owners = await github.OwnersAsync(CancellationToken.None).ConfigureAwait(false);
                _landed.Enqueue(() =>
                {
                    GitHubOwners = owners;
                    AskingGitHub = false;
                });
            }
            catch (GitHubException refused)
            {
                _landed.Enqueue(() =>
                {
                    GitHubProblem = refused.Message;
                    AskingGitHub = false;
                });
            }
        });
    }

    /// <summary>
    /// Makes an empty repository on GitHub for <paramref name="owner"/>, adds it as this one's remote <c>origin</c>, and
    /// pushes the branch to it, its upstream from then on; nothing where the repository has a remote already. What GitHub
    /// or Git refuses is said in <see cref="Problem"/>.
    /// </summary>
    /// <param name="owner">The account it is made for: the one signed in, or one of its organizations (<see cref="GitHubOwners"/>).</param>
    /// <param name="name">Its name, one <see cref="GitHubRepositories.WhyNotName"/> takes.</param>
    /// <param name="isPrivate">Whether only those given it see it.</param>
    public void PublishToGitHub(string owner, string name, bool isPrivate)
    {
        if (_git is not { } git || Presence != GitPresence.Repository || HasRemote)
        {
            return;
        }

        GitHubRepositories github = GitHub ??= new GitHubRepositories(stop => SignInAsync(git, stop));
        bool organization = GitHubOwners is { } owners && !string.Equals(owner, owners.User, StringComparison.Ordinal);
        Queue(Publishing, async () =>
        {
            string? problem = null;
            try
            {
                Uri made = await github.CreateAsync(owner, organization, name, isPrivate, CancellationToken.None).ConfigureAwait(false);
                string address = made.IsFile ? made.LocalPath : made.AbsoluteUri;
                GitRun run = await git.RunAsync(["remote", "add", "origin", address]).ConfigureAwait(false);
                if (!run.Succeeded)
                {
                    problem = $"{owner}/{name} was made on GitHub, but not added as this repository's remote: {run.Said}";
                }
                else
                {
                    run = await git.RunWithProgressAsync(["push", "--progress", "--set-upstream", "origin", "HEAD"], progress => _landed.Enqueue(() =>
                    {
                        if (Doing == Publishing)
                        {
                            Progress = progress;
                        }
                    })).ConfigureAwait(false);
                    problem = run.Succeeded ? null : $"{owner}/{name} was made on GitHub and added as the remote, but nothing was pushed: {run.Said}";
                }
            }
            catch (GitHubException refused)
            {
                problem = refused.Message;
            }

            Action looked = await Look(git).ConfigureAwait(false);
            return () =>
            {
                looked();
                Progress = null;
                Problem = problem;
            };
        });
    }

    /// <summary>
    /// GitHub's token for this computer's sign-in, as git's credential helper keeps it for github.com, the one a push
    /// signs in with; null where it keeps none. Read here and given to GitHub alone, never said.
    /// </summary>
    internal static async Task<string?> SignInAsync(GitClient git, CancellationToken cancellationToken)
    {
        GitRun run = await git.RunAsync(["credential", "fill"], "protocol=https\nhost=github.com\n\n", cancellationToken).ConfigureAwait(false);
        if (!run.Succeeded)
        {
            return null;
        }

        const string Password = "password=";
        return run.Output.Split('\n').Select(line => line.TrimEnd('\r')).FirstOrDefault(line => line.StartsWith(Password, StringComparison.Ordinal)) is { } found
            ? found[Password.Length..]
            : null;
    }

    /// <summary>Checks out another branch.</summary>
    public void Switch(string branch)
    {
        ArgumentException.ThrowIfNullOrEmpty(branch);
        Do($"Switching to {branch}…", ["switch", branch], $"The branch is still {Status?.Branch}");
    }

    /// <summary>Why a branch cannot be called <paramref name="name"/>, or null where it can.</summary>
    public string? WhyNotBranch(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string trimmed = name.Trim();
        return trimmed.Length == 0 ? "A branch needs a name"
            : trimmed.Any(char.IsWhiteSpace) || trimmed.IndexOfAny(['~', '^', ':', '?', '*', '[', '\\']) >= 0 || trimmed.Contains("..", StringComparison.Ordinal) || trimmed.StartsWith('-') || trimmed.EndsWith('/') || trimmed.EndsWith(".lock", StringComparison.Ordinal)
                ? "A branch's name has no spaces and none of ~ ^ : ? * [ \\ or .."
            : Branches.Contains(trimmed, StringComparer.Ordinal) ? $"There is a branch called {trimmed} already"
            : null;
    }

    /// <summary>Makes a branch where the current one is, and checks it out.</summary>
    public void NewBranch(string name)
    {
        if (WhyNotBranch(name) is not null)
        {
            return;
        }

        Do($"Making {name.Trim()}…", ["switch", "--create", name.Trim()], "No branch was made");
    }

    /// <summary>
    /// Takes changed files back to how the last commit has them: a changed or deleted one as it was, a
    /// new one put in the platform's trash, a renamed one where it was.
    /// </summary>
    /// <param name="paths">The files, by their paths from the game's folder.</param>
    public void Discard(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (_git is not { } git || paths.Count == 0)
        {
            return;
        }

        // Each row's own change and its sidecar's; not the file a sidecar alone changed, which is as
        // the last commit has it - a folder, say, which restored would take back all that is in it.
        HashSet<GitChange> real = [.. Status?.Changes ?? []];
        List<GitChange> changes = [.. Rows.Where(row => paths.Contains(row.Change.Path, StringComparer.Ordinal))
            .SelectMany(row => new[] { row.Change }.Concat(row.With))
            .Where(real.Contains)];
        Action<string>? trash = _trash();
        string home = Home;
        Queue("Discarding…", async () =>
        {
            // What the last commit has, its file and its index entry both as it has them, in one go,
            // as restoring the two apart leaves Git comparing a file it converted the line ends of to
            // an entry it did not; what it has not, out of the index, then in the trash.
            List<string> kept = [.. changes.Where(change => change.State is GitState.Modified or GitState.Deleted or GitState.Conflicted).Select(change => change.Path)
                .Concat(changes.Where(change => change.Was is not null).Select(change => change.Was!))];
            GitRun run = kept.Count > 0
                ? await git.RunWithPathsAsync(["restore", "--source=HEAD", "--staged", "--worktree"], kept).ConfigureAwait(false)
                : new GitRun(0, string.Empty, string.Empty);

            List<string> fresh = [.. changes.Where(change => change.State is GitState.Added or GitState.Renamed).Select(change => change.Path)];
            if (run.Succeeded && fresh.Count > 0)
            {
                run = await git.RunWithPathsAsync(["restore", "--staged"], fresh).ConfigureAwait(false);
            }

            string? problem = run.Succeeded ? null : $"Not every change was discarded: {run.Said}";
            foreach (GitChange change in changes.Where(change => change.State is GitState.Untracked or GitState.Added or GitState.Renamed))
            {
                string file = Path.Combine(home, change.Path.Replace('/', Path.DirectorySeparatorChar));
                try
                {
                    if (trash is null)
                    {
                        problem ??= $"{change.Path} was not deleted: there is no trash to put it in here";
                    }
                    else if (File.Exists(file))
                    {
                        trash(file);
                    }
                }
                catch (IOException refused)
                {
                    problem ??= $"{change.Path} was not deleted: {refused.Message}";
                }
            }

            Action looked = await Look(git).ConfigureAwait(false);
            return () =>
            {
                looked();
                Problem = problem;
            };
        });
    }

    /// <summary>
    /// Makes a repository of the game's folder: <c>git init</c>, the engine's <c>.gitignore</c> where
    /// the folder has none, and the game's files its first commit.
    /// </summary>
    public void CreateRepository()
    {
        if (_git is not { } git || Presence != GitPresence.NoRepository)
        {
            return;
        }

        string ignore = Path.Combine(Home, ".gitignore");
        Queue("Making the repository…", async () =>
        {
            GitRun run = await git.RunAsync(["init", "--quiet"]).ConfigureAwait(false);
            string? problem = run.Succeeded ? null : $"No repository was made: {run.Said}";
            if (problem is null)
            {
                try
                {
                    if (!File.Exists(ignore))
                    {
                        await File.WriteAllTextAsync(ignore, GameIgnore).ConfigureAwait(false);
                    }
                }
                catch (IOException refused)
                {
                    problem = $"The repository was made, with no .gitignore: {refused.Message}";
                }

                run = await git.RunAsync(["add", "--all"]).ConfigureAwait(false);
                if (run.Succeeded)
                {
                    run = await git.RunAsync(["commit", "--quiet", "--message", "Initial commit"]).ConfigureAwait(false);
                }

                if (!run.Succeeded)
                {
                    problem ??= WhoAreYou(run) is { } who ? $"The repository was made, but not its first commit. {who}" : $"The repository was made, but not its first commit: {run.Said}";
                }
            }

            Action looked = await Look(git).ConfigureAwait(false);
            return () =>
            {
                looked();
                Problem = problem;
            };
        });
    }

    /// <summary>
    /// Takes what Git did, and reads the status again where it is due: every few seconds, and soon
    /// after the project's files change; fetches every few minutes. Interface thread, every frame.
    /// </summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Action? landed))
        {
            landed();
            Bump();
        }

        if (_git is null || Busy || Presence is GitPresence.NoGit or GitPresence.Unknown)
        {
            return;
        }

        if (Presence == GitPresence.Repository && HasRemote && (!_sinceFetch.IsRunning || _sinceFetch.Elapsed >= FetchEvery))
        {
            _sinceFetch.Restart();
            Remote(null, ["fetch", "--prune", "--quiet"], null);
            return;
        }

        if (_due || _sinceStatus.Elapsed >= StatusEvery)
        {
            _due = false;
            Refresh();
        }
    }

    /// <summary>Waits for everything Git was asked to do, for <see cref="Pump"/> to take: what a test does.</summary>
    public void Finish() => _tail.Wait();

    /// <summary>The engine's <c>.gitignore</c> for a game made without one, as its templates have it.</summary>
    /// <remarks>Its lines end in <c>\n</c> whatever this file's checkout ends them with, which a raw string takes on.</remarks>
    internal static readonly string GameIgnore = """
        # What .NET builds
        bin/
        obj/

        # The solution each build writes beside the project, for a code editor to open, and the hook
        # MSBuild reads with it.
        /*.slnx
        /Directory.Solution.targets

        # The Cargo workspace a build writes beside the project, naming where the engine is on this
        # computer, and its lock. The editor keeps cache/, builds/ and the engine's packages out by
        # .gitignore files of their own.
        /Cargo.toml
        /Cargo.lock

        # Editors' own files, but VS Code's settings, the extensions it suggests, what it is told of the
        # engine's CSS and where its AI agents reach the editor, which the editor writes for everyone
        # working on the game.
        .vs/
        .idea/
        .vscode/*
        !.vscode/settings.json
        !.vscode/extensions.json
        !.vscode/abyss.css-data.json
        !.vscode/mcp.json
        *.user

        # Each person's own settings for Claude Code; the team's are in .claude/settings.json.
        .claude/settings.local.json

        """.ReplaceLineEndings("\n");

    /// <summary>A fetch, pull or push: what it says while it runs, what it asks Git, and what it says where it fails; nothing said for one by itself.</summary>
    private void Remote(string? doing, string[] arguments, string? failed)
    {
        if (_git is not { } git || Presence != GitPresence.Repository)
        {
            return;
        }

        if (!HasRemote)
        {
            if (failed is not null)
            {
                Problem = "This repository has no remote to fetch from or push to";
                Bump();
            }

            return;
        }

        Queue(doing, async () =>
        {
            // One the person asked for shows how far it is; the fetch every few minutes runs unseen.
            GitRun run = doing is null
                ? await git.RunAsync(arguments).ConfigureAwait(false)
                : await git.RunWithProgressAsync(arguments, progress => _landed.Enqueue(() =>
                {
                    if (Doing == doing)
                    {
                        Progress = progress;
                    }
                })).ConfigureAwait(false);
            Action looked = await Look(git).ConfigureAwait(false);
            return () =>
            {
                looked();
                Progress = null;
                if (failed is not null)
                {
                    Problem = run.Succeeded ? null : $"{failed}: {run.Said}";
                }

                if (run.Succeeded && arguments[0] == "push")
                {
                    Pushed?.Invoke();
                }
            };
        });
    }

    /// <summary>Asks Git one thing, then reads the status again.</summary>
    private void Do(string doing, string[] arguments, string failed)
    {
        if (_git is not { } git || Presence != GitPresence.Repository)
        {
            return;
        }

        Queue(doing, async () =>
        {
            GitRun run = await git.RunAsync(arguments).ConfigureAwait(false);
            Action looked = await Look(git).ConfigureAwait(false);
            return () =>
            {
                looked();
                Problem = run.Succeeded ? null : $"{failed}: {run.Said}";
            };
        });
    }

    /// <summary>Puts work on Git's thread after what is already there; what it hands back lands at <see cref="Pump"/>.</summary>
    private void Queue(string? doing, Func<Task<Action>> work)
    {
        Interlocked.Increment(ref _queued);
        if (doing is not null)
        {
            Doing = doing;
            Problem = null;
            Bump();
        }

        _tail = _tail.ContinueWith(
            async _ =>
            {
                try
                {
                    Action landed = await work().ConfigureAwait(false);
                    _landed.Enqueue(() =>
                    {
                        Interlocked.Decrement(ref _queued);
                        if (doing is not null && Doing == doing)
                        {
                            Doing = null;
                        }

                        landed();
                    });
                }
                catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    _landed.Enqueue(() =>
                    {
                        Interlocked.Decrement(ref _queued);
                        Doing = null;
                        Progress = null;
                        Problem = failed.Message;
                    });
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default).Unwrap();
    }

    /// <summary>Reads where the game is with Git, on Git's thread; what it found, to land on the interface's.</summary>
    private async Task<Action> Look(GitClient git)
    {
        GitRun prefix = await git.RunAsync(["rev-parse", "--show-prefix"]).ConfigureAwait(false);
        if (prefix.Exit == -1)
        {
            return () => Take(GitPresence.NoGit, null, [], false, string.Empty);
        }

        if (!prefix.Succeeded)
        {
            return () => Take(GitPresence.NoRepository, null, [], false, string.Empty);
        }

        string inside = prefix.Output.Trim();
        GitRun status = await git.RunAsync(["status", "--porcelain=v2", "--branch", "-z", "--untracked-files=all", "--", "."]).ConfigureAwait(false);
        GitRun branches = await git.RunAsync(["branch", "--format=%(refname:short)"]).ConfigureAwait(false);
        GitRun remotes = await git.RunAsync(["remote"]).ConfigureAwait(false);

        GitStatus? read = status.Succeeded ? GitClient.ParseStatus(status.Output, inside) : null;
        IReadOnlyList<string> names = branches.Succeeded
            ? [.. branches.Output.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).Order(StringComparer.Ordinal)]
            : [];
        bool remote = remotes.Succeeded && remotes.Output.Trim().Length > 0;
        string? problem = status.Succeeded ? null : $"Git could not say what changed: {status.Said}";
        Action lfs = await LookLfs(git).ConfigureAwait(false);
        return () =>
        {
            lfs();
            Take(GitPresence.Repository, read, names, remote, inside);
            if (problem is not null)
            {
                Problem = problem;
            }
        };
    }

    /// <summary>What a look found, kept: the rows with their ticks, each file's state and the folders with a change under them.</summary>
    private void Take(GitPresence presence, GitStatus? status, IReadOnlyList<string> branches, bool remote, string prefix)
    {
        _sinceStatus.Restart();
        Presence = presence;
        Status = status;
        Branches = branches;
        HasRemote = remote;
        _states.Clear();
        _folders.Clear();

        IReadOnlyList<GitChange> changes = status?.Changes ?? [];
        foreach (GitChange change in changes)
        {
            _states[change.Path] = change.State;
            for (int slash = change.Path.LastIndexOf('/'); slash > 0; slash = change.Path.LastIndexOf('/', slash - 1))
            {
                _folders.Add(change.Path[..slash]);
            }
        }

        // A sidecar with its file's row: the file's own change, or the file changed by its sidecar
        // alone; one whose file is not there, a row of its own.
        var own = changes.Where(change => !IsSidecar(change.Path)).ToDictionary(change => change.Path, StringComparer.Ordinal);
        var with = new Dictionary<string, List<GitChange>>(StringComparer.Ordinal);
        var rows = new SortedDictionary<string, GitChange>(StringComparer.Ordinal);
        foreach (GitChange change in changes)
        {
            if (!IsSidecar(change.Path))
            {
                rows[change.Path] = change;
                continue;
            }

            string file = change.Path[..^Sidecar.Length];
            if (own.ContainsKey(file) || File.Exists(Path.Combine(Home, file)) || Directory.Exists(Path.Combine(Home, file)))
            {
                rows.TryAdd(file, new GitChange(file, GitState.Modified));
                if (!with.TryGetValue(file, out List<GitChange>? list))
                {
                    list = [];
                    with[file] = list;
                }

                list.Add(change);
            }
            else
            {
                rows[change.Path] = change;
            }
        }

        foreach (string gone in _ticks.Keys.Where(path => !rows.ContainsKey(path)).ToList())
        {
            _ticks.Remove(gone);
        }

        Rows = [.. rows.Values.Select(change => new VersionControlRow(change, _ticks.GetValueOrDefault(change.Path, true), with.GetValueOrDefault(change.Path) ?? []))];
    }

    /// <summary>Whether a path is a sidecar's: its file's, after <c>.abyss</c>.</summary>
    private static bool IsSidecar(string path) => path.EndsWith(Sidecar, StringComparison.OrdinalIgnoreCase) && path.Length > Sidecar.Length;

    /// <summary>What to say where Git does not know who commits, or null where that was not it.</summary>
    private static string? WhoAreYou(GitRun run) =>
        run.Error.Contains("user.email", StringComparison.Ordinal) || run.Error.Contains("tell me who you are", StringComparison.OrdinalIgnoreCase)
            ? "Git does not know who you are yet: git config --global user.name and user.email"
            : null;

    private void Bump()
    {
        Version++;
    }
}
