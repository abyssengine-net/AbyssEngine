using System.Diagnostics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Git in the editor: what <c>git status</c> says, read; a game with no repository given one; its
/// changes listed with a tick each, the ticked committed and nothing else; a game inside a larger
/// repository its own files alone; branches made and switched; changes discarded; and a remote
/// fetched, pulled and pushed - each with the computer's own <c>git</c>, in folders of the test's.
/// </summary>
public sealed class VersionControlTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-git-{Guid.NewGuid():N}");
    private readonly List<string> _trashed = [];

    public VersionControlTests()
    {
        Directory.CreateDirectory(_root);

        // Who commits, for a computer whose Git has not been told.
        Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "tester@example.com");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Tester");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "tester@example.com");
    }

    public void Dispose()
    {
        try
        {
            // Git keeps its objects read-only.
            foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>Runs git in <paramref name="folder"/>, failing the test where it fails; what it wrote.</summary>
    private static string Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error}");
        return output;
    }

    /// <summary>A game's folder with a file or two, made a repository with its first commit.</summary>
    private string Game(string name = "game")
    {
        string game = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(game, "assets", "scenes"));
        File.WriteAllText(Path.Combine(game, "assets", "scenes", "main.scene"), "{}\n");
        File.WriteAllText(Path.Combine(game, "assets", "rock.mat"), "{}\n");
        Git(game, "init", "--quiet", "--initial-branch=main");
        Git(game, "add", "--all");
        Git(game, "commit", "--quiet", "--message", "first");
        return game;
    }

    private VersionControlViewModel Opened(string game, string git = "git")
    {
        var control = new VersionControlViewModel(() => path => { _trashed.Add(path); File.Delete(path); }, git);
        control.Open(game);
        Landed(control);
        return control;
    }

    /// <summary>Lets what Git was asked to do land.</summary>
    private static void Landed(VersionControlViewModel control)
    {
        control.Finish();
        control.Pump();
    }

    /// <summary>
    /// Each record of <c>git status --porcelain=v2 --branch -z</c> read: the branch, its upstream and
    /// how far apart they are; a file changed, added, deleted, renamed, in conflict and new; each by
    /// its path from the game's folder, one outside it left out; in path order.
    /// </summary>
    [Fact]
    public void WhatGitStatusSaysIsRead()
    {
        string porcelain = string.Join('\0',
            "# branch.oid 0123456789abcdef0123456789abcdef01234567",
            "# branch.head main",
            "# branch.upstream origin/main",
            "# branch.ab +2 -3",
            "1 .M N... 100644 100644 100644 aaaa bbbb game/assets/rock.mat",
            "1 A. N... 000000 100644 100644 0000 cccc game/assets/new file.png",
            "1 .D N... 100644 100644 000000 dddd dddd game/assets/gone.png",
            "2 R. N... 100644 100644 100644 eeee eeee R100 game/assets/moved.mat",
            "game/assets/was.mat",
            "u UU N... 100644 100644 100644 100644 ffff gggg hhhh game/assets/scenes/main.scene",
            "? game/scripts/Comet.cs",
            "1 .M N... 100644 100644 100644 aaaa bbbb other/outside.txt",
            string.Empty);

        GitStatus status = GitClient.ParseStatus(porcelain, "game/");

        Assert.Equal("main", status.Branch);
        Assert.Equal("origin/main", status.Upstream);
        Assert.Equal((2, 3), (status.Ahead, status.Behind));
        Assert.Equal(
            [
                new GitChange("assets/gone.png", GitState.Deleted),
                new GitChange("assets/moved.mat", GitState.Renamed, "assets/was.mat"),
                new GitChange("assets/new file.png", GitState.Added),
                new GitChange("assets/rock.mat", GitState.Modified),
                new GitChange("assets/scenes/main.scene", GitState.Conflicted),
                new GitChange("scripts/Comet.cs", GitState.Untracked),
            ],
            status.Changes);

        GitStatus detached = GitClient.ParseStatus("# branch.oid abc\0# branch.head (detached)\0", string.Empty);
        Assert.Equal(string.Empty, detached.Branch);
        Assert.Null(detached.Upstream);
    }

    /// <summary>
    /// A file whose deletion is staged while it is still there, as <c>git rm --cached</c> leaves it, which Git lists
    /// twice, deleted and new, is one changed row, and commits as the file it is.
    /// </summary>
    [Fact]
    public void AFileGitListsDeletedAndNewIsOneChangedRow()
    {
        string game = Game();
        File.WriteAllText(Path.Combine(game, "assets", "rock.mat"), "rougher\n");
        Git(game, "rm", "--cached", "--quiet", "assets/rock.mat");
        VersionControlViewModel control = Opened(game);

        VersionControlRow row = Assert.Single(control.Rows);
        Assert.Equal(new GitChange("assets/rock.mat", GitState.Modified), row.Change);
        Assert.Equal(GitState.Modified, control.StateOf("assets/rock.mat"));

        control.Message = "Rougher";
        Assert.True(control.Commit());
        Landed(control);
        Assert.Empty(control.Rows);
        Assert.Equal("rougher\n", Git(game, "show", "HEAD:assets/rock.mat"));
    }

    /// <summary>
    /// A game in no repository says so, and Create Repository makes one of its folder: the engine's
    /// .gitignore where it has none, and its files the first commit; a computer with no Git says so.
    /// </summary>
    [Fact]
    public void AGameWithNoRepositoryIsGivenOne()
    {
        string game = Path.Combine(_root, "fresh");
        Directory.CreateDirectory(Path.Combine(game, "assets"));
        File.WriteAllText(Path.Combine(game, "assets", "rock.mat"), "{}\n");

        Assert.Equal(GitPresence.NoGit, Opened(game, "git-that-is-not-there").Presence);

        VersionControlViewModel control = Opened(game);
        Assert.Equal(GitPresence.NoRepository, control.Presence);

        control.CreateRepository();
        Landed(control);

        Assert.Null(control.Problem);
        Assert.Equal(GitPresence.Repository, control.Presence);
        Assert.Empty(control.Rows);
        Assert.Contains("bin/", File.ReadAllText(Path.Combine(game, ".gitignore")), StringComparison.Ordinal);
        Assert.Contains("Initial commit", Git(game, "log", "--format=%s"), StringComparison.Ordinal);
        Assert.Contains("assets/rock.mat", Git(game, "ls-files"), StringComparison.Ordinal);
    }

    /// <summary>
    /// A game whose <c>settings/project.json</c> says it uses no version control runs no Git, though it
    /// is in a repository; Use with Git says it does, in the file, and looks at it; and one naming a
    /// version control this editor does not know says so.
    /// </summary>
    [Fact]
    public void AGameUsingNoVersionControlRunsNoGit()
    {
        string game = Game();
        File.WriteAllText(Path.Combine(game, "assets", "rock.mat"), "changed\n");
        new ProjectStamp("0.0.1") { VersionControl = ProjectStamp.NoVersionControl }.Write(game);

        VersionControlViewModel control = Opened(game);
        Assert.Equal((GitPresence.Off, ProjectStamp.NoVersionControl), (control.Presence, control.Mode));
        Assert.Empty(control.Rows);
        Assert.Null(control.StateOf("assets/rock.mat"));

        control.Use(ProjectStamp.Git);
        Landed(control);
        Assert.Equal((GitPresence.Repository, ProjectStamp.Git), (control.Presence, control.Mode));
        Assert.Equal(new ProjectStamp("0.0.1") { VersionControl = ProjectStamp.Git }, ProjectStamp.Read(game));
        Assert.Equal(GitState.Modified, control.StateOf("assets/rock.mat"));

        control.Use(ProjectStamp.NoVersionControl);
        Landed(control);
        Assert.Equal(GitPresence.Off, control.Presence);
        Assert.Null(control.StateOf("assets/rock.mat"));

        new ProjectStamp("0.0.1") { VersionControl = "perforce" }.Write(game);
        VersionControlViewModel other = Opened(game);
        Assert.Equal((GitPresence.Unsupported, "perforce"), (other.Presence, other.Mode));
        Assert.Empty(other.Rows);
    }

    /// <summary>
    /// What changed is listed in path order, each ticked; Commit commits the ticked files with the
    /// message and nothing else - an unticked one stays changed - and empties the message; a commit
    /// with no message, or nothing ticked, cannot be made.
    /// </summary>
    [Fact]
    public void TheTickedFilesAreCommittedAndNothingElse()
    {
        string game = Game();
        File.WriteAllText(Path.Combine(game, "assets", "rock.mat"), "{\"roughness\": 1}\n");
        File.WriteAllText(Path.Combine(game, "assets", "moss.png"), "moss");
        File.Delete(Path.Combine(game, "assets", "scenes", "main.scene"));

        VersionControlViewModel control = Opened(game);
        Assert.Equal("main", control.Status?.Branch);
        Assert.Equal(
            [("assets/moss.png", GitState.Untracked, true), ("assets/rock.mat", GitState.Modified, true), ("assets/scenes/main.scene", GitState.Deleted, true)],
            control.Rows.Select(row => (row.Change.Path, row.Change.State, row.Ticked)));
        Assert.Equal("A commit needs a message", control.WhyNotCommit);

        control.Tick("assets/rock.mat", false);
        control.Message = "Moss, and the old scene gone";
        control.Description = "The rock stays as it is.";
        Assert.Equal("Commit 2 files to main", control.CommitLabel);
        Assert.Null(control.WhyNotCommit);

        Assert.True(control.Commit());
        Landed(control);

        Assert.Null(control.Problem);
        Assert.Equal(string.Empty, control.Message);
        Assert.Equal([("assets/rock.mat", false)], control.Rows.Select(row => (row.Change.Path, row.Ticked)));
        Assert.Equal("Moss, and the old scene gone\n\nThe rock stays as it is.\n", Git(game, "log", "-1", "--format=%B").Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n') + "\n");
        Assert.Equal("assets/moss.png\nassets/scenes/main.scene\n", Git(game, "show", "--name-only", "--format=", "HEAD").Replace("\r\n", "\n", StringComparison.Ordinal));

        control.TickAll(false);
        Assert.Equal("No file is ticked", control.WhyNotCommit);
    }

    /// <summary>
    /// A file renamed by <c>git mv</c>, the rename already in Git's index, is one row and is committed
    /// as a rename: its old path is in neither the folder nor the index, which <c>git add</c> refuses,
    /// so the commit alone is given it.
    /// </summary>
    [Fact]
    public void ARenameGitAlreadyHoldsIsCommitted()
    {
        string game = Game();
        Git(game, "mv", "assets/rock.mat", "assets/stone.mat");

        VersionControlViewModel control = Opened(game);
        Assert.Equal([("assets/stone.mat", GitState.Renamed, "assets/rock.mat")], control.Rows.Select(row => (row.Change.Path, row.Change.State, row.Change.Was)));
        control.Message = "The rock is stone";
        Assert.True(control.Commit());
        Landed(control);

        Assert.Null(control.Problem);
        Assert.Empty(control.Rows);
        Assert.Equal("R100\tassets/rock.mat\tassets/stone.mat\n", Git(game, "show", "--name-status", "--format=", "-M", "HEAD").Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>
    /// A game inside a larger repository lists its own files alone, by their paths from its folder;
    /// and each file's state is there for the Project panel, a file whose sidecar alone changed as
    /// changed, and a folder with a change under it said so.
    /// </summary>
    [Fact]
    public void AGameInsideALargerRepositoryShowsItsOwnFiles()
    {
        string repository = Path.Combine(_root, "engine");
        string game = Path.Combine(repository, "samples", "Orbit");
        Directory.CreateDirectory(Path.Combine(game, "assets"));
        File.WriteAllText(Path.Combine(game, "assets", "rock.png"), "rock");
        File.WriteAllText(Path.Combine(game, "assets", "rock.png.abyss"), "{}");
        File.WriteAllText(Path.Combine(repository, "README.md"), "engine");
        Git(repository, "init", "--quiet", "--initial-branch=main");
        Git(repository, "add", "--all");
        Git(repository, "commit", "--quiet", "--message", "first");

        File.WriteAllText(Path.Combine(game, "assets", "rock.png.abyss"), "{\"filter\": \"point\"}");
        File.WriteAllText(Path.Combine(repository, "README.md"), "the engine");

        VersionControlViewModel control = Opened(game);

        VersionControlRow row = Assert.Single(control.Rows);
        Assert.Equal(new GitChange("assets/rock.png", GitState.Modified), row.Change);
        Assert.Equal([new GitChange("assets/rock.png.abyss", GitState.Modified)], row.With);
        Assert.Equal(GitState.Modified, control.StateOf("assets/rock.png"));
        Assert.Null(control.StateOf("assets/sand.png"));
        Assert.True(control.HasChangesUnder("assets"));
        Assert.False(control.HasChangesUnder("scripts"));
    }

    /// <summary>
    /// A file and its sidecar are one row, ticked, committed and discarded together: a new file with
    /// its new sidecar committed as one, and a file whose sidecar alone changed taken back with it,
    /// the file itself left as it was.
    /// </summary>
    [Fact]
    public void AFileAndItsSidecarGoTogether()
    {
        string game = Game();
        File.WriteAllText(Path.Combine(game, "assets", "moss.png"), "moss");
        File.WriteAllText(Path.Combine(game, "assets", "moss.png.abyss"), "{}");
        File.WriteAllText(Path.Combine(game, "assets", "rock.mat.abyss"), "{\"guid\": \"1\"}");
        Git(game, "add", "assets/rock.mat.abyss");
        Git(game, "commit", "--quiet", "--message", "the rock's sidecar");
        File.WriteAllText(Path.Combine(game, "assets", "rock.mat.abyss"), "{\"guid\": \"2\"}");

        VersionControlViewModel control = Opened(game);
        Assert.Equal(
            [("assets/moss.png", GitState.Untracked, "assets/moss.png.abyss"), ("assets/rock.mat", GitState.Modified, "assets/rock.mat.abyss")],
            control.Rows.Select(row => (row.Change.Path, row.Change.State, Assert.Single(row.With).Path)));

        control.Discard(["assets/rock.mat"]);
        Landed(control);
        Assert.Null(control.Problem);
        Assert.Equal("{\"guid\": \"1\"}", File.ReadAllText(Path.Combine(game, "assets", "rock.mat.abyss")));
        Assert.Equal("{}\n", File.ReadAllText(Path.Combine(game, "assets", "rock.mat")).Replace("\r\n", "\n", StringComparison.Ordinal));

        control.Message = "Moss";
        control.Commit();
        Landed(control);
        Assert.Empty(control.Rows);
        Assert.Equal("assets/moss.png\nassets/moss.png.abyss\n", Git(game, "show", "--name-only", "--format=", "HEAD").Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>A branch is made where the current one is and checked out; switched back; and a name Git cannot take, or one there already, refused.</summary>
    [Fact]
    public void BranchesAreMadeAndSwitched()
    {
        string game = Game();
        VersionControlViewModel control = Opened(game);
        Assert.Equal(["main"], control.Branches);

        Assert.Equal("A branch's name has no spaces and none of ~ ^ : ? * [ \\ or ..", control.WhyNotBranch("a comet"));
        Assert.Equal("There is a branch called main already", control.WhyNotBranch("main"));

        control.NewBranch("comet");
        Landed(control);
        Assert.Equal("comet", control.Status?.Branch);
        Assert.Equal(["comet", "main"], control.Branches);

        control.Switch("main");
        Landed(control);
        Assert.Equal("main", control.Status?.Branch);
        Assert.Null(control.Problem);
    }

    /// <summary>A changed file is taken back to its last commit, a deleted one comes back, and a new one goes to the trash.</summary>
    [Fact]
    public void ChangesAreDiscarded()
    {
        string game = Game();
        string rock = Path.Combine(game, "assets", "rock.mat");
        string moss = Path.Combine(game, "assets", "moss.png");
        string scene = Path.Combine(game, "assets", "scenes", "main.scene");
        File.WriteAllText(rock, "changed");
        File.WriteAllText(moss, "moss");
        File.Delete(scene);
        VersionControlViewModel control = Opened(game);
        Assert.Equal(3, control.Rows.Count);

        control.Discard(["assets/rock.mat", "assets/moss.png", "assets/scenes/main.scene"]);
        Landed(control);

        Assert.Null(control.Problem);
        Assert.Empty(control.Rows);
        Assert.Equal("{}\n", File.ReadAllText(rock).Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.True(File.Exists(scene));
        Assert.Equal([moss], _trashed);
    }

    /// <summary>
    /// A remote's branch: Push with no upstream sets it; what another clone pushes is fetched and
    /// counted as behind, and Pull brings it; a repository with no remote says so.
    /// </summary>
    [Fact]
    public void ARemoteIsFetchedPulledAndPushed()
    {
        string game = Game();
        VersionControlViewModel control = Opened(game);
        control.Push();
        Landed(control);
        Assert.Equal("This repository has no remote to fetch from or push to", control.Problem);

        string remote = Path.Combine(_root, "remote.git");
        Git(_root, "init", "--quiet", "--bare", remote);
        Git(game, "remote", "add", "origin", remote);
        control.Refresh();
        Landed(control);
        Assert.True(control.HasRemote);

        control.Push();
        Landed(control);
        Assert.Null(control.Problem);
        Assert.Null(control.Progress);
        Assert.Equal("origin/main", control.Status?.Upstream);

        // Another clone's commit, pushed.
        string other = Path.Combine(_root, "other");
        Git(_root, "clone", "--quiet", "--branch", "main", remote, other);
        File.WriteAllText(Path.Combine(other, "assets", "comet.mat"), "{}");
        Git(other, "add", "--all");
        Git(other, "commit", "--quiet", "--message", "a comet");
        Git(other, "push", "--quiet");

        control.Fetch();
        Landed(control);
        Assert.Equal(1, control.Status?.Behind);

        control.Pull();
        Landed(control);
        Assert.Null(control.Problem);
        Assert.Equal(0, control.Status?.Behind);
        Assert.True(File.Exists(Path.Combine(game, "assets", "comet.mat")));

        File.WriteAllText(Path.Combine(game, "assets", "rock.mat"), "changed");
        control.Refresh();
        Landed(control);
        control.Message = "A rougher rock";
        control.Commit();
        Landed(control);
        Assert.Equal(1, control.Status?.Ahead);
        control.Push();
        Landed(control);
        Assert.Equal(0, control.Status?.Ahead);
        Assert.Contains("A rougher rock", Git(remote, "log", "--format=%s", "main"), StringComparison.Ordinal);
    }

    /// <summary>
    /// A push asked for its progress tells it as Git writes it, its last stage last, and leaves Git's progress lines
    /// out of what it says Git wrote, the rest kept.
    /// </summary>
    [Fact]
    public async Task APushTellsItsProgress_AndSaysOnlyWhatIsNotProgress()
    {
        string game = Game();
        string remote = Path.Combine(_root, "remote.git");
        Git(_root, "init", "--quiet", "--bare", remote);
        Git(game, "remote", "add", "origin", remote);

        var told = new List<GitProgress>();
        GitRun run = await new GitClient(game).RunWithProgressAsync(["push", "--progress", "origin", "main"], progress =>
        {
            lock (told)
            {
                told.Add(progress);
            }
        });

        Assert.True(run.Succeeded, run.Error);
        Assert.NotEmpty(told);
        Assert.StartsWith("Writing objects: 100% (", told[^1].Text, StringComparison.Ordinal);
        Assert.Equal(1f, told[^1].Fraction);
        Assert.DoesNotContain("Writing objects", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', run.Error);
        Assert.Contains("main -> main", run.Error, StringComparison.Ordinal);
    }

    /// <summary>
    /// A repository with no remote is published to GitHub: GitHub lists the accounts the sign-in may make one for, the
    /// repository is made for the one picked, as private as asked, added as <c>origin</c>, and the branch pushed to it as
    /// its upstream. A name GitHub refuses is said and adds nothing; with no sign-in, nothing is asked of GitHub.
    /// </summary>
    [Fact]
    public void ARepositoryIsPublishedToGitHub()
    {
        string game = Game("Space Race");
        VersionControlViewModel control = Opened(game);
        Assert.Equal("Space-Race", control.RepositoryName);
        var github = new MadeOnGitHub(Path.Combine(_root, "made.git"));
        control.GitHub = new GitHubRepositories(_ => Task.FromResult<string?>(null), github);
        control.AskGitHub();
        Asked(control);
        Assert.StartsWith("This computer is not signed in to GitHub", control.GitHubProblem, StringComparison.Ordinal);
        Assert.Empty(github.Asked);

        control.GitHub = new GitHubRepositories(_ => Task.FromResult<string?>("gho_signed_in"), github);
        control.AskGitHub();
        Asked(control);
        Assert.Null(control.GitHubProblem);
        Assert.Equal(("ada", "acme"), (control.GitHubOwners?.User, Assert.Single(control.GitHubOwners!.Organizations)));

        github.Taken = true;
        control.PublishToGitHub("acme", "space-race", isPrivate: true);
        Landed(control);
        Assert.Equal("GitHub refused it: name already exists on this account", control.Problem);
        Assert.False(control.HasRemote);

        github.Taken = false;
        control.PublishToGitHub("acme", "space-race", isPrivate: true);
        Landed(control);
        Assert.Null(control.Problem);
        Assert.True(control.HasRemote);
        Assert.Equal("origin/main", control.Status?.Upstream);
        Assert.Equal(("POST", "/orgs/acme/repos", "Bearer gho_signed_in", """{"name":"space-race","private":true,"auto_init":false}"""), github.Asked.Last());
        Assert.Equal(Git(game, "rev-parse", "HEAD"), Git(github.Made, "rev-parse", "main"));

        // With a remote, there is nothing to publish.
        control.PublishToGitHub("ada", "another", isPrivate: false);
        Landed(control);
        Assert.DoesNotContain(github.Asked, asked => asked.Path == "/user/repos");
    }

    /// <summary>
    /// GitHub is signed in to with the token git's credential helper keeps for github.com, as a push signs in; with no
    /// helper that has one, with none.
    /// </summary>
    [Fact]
    public async Task GitHubIsSignedInToAsGitPushes()
    {
        // The computer's own helpers cleared first, an empty one resetting the list, so its real sign-in is never read;
        // and what is read is never put in a failure's message.
        string game = Game();
        Git(game, "config", "credential.helper", string.Empty);
        Git(game, "config", "--add", "credential.helper", "!f() { test \"$1\" = get && printf 'protocol=https\\nhost=github.com\\nusername=ada\\npassword=gho_from_the_helper\\r\\n'; }; f");
        string? read = await VersionControlViewModel.SignInAsync(new GitClient(game), CancellationToken.None);
        Assert.True(read == "gho_from_the_helper", "the helper's token was not the one read");

        Git(game, "config", "--unset-all", "credential.helper");
        Git(game, "config", "credential.helper", string.Empty);
        Git(game, "config", "--add", "credential.helper", "!f() { exit 0; }; f");
        read = await VersionControlViewModel.SignInAsync(new GitClient(game), CancellationToken.None);
        Assert.True(read is null, "a token was read where no helper has one");
    }

    /// <summary>Lets what GitHub was asked land.</summary>
    private static void Asked(VersionControlViewModel control)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (control.AskingGitHub)
        {
            control.Pump();
            Assert.True(DateTime.UtcNow < until, "GitHub's answer did not land");
            Thread.Sleep(5);
        }
    }

    /// <summary>GitHub as Publish to GitHub asks it: an account in one organization, and a repository made as a bare one on disk.</summary>
    private sealed class MadeOnGitHub(string made) : HttpMessageHandler
    {
        /// <summary>Where the repository is made.</summary>
        public string Made { get; } = made;

        /// <summary>Whether the name is taken, which GitHub refuses.</summary>
        public bool Taken { get; set; }

        /// <summary>What was asked: the method, the path, the Authorization header and the body.</summary>
        public List<(string Method, string Path, string? Authorization, string Body)> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            string path = request.RequestUri!.AbsolutePath;
            lock (Asked)
            {
                Asked.Add((request.Method.Method, path, request.Headers.Authorization?.ToString(), body));
            }

            if (path == "/user")
            {
                return Json(System.Net.HttpStatusCode.OK, """{"login":"ada"}""");
            }

            if (path == "/user/orgs")
            {
                return Json(System.Net.HttpStatusCode.OK, """[{"login":"acme"}]""");
            }

            if (Taken)
            {
                return Json((System.Net.HttpStatusCode)422, """{"message":"Repository creation failed.","errors":[{"resource":"Repository","code":"custom","field":"name","message":"name already exists on this account"}]}""");
            }

            Git(Path.GetDirectoryName(Made)!, "init", "--quiet", "--bare", Made);
            return Json(System.Net.HttpStatusCode.Created, $$"""{"clone_url":"{{new Uri(Made).AbsoluteUri}}"}""");
        }

        private static HttpResponseMessage Json(System.Net.HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
    }
}
