namespace Abyss.Editor.ViewModels;

/// <summary>
/// Project Settings ▸ Version Control's Large Files: where the game's Git LFS files are kept and which kinds, and
/// how much the website keeps of them.
/// </summary>
/// <remarks>
/// <para>
/// <b>The website's storage is offered</b> where the game is linked to an online project and the website says the
/// storage is open to the account; a game that keeps its files there already shows it all the same.
/// </para>
/// <para>
/// <b>Git's credential store holds the computer's sign-in</b> while the game keeps its large files on the website,
/// so a push from the editor, the command line or another Git client signs in; it is taken back as the computer signs
/// out.
/// </para>
/// </remarks>
public sealed class LargeFilesViewModel
{
    private readonly VersionControlViewModel _git;
    private readonly OnlineProjectViewModel _services;
    private readonly Func<string, string, Task> _credential;
    private string? _handed;
    private string? _handedTo;
    private bool _choosingServer;
    private string? _server;

    /// <param name="git">The game's Git, which writes and reads its Git LFS.</param>
    /// <param name="services">The game's online project, and the account the website is asked with.</param>
    /// <param name="credential">
    /// What runs <c>git credential</c> with a verb, <c>approve</c> or <c>reject</c>, and what goes on its input; the
    /// computer's <c>git</c> where null.
    /// </param>
    public LargeFilesViewModel(VersionControlViewModel git, OnlineProjectViewModel services, Func<string, string, Task>? credential = null)
    {
        ArgumentNullException.ThrowIfNull(git);
        ArgumentNullException.ThrowIfNull(services);
        _git = git;
        _services = services;
        _credential = credential ?? RunCredential;
        _git.Pushed += () =>
        {
            if (Storage == LfsStorage.AbyssEngine)
            {
                _services.LookAgain();
            }
        };
    }

    /// <summary>Where the game's large files are kept now.</summary>
    public LfsStorage Storage => GitLfs.StorageOf(_git.LfsOn, _git.LfsServer, _services.Account.Site.Address);

    /// <summary>Whether the website's storage may be picked: the game is linked, and the website says it is open to the account.</summary>
    public bool SiteOpen => _services.Linked is not null && _services.LfsStorage?.Open == true;

    /// <summary>The places the game's large files may be kept, in the order the list shows them.</summary>
    public IReadOnlyList<LfsStorage> Offered => SiteOpen || Storage == LfsStorage.AbyssEngine
        ? [LfsStorage.AbyssEngine, LfsStorage.GitHost, LfsStorage.Custom, LfsStorage.Off]
        : [LfsStorage.GitHost, LfsStorage.Custom, LfsStorage.Off];

    /// <summary>Whether the computer has git-lfs; null until Git was asked.</summary>
    public bool? Installed => _git.LfsInstalled;

    /// <summary>The kinds of file kept in Git LFS.</summary>
    public IReadOnlySet<LfsKind> Kinds => _git.LfsKinds;

    /// <summary>Whether a server's address is shown to be typed: the game names one, or Custom URL was just picked.</summary>
    public bool ShowsServer => _choosingServer || Storage == LfsStorage.Custom;

    /// <summary>The server's address as it is typed, the game's own until it is.</summary>
    public string Server
    {
        get => _server ?? _git.LfsServer ?? string.Empty;
        set => _server = value ?? string.Empty;
    }

    /// <summary>What the website keeps of the game's large files, <c>1.2 GB of 10 GB</c>; null where they are kept elsewhere, or it has not said.</summary>
    public string? Kept => Storage == LfsStorage.AbyssEngine && _services.Project is { } project && _services.LfsStorage is { ProjectQuota: > 0 } storage
        ? $"{GitLfs.Size(project.LfsUsed)} of {GitLfs.Size(storage.ProjectQuota)}"
        : null;

    /// <summary>How full the website's storage is for the game, from 0 to 1.</summary>
    public float KeptFraction => _services.Project is { } project && _services.LfsStorage is { ProjectQuota: > 0 } storage
        ? Math.Clamp(project.LfsUsed / (float)storage.ProjectQuota, 0f, 1f)
        : 0f;

    /// <summary>What a storage is called in the list.</summary>
    public static string NameOf(LfsStorage storage) => storage switch
    {
        LfsStorage.AbyssEngine => "Abyss Engine",
        LfsStorage.GitHost => "Git host's own",
        LfsStorage.Custom => "Custom URL",
        _ => "Off",
    };

    /// <summary>Keeps the game's large files in <paramref name="storage"/>: every kind where none were kept before. Custom URL waits for its address.</summary>
    public void Use(LfsStorage storage)
    {
        if (storage == LfsStorage.Custom)
        {
            _choosingServer = Storage != LfsStorage.Custom;
            _server = _choosingServer ? string.Empty : null;
            return;
        }

        _choosingServer = false;
        _server = null;
        if (storage == Storage)
        {
            return;
        }

        IReadOnlyCollection<LfsKind> kinds = _git.LfsOn ? _git.LfsKinds : GitLfs.Kinds;
        switch (storage)
        {
            case LfsStorage.Off:
                _git.UseLfs(null, null);
                break;
            case LfsStorage.GitHost:
                _git.UseLfs(kinds, null);
                break;
            case LfsStorage.AbyssEngine when _services.Linked is { } project:
                _git.UseLfs(kinds, _services.Account.Site.LfsAddress(project).AbsoluteUri);
                break;
        }
    }

    /// <summary>Why <see cref="Server"/> cannot be kept: not an address git-lfs reaches; null where it can.</summary>
    public string? WhyNotServer =>
        Uri.TryCreate(Server.Trim(), UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? null
            : "Type the Git LFS server's address, starting with https://";

    /// <summary>Keeps the game's large files on the server <see cref="Server"/> names.</summary>
    public void UseServer()
    {
        if (WhyNotServer is not null)
        {
            return;
        }

        string server = Server.Trim();
        _choosingServer = false;
        _server = null;
        if (server != _git.LfsServer || !_git.LfsOn)
        {
            _git.UseLfs(_git.LfsOn ? _git.LfsKinds : GitLfs.Kinds, server);
        }
    }

    /// <summary>Keeps <paramref name="kind"/>'s files in Git LFS, or no longer.</summary>
    public void Tick(LfsKind kind, bool ticked) => _git.TickLfs(kind, ticked);

    /// <summary>Asks for a page of the web to be opened in the person's browser.</summary>
    public event Action<Uri>? Browse;

    /// <summary>Opens where git-lfs comes from, for a computer without it.</summary>
    public void GetGitLfs() => Browse?.Invoke(GitLfs.Download);

    /// <summary>Hands the computer's sign-in to Git's credential store, or takes it back, as the sign-in and the storage change. Interface thread, every frame.</summary>
    public void Pump()
    {
        AccountViewModel account = _services.Account;
        string? token = account.Token;
        Uri site = account.Site.Address;
        if (token is not null && token != _handed && Storage == LfsStorage.AbyssEngine)
        {
            _handed = token;
            _handedTo = account.UserName ?? "abyss";
            Run("approve", $"protocol={site.Scheme}\nhost={site.Authority}\nusername={_handedTo}\npassword={token}\n\n");
        }
        else if (token is null && _handed is not null)
        {
            Run("reject", $"protocol={site.Scheme}\nhost={site.Authority}\nusername={_handedTo}\n\n");
            _handed = null;
            _handedTo = null;
        }
    }

    private void Run(string verb, string input)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await _credential(verb, input).ConfigureAwait(false);
            }
            catch (Exception refused) when (refused is IOException or InvalidOperationException)
            {
                // The store is the person's Git's; one that refuses leaves pushes asking, which the push then says.
            }
        });
    }

    private static async Task RunCredential(string verb, string input)
    {
        await new GitClient(Path.GetTempPath()).RunAsync(["credential", verb], input).ConfigureAwait(false);
    }
}
