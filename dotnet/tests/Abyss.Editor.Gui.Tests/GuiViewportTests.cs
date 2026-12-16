using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// A panel dragged out of the main window becomes a window of its own.
/// </summary>
/// <remarks>
/// Dear ImGui decides when a panel needs a window (a floating panel not wholly inside the main one)
/// and asks its platform to make it. Here the engine is that platform: the requested window is one the
/// engine opens at the requested place and size, the panel is painted into it, and it closes when the
/// panel goes back inside. The tests are headless, so no real window appears and nothing depends on
/// the desktop; they prove every step the engine and the runtime take, and the driving script shows
/// what a real window looks like.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiViewportTests
{
    private static string FontPath =>
        Path.Combine(
            AppContext.BaseDirectory,
            "assets",
            "fonts",
            "Roboto",
            "Roboto-VariableFont_wdth,wght.ttf");

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private static GuiRuntime Start(World world, bool viewports, bool floatingAreWindows = false) =>
        GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = FontPath,
            FontSize = 16f,
            Viewports = viewports,
            FloatingPanelsAreWindows = floatingAreWindows,
        });

    /// <summary>
    /// Draws one frame with a floating panel, put down at a place if one is given, as a drag leaves
    /// it, and reports which viewport it ended up in.
    /// </summary>
    /// <remarks>
    /// Put at a place once rather than every frame: a panel on its own is in a dock node of its own,
    /// and placing it takes it out of the node, which is made again the next frame.
    /// </remarks>
    private static uint Frame(GuiRuntime gui, Vector2? at, InputState input = default)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, input);

        // One panel that stays put, so the main window always has something of its own to draw.
        ImGui.SetNextWindowPos(new Vector2(40f, 40f), ImGuiCond.Once);
        ImGui.SetNextWindowSize(new Vector2(200f, 120f), ImGuiCond.Once);
        ImGui.Begin("Stays", ImGuiWindowFlags.NoSavedSettings);
        ImGui.TextUnformatted("a panel nobody moved");
        ImGui.End();

        if (at is { } place)
        {
            ImGui.SetNextWindowPos(place);
            ImGui.SetNextWindowSize(new Vector2(400f, 300f));
        }

        ImGui.Begin("Torn off", ImGuiWindowFlags.NoSavedSettings);
        ImGui.TextUnformatted("a panel somebody dragged");
        uint viewport = ImGui.GetWindowViewport().ID;
        ImGui.End();

        gui.EndFrame();
        return viewport;
    }

    /// <summary>
    /// A panel dragged by its tab, pressed at <paramref name="from"/> in the main window's points and
    /// let go of at <paramref name="to"/>, a frame drawn by <paramref name="frame"/> for each step; then
    /// a few frames to settle, the pointer away.
    /// </summary>
    private static void DragTab(Action<InputState> frame, Vector2 from, Vector2 to)
    {
        frame(GuiInputProbe.At(from.X, from.Y));
        frame(GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 4; step++)
        {
            Vector2 at = Vector2.Lerp(from, to, step / 4f);
            frame(GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        frame(GuiInputProbe.At(to.X, to.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        for (int settle = 0; settle < 4; settle++)
        {
            frame(GuiInputProbe.At(-50f, -50f));
        }
    }

    /// <summary>Where a panel put down at <paramref name="corner"/> is pressed to drag it by its tab.</summary>
    private static Vector2 TabOf(Vector2 corner) => corner + new Vector2(30f, 10f);

    /// <summary>The panel put down at a place, and a few frames, which is how long the library takes to settle on a viewport.</summary>
    private static uint Settle(GuiRuntime gui, Vector2 at)
    {
        uint viewport = Frame(gui, at);
        for (int frame = 0; frame < 4; frame++)
        {
            viewport = Frame(gui, null);
        }

        return viewport;
    }

    /// <summary>A panel hanging off the edge of the main window gets a window of its own.</summary>
    /// <remarks>
    /// <b>Off the edge rather than far away</b>: the library asks for a window as soon as a panel
    /// is not wholly inside the main one, and keeps panels near the monitors it knows - which on a
    /// headless world is the main window described as the one monitor there is.
    /// </remarks>
    [Fact]
    public void APanelOffTheEdgeGetsAWindowOfItsOwn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);

        Assert.True(gui.ViewportsEnabled);

        uint viewport = Settle(gui, new Vector2(1100f, 100f));

        Assert.Equal(1, gui.ViewportWindows);

        WindowId window = Assert.IsType<WindowId>(gui.WindowOf(viewport));
        Assert.False(window.IsPrimary);

        WindowState state = Assert.IsType<WindowState>(world.WindowStateOf(window));
        Assert.Equal((1100, 100, 400u, 300u), (state.X, state.Y, state.Width, state.Height));
    }

    /// <summary>
    /// Moved and sized by the platform - dragged by its title bar, maximized, snapped to a half of
    /// the screen, a monitor unplugged - a torn-off panel follows its window, and a panel the library
    /// moves is not pulled back to where its window was a frame before.
    /// </summary>
    /// <remarks>
    /// Headless, the test is the platform: it moves and sizes the window from outside.
    /// </remarks>
    [Fact]
    public void APanelFollowsItsWindowAsThePlatformMovesIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true, floatingAreWindows: true);

        // Placed once, and left where it is after that.
        (Vector2 At, Vector2 Size, uint Viewport) Free(Vector2? at = null, Vector2? size = null, InputState input = default)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, input);
            if (at is { } place)
            {
                ImGui.SetNextWindowPos(place);
            }

            if (size is { } wanted)
            {
                ImGui.SetNextWindowSize(wanted);
            }

            ImGui.Begin("Torn off", ImGuiWindowFlags.NoSavedSettings);
            ImGui.TextUnformatted("a panel somebody dragged");
            (Vector2, Vector2, uint) drawn = (ImGui.GetWindowPos(), ImGui.GetWindowSize(), ImGui.GetWindowViewport().ID);
            ImGui.End();
            gui.EndFrame();
            return drawn;
        }

        (Vector2 At, Vector2 Size, uint Viewport) drawn = Free(new Vector2(1100f, 100f), new Vector2(400f, 300f));
        for (int frame = 0; frame < 4; frame++)
        {
            drawn = Free();
        }

        WindowId window = Assert.IsType<WindowId>(gui.WindowOf(drawn.Viewport));
        Assert.Equal((1100, 100, 400u, 300u), Place(world, window));

        // The platform moves and sizes it, as a maximize does.
        world.PlaceWindow(window, 0, 0);
        world.ResizeWindow(window, 1280, 690);
        for (int frame = 0; frame < 4; frame++)
        {
            drawn = Free();
        }

        Assert.Equal((Vector2.Zero, new Vector2(1280f, 690f)), (drawn.At, drawn.Size));
        Assert.Equal((0, 0, 1280u, 690u), Place(world, window));

        // The library moves it, frame after frame, as its tab is dragged: the window goes with it,
        // and nothing pulls it back.
        DragTab(input => drawn = Free(input: input), TabOf(Vector2.Zero), TabOf(new Vector2(200f, 40f)));

        Assert.Equal(new Vector2(200f, 40f), drawn.At);
        Assert.Equal((200, 40), (Place(world, window).X, Place(world, window).Y));

        static (int X, int Y, uint Width, uint Height) Place(World world, WindowId window) =>
            world.WindowStateOf(window) is { } state ? (state.X, state.Y, state.Width, state.Height) : default;
    }

    /// <summary>
    /// A torn-off panel's window has the platform's title bar and border, and the panel keeps its
    /// tab under them rather than taking a title bar of the library's, so it is dragged back into
    /// the editor by its tab - its window found still, though the panel's viewport is its dock
    /// node's now, and its id with it; a menu hanging out of the main window is a bare window still.
    /// </summary>
    [Fact]
    public void ATornOffPanelHasThePlatformsFrameAndKeepsItsTab()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true, floatingAreWindows: true);
        Assert.False(ImGui.GetIO().ConfigViewportsNoDecoration);

        (bool Docked, ImGuiViewportFlags Panel, uint Viewport, ImGuiViewportFlags? Menu) drawn = default;
        for (int frame = 0; frame < 6; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            if (frame == 0)
            {
                ImGui.SetNextWindowPos(new Vector2(1100f, 100f));
                ImGui.SetNextWindowSize(new Vector2(400f, 300f));
            }

            ImGui.Begin("Torn off", ImGuiWindowFlags.NoSavedSettings);
            ImGui.TextUnformatted("a panel somebody dragged");
            drawn.Docked = ImGui.IsWindowDocked();
            drawn.Panel = ImGui.GetWindowViewport().Flags;
            drawn.Viewport = ImGui.GetWindowViewport().ID;
            ImGui.End();

            ImGui.Begin("Stays", ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking);
            if (frame == 2)
            {
                ImGui.OpenPopup("menu");
            }

            ImGui.SetNextWindowPos(new Vector2(1200f, 650f));
            if (ImGui.BeginPopup("menu"))
            {
                ImGui.TextUnformatted("a menu hanging out of the window");
                drawn.Menu = ImGui.GetWindowViewport().Flags;
                ImGui.EndPopup();
            }

            ImGui.End();
            gui.EndFrame();
        }

        Assert.True(drawn.Docked, "a panel on its own is in a dock node of its own, its tab shown");
        Assert.Equal(ImGuiViewportFlags.None, drawn.Panel & ImGuiViewportFlags.NoDecoration);

        // Its window found still, once the panel's viewport is the node's, its id the node's.
        WindowId window = Assert.IsType<WindowId>(gui.WindowOf(drawn.Viewport));
        Assert.Equal((1100, 100), world.WindowStateOf(window) is { } state ? (state.X, state.Y) : default);
        Assert.Equal(ImGuiViewportFlags.NoDecoration, drawn.Menu & ImGuiViewportFlags.NoDecoration);
    }

    /// <summary>
    /// A panel in a window of its own is sized by the platform's frame alone: dragged by the
    /// library's edge or its corner just inside that frame, held there a moment first as a person
    /// would, it stays the size it was, its window with it, where the corner is a hole the pointer
    /// passes through.
    /// </summary>
    [Fact]
    public void ATornOffPanelIsSizedByThePlatformsFrameAlone()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true, floatingAreWindows: true);
        Assert.False(ImGui.GetIO().ConfigWindowsResizeFromEdges);

        (Vector2 Corner, Vector2 Size, uint Viewport) Free(Vector2? at = null, InputState input = default)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, input);
            if (at is { } place)
            {
                ImGui.SetNextWindowPos(place);
                ImGui.SetNextWindowSize(new Vector2(400f, 300f));
            }

            ImGui.Begin("Torn off", ImGuiWindowFlags.NoSavedSettings);
            PlatformFrames.LeaveSizingToThePlatform();
            ImGui.TextUnformatted("a panel somebody dragged");
            ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
            (Vector2, Vector2, uint) drawn = (viewport.Pos, viewport.Size, viewport.ID);
            ImGui.End();
            gui.EndFrame();
            return drawn;
        }

        // Pointed at for a while, pressed, dragged and let go of.
        void Drag(Vector2 from, Vector2 to)
        {
            for (int frame = 0; frame < 20; frame++)
            {
                Free(input: GuiInputProbe.At(from.X, from.Y));
            }

            Free(input: GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
            for (int step = 1; step <= 4; step++)
            {
                Vector2 at = Vector2.Lerp(from, to, step / 4f);
                Free(input: GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
            }

            Free(input: GuiInputProbe.At(to.X, to.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        }

        (Vector2 Corner, Vector2 Size, uint Viewport) drawn = Free(new Vector2(1100f, 100f));
        for (int frame = 0; frame < 4; frame++)
        {
            drawn = Free();
        }

        Assert.Equal(new Vector2(400f, 300f), drawn.Size);
        Assert.NotNull(PlatformFrames.LastHole);
        WindowId window = Assert.IsType<WindowId>(gui.WindowOf(drawn.Viewport));

        // Its bottom right corner, just inside the window's.
        Vector2 far = drawn.Corner + drawn.Size;
        Drag(far - new Vector2(5f, 5f), far + new Vector2(60f, 60f));
        drawn = Free();
        Assert.Equal(new Vector2(400f, 300f), drawn.Size);

        // Its right edge, just inside, where wherever the window is after.
        far = drawn.Corner + drawn.Size;
        Drag(new Vector2(far.X - 2f, drawn.Corner.Y + 150f), new Vector2(far.X + 60f, drawn.Corner.Y + 150f));
        Assert.Equal(new Vector2(400f, 300f), Free().Size);
        Assert.Equal((400u, 300u), world.WindowStateOf(window) is { } state ? (state.Width, state.Height) : default);
    }

    /// <summary>The panel is drawn in its window, and the main window's frame goes on as well.</summary>
    /// <remarks>
    /// <para>
    /// Two windows are two draw calls at the least - one each, where one window drawing both panels
    /// was one - and the triangle count is both windows' together, because that is what the
    /// interface cost.
    /// </para>
    /// <para>
    /// Each clip rectangle and the triangles it clips are moved into their window's coordinates
    /// together: either left in the desktop's, everything is clipped away and the window draws
    /// nothing, as the main window would whenever it is not at the desktop's corner.
    /// </para>
    /// </remarks>
    [Fact]
    public void ThePanelIsPaintedIntoItsWindow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);

        Settle(gui, new Vector2(100f, 100f));
        uint inside = gui.Triangles;
        uint callsInside = gui.DrawCalls;

        // Dragged by its tab off the main window's edge.
        DragTab(input => Frame(gui, null, input), TabOf(new Vector2(100f, 100f)), TabOf(new Vector2(1100f, 100f)));

        Assert.Equal(1, gui.ViewportWindows);
        Assert.True(gui.DrawCalls > callsInside, $"{gui.DrawCalls} draw calls, {callsInside} before");
        Assert.True(gui.Triangles > 0 && inside > 0);
    }

    /// <summary>Dragged back inside by its tab, the panel goes back into the main window and its window closes.</summary>
    [Fact]
    public void BackInsideTheWindowCloses()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);

        uint viewport = Settle(gui, new Vector2(1100f, 100f));
        WindowId window = Assert.IsType<WindowId>(gui.WindowOf(viewport));

        DragTab(input => Frame(gui, null, input), TabOf(new Vector2(1100f, 100f)), TabOf(new Vector2(100f, 100f)));
        uint after = Frame(gui, null);

        Assert.Equal(0, gui.ViewportWindows);
        Assert.Equal(ImGui.GetMainViewport().ID, after);
        Assert.Null(world.WindowStateOf(window));
    }

    /// <summary>
    /// When asked, every floating panel is its own window, even one wholly inside the main window, which
    /// would otherwise be merged into it.
    /// </summary>
    /// <remarks>
    /// Of two torn-off panels, one hanging off the editor's edge gets a window, and one inside the editor
    /// would be merged into the main window. The first is owned by the main window, which keeps it above
    /// the main window and so above the second, whichever was clicked. Here both panels are inside the
    /// main window and both get one; which is in front is then the system's to decide, and the driving
    /// script checks it.
    /// </remarks>
    [Fact]
    public void AskedToEveryFloatingPanelIsAWindow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true, floatingAreWindows: true);

        uint viewport = Settle(gui, new Vector2(300f, 200f));

        Assert.NotEqual(ImGui.GetMainViewport().ID, viewport);
        Assert.Equal(2, gui.ViewportWindows);
        Assert.IsType<WindowId>(gui.WindowOf(viewport));
    }

    /// <summary>
    /// A dialog is a window of its own over the middle of the main window, not drawn in the main window
    /// under a torn-off panel, and the main window and the panel's wait behind it until it closes.
    /// </summary>
    /// <remarks>
    /// Headless, no window is held by the platform itself: the test sees which the runtime holds, the
    /// driving script what holding them does.
    /// </remarks>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADialogIsAWindowOfItsOwnAboveTheRest(bool floatingAreWindows)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true, floatingAreWindows);

        uint panelViewport = Settle(gui, new Vector2(1100f, 100f));
        WindowId panel = Assert.IsType<WindowId>(gui.WindowOf(panelViewport));
        Assert.Null(gui.DialogWindow);

        uint? dialogViewport = null;
        for (int frame = 0; frame < 6; frame++)
        {
            dialogViewport = Asked(gui, asking: true);
        }

        uint main = ImGui.GetMainViewport().ID;
        Assert.NotNull(dialogViewport);
        Assert.NotEqual(main, dialogViewport);
        Assert.NotEqual(panelViewport, dialogViewport);

        WindowId dialog = Assert.IsType<WindowId>(gui.WindowOf(dialogViewport.Value));
        Assert.Equal(dialog, gui.DialogWindow);
        Assert.True(gui.IsBehindDialog(WindowId.Primary));
        Assert.True(gui.IsBehindDialog(panel));
        Assert.False(gui.IsBehindDialog(dialog));

        // Over the middle of the main window, which is 1280 by 720 from the desktop's corner here.
        WindowState shown = Assert.IsType<WindowState>(world.WindowStateOf(dialog));
        Assert.InRange(shown.X + (shown.Width / 2f), 638f, 642f);
        Assert.InRange(shown.Y + (shown.Height / 2f), 358f, 362f);

        for (int frame = 0; frame < 4; frame++)
        {
            Asked(gui, asking: false);
        }

        Assert.Null(gui.DialogWindow);
        Assert.Null(world.WindowStateOf(dialog));
        Assert.False(gui.IsBehindDialog(WindowId.Primary));
        Assert.False(gui.IsBehindDialog(panel));
    }

    /// <summary>
    /// A panel that appears in a window of its own while a dialog is open, as one restored when the editor starts
    /// under its crash report, waits behind the dialog as the rest do.
    /// </summary>
    /// <remarks>
    /// The library puts a window made without taking focus in front of every other, a dialog's too, and brings a
    /// dock node's window to the front as it appears; the panel would then be drawn in front of the dialog, not
    /// dimmed, and not held behind it.
    /// </remarks>
    [Fact]
    public void APanelAppearingUnderADialogWaitsBehindIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);

        uint? dialogViewport = null;
        for (int frame = 0; frame < 6; frame++)
        {
            dialogViewport = Asked(gui, asking: true);
        }

        WindowId dialog = Assert.IsType<WindowId>(gui.WindowOf(Assert.IsType<uint>(dialogViewport)));

        uint restoredViewport = 0;
        for (int frame = 0; frame < 6; frame++)
        {
            restoredViewport = AskedOverRestored(gui);
        }

        WindowId restored = Assert.IsType<WindowId>(gui.WindowOf(restoredViewport));
        Assert.NotEqual(dialog, restored);
        Assert.Equal(dialog, gui.DialogWindow);
        Assert.True(gui.IsBehindDialog(restored));
    }

    /// <summary>
    /// One frame of the dialog over a panel off the main window's edge that does not take focus as it appears, drawn
    /// first as the editor draws its panels: the panel's viewport.
    /// </summary>
    private static uint AskedOverRestored(GuiRuntime gui)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.SetNextWindowPos(new Vector2(1100f, 400f), ImGuiCond.Once);
        ImGui.SetNextWindowSize(new Vector2(300f, 200f), ImGuiCond.Once);
        ImGui.Begin("Restored", ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing);
        ImGui.TextUnformatted("a panel the layout brought back");
        uint viewport = ImGui.GetWindowViewport().ID;
        ImGui.End();

        if (Dialogs.Begin("Question", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.TextUnformatted("Save the changes to the scene?");
            ImGui.EndPopup();
        }

        gui.EndFrame();
        return viewport;
    }

    /// <summary>One frame of the panel torn off, with a dialog over it while asking: the dialog's viewport, or null with none.</summary>
    private static uint? Asked(GuiRuntime gui, bool asking)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.Begin("Torn off", ImGuiWindowFlags.NoSavedSettings);
        ImGui.TextUnformatted("a panel somebody dragged");
        ImGui.End();

        uint? viewport = null;
        if (asking && !ImGui.IsPopupOpen("Question"))
        {
            ImGui.OpenPopup("Question");
        }

        if (asking && Dialogs.Begin("Question", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.TextUnformatted("Save the changes to the scene?");
            viewport = ImGui.GetWindowViewport().ID;
            ImGui.EndPopup();
        }

        gui.EndFrame();
        return viewport;
    }

    /// <summary>Without viewports, a dialog is drawn in the main window, the only one there is, and nothing is held behind it.</summary>
    [Fact]
    public void WithoutViewportsADialogIsInTheMainWindow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: false);

        uint? viewport = null;
        for (int frame = 0; frame < 4; frame++)
        {
            viewport = Asked(gui, asking: true);
        }

        Assert.Equal(ImGui.GetMainViewport().ID, viewport);
        Assert.Null(gui.DialogWindow);
        Assert.False(gui.IsBehindDialog(WindowId.Primary));
    }

    /// <summary>Closing the interface closes every window it opened.</summary>
    [Fact]
    public void DisposingTheInterfaceClosesItsWindows()
    {
        using World world = Painting();
        GuiRuntime gui = Start(world, viewports: true);

        uint viewport = Settle(gui, new Vector2(1100f, 100f));
        WindowId window = Assert.IsType<WindowId>(gui.WindowOf(viewport));

        gui.Dispose();

        Assert.Null(world.WindowStateOf(window));
    }

    /// <summary>
    /// Closing the interface after its windows can no longer be closed does not end the process.
    /// </summary>
    /// <remarks>
    /// When the editor closes with a panel torn off, the frame loop has already taken the world by the
    /// time the interface is disposed, so closing the panel's window throws. The platform callback tells
    /// the library the viewport is released before anything that can throw, since the library checks as
    /// soon as the callback returns and fails fast. Here the window is closed behind the interface's back
    /// instead, which makes closing it throw the same way. If that order regresses, this test does not
    /// fail: the test run ends.
    /// </remarks>
    [Fact]
    public void ClosingAfterTheWindowsAreGoneDoesNotEndTheProcess()
    {
        using World world = Painting();
        GuiRuntime gui = Start(world, viewports: true);

        uint viewport = Settle(gui, new Vector2(1100f, 100f));
        world.DespawnWindow(Assert.IsType<WindowId>(gui.WindowOf(viewport)));

        gui.Dispose();
    }

    /// <summary>Without viewports, a panel off the edge stays a panel inside the main window.</summary>
    /// <remarks>The switch is off by default; an interface asks for windows, it is not given them.</remarks>
    [Fact]
    public void WithoutViewportsAPanelStaysInTheMainWindow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: false);

        uint viewport = Settle(gui, new Vector2(1100f, 100f));

        Assert.False(gui.ViewportsEnabled);
        Assert.Equal(0, gui.ViewportWindows);
        Assert.Equal(ImGui.GetMainViewport().ID, viewport);
    }

    /// <summary>
    /// A panel in a window of its own gives the window its name, without the icon its tab has.
    /// </summary>
    /// <remarks>
    /// The system draws that title bar, in a font with none of Phosphor's icons, and the library
    /// passes on the name as the tab shows it - up to <c>###</c>, icon and all.
    /// </remarks>
    [Theory]
    [InlineData(Icons.Wrench + " Inspector###Inspector", "Inspector")]
    [InlineData("Inspector", "Inspector")]
    public void APanelsWindowIsCalledItsNameWithoutItsIcon(string name, string title)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);

        uint viewport = 0;

        for (int frame = 0; frame < 4; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            ImGui.SetNextWindowPos(new Vector2(1100f, 100f));
            ImGui.SetNextWindowSize(new Vector2(400f, 300f));
            ImGui.Begin(name, ImGuiWindowFlags.NoSavedSettings);
            viewport = ImGui.GetWindowViewport().ID;
            ImGui.End();
            gui.EndFrame();
        }

        Assert.NotNull(gui.WindowOf(viewport));
        Assert.Equal(title, gui.TitleOf(viewport));
    }

    /// <summary>The main viewport is the primary window, whatever else is open.</summary>
    [Fact]
    public void TheMainViewportIsThePrimaryWindow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);

        Frame(gui, new Vector2(100f, 100f));

        Assert.Equal(WindowId.Primary, gui.WindowOf(ImGui.GetMainViewport().ID));
        // A viewport the library never made has no window.
        Assert.Null(gui.WindowOf(12345));
    }
    /// <summary>
    /// The cursor gone to another application is nowhere, unless something is being dragged: then
    /// it stays where it was last seen, so the dragged thing's tooltip stays on a monitor.
    /// </summary>
    [Fact]
    public void ADraggedThingsCursorStaysWhereItWasLastSeen()
    {
        var nowhere = new Vector2(float.MinValue, float.MinValue);
        Vector2 seen = nowhere;

        Assert.Equal(nowhere, GuiRuntime.Kept(nowhere, ref seen, dragging: true));
        Assert.Equal(new Vector2(40, 50), GuiRuntime.Kept(new Vector2(40, 50), ref seen, dragging: false));
        Assert.Equal(nowhere, GuiRuntime.Kept(nowhere, ref seen, dragging: false));
        Assert.Equal(new Vector2(40, 50), GuiRuntime.Kept(nowhere, ref seen, dragging: true));
        Assert.Equal(new Vector2(70, 20), GuiRuntime.Kept(new Vector2(70, 20), ref seen, dragging: true));
        Assert.Equal(new Vector2(70, 20), GuiRuntime.Kept(nowhere, ref seen, dragging: true));
    }
}
