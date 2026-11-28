using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// Escape goes to the popup on top first: a menu closes, a list over a modal closes before the modal
/// hears it, and a field being typed in keeps its Escape; see <see cref="Popups"/>.
/// </summary>
[Collection(GuiCollection.Name)]
public sealed class GuiPopupTests
{
    private static string Fonts => Path.Combine(AppContext.BaseDirectory, "assets", "fonts");

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private static GuiRuntime Start(World world) =>
        GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = Path.Combine(Fonts, "Roboto", "Roboto-VariableFont_wdth,wght.ttf"),
            FontSize = 15f,
        });

    /// <summary>A frame of a window that <paramref name="draw"/> fills, Escape pressed and let go in it where <paramref name="escape"/> says.</summary>
    private static void Frame(GuiRuntime gui, bool escape, Action draw)
    {
        KeyEvent[] keys = escape ? [new KeyEvent(Key.Escape, true), new KeyEvent(Key.Escape, false)] : [];
        gui.BeginFrame(1f / 60f, 1280f, 720f, GuiInputProbe.At(5f, 5f), default, keys);
        ImGui.SetNextWindowPos(new Vector2(100f, 100f));
        ImGui.SetNextWindowSize(new Vector2(400f, 300f));
        ImGui.Begin("Popups", ImGuiWindowFlags.NoSavedSettings);
        draw();
        ImGui.End();
        gui.EndFrame();
    }

    /// <summary>
    /// A menu stays open until Escape, which closes it as the frame ends; the window under it does
    /// not hear that Escape, and hears the next with nothing open.
    /// </summary>
    [Fact]
    public void EscapeClosesAMenuBeforeTheWindowUnderItHearsIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        bool open = false;
        bool heard = false;
        void Draw(bool opening)
        {
            heard |= Popups.Escaped();
            if (opening)
            {
                ImGui.OpenPopup("menu");
            }

            open = ImGui.BeginPopup("menu");
            if (open)
            {
                ImGui.TextUnformatted("Item");
                ImGui.EndPopup();
            }
        }

        Frame(gui, escape: false, () => Draw(opening: true));
        Frame(gui, escape: false, () => Draw(opening: false));
        Assert.True(open);

        Frame(gui, escape: true, () => Draw(opening: false));
        Assert.False(heard, "the window heard the Escape the menu was open for");
        Frame(gui, escape: false, () => Draw(opening: false));
        Assert.False(open);

        Frame(gui, escape: true, () => Draw(opening: false));
        Assert.True(heard);
    }

    /// <summary>
    /// A list open over a modal closes on Escape, the modal staying and not hearing it; the next
    /// Escape is the modal's.
    /// </summary>
    [Fact]
    public void EscapeClosesAListOverAModalAndThenTheModalHearsIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        bool modal = false;
        bool list = false;
        bool heard = false;
        void Draw(bool opening)
        {
            if (opening)
            {
                ImGui.OpenPopup("modal");
            }

            modal = ImGui.BeginPopupModal("modal", ImGuiWindowFlags.AlwaysAutoResize);
            if (!modal)
            {
                return;
            }

            heard |= Popups.Escaped();
            if (opening)
            {
                ImGui.OpenPopup("list");
            }

            list = ImGui.BeginPopup("list");
            if (list)
            {
                ImGui.TextUnformatted("Choice");
                ImGui.EndPopup();
            }

            ImGui.EndPopup();
        }

        Frame(gui, escape: false, () => Draw(opening: true));
        Frame(gui, escape: false, () => Draw(opening: false));
        Assert.True(modal && list);

        Frame(gui, escape: true, () => Draw(opening: false));
        Frame(gui, escape: false, () => Draw(opening: false));
        Assert.True(modal);
        Assert.False(list);
        Assert.False(heard, "the modal heard the Escape its list was open for");

        Frame(gui, escape: true, () => Draw(opening: false));
        Assert.True(heard);
        Assert.True(modal, "a modal closes itself on Escape, not by the popups'");
    }

    /// <summary>A field typed in inside a popup takes the Escape that stops it; the popup closes on the next.</summary>
    [Fact]
    public void AFieldInAPopupKeepsItsEscape()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        bool open = false;
        string text = "name";
        void Draw(bool opening, bool focus)
        {
            if (opening)
            {
                ImGui.OpenPopup("rename");
            }

            open = ImGui.BeginPopup("rename");
            if (open)
            {
                if (focus)
                {
                    ImGui.SetKeyboardFocusHere();
                }

                ImGui.InputText("##name", ref text, 64);
                ImGui.EndPopup();
            }
        }

        Frame(gui, escape: false, () => Draw(opening: true, focus: true));
        Frame(gui, escape: false, () => Draw(opening: false, focus: false));
        Frame(gui, escape: false, () => Draw(opening: false, focus: false));
        Assert.True(ImGui.IsAnyItemActive() || open);

        Frame(gui, escape: true, () => Draw(opening: false, focus: false));
        Frame(gui, escape: false, () => Draw(opening: false, focus: false));
        Assert.True(open, "the popup closed on the Escape its field took");

        Frame(gui, escape: true, () => Draw(opening: false, focus: false));
        Frame(gui, escape: false, () => Draw(opening: false, focus: false));
        Assert.False(open);
    }
}
