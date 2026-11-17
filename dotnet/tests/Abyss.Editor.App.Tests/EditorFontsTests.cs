using Abyss.Editor.Gui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The faces the editor draws other scripts with: Noto's, then the system's CJK faces in the order
/// the project's languages put them, and each Han language's common characters.
/// </summary>
public sealed class EditorFontsTests
{
    private static string Assets => Path.Combine(AppContext.BaseDirectory, "assets");

    /// <summary>
    /// Each Han language's common characters are its standard's first level, with its kana or its
    /// syllables: thousands, not the tens of thousands a face has; nothing for other languages.
    /// </summary>
    [Fact]
    public void AHanLanguagesCommonCharactersAreItsStandards()
    {
        string japanese = EditorFonts.Common("ja");
        Assert.InRange(japanese.Length, 2965, 4000);
        Assert.Contains((char)0x3042, japanese);
        Assert.Contains((char)0x30A2, japanese);
        Assert.Contains((char)0x65E5, japanese);

        Assert.InRange(EditorFonts.Common("zh-Hans").Length, 3755, 5000);
        Assert.Contains((char)0x7684, EditorFonts.Common("zh-Hans"));
        Assert.InRange(EditorFonts.Common("zh-Hant").Length, 5401, 6000);
        Assert.Contains((char)0x5011, EditorFonts.Common("zh-Hant"));

        string korean = EditorFonts.Common("ko");
        Assert.InRange(korean.Length, 2350, 3500);
        Assert.Contains((char)0xAC00, korean);
        Assert.Contains((char)0xD79D, korean);

        Assert.Empty(EditorFonts.Common("en"));
        Assert.Empty(EditorFonts.Common("ar"));
    }

    /// <summary>
    /// Noto's faces come first and are whole; then the system's CJK faces, on demand, the project's
    /// first Han language's first, Korean's taking Hangul and the others not; the same list again for
    /// the same first language, so the atlas is not built again for nothing.
    /// </summary>
    [Fact]
    public void TheProjectsFirstHanLanguageGoesFirst()
    {
        IReadOnlyList<FallbackFont> korean = EditorFonts.For(Assets, ["en", "ko", "ja"]);
        Assert.Equal(EditorFonts.Noto(Assets), korean.TakeWhile(font => !font.OnDemand));
        Assert.All(korean.SkipWhile(font => !font.OnDemand), font => Assert.True(font.OnDemand));

        FallbackFont first = korean.First(font => font.OnDemand);
        Assert.Contains(first.Family, new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" });
        Assert.True(first.Covers((char)0xAC00) && first.Covers((char)0x4E00));

        IReadOnlyList<FallbackFont> japanese = EditorFonts.For(Assets, ["ja", "ko"]);
        FallbackFont kanji = japanese.First(font => font.OnDemand);
        Assert.Contains(kanji.Family, new[] { "Yu Gothic UI", "Hiragino Sans", "Noto Sans CJK JP" });
        Assert.False(kanji.Covers((char)0xAC00));
        Assert.Same(japanese, EditorFonts.For(Assets, ["ja"]));

        // With no Han language, the system's: Traditional by its script or region, else Simplified.
        Assert.Contains(EditorFonts.For(Assets, ["en", "ru"], system: "en-US").First(font => font.OnDemand).Family, new[] { "Microsoft YaHei UI", "Hiragino Sans GB", "Noto Sans CJK SC" });
        Assert.Contains(EditorFonts.For(Assets, ["en"], system: "zh-Hant-TW").First(font => font.OnDemand).Family, new[] { "Microsoft JhengHei UI", "Heiti TC", "Noto Sans CJK TC" });
        Assert.Contains(EditorFonts.For(Assets, ["en"], system: "ja-JP").First(font => font.OnDemand).Family, new[] { "Yu Gothic UI", "Hiragino Sans", "Noto Sans CJK JP" });
    }
}
