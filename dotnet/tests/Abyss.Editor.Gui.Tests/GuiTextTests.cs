using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// The interface can draw the scripts the people using it write in.
/// </summary>
/// <remarks>
/// <para>
/// Every character the typeface has is drawn from it, put in the glyph atlas the first time it is
/// drawn, so a shortcut typed on a Russian keyboard, or an entity named in Russian, does not come
/// out as <c>?</c>.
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

    /// <summary>A line in each script the tests draw, by the script it is in.</summary>
    public static TheoryData<string, string> Lines { get; } = new()
    {
        { "Russian", "Куб, Ёлка № 5 — 100 ₽" },
        { "Ukrainian", "Ґанок, їжак, єнот" },
        { "Belarusian", "Ўзор" },
        { "Kazakh", "әғқңөұүһ" },
        { "Serbian", "Љубав, Његош, Ђак" },
        { "Greek", "Ωμέγα, λάμβδα" },
        { "Polish", "Łódź, żółć, gęś" },
        { "Czech", "Příliš žluťoučký kůň" },
        { "Turkish", "Işık, ğüş" },
        { "Romanian", "Știință, țară" },
        { "Vietnamese", "Tiếng Việt, người" },
        { "German and French", "Größe, Ça, œuvre — «guillemets» …" },
        { "Currency", "€ £ ¥ ₽" },
    };

    /// <summary>The text's face.</summary>
    private static ImFontPtr Face() => ImGui.GetIO().Fonts.Fonts[0];

    /// <summary>A line in a script somebody writes in has a glyph for every character of it.</summary>
    [Theory]
    [MemberData(nameof(Lines))]
    public void EveryCharacterOfTheLineHasAGlyph(string script, string line)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var missing = line
            .Where(c => c != ' ')
            .Where(IsMissing)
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

        Assert.True(IsMissing('中'));
        Assert.Equal(0xFFFD, (int)Face().FallbackChar);
    }

    /// <summary>
    /// The atlas stays within its budget with every line above drawn: 512 by 512 at the editor's
    /// size, a megabyte of RGBA.
    /// </summary>
    /// <remarks>
    /// A glyph goes in the atlas the first time it is drawn, so the atlas is as big as what was shown;
    /// a rasterizer or a padding that made each glyph ten times the room would pass every other test
    /// here and quietly cost ten times the memory, so the size is held rather than trusted.
    /// </remarks>
    [Fact]
    public void TheAtlasStaysWithinItsBudget()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.Begin("Lines");
        foreach (object[] line in Lines)
        {
            ImGui.TextUnformatted((string)line[1]);
        }

        ImGui.End();
        gui.EndFrame();

        ImTextureDataPtr texture = ImGui.GetIO().Fonts.TexData;
        Assert.True(
            texture.Width * texture.Height <= 512 * 512,
            $"the atlas is {texture.Width}x{texture.Height}");
    }

    private static bool IsMissing(char c) => !GuiRuntime.Draws(c.ToString());
}
