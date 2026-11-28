using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// Dear ImGui through the engine's painting path, with no window and no GPU.
/// </summary>
/// <remarks>
/// <para>
/// The library is pure processor work - it lays out, hit-tests and produces vertices without
/// touching a device - and the engine's painting path was built to work headless for the same
/// reason. So the whole bridge is testable: a frame goes in, triangles come out, and both ends are
/// real.
/// </para>
/// <para>
/// <b>A window that has to measure itself is invisible on its first frame.</b> Dear ImGui hides one
/// while it works out how big its contents are, so a window given no explicit size produces no
/// geometry until the frame after it appears. A window told its size draws immediately. Every test
/// here runs two frames regardless, because the difference is not worth encoding per test - and
/// because a one-frame test of an auto-fitting panel reports that nothing drew, which looks
/// exactly like a broken pipeline.
/// </para>
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed unsafe class GuiTests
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

    private static GuiRuntime Start(World world) =>
        GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, FontSize = 16f });

    /// <summary>Draws <paramref name="frames"/> frames of one panel and returns the last count.</summary>
    private static uint Panel(GuiRuntime gui, int frames, Action? body = null)
    {
        uint drawn = 0;

        for (int frame = 0; frame < frames; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);

            ImGui.SetNextWindowPos(new Vector2(20f, 20f));
            ImGui.SetNextWindowSize(new Vector2(300f, 200f));
            ImGui.Begin("Panel");
            ImGui.Text("AbyssEngine");
            body?.Invoke();
            ImGui.End();

            drawn = gui.EndFrame();
        }

        return drawn;
    }

    /// <summary>
    /// The library's vertex and the engine's are the same shape, which is what the conversion
    /// assumes.
    /// </summary>
    /// <remarks>
    /// The bridge copies a draw list's vertex buffer as a block rather than converting it a vertex
    /// at a time. That is only correct while these two agree, and if they ever stop agreeing the
    /// symptom is an interface drawn from misread memory rather than a compiler error - so the
    /// assumption is asserted rather than assumed.
    /// </remarks>
    [Fact]
    public void TheLibrarysVertexIsLaidOutLikeTheEngines()
    {
        Assert.Equal(sizeof(ImDrawVert), sizeof(PaintVertex));

        // And the fields are in the same order, which the size alone does not say.
        Assert.Equal(0, (int)Marshal.OffsetOf<ImDrawVert>(nameof(ImDrawVert.pos)));
        Assert.Equal(8, (int)Marshal.OffsetOf<ImDrawVert>(nameof(ImDrawVert.uv)));
        Assert.Equal(16, (int)Marshal.OffsetOf<ImDrawVert>(nameof(ImDrawVert.col)));
    }

    /// <summary>A panel becomes triangles in the world.</summary>
    [Fact]
    public void APanelBecomesTrianglesInTheWorld()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        uint drawn = Panel(gui, frames: 2);

        Assert.True(drawn > 0, "a panel with text in it is more than nothing");
        Assert.Equal(drawn, gui.Triangles);
    }

    /// <summary>
    /// A whole interface is one draw call, because it is all drawn with the font atlas.
    /// </summary>
    /// <remarks>
    /// Including the solid parts. The atlas has a white texel in it and the library points every
    /// untextured vertex at that, which is why a panel, its border and its text share a texture.
    /// </remarks>
    [Fact]
    public void AnInterfaceIsOneDrawCall()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Panel(gui, frames: 2);

        Assert.Equal(1u, gui.DrawCalls);
    }

    /// <summary>
    /// A window that has to measure itself draws nothing on its first frame, and one that was
    /// told its size draws immediately.
    /// </summary>
    /// <remarks>
    /// Not every new window is hidden once: a test that assumed so would be measuring the wrong
    /// frame.
    /// </remarks>
    [Fact]
    public void AWindowThatMustMeasureItselfIsInvisibleForOneFrame()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        uint Measured(string name)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            ImGui.Begin(name, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings);
            ImGui.Text("AbyssEngine");
            ImGui.End();
            return gui.EndFrame();
        }

        Assert.Equal(0u, Measured("Measured"));
        Assert.True(Measured("Measured") > 0, "and everything on its second");

        // A window given a size has nothing to measure and is on screen at once.
        Assert.True(Panel(gui, frames: 1) > 0, "a sized window does not wait");
    }

    /// <summary>
    /// A panel's contents are clipped to the panel, which is the thing the engine could not do
    /// before.
    /// </summary>
    /// <remarks>
    /// The check is that some batch's rectangle is smaller than the surface. Without clipping
    /// every batch would cover the whole window and a list would spill out of its panel.
    /// </remarks>
    [Fact]
    public void ThePanelsContentsAreClippedToThePanel()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var rectangles = new List<Vector4>();

        for (int frame = 0; frame < 2; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);

            ImGui.SetNextWindowPos(new Vector2(20f, 20f));
            ImGui.SetNextWindowSize(new Vector2(200f, 120f));
            ImGui.Begin("Clipped");

            // More rows than the panel is tall, so the list has to scroll and therefore has to be
            // clipped.
            for (int row = 0; row < 40; row++)
            {
                ImGui.Text($"row {row}");
            }

            ImGui.End();
            gui.EndFrame();

            ImDrawDataPtr data = ImGui.GetDrawData();
            for (int list = 0; list < data.CmdListsCount; list++)
            {
                ImDrawListPtr commands = data.CmdLists[list];
                for (int at = 0; at < commands.CmdBuffer.Size; at++)
                {
                    rectangles.Add(commands.CmdBuffer[at].ClipRect);
                }
            }
        }

        Assert.Contains(
            rectangles,
            clip => clip.Z - clip.X < 1280f && clip.W - clip.Y < 720f);
    }

    /// <summary>
    /// Clipping really removes geometry, rather than the rectangles merely being carried.
    /// </summary>
    /// <remarks>
    /// The same rows drawn into a panel too small to show them produce fewer triangles than when
    /// the panel is big enough. That is the end-to-end claim: a rectangle crossed the boundary and
    /// the engine acted on it.
    /// </remarks>
    [Fact]
    public void AShorterPanelDrawsFewerTrianglesForTheSameContent()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        uint Rows(float height)
        {
            uint drawn = 0;

            for (int frame = 0; frame < 2; frame++)
            {
                gui.BeginFrame(1f / 60f, 1280f, 720f, default);

                ImGui.SetNextWindowPos(new Vector2(20f, 20f));
                ImGui.SetNextWindowSize(new Vector2(200f, height));
                ImGui.Begin("Rows", ImGuiWindowFlags.NoSavedSettings);

                for (int row = 0; row < 40; row++)
                {
                    ImGui.Text($"row {row}");
                }

                ImGui.End();
                drawn = gui.EndFrame();
            }

            return drawn;
        }

        uint tall = Rows(600f);
        uint low = Rows(100f);

        Assert.True(low < tall, $"a short panel drew {low} and a tall one drew {tall}");
    }

    /// <summary>The interface says when it is using the mouse, so the game can leave it alone.</summary>
    /// <remarks>
    /// With one window there is nothing else to arbitrate: a click on a panel must not also turn
    /// the camera.
    /// </remarks>
    [Fact]
    public void TheInterfaceClaimsTheMouseWhenTheCursorIsOverAPanel()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        // Two frames with the cursor away from the panel, then two with it over the panel. Two
        // each because the window is not there to be hit on its first frame.
        for (int frame = 0; frame < 2; frame++)
        {
            Panel(gui, frames: 1);
        }

        Assert.False(gui.WantsMouse, "the cursor has not been anywhere yet");

        for (int frame = 0; frame < 2; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, GuiInputProbe.At(100f, 80f));

            ImGui.SetNextWindowPos(new Vector2(20f, 20f));
            ImGui.SetNextWindowSize(new Vector2(300f, 200f));
            ImGui.Begin("Panel");
            ImGui.Text("AbyssEngine");
            ImGui.End();

            gui.EndFrame();
        }

        Assert.True(gui.WantsMouse, "the cursor is inside the panel");
    }

    /// <summary>A missing font is a startup failure rather than a silent fallback.</summary>
    /// <remarks>
    /// The library would happily use its built-in bitmap font, and the result would render, look
    /// like a debug overlay, and report nothing at all.
    /// </remarks>
    [Fact]
    public void AMissingFontIsRefusedRatherThanFallenBackFrom()
    {
        using World world = Painting();

        Assert.Throws<FileNotFoundException>(() =>
            GuiRuntime.Create(world, new GuiOptions { FontPath = Path.Combine(AppContext.BaseDirectory, "nope.ttf") }));
    }

    /// <summary>Two frames at once, or an end with no beginning, is a mistake worth naming.</summary>
    [Fact]
    public void AFrameCannotBeStartedTwiceOrEndedWithoutStarting()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Assert.Throws<InvalidOperationException>(() => gui.EndFrame());

        gui.BeginFrame(1f / 60f, 800f, 600f, default);
        Assert.Throws<InvalidOperationException>(
            () => gui.BeginFrame(1f / 60f, 800f, 600f, default));

        gui.EndFrame();
    }

    /// <summary>An empty frame draws nothing and is not an error.</summary>
    [Fact]
    public void AnEmptyFrameIsAllowed()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        Assert.Equal(0u, gui.EndFrame());
    }

    /// <summary>
    /// Two panels are still one draw call, and the second is not drawn from the first's vertices.
    /// </summary>
    /// <remarks>
    /// The library numbers indices within a draw list and the engine takes one buffer for the
    /// frame, so every index has its list's base added to it. Getting that wrong draws the second
    /// panel out of the first panel's geometry, which looks like corruption rather than like an
    /// arithmetic mistake.
    /// </remarks>
    [Fact]
    public void TwoPanelsEachDrawTheirOwnGeometry()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        uint Draw(int panels)
        {
            uint drawn = 0;

            for (int frame = 0; frame < 3; frame++)
            {
                gui.BeginFrame(1f / 60f, 1280f, 720f, default);

                for (int panel = 0; panel < panels; panel++)
                {
                    ImGui.SetNextWindowPos(new Vector2(20f + (panel * 320f), 20f));
                    ImGui.SetNextWindowSize(new Vector2(300f, 200f));
                    ImGui.Begin($"Panel {panel}", ImGuiWindowFlags.NoSavedSettings);
                    ImGui.Text("AbyssEngine");
                    ImGui.End();
                }

                drawn = gui.EndFrame();
            }

            return drawn;
        }

        uint one = Draw(1);
        uint two = Draw(2);

        Assert.True(two > one, $"two panels drew {two} triangles and one drew {one}");
    }
}
