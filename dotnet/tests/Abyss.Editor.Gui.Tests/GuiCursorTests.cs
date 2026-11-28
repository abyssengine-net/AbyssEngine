using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// The pointer takes the shape the interface asks for: a text bar over a field, an arrow over an
/// edge that can be dragged.
/// </summary>
/// <remarks>
/// Asked for by somebody who could not tell where a panel could be resized. Headless, so there is
/// no main window to show a shape over; what is proven is what the interface asked for, and that
/// every window it has one in is told.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiCursorTests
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

    private static GuiRuntime Start(World world, bool viewports = false) =>
        GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, FontSize = 16f, Viewports = viewports });

    /// <summary>
    /// A frame with one floating panel at a place: a text field across its top and nothing else.
    /// </summary>
    private static void Frame(GuiRuntime gui, Vector2 panel, in InputState input)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, input);

        ImGui.SetNextWindowPos(panel);
        ImGui.SetNextWindowSize(new Vector2(300f, 200f));
        ImGui.Begin("Fields", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);

        string text = "a name";
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##name", ref text, 64);

        ImGui.End();
        gui.EndFrame();
    }

    /// <summary>Rests the pointer somewhere for long enough that anything with a delay has shown.</summary>
    private static CursorShape Rest(GuiRuntime gui, Vector2 panel, Vector2 at)
    {
        for (int frame = 0; frame < 6; frame++)
        {
            Frame(gui, panel, GuiInputProbe.At(at.X, at.Y));
        }

        return gui.Cursor;
    }

    /// <summary>Over a text field the pointer is a text bar, and over nothing it is the arrow.</summary>
    [Fact]
    public void ATextFieldAsksForTheTextBar()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panel = new Vector2(100f, 100f);

        Assert.Equal(CursorShape.Text, Rest(gui, panel, new Vector2(200f, 115f)));
        Assert.Equal(CursorShape.Default, Rest(gui, panel, new Vector2(700f, 500f)));
    }

    /// <summary>
    /// A panel's bottom-right corner asks for the diagonal arrow that says it can be dragged.
    /// </summary>
    [Fact]
    public void APanelsCornerAsksForTheDiagonalArrow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panel = new Vector2(100f, 100f);

        Assert.Equal(CursorShape.ResizeNWSE, Rest(gui, panel, new Vector2(397f, 297f)));
    }

    /// <summary>A panel in a window of its own passes the shape to that window.</summary>
    /// <remarks>
    /// The shape belongs to a window, and the platform shows the one under the pointer - so a
    /// panel torn off onto another monitor has to be told, or its fields would show the arrow.
    /// </remarks>
    [Fact]
    public void APanelsOwnWindowIsToldTheShape()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world, viewports: true);

        // Past the main window's right edge, so it has a window of its own.
        var panel = new Vector2(1100f, 100f);

        Assert.Equal(CursorShape.Text, Rest(gui, panel, new Vector2(1300f, 115f)));
        Assert.Equal(1, gui.ViewportWindows);

        Assert.Equal(CursorShape.Text, world.CursorOf(WindowOfTheOnlyPanel(gui)));
    }

    private static WindowId WindowOfTheOnlyPanel(GuiRuntime gui)
    {
        ImGuiPlatformIOPtr platform = ImGui.GetPlatformIO();

        for (int at = 0; at < platform.Viewports.Size; at++)
        {
            if (gui.WindowOf(platform.Viewports[at].ID) is { IsPrimary: false } window)
            {
                return window;
            }
        }

        throw new InvalidOperationException("no panel has a window of its own");
    }
}
