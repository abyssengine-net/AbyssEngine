using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// A menu item's icon is drawn in a column of its own, before the names.
/// </summary>
/// <remarks>
/// Through Dear ImGui's own <c>MenuItemEx</c>, which the binding does not wrap; see
/// <see cref="Menus"/>. At the editor's size and with its fonts, as <see cref="GuiIconTests"/> is.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiMenuTests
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
            IconFontPath = Path.Combine(Fonts, "Phosphor", "Phosphor-Fill.ttf"),
            FontSize = 15f,
        });

    /// <summary>
    /// Draws a list of two items, as the Window menu's last panel and its Reset Layout are, and
    /// says where the first was and whether either was chosen.
    /// </summary>
    private static (Vector2 Min, Vector2 Max, bool Chosen) Frame(GuiRuntime gui, in InputState input, bool enabled = true)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, input);

        ImGui.SetNextWindowPos(new Vector2(100f, 100f));
        ImGui.SetNextWindowSize(new Vector2(260f, 120f));
        ImGui.Begin("A menu", ImGuiWindowFlags.NoSavedSettings);

        bool chosen = Menus.Item("Scene", Icons.CubeFocus, "Ctrl+1", enabled: enabled);
        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        chosen |= ImGui.MenuItem("Reset Layout");

        ImGui.End();
        gui.EndFrame();

        return (min, max, chosen);
    }

    /// <summary>Where the pen was when a character was drawn, or null if it was not drawn once.</summary>
    private static float? PenOf(char character)
    {
        AtlasGlyph glyph = AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], character)!.Value;
        List<(Vector2 TopLeft, Vector2 BottomRight)> places = glyph.Places();
        return places.Count == 1 ? places[0].TopLeft.X - glyph.X0 : null;
    }

    /// <summary>
    /// An item with no icon starts its name where the items with one start theirs, after the icons.
    /// </summary>
    /// <remarks>
    /// Which is the point of the icon being given to the library as an icon rather than written at
    /// the front of the name: then the item with no icon would start its name under the icon.
    /// Three frames, because a menu's columns are measured in one frame and used in the next.
    /// </remarks>
    [Fact]
    public void AnItemWithNoIconLinesUpWithOnesThatHaveOne()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        for (int frame = 0; frame < 3; frame++)
        {
            Frame(gui, default);
        }

        float scene = Assert.NotNull(PenOf('S'));
        float reset = Assert.NotNull(PenOf('R'));
        (Vector2 icon, _) = Assert.Single(AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], Icons.CubeFocus[0])!.Value.Places());

        Assert.Equal(scene, reset, 0.01f);
        Assert.True(icon.X < scene - 10f, $"the icon is at {icon.X} and the name at {scene}");
    }

    /// <summary>An item with an icon is chosen by a click, and not while it is disabled.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnItemWithAnIconIsChosenByAClick(bool enabled)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        (Vector2 min, Vector2 max, _) = Frame(gui, default, enabled);
        Frame(gui, default, enabled);

        Vector2 at = (min + max) / 2f;
        bool chosen = false;

        chosen |= Frame(gui, GuiInputProbe.At(at.X, at.Y), enabled).Chosen;
        chosen |= Frame(gui, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), enabled).Chosen;
        chosen |= Frame(gui, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), enabled).Chosen;
        chosen |= Frame(gui, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), enabled).Chosen;

        Assert.Equal(enabled, chosen);
    }
}
