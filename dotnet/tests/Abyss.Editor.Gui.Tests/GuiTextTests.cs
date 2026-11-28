using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// The interface can draw the scripts the people using it write in.
/// </summary>
/// <remarks>
/// <para>
/// Every character the typeface has is in the glyph atlas, so a shortcut typed on a Russian
/// keyboard, or an entity named in Russian, does not come out as <c>?</c>.
/// </para>
/// <para>
/// At the editor's own size, fifteen pixels, because that is the size the atlas budget below is
/// measured at.
/// </para>
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiTextTests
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
        GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, FontSize = 15f });

    /// <summary>The one face the atlas was built with.</summary>
    private static ImFontPtr Face() => ImGui.GetIO().Fonts.Fonts[0];

    /// <summary>A line in a script somebody writes in has a glyph for every character of it.</summary>
    [Theory]
    [InlineData("Russian", "Куб, Ёлка № 5 — 100 ₽")]
    [InlineData("Ukrainian", "Ґанок, їжак, єнот")]
    [InlineData("Belarusian", "Ўзор")]
    [InlineData("Kazakh", "әғқңөұүһ")]
    [InlineData("Serbian", "Љубав, Његош, Ђак")]
    [InlineData("Greek", "Ωμέγα, λάμβδα")]
    [InlineData("Polish", "Łódź, żółć, gęś")]
    [InlineData("Czech", "Příliš žluťoučký kůň")]
    [InlineData("Turkish", "Işık, ğüş")]
    [InlineData("Romanian", "Știință, țară")]
    [InlineData("Vietnamese", "Tiếng Việt, người")]
    [InlineData("German and French", "Größe, Ça, œuvre — «guillemets» …")]
    [InlineData("Currency", "€ £ ¥ ₽")]
    public void EveryCharacterOfTheLineHasAGlyph(string script, string line)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        ImFontPtr face = Face();
        var missing = line
            .Where(c => c != ' ')
            .Where(c => IsMissing(face, c))
            .Select(c => $"U+{(int)c:X4} '{c}'")
            .ToList();

        Assert.True(missing.Count == 0, $"{script}: no glyph for {string.Join(", ", missing)}");
    }

    /// <summary>
    /// A character the typeface does not have is drawn as the replacement character, not as a
    /// question mark.
    /// </summary>
    /// <remarks>
    /// The library falls back to U+FFFD when the atlas has it and to <c>?</c> only when it does not.
    /// It did not, so a character that could not be drawn passed for a typo. Chinese is the
    /// example because this typeface has none of it.
    /// </remarks>
    [Fact]
    public void AMissingCharacterIsTheReplacementCharacter()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        ImFontPtr face = Face();

        Assert.True(IsMissing(face, '中'));
        Assert.Equal(0xFFFD, (int)face.FallbackChar);
    }

    /// <summary>
    /// The atlas stays within its budget: 512 by 512 at the editor's size, a megabyte of RGBA.
    /// </summary>
    /// <remarks>
    /// Asking for every character the typeface has means the atlas is as big as the typeface is
    /// wide. For Roboto that is 925 glyphs and this size; a typeface swapped for one with ten times
    /// the glyphs would pass every other test here and quietly cost ten times the memory, so the
    /// size is held rather than trusted.
    /// </remarks>
    [Fact]
    public void TheAtlasStaysWithinItsBudget()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        ImFontAtlasPtr atlas = ImGui.GetIO().Fonts;

        Assert.True(
            atlas.TexWidth * atlas.TexHeight <= 512 * 512,
            $"the atlas is {atlas.TexWidth}x{atlas.TexHeight}");
    }

    private static unsafe bool IsMissing(ImFontPtr face, char c) =>
        face.FindGlyphNoFallback(c).NativePtr == null;
}
