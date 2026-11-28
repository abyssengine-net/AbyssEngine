using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// What a world has from the moment it is made: a window, assets, a renderer.
/// </summary>
/// <remarks>
/// <para>
/// <b>Set up when made, as a game's Rust plugins are installed last and find what is there</b>, as a
/// Bevy game's plugins come after <c>DefaultPlugins</c>: a plugin checking for Bevy's clock or a
/// renderer is answered by what went in before it. Nothing adds these afterwards.
/// </para>
/// <para>
/// A part left <see langword="null"/> is one the world does not have. A world with none is headless
/// (tests, benchmarks, a dedicated server) and pays for none of it.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using World world = World.Create(new WorldSetup
/// {
///     Window = new WindowSetup("Orbit", 1280, 720),
///     Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")),
///     Rendering = new RenderSetup(),
/// });
/// </code>
/// </example>
public sealed record WorldSetup
{
    /// <summary>The engine's window, and the input that comes through it.</summary>
    public WindowSetup? Window { get; init; }

    /// <summary>
    /// The asset server and the asset types. A renderer brings them too, from Bevy's default root,
    /// when this is <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// Available without a renderer: a dedicated server may want mesh data for collision with no GPU.
    /// </remarks>
    public AssetSetup? Assets { get; init; }

    /// <summary>
    /// The renderer, and the camera and light it starts with. Needs <see cref="Window"/>, since it
    /// presents into one.
    /// </summary>
    /// <remarks>
    /// The GPU device is built asynchronously, so a host driving frames itself gets <see langword="false"/>
    /// from <see cref="World.RunBevyFrame"/> for the first few; under
    /// <see cref="World.RunFrameLoop(Func{float, bool}, Action{float})"/> the runner waits.
    /// </remarks>
    public RenderSetup? Rendering { get; init; }

    /// <summary>
    /// Whether sound is heard: played to the platform's output, where there is one, rather than to
    /// nothing. A world with assets plays sound either way, so a test runs a game's sound silently.
    /// </summary>
    public bool Audio { get; init; }
}

/// <summary>The engine's window.</summary>
/// <remarks>
/// <para>
/// <b>A window hands the frame loop to the platform:</b> afterwards only
/// <see cref="World.RunFrameLoop(Func{float, bool}, Action{float})"/> advances the app, as
/// <see cref="World.RunBevyFrame"/> would not pump the window's messages and it would stop responding.
/// </para>
/// <para>
/// <b>Make a world with one, and run the loop, from the main thread</b>, as the platform's event loop
/// expects; anywhere else is a native panic, arriving as <see cref="AbyssStatus.Panic"/> with the
/// reason. So no unit test opens a window.
/// </para>
/// </remarks>
/// <param name="Title">Text in the title bar.</param>
/// <param name="Width">Width in logical pixels.</param>
/// <param name="Height">Height in logical pixels.</param>
public sealed record WindowSetup(string Title = "AbyssEngine", int Width = 1280, int Height = 720)
{
    /// <summary>Whether to wait for vertical blank when presenting. On unless turned off.</summary>
    public bool VSync { get; init; } = true;

    /// <summary>
    /// Whether this window is going to be docked inside another application's. Turns off
    /// decorations, starts it hidden, and lets the engine's event loop run off the main thread so
    /// the host can keep it - see <see cref="World.WindowHandle"/> for the other half.
    /// </summary>
    /// <remarks>
    /// <b>Windows and Linux only:</b> on macOS neither the engine nor a host toolkit can give up the
    /// main thread, so the flag is ignored and the window opens as its own.
    /// </remarks>
    public bool Embedded { get; init; }

    /// <summary>How the window fills the screen: a window of the size given, or borderless across the screen it opens on.</summary>
    public FullscreenMode Fullscreen { get; init; } = FullscreenMode.Windowed;

    /// <summary>Whether the window can be resized. On unless turned off.</summary>
    public bool Resizable { get; init; } = true;

    /// <summary>
    /// Where the window's client area's top left corner goes on the desktop, in physical pixels - where
    /// it was when it was last open, say - or null for where the platform puts a new window. A place on
    /// no monitor any more is not kept: the window opens in the middle of the primary one.
    /// </summary>
    public (int X, int Y)? Place { get; init; }

    /// <summary>Whether the window opens maximized: at <see cref="Place"/> first, so that it goes back there when it is restored.</summary>
    public bool Maximized { get; init; }
}

/// <summary>Where a world's assets are read from.</summary>
/// <param name="Root">
/// The directory every loaded path is resolved against, or <see langword="null"/> for Bevy's default,
/// <c>assets</c> beside the executable. The only boundary between a path and the disk, so a host that
/// lets a person or a script name files sets it to the project.
/// </param>
public sealed record AssetSetup(string? Root = null);

/// <summary>The renderer.</summary>
public sealed record RenderSetup
{
    /// <summary>
    /// Linear RGBA in 0..1 for the color the window is cleared to, or <see langword="null"/> for
    /// the engine's default.
    /// </summary>
    public (float R, float G, float B, float A)? ClearColor { get; init; }

    /// <summary>
    /// How many samples a 2D or 3D camera draws with where it says none of its own - 1 for no MSAA,
    /// 2, 4 or 8 - or null for Bevy's four. A camera with an MSAA of its own keeps it.
    /// </summary>
    /// <remarks>
    /// A built game on Android gives its Player's Android Anti-Aliasing, none unless the game says, as a
    /// phone's GPU pays for MSAA in every pass Bevy draws.
    /// </remarks>
    public int? CameraMsaa { get; init; }

    /// <summary>
    /// Whether there is a GPU to draw on; on unless turned off. Without one the renderer is built as
    /// it is with one - Bevy's shader library loaded, what a game's shaders import - and draws
    /// nothing, so it needs no window: what a build on a computer with no GPU makes, to compile a
    /// game's shaders against.
    /// </summary>
    public bool Gpu { get; init; } = true;
}
