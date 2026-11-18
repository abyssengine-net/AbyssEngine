using System.Collections.Concurrent;
using System.Net;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Project Settings' Services: the online project the game is linked to, <c>"onlineProject"</c> in
/// <c>settings/project.json</c>, which everyone working on the game shares, and the website's services belong to.
/// Linked, it is shown as the website tells the account of it, or as one the account has none of; not linked, one
/// is made, or one of the account's linked.
/// </summary>
/// <remarks>
/// <para>
/// <b>Asked of the website off the interface thread</b>, with the computer's sign-in; what it answers lands in
/// <see cref="Pump"/>. Asked again as the sign-in changes, and as the link does.
/// </para>
/// <para>
/// <b>The link is the file's</b>: written at once, so it is committed with the game, and read again as the game
/// opens. The website is never told of a link or an unlink: a project is the game's for whoever has the file.
/// </para>
/// </remarks>
public sealed class OnlineProjectViewModel : ObservableObject
{
    private readonly Func<AccountViewModel> _account;
    private readonly ConcurrentQueue<Action> _landed = new();
    private long _asked;
    private string? _askedWith;
    private IReadOnlyList<OnlineProject> _projects = [];
    private IReadOnlyList<SiteTeam> _teams = [];
    private string _newName = string.Empty;
    private Guid? _linked;
    private OnlineProject? _project;
    private bool _missing;
    private bool _busy;
    private string? _problem;
    private string? _newTeam;
    private SiteLfsStorage? _lfsStorage;

    /// <summary>Services for the account <paramref name="account"/> gives, as it is now.</summary>
    public OnlineProjectViewModel(Func<AccountViewModel> account)
    {
        ArgumentNullException.ThrowIfNull(account);
        _account = account;
    }

    /// <summary>The game's folder; empty while no game is open.</summary>
    public string Home { get; private set; } = string.Empty;

    /// <summary>The id <c>settings/project.json</c> links the game to; null for none.</summary>
    public Guid? Linked
    {
        get => _linked;
        private set => Set(ref _linked, value);
    }

    /// <summary>The linked project, as the website tells the account of it; null until it has, or where it has none.</summary>
    public OnlineProject? Project
    {
        get => _project;
        private set => Set(ref _project, value);
    }

    /// <summary>Whether the website has no project of the linked id the account may see: another's, or removed.</summary>
    public bool Missing
    {
        get => _missing;
        private set => Set(ref _missing, value);
    }

    /// <summary>Whether the website is being asked.</summary>
    public bool Busy
    {
        get => _busy;
        private set => Set(ref _busy, value);
    }

    /// <summary>What went wrong the last time, said as the website or the file said it; null where nothing did.</summary>
    public string? Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    /// <summary>The website's Git LFS storage as the account may use it; null until the website said, or where it could not.</summary>
    public SiteLfsStorage? LfsStorage
    {
        get => _lfsStorage;
        private set => Set(ref _lfsStorage, value);
    }

    /// <summary>The account's projects, its own and its teams', any of which the game may be linked to.</summary>
    public IReadOnlyList<OnlineProject> Projects
    {
        get => _projects;
        private set => Set(ref _projects, value);
    }

    /// <summary>The teams the account owns or administers, which a project may be made for.</summary>
    public IReadOnlyList<SiteTeam> Teams
    {
        get => _teams;
        private set => Set(ref _teams, value);
    }

    /// <summary>What a project made now is called: the game's folder's name until something else is typed.</summary>
    public string NewName
    {
        get => _newName;
        set => Set(ref _newName, value);
    }

    /// <summary>The team a project made now is for, by its name; null for the account's own.</summary>
    public string? NewTeam
    {
        get => _newTeam;
        set => Set(ref _newTeam, value);
    }

    /// <summary>The account the computer is signed in as.</summary>
    public AccountViewModel Account => _account();

    /// <summary>Whether the computer is signed in, which everything here asks the website with.</summary>
    public bool SignedIn => Account.Token is not null;

    /// <summary>Where the account's projects are on the website.</summary>
    public Uri Page => Account.Site.Page("/account/projects");

    /// <summary>Asks for a page of the website to be opened in the person's browser.</summary>
    public event Action<Uri>? Browse;

    /// <summary>Opens the account's projects on the website.</summary>
    public void Visit() => Browse?.Invoke(Page);

    /// <summary>Reads the link of the game in <paramref name="home"/>, and asks the website of it.</summary>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        Home = home;
        NewName = home.Length > 0 ? Path.GetFileName(Path.TrimEndingDirectorySeparator(home)) : string.Empty;
        NewTeam = null;
        Problem = null;
        Linked = ReadLink();
        _askedWith = null;
        Project = null;
        Missing = false;
        Projects = [];
        Teams = [];
    }

    /// <summary>
    /// Asks the website again where the sign-in changed since it last did, or nothing was asked yet: what the link
    /// names, or the account's projects and teams to link or make one. Interface thread, as the page is shown.
    /// </summary>
    public void Look()
    {
        string? token = Account.Token;
        if (Home.Length == 0 || token == _askedWith)
        {
            return;
        }

        _askedWith = token;
        Project = null;
        Missing = false;
        Projects = [];
        Teams = [];
        LfsStorage = null;
        if (token is not null)
        {
            Ask(token);
        }
    }

    /// <summary>Asks the website again, as <see cref="Look"/> does, though the sign-in is the same: after a push, for what the storage keeps.</summary>
    public void LookAgain()
    {
        if (Busy)
        {
            return;
        }

        _askedWith = null;
        Look();
    }

    /// <summary>Makes a project called <see cref="NewName"/>, the account's own or <see cref="NewTeam"/>'s, and links the game to it.</summary>
    public void Create()
    {
        if (Account.Token is not { } token || Busy || NewName.Trim().Length == 0)
        {
            return;
        }

        string name = NewName.Trim();
        string? team = NewTeam;
        AbyssSite site = Account.Site;
        long asked = ++_asked;
        Busy = true;
        Problem = null;
        _ = Task.Run(async () =>
        {
            try
            {
                OnlineProject made = await site.CreateProjectAsync(name, team, token, CancellationToken.None).ConfigureAwait(false);
                _landed.Enqueue(() =>
                {
                    Busy = false;
                    if (asked == _asked && WriteLink(made.Id))
                    {
                        Project = made;
                    }
                });
            }
            catch (SiteException refused)
            {
                _landed.Enqueue(() =>
                {
                    Busy = false;
                    Problem = refused.Status == HttpStatusCode.Forbidden && team is null
                        ? "This computer signed in before its sign-in could make projects: sign out of the editor and in again."
                        : refused.Message;
                });
            }
        });
    }

    /// <summary>Links the game to <paramref name="project"/>, one of the account's.</summary>
    public void Link(OnlineProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (WriteLink(project.Id))
        {
            Project = project;
            Missing = false;
        }
    }

    /// <summary>Links the game to no project; the project itself stays the account's on the website.</summary>
    public void Unlink()
    {
        if (!WriteLink(null))
        {
            return;
        }

        Project = null;
        Missing = false;
        if (Account.Token is { } token)
        {
            Ask(token);
        }
    }

    /// <summary>Takes what the website answered. Interface thread, every frame.</summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Action? landed))
        {
            landed();
        }
    }

    private void Ask(string token)
    {
        AbyssSite site = Account.Site;
        Guid? linked = Linked;
        long asked = ++_asked;
        Busy = true;
        _ = Task.Run(async () =>
        {
            try
            {
                // Git LFS on the website is offered where it says it is open; one that cannot say is offered nothing.
                SiteLfsStorage? storage;
                try
                {
                    storage = await site.LfsStorageAsync(token, CancellationToken.None).ConfigureAwait(false);
                }
                catch (SiteException)
                {
                    storage = null;
                }

                if (linked is { } id)
                {
                    OnlineProject? found = await site.ProjectAsync(id, token, CancellationToken.None).ConfigureAwait(false);
                    IReadOnlyList<OnlineProject> mine = found is null ? await site.ProjectsAsync(token, CancellationToken.None).ConfigureAwait(false) : [];
                    _landed.Enqueue(() =>
                    {
                        if (asked == _asked)
                        {
                            Busy = false;
                            Project = found;
                            Missing = found is null;
                            Projects = mine;
                            LfsStorage = storage;
                        }
                    });
                    return;
                }

                IReadOnlyList<OnlineProject> projects = await site.ProjectsAsync(token, CancellationToken.None).ConfigureAwait(false);

                // A project of the account's own is made all the same where its teams cannot be told.
                IReadOnlyList<SiteTeam> teams;
                try
                {
                    teams = await site.TeamsAsync(token, CancellationToken.None).ConfigureAwait(false);
                }
                catch (SiteException)
                {
                    teams = [];
                }
                _landed.Enqueue(() =>
                {
                    if (asked == _asked)
                    {
                        Busy = false;
                        Projects = projects;
                        Teams = teams;
                        LfsStorage = storage;
                        NewTeam = NewTeam is { } team && teams.Any(each => each.Name == team) ? team : null;
                    }
                });
            }
            catch (SiteException unasked)
            {
                _landed.Enqueue(() =>
                {
                    if (asked == _asked)
                    {
                        Busy = false;
                        Problem = unasked.Message;
                    }
                });
            }
        });
    }

    private Guid? ReadLink()
    {
        try
        {
            return Home.Length > 0 ? ProjectStamp.Read(Home)?.OnlineProject : null;
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            Problem = $"{ProjectStamp.PathName} could not be read: {unread.Message}";
            return null;
        }
    }

    /// <summary>Writes the link into <c>settings/project.json</c>; whether it was.</summary>
    private bool WriteLink(Guid? project)
    {
        try
        {
            ((ProjectStamp.Read(Home) ?? ProjectStamp.Now) with { OnlineProject = project }).Write(Home);
            Linked = project;
            Problem = null;
            return true;
        }
        catch (Exception unwritten) when (unwritten is FormatException or IOException or UnauthorizedAccessException)
        {
            Problem = $"{ProjectStamp.PathName} could not be written: {unwritten.Message}";
            return false;
        }
    }
}
