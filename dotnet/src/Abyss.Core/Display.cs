using System.Runtime.InteropServices;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>Laid out as <c>abyss_core::display::DisplaySettings</c> is.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DisplayRecord
{
    public uint Mode;
    public uint VSync;
    public uint FrameCap;
    public uint WindowWidth;
    public uint WindowHeight;
    public uint ScreenWidth;
    public uint ScreenHeight;
    public uint ScreenRefreshMillihertz;
    public uint OnScreen;
}

/// <summary>Laid out as <c>abyss_core::display::ScreenMode</c> is.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ScreenModeRecord
{
    public uint Width;
    public uint Height;
    public uint RefreshMillihertz;
}

/// <summary>Laid out as <c>abyss_core::display::ScreenRow</c> is.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ScreenRecord
{
    public uint Width;
    public uint Height;
    public uint RefreshMillihertz;
    public uint Primary;
    public uint NameLength;
}

/// <summary>One screen the game can be shown on, as a settings screen offers it: <see cref="GameDisplay.Screens"/>.</summary>
/// <param name="Name">What the platform calls it: <c>\\.\DISPLAY1</c> on Windows, the monitor's model on macOS, its output on Linux; empty where it says nothing.</param>
/// <param name="Width">How wide, in its own pixels, at the resolution it shows now.</param>
/// <param name="Height">How high, in its own pixels.</param>
/// <param name="RefreshRate">How many times a second it refreshes now, in hertz; 0 where it is not known.</param>
/// <param name="IsPrimary">Whether it is the primary screen, the desktop's main one.</param>
public readonly record struct Screen(string Name, int Width, int Height, float RefreshRate, bool IsPrimary);

/// <summary>A window's size, in logical pixels: <see cref="GameDisplay.WindowSize"/>.</summary>
/// <param name="Width">How wide.</param>
/// <param name="Height">How high.</param>
public readonly record struct WindowSize(int Width, int Height);

/// <summary>One way the screen can be shown, as a settings screen offers it: <see cref="GameDisplay.Resolutions"/>.</summary>
/// <param name="Width">How wide, in the screen's own pixels.</param>
/// <param name="Height">How high, in the screen's own pixels.</param>
/// <param name="RefreshRate">How many times a second it refreshes, in hertz; 0 for the fastest it shows at that size.</param>
public readonly record struct Resolution(int Width, int Height, float RefreshRate);

/// <summary>Laid out as <c>abyss_core::display::SafeArea</c> is.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SafeAreaRecord
{
    public float Top;
    public float Right;
    public float Bottom;
    public float Left;
}

/// <summary>
/// The part of the screen nothing covers, as how far in from each edge it starts, in the screen's
/// logical pixels, an iPhone's points: <see cref="GameDisplay.SafeArea"/>.
/// </summary>
/// <param name="Top">From the top edge: a phone's notch or camera, held upright.</param>
/// <param name="Right">From the right edge.</param>
/// <param name="Bottom">From the bottom edge: a phone's home bar.</param>
/// <param name="Left">From the left edge.</param>
public readonly record struct SafeArea(float Top, float Right, float Bottom, float Left)
{
    /// <summary>A screen nothing covers any of, as a desktop's.</summary>
    public static SafeArea None => default;
}

/// <summary>
/// How the game is displayed, as a settings screen offers it: windowed or fullscreen
/// (<see cref="Mode"/>) on which screen (<see cref="Screen"/>), whether frames wait for the display's
/// refresh (<see cref="VSync"/>), and a frame rate cap (<see cref="FrameRateCap"/>) among the rates
/// the display supports (<see cref="RefreshRates"/>); and the current frame rate
/// (<see cref="FrameRate"/>), for a debug overlay. <see cref="World.Display"/>.
/// </summary>
/// <remarks>
/// <para>
/// In a standalone game a setting applies from the next frame: the window mode and present mode as
/// Bevy changes a window's, and the cap by holding each frame's end until its share of a second has
/// passed. It starts as the Player settings opened the window. In the editor the Game panel's window
/// and pacing are the editor's, so settings are stored and read back but not applied
/// (<see cref="Applies"/> is false); <see cref="FrameRate"/> is measured in both.
/// </para>
/// <para>
/// On a phone, a cap matching one of <see cref="RefreshRates"/> asks the display to refresh at that
/// rate, so 60 on a 90 Hz display is not shown unevenly; another cap, such as 30, asks for its lowest
/// whole multiple there, and no cap leaves the rate to the phone. A phone starts capped at
/// <see cref="PhoneFrameRateCap"/>, steadier and cooler than the display's maximum, at which a phone
/// soon throttles its GPU and drops frames. A desktop display's rate is never changed.
/// </para>
/// </remarks>
public sealed unsafe class GameDisplay
{
    /// <summary>The most frames a second <see cref="FrameRateCap"/> can say.</summary>
    public const int MostFrames = 1000;

    /// <summary>The <see cref="FrameRateCap"/> a game on a phone starts at; see the remarks. A game on a desktop starts at none.</summary>
    public const int PhoneFrameRateCap = 60;

    private readonly World _world;
    private FullscreenMode _mode;
    private bool _vsync = true;
    private int _cap;
    private WindowSize? _windowSize;
    private Resolution? _resolution;
    private int? _screen;

    internal GameDisplay(World world) => _world = world;

    /// <summary>Whether what is set is applied: in a game on its own, and not in the editor, whose window the game's is not.</summary>
    public bool Applies { get; private set; }

    /// <summary>Its window framed, borderless across the screen it is on at the desktop's resolution, or the screen's alone at <see cref="Resolution"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A mode there is none of.</exception>
    /// <exception cref="AbyssException">In a game on its own, exclusive at a <see cref="Resolution"/> the screen does not show; the mode left as it was.</exception>
    public FullscreenMode Mode
    {
        get => _mode;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "a window is shown Windowed, Borderless or Exclusive");
            }

            FullscreenMode was = _mode;
            _mode = value;
            ApplyOr(() => _mode = was);
        }
    }

    /// <summary>
    /// The window's size while <see cref="Mode"/> is <see cref="FullscreenMode.Windowed"/>, in logical pixels; null for
    /// the size it has, as Player opened it or the player dragged it to.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A side of 0 or less.</exception>
    public WindowSize? WindowSize
    {
        get => _windowSize;
        set
        {
            if (value is { } size)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(value));
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(value));
            }

            _windowSize = value;
            Apply();
        }
    }

    /// <summary>
    /// The screen's resolution while <see cref="Mode"/> is <see cref="FullscreenMode.Exclusive"/>: one of
    /// <see cref="Resolutions"/>; null for the one the desktop shows.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A side of 0 or less, or a refresh rate below 0.</exception>
    /// <exception cref="AbyssException">In a game on its own, set while exclusive, a resolution the screen does not show; the resolution left as it was.</exception>
    public Resolution? Resolution
    {
        get => _resolution;
        set
        {
            if (value is { } shown)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(shown.Width, nameof(value));
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(shown.Height, nameof(value));
                ArgumentOutOfRangeException.ThrowIfNegative(shown.RefreshRate, nameof(value));
            }

            Resolution? was = _resolution;
            _resolution = value;
            ApplyOr(() => _resolution = was);
        }
    }

    /// <summary>
    /// The resolutions the screen the game is on can be shown at, largest first, the fastest refresh first at each size,
    /// for a settings screen to offer as <see cref="Resolution"/>. Read as it is asked for, as the window may have moved
    /// to another monitor; empty where there is no screen to read, and on a phone and in a browser.
    /// </summary>
    public IReadOnlyList<Resolution> Resolutions => _world.ScreenModesNow();

    /// <summary>
    /// The screens the game can be shown on, the primary first, then the rest from left to right, for a settings screen to
    /// offer as <see cref="Screen"/>. Read as it is asked for, as a monitor may be plugged in or out; empty where there is
    /// no screen to read, and on a phone and in a browser.
    /// </summary>
    public IReadOnlyList<Screen> Screens => _world.ScreensNow().Screens;

    /// <summary>
    /// The screen the game is shown on, as its place in <see cref="Screens"/>: the one set, or else the one its window is on
    /// now; null where there is none to read. Set, the game moves there - fullscreen across it, or its window to its middle -
    /// and <see cref="Resolutions"/> and <see cref="RefreshRates"/> are of it; null leaves the game where it is.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Below 0.</exception>
    /// <exception cref="AbyssException">In a game on its own, a screen there is none of; the screen left as it was.</exception>
    public int? Screen
    {
        get => _screen ?? _world.ScreensNow().Now;
        set
        {
            if (value is { } screen)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(screen, nameof(value));
            }

            int? was = _screen;
            _screen = value;
            ApplyOr(() => _screen = was);
        }
    }

    /// <summary>Whether it waits for the display to refresh before showing a frame: no tearing, and no more frames than the display shows.</summary>
    public bool VSync
    {
        get => _vsync;
        set
        {
            _vsync = value;
            Apply();
        }
    }

    /// <summary>The most frames a second it draws; 0 for as many as it can. On a phone, the rate its display is asked for too, and <see cref="PhoneFrameRateCap"/> as the game starts; see the remarks.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Below 0, or above <see cref="MostFrames"/>.</exception>
    public int FrameRateCap
    {
        get => _cap;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MostFrames);
            _cap = value;
            Apply();
        }
    }

    /// <summary>How many frames a second are drawn, counted over the last half second.</summary>
    public float FrameRate => _world.FrameRateNow();

    /// <summary>
    /// The refresh rates the display the game is shown on can show at the resolution it shows, in
    /// hertz, highest first, each once: what a settings screen offers <see cref="FrameRateCap"/>
    /// among. Read as it is asked for, as the window may have moved to another monitor; empty where
    /// there is no display to read, as in a browser. On a phone 60 is among them whether it lists it
    /// or not, as some list a game only their highest rate.
    /// </summary>
    public IReadOnlyList<float> RefreshRates => _world.RefreshRatesNow().Rates;

    /// <summary>The refresh rate the display the game is shown on shows now, in hertz; 0 where it is not known, as in a browser.</summary>
    public float RefreshRate => _world.RefreshRatesNow().Now;

    /// <summary>
    /// The part of the screen nothing covers, as how far in from each edge it starts: on an iPhone
    /// its notch or camera, its rounded corners and its home bar are outside it, which the game's
    /// window is drawn under; on an Android phone its camera's cutout, and the system bars where
    /// they are shown; in a browser what the page's CSS says of the game's canvas;
    /// <see cref="SafeArea.None"/> on a desktop. A view of the game's own over the screen, as a banner
    /// ad, is outside it too, as <see cref="SetCovered"/> tells. Read as it is asked for, as it changes
    /// when the phone is turned. In the screen's logical pixels, an iPhone's points. A UI
    /// document's stylesheet reads it too, as <c>var(--safe-area-inset-top)</c> or
    /// <c>env(safe-area-inset-top)</c> and the other three sides, in the document's own pixels, as
    /// its reference resolution scales them, so it pads by as much of the screen.
    /// </summary>
    public SafeArea SafeArea => _world.SafeAreaNow();

    /// <summary>
    /// The part of the screen the device itself leaves: <see cref="SafeArea"/> without what the
    /// game's own views over it cover. What such a view places itself inside, as a banner at the
    /// bottom sits above a phone's home bar.
    /// </summary>
    public SafeArea DeviceSafeArea => _world.DeviceSafeAreaNow();

    /// <summary>
    /// Tells what a view of the game's own over the screen covers of it, as a banner ad a package
    /// shows: how far in from each edge it reaches, the device's safe area beside it included, in the
    /// screen's logical pixels. <see cref="SafeArea"/> and the stylesheets' safe area variables keep
    /// clear of it from then on, so an interface that keeps to the safe area keeps clear of it by
    /// itself. <see cref="SafeArea.None"/> once it covers nothing; a side below none is none.
    /// </summary>
    /// <param name="by">The view's own name, which keeps what two views cover apart, as <c>ads</c>.</param>
    /// <param name="covered">What it covers.</param>
    public void SetCovered(string by, SafeArea covered) => _world.SetCovered(by, covered);

    /// <summary>
    /// How far up from the bottom of the screen a phone's on-screen keyboard reaches, in the
    /// screen's logical pixels: 0 while none is shown, and on a desktop. What is in the documents on
    /// the screen is moved up by itself to show the field being typed into, while each document's
    /// root stays, as the screen it is drawn on; a UI panel in the world, or a document that follows
    /// an entity, is the game's to move, by this.
    /// </summary>
    public float OnScreenKeyboard => _world.OnScreenKeyboardNow();

    /// <summary>How the engine shows the game now, as it was last told: what a test reads back.</summary>
    internal (FullscreenMode Mode, bool VSync, int FrameRateCap) Shown()
    {
        DisplayRecord shown = _world.DisplayNow();
        return ((FullscreenMode)shown.Mode, shown.VSync != 0, (int)shown.FrameCap);
    }

    /// <summary>The engine's whole record of how the game is shown, the sizes with it: what a test reads back.</summary>
    internal DisplayRecord ShownRecord() => _world.DisplayNow();

    /// <summary>
    /// Starts as the window opened - <paramref name="mode"/>, <paramref name="vsync"/>, and on a phone
    /// <see cref="PhoneFrameRateCap"/>, elsewhere no cap - applied from now on where
    /// <paramref name="applies"/>. The player's and the editor's to call, as a game starts or is played.
    /// </summary>
    public void Start(FullscreenMode mode, bool vsync, bool applies) =>
        Start(mode, vsync, applies, Android.IsHost ? PhoneFrameRateCap : 0);

    /// <summary>
    /// Starts as <see cref="Start(FullscreenMode, bool, bool)"/> does, capped at <paramref name="cap"/>: the cap applied
    /// at once where it is one, and exclusive fullscreen too, which the window opened borderless for.
    /// </summary>
    internal void Start(FullscreenMode mode, bool vsync, bool applies, int cap)
    {
        (_mode, _vsync, _cap) = (mode, vsync, cap);
        (_windowSize, _resolution, _screen) = (null, null, null);
        Applies = applies;
        if (cap > 0 || mode == FullscreenMode.Exclusive)
        {
            Apply();
        }
    }

    private void Apply()
    {
        if (Applies)
        {
            _world.ApplyDisplay(new DisplayRecord
            {
                Mode = (uint)_mode,
                VSync = _vsync ? 1u : 0u,
                FrameCap = (uint)_cap,
                WindowWidth = (uint)(_windowSize?.Width ?? 0),
                WindowHeight = (uint)(_windowSize?.Height ?? 0),
                ScreenWidth = (uint)(_resolution?.Width ?? 0),
                ScreenHeight = (uint)(_resolution?.Height ?? 0),
                ScreenRefreshMillihertz = (uint)MathF.Round((_resolution?.RefreshRate ?? 0f) * 1000f),
                OnScreen = _screen is { } screen ? (uint)screen + 1 : 0,
            });
        }
    }

    /// <summary>Applies, or where the engine refuses, puts back what was set (<paramref name="undo"/>) before the refusal is thrown.</summary>
    private void ApplyOr(Action undo)
    {
        try
        {
            Apply();
        }
        catch (AbyssException)
        {
            undo();
            throw;
        }
    }
}

public sealed unsafe partial class World
{
    private GameDisplay? _display;

    /// <summary>How the game is shown as it plays, and how many frames a second it draws; see <see cref="GameDisplay"/>.</summary>
    public GameDisplay Display => _display ??= new GameDisplay(this);

    internal void ApplyDisplay(DisplayRecord settings)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_apply(_handle, &settings));
    }

    internal DisplayRecord DisplayNow()
    {
        ThrowIfDisposed();
        DisplayRecord shown;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display(_handle, &shown));
        return shown;
    }

    internal SafeArea SafeAreaNow()
    {
        ThrowIfDisposed();
        SafeAreaRecord safe;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_safe_area(_handle, &safe));
        return new SafeArea(safe.Top, safe.Right, safe.Bottom, safe.Left);
    }

    internal SafeArea DeviceSafeAreaNow()
    {
        ThrowIfDisposed();
        SafeAreaRecord safe;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_device_safe_area(_handle, &safe));
        return new SafeArea(safe.Top, safe.Right, safe.Bottom, safe.Left);
    }

    internal void SetCovered(string by, SafeArea covered)
    {
        ArgumentException.ThrowIfNullOrEmpty(by);
        ThrowIfDisposed();
        byte[] named = Encoding.UTF8.GetBytes(by);
        fixed (byte* first = named)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_display_set_covered(_handle, first, (uint)named.Length, covered.Top, covered.Right, covered.Bottom, covered.Left));
        }
    }

    internal float OnScreenKeyboardNow()
    {
        ThrowIfDisposed();
        float bottom;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_keyboard(_handle, &bottom));
        return bottom;
    }

    internal float FrameRateNow()
    {
        ThrowIfDisposed();
        float rate;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_frame_rate(_handle, &rate));
        return rate;
    }

    internal Resolution[] ScreenModesNow()
    {
        ThrowIfDisposed();
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_screen_modes(_handle, null, 0, &count));
        if (count == 0)
        {
            return [];
        }

        var modes = new ScreenModeRecord[count];
        fixed (ScreenModeRecord* every = modes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_screen_modes(_handle, every, (uint)modes.Length, &count));
        }

        var resolutions = new Resolution[Math.Min(count, (uint)modes.Length)];
        for (int at = 0; at < resolutions.Length; at++)
        {
            resolutions[at] = new Resolution((int)modes[at].Width, (int)modes[at].Height, modes[at].RefreshMillihertz / 1000f);
        }

        return resolutions;
    }

    internal (Screen[] Screens, int? Now) ScreensNow()
    {
        ThrowIfDisposed();
        uint count;
        uint namesLength;
        int now;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_screens(_handle, null, 0, &count, null, 0, &namesLength, &now));
        if (count == 0)
        {
            return ([], null);
        }

        var rows = new ScreenRecord[count];
        byte[] names = new byte[namesLength];
        fixed (ScreenRecord* every = rows)
        fixed (byte* text = names)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_screens(_handle, every, (uint)rows.Length, &count, text, (uint)names.Length, &namesLength, &now));
        }

        // A monitor plugged in between the two reads leaves names longer than the bytes given, none of them written.
        bool named = namesLength <= names.Length;
        var screens = new Screen[Math.Min(count, (uint)rows.Length)];
        int from = 0;
        for (int at = 0; at < screens.Length; at++)
        {
            int length = (int)rows[at].NameLength;
            string name = named && from + length <= names.Length ? System.Text.Encoding.UTF8.GetString(names, from, length) : "";
            from += length;
            screens[at] = new Screen(name, (int)rows[at].Width, (int)rows[at].Height, rows[at].RefreshMillihertz / 1000f, rows[at].Primary != 0);
        }

        return (screens, now >= 0 && now < screens.Length ? now : null);
    }

    internal (float[] Rates, float Now) RefreshRatesNow()
    {
        ThrowIfDisposed();
        const uint Some = 32;
        float* some = stackalloc float[(int)Some];
        uint count;
        float now;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_refresh_rates(_handle, some, Some, &count, &now));
        if (count <= Some)
        {
            return (new ReadOnlySpan<float>(some, (int)count).ToArray(), now);
        }

        float[] all = new float[count];
        fixed (float* every = all)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_refresh_rates(_handle, every, (uint)all.Length, &count, &now));
        }

        return (all.AsSpan(0, (int)Math.Min(count, (uint)all.Length)).ToArray(), now);
    }
}
