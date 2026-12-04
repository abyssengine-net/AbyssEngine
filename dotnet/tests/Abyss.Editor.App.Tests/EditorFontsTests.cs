using Abyss.Editor.Gui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The faces the editor draws other scripts with: Noto's, then the system's CJK faces in the order
/// the project's languages put them.
/// </summary>
public sealed class EditorFontsTests
{
    private static string Assets => Path.Combine(AppContext.BaseDirectory, "assets");

    /// <summary>
    /// Noto's faces come first; then the system's CJK faces, each a face of a collection by its
    /// family, the project's first Han language's first, Korean's taking Hangul and the others not;
    /// the same list again for the same first language, so the faces are not added again for nothing.
    /// </summary>
    [Fact]
    public void TheProjectsFirstHanLanguageGoesFirst()
    {
        IReadOnlyList<FallbackFont> korean = EditorFonts.For(Assets, ["en", "ko", "ja"]);
        Assert.Equal(EditorFonts.Noto(Assets), korean.TakeWhile(font => font.Family is null));
        Assert.All(korean.SkipWhile(font => font.Family is null), font => Assert.NotNull(font.Family));

        FallbackFont first = korean.First(font => font.Family is not null);
        Assert.Contains(first.Family, new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" });
        Assert.True(first.Covers((char)0xAC00) && first.Covers((char)0x4E00));

        IReadOnlyList<FallbackFont> japanese = EditorFonts.For(Assets, ["ja", "ko"]);
        FallbackFont kanji = japanese.First(font => font.Family is not null);
        Assert.Contains(kanji.Family, new[] { "Yu Gothic UI", "Hiragino Sans", "Noto Sans CJK JP" });
        Assert.False(kanji.Covers((char)0xAC00));
        Assert.Same(japanese, EditorFonts.For(Assets, ["ja"]));

        // With no Han language, the system's: Traditional by its script or region, else Simplified.
        Assert.Contains(EditorFonts.For(Assets, ["en", "ru"], system: "en-US").First(font => font.Family is not null).Family, new[] { "Microsoft YaHei UI", "Hiragino Sans GB", "Noto Sans CJK SC" });
        Assert.Contains(EditorFonts.For(Assets, ["en"], system: "zh-Hant-TW").First(font => font.Family is not null).Family, new[] { "Microsoft JhengHei UI", "Heiti TC", "Noto Sans CJK TC" });
        Assert.Contains(EditorFonts.For(Assets, ["en"], system: "ja-JP").First(font => font.Family is not null).Family, new[] { "Yu Gothic UI", "Hiragino Sans", "Noto Sans CJK JP" });
    }
}
