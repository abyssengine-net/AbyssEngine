namespace Abyss.Editor.ViewModels;

/// <summary>
/// Git LFS for the game, on Git's thread with the rest of what the panel asks Git, so two runs never want the index
/// at once: whether the computer has git-lfs, which kinds of the game's files it keeps, and on which server.
/// </summary>
public sealed partial class VersionControlViewModel
{
    private LfsFacts? _lfsFacts;
    private bool? _lfsInstalled;
    private bool _lfsOn;
    private string? _lfsServer;
    private IReadOnlySet<LfsKind> _lfsKinds = new HashSet<LfsKind>();

    /// <summary>Whether the computer has git-lfs; null until Git was asked.</summary>
    public bool? LfsInstalled => _lfsInstalled;

    /// <summary>Whether the game's <c>.gitattributes</c> has the editor's Git LFS lines.</summary>
    public bool LfsOn => _lfsOn;

    /// <summary>The server the repository's <c>.lfsconfig</c> names; null for the Git host's own.</summary>
    public string? LfsServer => _lfsServer;

    /// <summary>The kinds of file the editor's lines keep in Git LFS.</summary>
    public IReadOnlySet<LfsKind> LfsKinds => _lfsKinds;

    /// <summary>Says a push went through: what the website keeps of the game's large files may have grown.</summary>
    public event Action? Pushed;

    /// <summary>
    /// Keeps <paramref name="kinds"/> in Git LFS, on <paramref name="server"/> or the Git host's own where it is null,
    /// or nothing where <paramref name="kinds"/> is null; the files of the kinds that changed are added again, so the
    /// next commit moves them in or out of Git LFS.
    /// </summary>
    public void UseLfs(IReadOnlyCollection<LfsKind>? kinds, string? server)
    {
        if (_git is not { } git || Presence != GitPresence.Repository)
        {
            return;
        }

        if (kinds is not null && LfsInstalled != true)
        {
            Problem = "Git LFS is not on this computer";
            Bump();
            return;
        }

        string home = Home;
        HashSet<LfsKind>? wanted = kinds is null ? null : [.. kinds];
        Queue("Setting up Git LFS…", async () =>
        {
            string? problem;
            try
            {
                problem = await WriteLfs(git, home, wanted, server).ConfigureAwait(false);
            }
            catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
            {
                problem = $"Git LFS could not be set up: {unwritten.Message}";
            }

            Action looked = await Look(git).ConfigureAwait(false);
            return () =>
            {
                looked();
                Problem = problem;
            };
        });
    }

    /// <summary>Keeps <paramref name="kind"/>'s files in Git LFS, or no longer, on the server the game has.</summary>
    public void TickLfs(LfsKind kind, bool ticked)
    {
        if (!LfsOn || LfsKinds.Contains(kind) == ticked)
        {
            return;
        }

        UseLfs(ticked ? [.. LfsKinds, kind] : [.. LfsKinds.Where(each => each != kind)], LfsServer);
    }

    /// <summary>Reads the game's Git LFS, on Git's thread; what it found, to land on the interface's.</summary>
    private async Task<Action> LookLfs(GitClient git)
    {
        LfsFacts facts = await FactsOf(git).ConfigureAwait(false);
        string? attributes;
        string? config;
        try
        {
            attributes = ReadIfThere(Path.Combine(git.Folder, GitLfs.AttributesName));
            config = facts.Root.Length > 0 ? ReadIfThere(Path.Combine(facts.Root, GitLfs.ConfigName)) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // A file another program holds this moment: what was read before stands until the next look.
            return () => _lfsInstalled = facts.Installed;
        }

        bool on = GitLfs.IsOn(attributes);
        IReadOnlySet<LfsKind> kinds = GitLfs.KindsIn(attributes);
        string? server = GitLfs.ServerIn(config);
        return () =>
        {
            _lfsInstalled = facts.Installed;
            _lfsOn = on;
            _lfsKinds = kinds;
            _lfsServer = server;
        };
    }

    /// <summary>What a repository's Git LFS does not change while it is open: where its root is, and whether git-lfs is there.</summary>
    private async Task<LfsFacts> FactsOf(GitClient git)
    {
        if (_lfsFacts is { } known && known.Folder == git.Folder)
        {
            return known;
        }

        GitRun root = await git.RunAsync(["rev-parse", "--show-toplevel"]).ConfigureAwait(false);
        GitRun version = await git.RunAsync(["lfs", "version"]).ConfigureAwait(false);
        var facts = new LfsFacts(git.Folder, root.Succeeded ? root.Output.Trim() : string.Empty, version.Succeeded);
        _lfsFacts = facts;
        return facts;
    }

    /// <summary>Writes the game's Git LFS and adds again the files whose kinds changed; what went wrong, or null.</summary>
    private async Task<string?> WriteLfs(GitClient git, string home, IReadOnlySet<LfsKind>? kinds, string? server)
    {
        LfsFacts facts = await FactsOf(git).ConfigureAwait(false);
        if (kinds is not null)
        {
            GitRun installed = await git.RunAsync(["lfs", "install", "--local"]).ConfigureAwait(false);
            if (!installed.Succeeded)
            {
                return $"Git LFS could not be set up: {installed.Said}";
            }
        }

        string attributesPath = Path.Combine(home, GitLfs.AttributesName);
        string? attributes = ReadIfThere(attributesPath);
        IReadOnlySet<LfsKind> before = GitLfs.IsOn(attributes) ? GitLfs.KindsIn(attributes) : new HashSet<LfsKind>();
        WriteOrDelete(attributesPath, attributes, GitLfs.With(attributes, kinds));
        if (attributes is not null && !File.Exists(attributesPath))
        {
            // Git reads a file's attributes from the index where the working tree has no .gitattributes: the lines
            // taken out would still move the files below into Git LFS until the file's deletion is staged.
            await git.RunAsync(["rm", "--cached", "--quiet", "--ignore-unmatch", "--", GitLfs.AttributesName]).ConfigureAwait(false);
        }
        else if (attributes is null && File.Exists(attributesPath))
        {
            // The file back where Off staged its deletion: the index takes the commit's again, so turning Git LFS off
            // and on leaves the game as it was. Where the commit has none, there is nothing to take back.
            await git.RunAsync(["reset", "--quiet", "--", GitLfs.AttributesName]).ConfigureAwait(false);
        }

        if (facts.Root.Length > 0)
        {
            string configPath = Path.Combine(facts.Root, GitLfs.ConfigName);
            string? config = ReadIfThere(configPath);
            WriteOrDelete(configPath, config, GitLfs.WithServer(config, kinds is null ? null : server));
        }

        HashSet<LfsKind> changed = [.. before];
        changed.SymmetricExceptWith(kinds ?? new HashSet<LfsKind>());
        if (changed.Count == 0)
        {
            return null;
        }

        GitRun tracked = await git.RunAsync(["ls-files", "-z"]).ConfigureAwait(false);
        if (!tracked.Succeeded)
        {
            return $"Git could not list the game's files: {tracked.Said}";
        }

        List<string> moving = [.. tracked.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(path => GitLfs.IsOf(path, changed))];
        if (moving.Count == 0)
        {
            return null;
        }

        GitRun added = await git.RunWithPathsAsync(["add", "--renormalize"], moving).ConfigureAwait(false);
        return added.Succeeded ? null : $"The game's files could not be moved: {added.Said}";
    }

    private static string? ReadIfThere(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    /// <summary>Writes <paramref name="text"/> where it differs from what was there; deletes the file where it says nothing.</summary>
    private static void WriteOrDelete(string path, string? was, string text)
    {
        if (text == (was ?? string.Empty))
        {
            return;
        }

        if (text.Length == 0)
        {
            File.Delete(path);
        }
        else
        {
            File.WriteAllText(path, text);
        }
    }

    /// <param name="Folder">The game's folder these are of.</param>
    /// <param name="Root">The repository's root, where <c>.lfsconfig</c> is read; empty where Git could not say.</param>
    /// <param name="Installed">Whether git-lfs is there.</param>
    private sealed record LfsFacts(string Folder, string Root, bool Installed);
}
