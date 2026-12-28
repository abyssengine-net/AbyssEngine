using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The game as an application: its name, maker and version from its Player settings, and the build
/// profile it was built with; whether it is running in the editor, or in the background on a phone;
/// quitting from its code (a main menu's Exit) and whether quitting is possible; and opening a web
/// page (an About screen's link). <see cref="World.Application"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Quit"/> ends a standalone game after the frame it is called in: its plugins are told
/// they are stopping while the world still exists, so they can save, and then the window closes. The
/// window's close button and Alt+F4 end it the same way, and so does the engine where it cannot go on,
/// as after a graphics error: <see cref="Quitting"/> is set as that last frame starts. In the editor
/// it stops Play, as the Stop button does.
/// </para>
/// <para>
/// On a computer, Ctrl+C in the terminal it was started from, and the system asking it to stop (<c>SIGTERM</c>, as
/// <c>docker stop</c> sends), ask it to quit as its window's close button does. A second ends it at once.
/// </para>
/// <para>
/// While <see cref="HoldQuit"/> is set, the player's own ways to quit (the close button, Alt+F4, and
/// on a Mac Cmd+Q and the Dock's Quit) end nothing: they set <see cref="QuitAsked"/>, so the game can
/// ask in its own words ("Save before quitting?") and answer with <see cref="Quit"/> or
/// <see cref="KeepPlaying"/>. A game's own Exit asks the same way with <see cref="AskToQuit"/>. A
/// browser does not let a page ask in its own words, so it asks its own question before the tab closes
/// or reloads. The editor's Stop asks nothing.
/// </para>
/// <para>
/// The name is what the build was given: Product, or the game assembly's name when Player names none,
/// as in the window title; in the editor it is read from Player when Play starts.
/// </para>
/// </remarks>
public sealed class GameApplication
{
    private bool _holdQuit;

    internal GameApplication()
    {
    }

    /// <summary>What the game is called: Player's Product, or the game's own name where it says none.</summary>
    public string Product { get; private set; } = string.Empty;

    /// <summary>Who makes it, as Player says; empty where it says no one.</summary>
    public string Company { get; private set; } = string.Empty;

    /// <summary>Its version, as Player says: <c>major.minor.patch</c>.</summary>
    public string Version { get; private set; } = PlayerSettings.DefaultVersion;

    /// <summary>
    /// The build profile it was built with, by its id - <c>android-google</c>, <c>win64-demo</c> - as Build Settings lists
    /// it; in the editor, the one picked. Empty where none is known: a game played from its folder.
    /// </summary>
    public string Profile { get; private set; } = string.Empty;

    /// <summary>Whether it is played in the editor, rather than on its own.</summary>
    public bool InEditor { get; private set; }

    /// <summary>
    /// Whether it plays with no window, renderer or sound, as a dedicated server does: a built game started with
    /// <c>--headless</c>. Its frames are capped at its fixed rate, and its log goes to the terminal.
    /// </summary>
    public bool IsHeadless { get; private set; }

    /// <summary>
    /// The command line it was started with, without the program: a built game's, or <c>dotnet run</c>'s, such as
    /// <c>--headless --port 7777</c>. Empty in the editor and in a browser, which start a game with none.
    /// </summary>
    public IReadOnlyList<string> Arguments { get; internal set; } = [];

    /// <summary>Whether its end has been asked for, by <see cref="Quit"/>, by its window's close while it holds no quit, or by the engine where it cannot go on: what ends it after this frame.</summary>
    public bool Quitting { get; private set; }

    /// <summary>Ends the game after this frame: a game on its own closes, its plugins told first; the editor stops Play.</summary>
    public void Quit()
    {
        Quitting = true;
        QuitAsked = false;
    }

    /// <summary>
    /// Whether the player's own ways to quit ask the game first, setting <see cref="QuitAsked"/>,
    /// rather than end it: set while there is something to lose, such as progress not saved. In a
    /// browser, the browser asks before its tab is closed or reloaded. False as the game starts.
    /// </summary>
    public bool HoldQuit
    {
        get => _holdQuit;
        set
        {
            if (value == _holdQuit)
            {
                return;
            }

            _holdQuit = value;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_hold_leave(value ? 1u : 0u));
        }
    }

    /// <summary>
    /// Whether the player asked to quit while <see cref="HoldQuit"/> was set, and the game has not
    /// answered: <see cref="Quit"/> ends it, <see cref="KeepPlaying"/> plays on.
    /// </summary>
    public bool QuitAsked { get; private set; }

    /// <summary>
    /// Asks to quit as the window's close button does: sets <see cref="QuitAsked"/> while
    /// <see cref="HoldQuit"/> is set, and otherwise quits.
    /// </summary>
    public void AskToQuit()
    {
        if (HoldQuit)
        {
            QuitAsked = true;
        }
        else
        {
            Quit();
        }
    }

    /// <summary>Answers <see cref="QuitAsked"/> with no: the game plays on.</summary>
    public void KeepPlaying() => QuitAsked = false;

    /// <summary>
    /// Whether the game is in the background: on a phone, another app in front of it or its screen
    /// off. Never on a computer, where a game plays on behind other windows, nor in a browser,
    /// whose hidden tab has no frames to be told in.
    /// </summary>
    public bool InBackground { get; private set; }

    /// <summary>
    /// Raised on the engine thread as the game goes to the background, in its last frame before the
    /// system may stop it - to save, or send what it keeps - and as it comes back, in its first.
    /// <see cref="InBackground"/> says which.
    /// </summary>
    public event Action? InBackgroundChanged;

    /// <summary>What the Profiler calls the game's handlers of <see cref="InBackgroundChanged"/>.</summary>
    private static readonly ProfiledCode s_backgroundChanged = new(nameof(InBackgroundChanged), null, ProfileRole.Async);

    /// <summary>Says whether the game is in the background, as the player reads it each frame: <see cref="InBackgroundChanged"/> raised where that changed.</summary>
    internal void Follow(bool inBackground)
    {
        if (inBackground == InBackground)
        {
            return;
        }

        InBackground = inBackground;
        if (InBackgroundChanged is { } changed)
        {
            using (HostProfile.Call(s_backgroundChanged, ProfileRole.Event))
            {
                changed();
            }
        }
    }

    /// <summary>
    /// Whether <see cref="Quit"/> ends anything a player sees: false in a browser, where a game
    /// cannot close the tab it plays in, so a menu leaves its Quit out.
    /// </summary>
    public bool CanQuit => !Browser.IsHost;

    /// <summary>Whether the game plays in a browser: where its <see cref="JSImportAttribute"/> methods call its page.</summary>
    public bool IsWeb => Browser.IsHost;

    /// <summary>
    /// Opens a web page: in the system's browser, or in a new tab where the game plays in a browser -
    /// where the browser refuses a tab no click or key asked for, on the player's next click or key.
    /// Nothing waits for it.
    /// </summary>
    /// <param name="url">The page's link: <c>https://</c> or <c>http://</c> and a site, as <c>https://abyssengine.net</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="url"/> is null.</exception>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidLink"/> for what is not a web page's link - another scheme, no
    /// site, a space - which is never opened, so a game cannot start another program through one.
    /// </exception>
    public void OpenLink(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_open_link(url));
    }

    /// <summary>Says what the game is, from its Player settings, as it starts: in the editor where <paramref name="inEditor"/>. The player's and the editor's to call, as a game starts or is played.</summary>
    /// <param name="player">Its Player, as the profile built or picked makes it.</param>
    /// <param name="product">What it is called.</param>
    /// <param name="inEditor">Whether it is played in the editor.</param>
    /// <param name="profile">The build profile it is, by its id; empty for none known.</param>
    /// <param name="headless">Whether it plays with no window, renderer or sound.</param>
    /// <param name="onlineProject">The online project it is linked to (<c>settings/project.json</c>), which the engine's relay and lobbies know it by; null for none.</param>
    public void Start(PlayerSettings player, string product, bool inEditor, string profile = "", bool headless = false, Guid? onlineProject = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(profile);
        Profile = profile;
        Product = product;
        Company = player.Company;
        Version = player.Version;
        InEditor = inEditor;
        OnlineProject = onlineProject;
        IsHeadless = headless;
        Quitting = false;
        QuitAsked = false;
        HoldQuit = false;
        InBackground = false;
    }

    /// <summary>The online project it is linked to, which the engine's relay and lobbies know it by; null for none.</summary>
    internal Guid? OnlineProject { get; private set; }

    /// <summary>Whether its end was asked for since this was last asked: once a quit. The editor's, which stops Play for it.</summary>
    public bool TakeQuit()
    {
        bool asked = Quitting;
        Quitting = false;
        return asked;
    }
}

public sealed partial class World
{
    private GameApplication? _application;

    /// <summary>The game as an application: its name and version, whether it is in the editor, and Quit; see <see cref="GameApplication"/>.</summary>
    public GameApplication Application => _application ??= new GameApplication();
}
