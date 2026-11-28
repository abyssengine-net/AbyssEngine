using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The game as an application: what it is called, who makes it and its version, as its Player
/// settings say; whether it is played in the editor; its end, asked for from its code — a main
/// menu's Exit — and whether there is one; and a web page opened from it, an About screen's link.
/// <see cref="World.Application"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Quit</b> ends a game on its own after the frame it is asked in: its plugins told they are
/// stopping, with the world still there, so what they save is saved, and then the window closed. Its
/// window's close button and Alt+F4 end it the same way. In the editor it stops Play, as the Stop
/// button does.
/// </para>
/// <para>
/// <b>Asking first.</b> While <see cref="HoldQuit"/> is set, the player's own ways to quit — the
/// window's close button, Alt+F4, and on a Mac Cmd+Q and the Dock's Quit — end nothing: they set
/// <see cref="QuitAsked"/>, for the game to ask in its own words ("Save before quitting?") and answer
/// with <see cref="Quit"/> or <see cref="KeepPlaying"/>. A game's own Exit asks the same with
/// <see cref="AskToQuit"/>. In a browser, which lets no page ask in its own words, the browser asks
/// its own question before the tab is closed or reloaded. The editor's Stop asks nothing.
/// </para>
/// <para>
/// <b>What it is called</b> is what the build was given: Product, or the game's assembly's name where
/// Player names none, as its window's title is; in the editor, read from Player as Play starts.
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

    /// <summary>Whether it is played in the editor, rather than on its own.</summary>
    public bool InEditor { get; private set; }

    /// <summary>Whether its end has been asked for, by <see cref="Quit"/>, or by its window's close while it holds no quit: what ends it after this frame.</summary>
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
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_hold_leave(value ? 1u : 0u), nameof(AbyssFfi.abyss_hold_leave));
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
    /// Whether <see cref="Quit"/> ends anything a player sees: false in a browser, where a game
    /// cannot close the tab it plays in, so a menu leaves its Quit out.
    /// </summary>
    public bool CanQuit => !Browser.IsHost;

    /// <summary>Whether the game plays in a browser: where its <see cref="JSImportAttribute"/> methods call its page.</summary>
    public bool IsWeb => Browser.IsHost;

    /// <summary>
    /// Opens a web page: in the system's browser, or in a new tab where the game plays in a browser —
    /// where the browser refuses a tab no click or key asked for, on the player's next click or key.
    /// Nothing waits for it.
    /// </summary>
    /// <param name="url">The page's link: <c>https://</c> or <c>http://</c> and a site, as <c>https://abyssengine.net</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="url"/> is null.</exception>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidLink"/> for what is not a web page's link — another scheme, no
    /// site, a space — which is never opened, so a game cannot start another program through one.
    /// </exception>
    public void OpenLink(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_open_link(url), nameof(AbyssFfi.abyss_open_link));
    }

    /// <summary>Says what the game is, from its Player settings, as it starts: in the editor where <paramref name="inEditor"/>. The player's and the editor's to call, as a game starts or is played.</summary>
    public void Start(PlayerSettings player, string product, bool inEditor)
    {
        ArgumentNullException.ThrowIfNull(player);
        Product = product;
        Company = player.Company;
        Version = player.Version;
        InEditor = inEditor;
        Quitting = false;
        QuitAsked = false;
        HoldQuit = false;
    }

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
