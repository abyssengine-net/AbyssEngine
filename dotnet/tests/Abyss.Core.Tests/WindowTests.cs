using System.Runtime.CompilerServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Windows besides the first, through the managed boundary.
/// </summary>
/// <remarks>
/// Headless, so no platform window appears: what crosses is the engine's half - a window asked
/// for, what is reported about it before the platform has made it, a frame painted into it, and
/// closing it. The real windows are the driving script's to show.
/// </remarks>
public sealed class WindowTests
{
    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    /// <summary>The two rows are the size the engine writes.</summary>
    [Fact]
    public void TheRowsAreTheSizeTheAbiNames()
    {
        Assert.Equal(24, Unsafe.SizeOf<WindowState>());
        Assert.Equal(24, Unsafe.SizeOf<DisplayMonitor>());
    }

    /// <summary>A window is reported where and as big as it was asked, before it exists.</summary>
    /// <remarks>
    /// The platform's window appears the next time the event loop runs, which on a headless world
    /// is never - so everything here is what was asked for, and <c>Created</c> says so.
    /// </remarks>
    [Fact]
    public void AWindowIsWhereItWasAskedToBe()
    {
        using World world = Painting();

        WindowId window = world.SpawnWindow(100, 200, 640, 480, WindowFlags.None, title: "Inspector");

        Assert.False(window.IsPrimary);

        WindowState state = Assert.IsType<WindowState>(world.WindowStateOf(window));
        Assert.Equal((100, 200, 640u, 480u), (state.X, state.Y, state.Width, state.Height));
        Assert.False(state.Created);
        Assert.False(state.Focused);

        world.PlaceWindow(window, 150, 250);
        world.ResizeWindow(window, 800, 600);
        world.ShowWindow(window);
        world.RetitleWindow(window, "Hierarchy");

        state = Assert.IsType<WindowState>(world.WindowStateOf(window));
        Assert.Equal((150, 250, 800u, 600u), (state.X, state.Y, state.Width, state.Height));
    }

    /// <summary>A window that has gone, and a primary that never came, are answers rather than errors.</summary>
    [Fact]
    public void AMissingWindowIsNull()
    {
        using World world = Painting();

        Assert.Null(world.WindowStateOf(WindowId.Primary));

        WindowId window = world.SpawnWindow(0, 0, 100, 100);
        world.DespawnWindow(window);

        Assert.Null(world.WindowStateOf(window));
    }

    /// <summary>Changing a window nobody opened is a mistake, and says which one.</summary>
    /// <remarks>
    /// Asking about one is an answer; moving one is an order, and an order to a window that is not
    /// there - or to the primary, which is not a caller's to move - is refused by code.
    /// </remarks>
    [Fact]
    public void ChangingAWindowNobodyOpenedIsRefused()
    {
        using World world = Painting();

        AbyssException error = Assert.Throws<AbyssException>(() => world.PlaceWindow(new WindowId(12345), 0, 0));
        Assert.Equal(AbyssStatus.WindowNotFound, error.Status);

        error = Assert.Throws<AbyssException>(() => world.DespawnWindow(WindowId.Primary));
        Assert.Equal(AbyssStatus.WindowNotFound, error.Status);
    }

    /// <summary>
    /// The main window's title is said every frame, from before the window exists, so a window that
    /// is not there is an answer rather than an error; and holding its close is said before it does.
    /// </summary>
    [Fact]
    public void TheMainWindowIsRetitledAndHeldBeforeItExists()
    {
        using World world = Painting();

        Assert.False(world.RetitleWindow(WindowId.Primary, "orbit* — Abyss.Orbit — AbyssEngine"));
        world.HoldWindowClose(true);
        world.HoldWindowClose(false);

        WindowId window = world.SpawnWindow(0, 0, 100, 100);
        Assert.True(world.RetitleWindow(window, "Inspector"));
        world.DespawnWindow(window);
        Assert.False(world.RetitleWindow(window, "Inspector"));
    }

    /// <summary>A window with no pixels in it is refused rather than opened.</summary>
    [Fact]
    public void AWindowWithNoPixelsIsRefused()
    {
        using World world = Painting();

        AbyssException error = Assert.Throws<AbyssException>(() => world.SpawnWindow(0, 0, 0, 100));
        Assert.Equal(AbyssStatus.InvalidWindowRequest, error.Status);
    }

    /// <summary>A frame painted into a window reaches it, and counts as a draw call of the interface's.</summary>
    [Fact]
    public void AFrameReachesASecondWindow()
    {
        using World world = Painting();
        WindowId window = world.SpawnWindow(0, 0, 400, 300);

        PaintVertex[] vertices =
        [
            new(0f, 0f, 0f, 0f, 0xFFFF_FFFF),
            new(64f, 0f, 0f, 0f, 0xFFFF_FFFF),
            new(0f, 64f, 0f, 0f, 0xFFFF_FFFF),
        ];
        uint[] indices = [0, 1, 2];
        PaintBatch[] batches = [new(0f, 0f, 400f, 300f, 0, 3, 0)];

        Assert.Equal(1u, world.PaintWindow(window, vertices, indices, batches, 400f, 300f));
        Assert.Equal(1u, world.PaintDrawCalls());

        // And it goes with the window.
        world.DespawnWindow(window);
        Assert.Equal(0u, world.PaintDrawCalls());
    }

    /// <summary>A headless world has no monitors, and nothing to hand a handle out for.</summary>
    [Fact]
    public void AHeadlessWorldHasNoMonitorsAndNoHandles()
    {
        using World world = Painting();
        WindowId window = world.SpawnWindow(0, 0, 100, 100);

        Assert.Empty(world.Monitors());
        Assert.Null(world.HandleOf(window));
    }

    /// <summary>Moving the game's camera needs a camera, and a headless world has none.</summary>
    [Fact]
    public void MovingTheCameraNeedsARenderer()
    {
        using World world = Painting();
        WindowId window = world.SpawnWindow(0, 0, 100, 100);

        AbyssException error = Assert.Throws<AbyssException>(() => world.SetCameraWindow(window));
        Assert.Equal(AbyssStatus.NoRenderer, error.Status);

        error = Assert.Throws<AbyssException>(() => world.SetCameraActive(false));
        Assert.Equal(AbyssStatus.NoRenderer, error.Status);
    }

    /// <summary>A window keeps the pointer shape it is given, and every shape comes back.</summary>
    /// <remarks>
    /// A primary that does not exist - every headless world - is false and null rather than an
    /// exception, because an interface says the shape every frame and should not have to catch
    /// its way through a world with no window to say it to.
    /// </remarks>
    [Fact]
    public void AWindowKeepsThePointerShapeItIsGiven()
    {
        using World world = Painting();
        WindowId window = world.SpawnWindow(0, 0, 100, 100);

        Assert.Equal(CursorShape.Default, world.CursorOf(window));

        foreach (CursorShape shape in Enum.GetValues<CursorShape>())
        {
            Assert.True(world.SetCursor(window, shape));
            Assert.Equal(shape, world.CursorOf(window));
        }

        Assert.False(world.SetCursor(WindowId.Primary, CursorShape.Text));
        Assert.Null(world.CursorOf(WindowId.Primary));

        AbyssException error = Assert.Throws<AbyssException>(() => world.SetCursor(window, (CursorShape)99));
        Assert.Equal(AbyssStatus.InvalidWindowRequest, error.Status);
    }

    /// <summary>
    /// The input method is asked for in a window and turned off again, and nothing is composed in a
    /// window no method has composed in; a primary that does not exist is false and null, as the
    /// pointer's shape is, while off is always there to ask for.
    /// </summary>
    [Fact]
    public void TheInputMethodIsAskedForInAWindow()
    {
        using World world = Painting();
        WindowId window = world.SpawnWindow(0, 0, 100, 100);

        Assert.True(world.SetInputMethod(window, new System.Numerics.Vector2(40f, 73f)));
        Assert.Null(world.CompositionOf(window));
        Assert.True(world.SetInputMethod(null));

        Assert.False(world.SetInputMethod(WindowId.Primary, System.Numerics.Vector2.Zero));
        Assert.Null(world.CompositionOf(WindowId.Primary));
    }

    /// <summary>
    /// The pointer over a window is held and let go, and saying either twice is no change; a
    /// primary that does not exist is false and null, as the shape's is.
    /// </summary>
    [Fact]
    public void ThePointerOverAWindowIsHeldAndLetGo()
    {
        using World world = Painting();
        WindowId window = world.SpawnWindow(0, 0, 100, 100);

        Assert.Equal(false, world.IsCursorCaptured(window));

        Assert.True(world.CaptureCursor(window, true));
        Assert.True(world.CaptureCursor(window, true));
        Assert.Equal(true, world.IsCursorCaptured(window));

        Assert.True(world.CaptureCursor(window, false));
        Assert.Equal(false, world.IsCursorCaptured(window));

        Assert.False(world.CaptureCursor(WindowId.Primary, true));
        Assert.Null(world.IsCursorCaptured(WindowId.Primary));
    }
}
