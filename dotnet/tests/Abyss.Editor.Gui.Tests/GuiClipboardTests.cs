using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// What the interface copies goes to the clipboard it is given, and what it pastes comes from it:
/// Control+C and Control+V in a box being typed in, and a copy the editor makes itself.
/// </summary>
/// <remarks>
/// Each with a clipboard of the interface's own, which is what one is given unless it is given
/// another: a test that used the platform's would take the place of whatever the person running it
/// had copied.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiClipboardTests
{
    private static string FontPath =>
        Path.Combine(AppContext.BaseDirectory, "assets", "fonts", "Roboto", "Roboto-VariableFont_wdth,wght.ttf");

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    /// <summary>One frame with a box to type in, at a known place; returns what the box holds after it.</summary>
    private static string Frame(GuiRuntime gui, in InputState input, string text, KeyEvent[]? keys = null)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, input, default, keys ?? []);

        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(new Vector2(400f, 300f));
        ImGui.Begin("Box", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings);
        ImGui.SetNextItemWidth(300f);
        ImGui.InputText("##name", ref text, 64);
        ImGui.End();

        gui.EndFrame();
        return text;
    }

    /// <summary>Unless it is given another, the interface's clipboard is its own.</summary>
    [Fact]
    public void TheClipboardIsTheInterfacesOwnUnlessItIsGivenAnother()
    {
        Assert.IsType<OwnClipboard>(new GuiOptions { FontPath = FontPath }.Clipboard);
    }

    /// <summary>
    /// What the library copies goes to the clipboard given, every character of it, and what it
    /// pastes comes from there; a clipboard holding nothing is an empty text to it.
    /// </summary>
    [Fact]
    public void WhatTheLibraryCopiesGoesToTheClipboardGiven()
    {
        using World world = Painting();
        var clipboard = new OwnClipboard();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, Clipboard = clipboard });
        Assert.Same(clipboard, gui.Clipboard);

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.SetClipboardText("Куб (1)");
        Assert.Equal("Куб (1)", clipboard.Text);

        clipboard.Text = "Сфера №2";
        Assert.Equal("Сфера №2", ImGui.GetClipboardText());

        // Longer than what was read before, so the buffer behind it grows.
        clipboard.Text = new string('x', 5000);
        Assert.Equal(5000, ImGui.GetClipboardText().Length);

        clipboard.Text = null;
        Assert.Equal(string.Empty, ImGui.GetClipboardText());
        gui.EndFrame();
    }

    /// <summary>A box being typed in pastes what the clipboard holds on Control+V, and copies to it on Control+A, Control+C.</summary>
    [Fact]
    public void ABoxBeingTypedInPastesAndCopies()
    {
        using World world = Painting();
        var clipboard = new OwnClipboard { Text = "Лампа" };
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, Clipboard = clipboard });

        string text = string.Empty;
        (float x, float y) = (100f, 18f);
        text = Frame(gui, GuiInputProbe.At(x, y), text);
        text = Frame(gui, GuiInputProbe.At(x, y), text);
        text = Frame(gui, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), text);
        text = Frame(gui, GuiInputProbe.At(x, y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), text);

        KeyEvent[] paste = [new(GuiInputProbe.Shortcut, true), new(Key.V, true), new(Key.V, false), new(GuiInputProbe.Shortcut, false)];
        text = Frame(gui, default, text, paste);
        for (int frame = 0; frame < 4; frame++)
        {
            text = Frame(gui, default, text);
        }

        Assert.Equal("Лампа", text);

        clipboard.Text = null;
        KeyEvent[] all = [new(GuiInputProbe.Shortcut, true), new(Key.A, true), new(Key.A, false), new(GuiInputProbe.Shortcut, false)];
        KeyEvent[] copy = [new(GuiInputProbe.Shortcut, true), new(Key.C, true), new(Key.C, false), new(GuiInputProbe.Shortcut, false)];
        text = Frame(gui, default, text, all);
        text = Frame(gui, default, text);
        text = Frame(gui, default, text, copy);
        for (int frame = 0; frame < 4; frame++)
        {
            text = Frame(gui, default, text);
        }

        Assert.Equal("Лампа", clipboard.Text);
    }

    /// <summary>
    /// A clipboard that fails cannot fail back through the library, so what it failed with is
    /// thrown as the next frame begins, as a platform callback's is.
    /// </summary>
    [Fact]
    public void AClipboardThatFailsFailsTheNextFrame()
    {
        using World world = Painting();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, Clipboard = new Failing() });

        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        Assert.Equal(string.Empty, ImGui.GetClipboardText());
        gui.EndFrame();

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => gui.BeginFrame(1f / 60f, 1280f, 720f, default));
        Assert.Equal("the clipboard is broken", thrown.Message);
    }

    private sealed class Failing : ITextClipboard
    {
        public string? Text
        {
            get => throw new InvalidOperationException("the clipboard is broken");
            set => throw new InvalidOperationException("the clipboard is broken");
        }
    }
}
