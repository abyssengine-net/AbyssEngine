using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>Laid out as <c>abyss_core::display::DisplaySettings</c> is.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DisplayRecord
{
    public uint Mode;
    public uint VSync;
    public uint FrameCap;
}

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
/// How the game is shown as it plays, as a settings screen offers it: its window framed or across
/// the screen (<see cref="Mode"/>), waiting for the display to refresh before it shows a frame
/// (<see cref="VSync"/>), and no more frames a second than <see cref="FrameRateCap"/>, among the
/// rates the display refreshes at (<see cref="RefreshRates"/>); and how many it is drawing
/// (<see cref="FrameRate"/>), as a debug screen shows. <see cref="World.Display"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>In a game on its own</b> a setting applies from the next frame: the window's mode and present mode
/// as Bevy changes a window's, and the cap by holding each frame's end until its share of a second has
/// passed. It starts as the Player settings opened the window.
/// </para>
/// <para>
/// <b>In the editor</b> the Game panel's window and pace are the editor's: a setting is kept and read
/// back, not applied (<see cref="Applies"/> is false). <see cref="FrameRate"/> is counted in both.
/// </para>
/// <para>
/// <b>On a phone</b> a cap at one of <see cref="RefreshRates"/> asks the display to refresh at it, so 60
/// on a 90 Hz display is not shown unevenly; another cap, such as 30, asks for its lowest whole
/// multiple there, and no cap leaves the rate to the phone. A phone starts capped at
/// <see cref="PhoneFrameRateCap"/>: steadier and cooler than the display's most, at which a phone soon
/// lowers its GPU's clock and drops frames. A desktop's display is never asked.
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

    internal GameDisplay(World world) => _world = world;

    /// <summary>Whether what is set is applied: in a game on its own, and not in the editor, whose window the game's is not.</summary>
    public bool Applies { get; private set; }

    /// <summary>Its window framed, or borderless across the screen it is on, the desktop's resolution kept.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A mode there is none of.</exception>
    public FullscreenMode Mode
    {
        get => _mode;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "a window is shown Windowed or Borderless");
            }

            _mode = value;
            Apply();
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
    /// window is drawn under; <see cref="SafeArea.None"/> on a desktop. Read as it is asked for, as
    /// it changes when the phone is turned. In the screen's logical pixels, an iPhone's points. A UI
    /// document's stylesheet reads it too, as <c>var(--safe-area-inset-top)</c> or
    /// <c>env(safe-area-inset-top)</c> and the other three sides, in the document's own pixels, as
    /// its reference resolution scales them, so it pads by as much of the screen.
    /// </summary>
    public SafeArea SafeArea => _world.SafeAreaNow();

    /// <summary>How the engine shows the game now, as it was last told: what a test reads back.</summary>
    internal (FullscreenMode Mode, bool VSync, int FrameRateCap) Shown()
    {
        DisplayRecord shown = _world.DisplayNow();
        return ((FullscreenMode)shown.Mode, shown.VSync != 0, (int)shown.FrameCap);
    }

    /// <summary>
    /// Starts as the window opened — <paramref name="mode"/>, <paramref name="vsync"/>, and on a phone
    /// <see cref="PhoneFrameRateCap"/>, elsewhere no cap — applied from now on where
    /// <paramref name="applies"/>. The player's and the editor's to call, as a game starts or is played.
    /// </summary>
    public void Start(FullscreenMode mode, bool vsync, bool applies) =>
        Start(mode, vsync, applies, Android.IsHost ? PhoneFrameRateCap : 0);

    /// <summary>Starts as <see cref="Start(FullscreenMode, bool, bool)"/> does, capped at <paramref name="cap"/>: the cap applied at once where it is one.</summary>
    internal void Start(FullscreenMode mode, bool vsync, bool applies, int cap)
    {
        (_mode, _vsync, _cap) = (mode, vsync, cap);
        Applies = applies;
        if (cap > 0)
        {
            Apply();
        }
    }

    private void Apply()
    {
        if (Applies)
        {
            _world.ApplyDisplay(new DisplayRecord { Mode = (uint)_mode, VSync = _vsync ? 1u : 0u, FrameCap = (uint)_cap });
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
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_apply(_handle, &settings), nameof(AbyssFfi.abyss_display_apply));
    }

    internal DisplayRecord DisplayNow()
    {
        ThrowIfDisposed();
        DisplayRecord shown;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display(_handle, &shown), nameof(AbyssFfi.abyss_display));
        return shown;
    }

    internal SafeArea SafeAreaNow()
    {
        ThrowIfDisposed();
        SafeAreaRecord safe;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_safe_area(_handle, &safe), nameof(AbyssFfi.abyss_display_safe_area));
        return new SafeArea(safe.Top, safe.Right, safe.Bottom, safe.Left);
    }

    internal float FrameRateNow()
    {
        ThrowIfDisposed();
        float rate;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_frame_rate(_handle, &rate), nameof(AbyssFfi.abyss_display_frame_rate));
        return rate;
    }

    internal (float[] Rates, float Now) RefreshRatesNow()
    {
        ThrowIfDisposed();
        const uint Some = 32;
        float* some = stackalloc float[(int)Some];
        uint count;
        float now;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_refresh_rates(_handle, some, Some, &count, &now), nameof(AbyssFfi.abyss_display_refresh_rates));
        if (count <= Some)
        {
            return (new ReadOnlySpan<float>(some, (int)count).ToArray(), now);
        }

        float[] all = new float[count];
        fixed (float* every = all)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_display_refresh_rates(_handle, every, (uint)all.Length, &count, &now), nameof(AbyssFfi.abyss_display_refresh_rates));
        }

        return (all.AsSpan(0, (int)Math.Min(count, (uint)all.Length)).ToArray(), now);
    }
}
