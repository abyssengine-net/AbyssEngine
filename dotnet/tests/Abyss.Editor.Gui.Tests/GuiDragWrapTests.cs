using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// A number dragged to an edge of the screen: the pointer is sent to the opposite edge, and the number goes on
/// changing from where it was, the jump itself changing nothing.
/// </summary>
/// <remarks>
/// Headless, so the pointer is moved by a stand-in that notes where it was sent, and each frame's snapshot says where
/// the system has it, as a real one would a frame later.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiDragWrapTests
{
    private const float Width = 1280f;
    private const float Height = 720f;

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

    private static GuiRuntime Start(World world, bool viewports) =>
        GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, FontSize = 16f, Viewports = viewports });

    /// <summary>The interface, a number field and a plain button, drawn for a frame of input.</summary>
    private sealed class Window(GuiRuntime gui)
    {
        public float Value;

        public Vector2 Field;

        public Vector2 Plain;

        public Vector2 Pointer;

        public void Frame(InputState input)
        {
            gui.BeginFrame(1f / 60f, Width, Height, input);
            ImGui.SetNextWindowPos(Vector2.Zero);
            ImGui.SetNextWindowSize(new Vector2(Width, Height));
            ImGui.Begin("Numbers", ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize);
            ImGui.SetNextItemWidth(200f);
            Drags.Float("##value", ref Value);
            Field = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2f;
            ImGui.InvisibleButton("##plain", new Vector2(200f, 40f));
            Plain = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2f;
            ImGui.End();
            Pointer = ImGui.GetIO().MousePos;
            gui.EndFrame();
        }

        public void Hold(float x, float y) => Frame(GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));

        public void Press(Vector2 at)
        {
            Frame(GuiInputProbe.At(at.X, at.Y));
            Frame(GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        }
    }

    /// <summary>
    /// Dragged to the right edge of a screen the window fills, the pointer is sent in from its left; until the system
    /// says it is there the number holds, and from there it goes on rising by what the pointer moves. Let go of, the
    /// interface has the system's pointer again.
    /// </summary>
    [Fact]
    public void ANumberDraggedToAnEdgeGoesOnFromTheOtherSide()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);
        var sent = new List<Vector2>();
        gui.MovePointer = at =>
        {
            sent.Add(at);
            return true;
        };
        var window = new Window(gui);
        window.Frame(default);
        Vector2 field = window.Field;

        window.Press(field);
        window.Hold(field.X + 100f, field.Y);
        window.Hold(Width - 1f, field.Y);
        Assert.Equal([new Vector2(8f, field.Y)], sent);
        float atEdge = window.Value;
        Assert.True(atEdge > 100f, $"dragged to the edge, the number is {atEdge}");

        // The system has not moved it yet: nothing changes, and it is not sent again.
        window.Hold(Width - 1f, field.Y);
        Assert.Equal(atEdge, window.Value);
        Assert.Single(sent);

        // There, and 30 points on: the number rises by those 30 alone.
        window.Hold(38f, field.Y);
        Assert.Equal(atEdge + 30f, window.Value);
        Assert.Equal(Width - 1f + 30f, window.Pointer.X);
        window.Hold(48f, field.Y);
        Assert.Equal(atEdge + 40f, window.Value);

        window.Frame(GuiInputProbe.At(48f, field.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        window.Frame(GuiInputProbe.At(48f, field.Y));
        Assert.Equal(48f, window.Pointer.X);
        Assert.Equal(atEdge + 40f, window.Value);
        Assert.Single(sent);
    }

    /// <summary>
    /// On a screen wider and taller than the window, the window's edge is passed by: the pointer is sent in from the
    /// screen's opposite edge once it reaches the screen's own, and the number has gone on rising all the way there.
    /// </summary>
    [Fact]
    public void TheScreensEdgeWrapsAndNotTheWindows()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);
        var sent = new List<Vector2>();
        gui.MovePointer = at =>
        {
            sent.Add(at);
            return true;
        };
        gui.ScreenAt = _ => (new Vector2(-100f, -50f), new Vector2(2460f, 1390f));
        var window = new Window(gui);
        window.Frame(default);
        Vector2 field = window.Field;

        window.Press(field);
        window.Hold(field.X + 100f, field.Y);
        window.Hold(Width - 1f, field.Y);
        window.Hold(Width + 300f, Height + 100f);
        Assert.Empty(sent);
        float beyond = window.Value;
        Assert.True(beyond > Width - 1f - field.X, $"dragged past the window, the number is {beyond}");

        window.Hold(2459f, field.Y);
        Assert.Equal([new Vector2(-92f, field.Y)], sent);
        window.Hold(field.X, 1389f);
        Assert.Equal([new Vector2(-92f, field.Y), new Vector2(field.X, -42f)], sent);
    }

    /// <summary>
    /// A move fast enough to carry the pointer past the screen's edge onto the monitor beside it, in one frame, sends
    /// it back in from the opposite edge of the screen the drag was pressed on, and the number goes on by every point
    /// of the move.
    /// </summary>
    [Fact]
    public void AMovePastTheScreenOntoAnotherMonitorComesBack()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);
        var sent = new List<Vector2>();
        gui.MovePointer = at =>
        {
            sent.Add(at);
            return true;
        };
        gui.ScreenAt = at => at.X < Width ? (Vector2.Zero, new Vector2(Width, Height)) : (new Vector2(Width, 0f), new Vector2(2f * Width, Height));
        var window = new Window(gui);
        window.Frame(default);
        Vector2 field = window.Field;

        window.Press(field);
        window.Hold(field.X + 100f, field.Y);
        float before = window.Value;
        window.Hold(Width + 400f, field.Y);
        Assert.Equal([new Vector2(8f, field.Y)], sent);
        float flung = window.Value;
        Assert.Equal(before + Width + 300f - field.X, flung);

        window.Hold(18f, field.Y);
        Assert.Equal(flung + 10f, window.Value);
        Assert.Single(sent);
    }

    /// <summary>Anything but a number dragged to an edge leaves the pointer where it is, and so does a number with no windows of their own.</summary>
    [Fact]
    public void OnlyANumberWrapsAndOnlyWithWindowsOfTheirOwn()
    {
        var sent = new List<Vector2>();
        using (World world = Painting())
        using (GuiRuntime gui = Start(world, viewports: true))
        {
            gui.MovePointer = at =>
            {
                sent.Add(at);
                return true;
            };
            var window = new Window(gui);
            window.Frame(default);
            Vector2 plain = window.Plain;
            window.Press(plain);
            window.Hold(plain.X + 100f, plain.Y);
            window.Hold(Width - 1f, plain.Y);
        }

        using (World world = Painting())
        using (GuiRuntime gui = Start(world, viewports: false))
        {
            gui.MovePointer = at =>
            {
                sent.Add(at);
                return true;
            };
            var window = new Window(gui);
            window.Frame(default);
            Vector2 field = window.Field;
            window.Press(field);
            window.Hold(field.X + 100f, field.Y);
            window.Hold(Width - 1f, field.Y);
            Assert.True(window.Value > 100f);
        }

        Assert.Empty(sent);
    }
}
