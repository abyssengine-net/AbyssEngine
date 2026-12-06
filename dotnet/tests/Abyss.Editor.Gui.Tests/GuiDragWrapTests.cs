using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// A number dragged to an edge of its window: the pointer is sent to the opposite edge, and the number goes on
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
    /// Dragged to the window's right edge, the pointer is sent in from its left; until the system says it is there the
    /// number holds, and from there it goes on rising by what the pointer moves. Let go of, the interface has the
    /// system's pointer again.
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
