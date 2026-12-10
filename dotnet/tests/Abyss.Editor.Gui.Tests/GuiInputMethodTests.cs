using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// The platform's input method is wanted in the window a box that takes letters is typed in, its
/// caret under the box's line, and nowhere else: not before the box is typed in, nor after it is let
/// go of, nor for a box for a password or a number.
/// </summary>
/// <remarks>
/// What the interface wants, read from it: a headless world has no main window to turn the method on
/// in, and says so as it is asked (<c>WindowTests</c>).
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiInputMethodTests
{
    /// <summary>The kinds of box typed in.</summary>
    public enum Box
    {
        /// <summary>A text box.</summary>
        Text,

        /// <summary>A text box for a password.</summary>
        Password,

        /// <summary>A box for a number.</summary>
        Number,

        /// <summary>A number dragged, typed in by a click.</summary>
        Drag,
    }

    private static string FontPath =>
        Path.Combine(AppContext.BaseDirectory, "assets", "fonts", "Roboto", "Roboto-VariableFont_wdth,wght.ttf");

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    /// <summary>One frame with one box at a known place; returns where the box was drawn.</summary>
    private static (Vector2 Min, Vector2 Max) Frame(GuiRuntime gui, in InputState input, Box box)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, input);

        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(new Vector2(400f, 300f));
        ImGui.Begin("Box", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings);
        ImGui.SetNextItemWidth(300f);
        string text = "Lamp";
        float number = 1.5f;
        switch (box)
        {
            case Box.Text:
                ImGui.InputText("##box", ref text, 64);
                break;
            case Box.Password:
                ImGui.InputText("##box", ref text, 64, ImGuiInputTextFlags.Password);
                break;
            case Box.Number:
                ImGui.InputFloat("##box", ref number);
                break;
            case Box.Drag:
                ImGui.DragFloat("##box", ref number);
                break;
        }

        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.End();

        gui.EndFrame();
        return (min, max);
    }

    /// <summary>Clicks at a place, pressed and let go, with frames before and after; returns where the box was drawn.</summary>
    private static (Vector2 Min, Vector2 Max) Click(GuiRuntime gui, Box box, float x, float y)
    {
        Frame(gui, GuiInputProbe.At(x, y), box);
        Frame(gui, GuiInputProbe.At(x, y), box);
        Frame(gui, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), box);
        Frame(gui, GuiInputProbe.At(x, y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), box);
        Frame(gui, GuiInputProbe.At(x, y), box);
        return Frame(gui, GuiInputProbe.At(x, y), box);
    }

    /// <summary>
    /// A text box typed in wants the input method in the main window, its caret within the box
    /// under its line, where what the method offers is listed; let go of, it wants none.
    /// </summary>
    [Fact]
    public void ATextBoxTypedInWantsTheInputMethodUnderItsLine()
    {
        using World world = Painting();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath });

        Frame(gui, GuiInputProbe.At(100f, 18f), Box.Text);
        Assert.Null(gui.InputMethodWanted);

        (Vector2 min, Vector2 max) = Click(gui, Box.Text, 100f, 18f);
        (WindowId window, Vector2 caret) = Assert.NotNull(gui.InputMethodWanted);
        Assert.Equal(WindowId.Primary, window);
        Assert.InRange(caret.X, min.X, max.X);
        Assert.InRange(caret.Y, (min.Y + max.Y) / 2f, max.Y);

        Click(gui, Box.Text, 350f, 250f);
        Assert.Null(gui.InputMethodWanted);
    }

    /// <summary>A box for a password or a number, typed in, wants none: its letters are typed as keys, or hidden as they are.</summary>
    [Theory]
    [InlineData(Box.Password)]
    [InlineData(Box.Number)]
    [InlineData(Box.Drag)]
    public void ABoxForAPasswordOrANumberWantsNone(Box box)
    {
        using World world = Painting();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath });

        Click(gui, box, 100f, 18f);
        Assert.True(ImGuiInternal.GetActiveID() != 0, "the box is typed in");
        Assert.Null(gui.InputMethodWanted);
    }
}
