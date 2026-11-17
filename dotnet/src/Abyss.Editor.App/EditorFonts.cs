using System.Text;
using Abyss.Core;
using Abyss.Editor.Gui;

namespace Abyss.Editor.App;

/// <summary>
/// The faces the editor draws the scripts Roboto has no letters of with: Noto Sans for Arabic,
/// Hebrew, Thai, Lao, Armenian, Georgian and Ethiopic, shipped with the editor; the system's own faces
/// for Chinese, Japanese and Korean, which every Windows and macOS has, and which a Linux has where
/// Noto Sans CJK is installed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Noto, as it is made to sit beside Roboto</b>: Android sets every other script in it, with
/// Roboto's metrics, and it is under the SIL Open Font License as Roboto is. Each is under a megabyte,
/// so all of it is put in the atlas from the start.
/// </para>
/// <para>
/// <b>CJK from the system</b>: Noto Sans CJK would be 23 megabytes in every editor, one file a
/// region. The system's faces are the ones its users read every other program in. A kanji is drawn
/// from the face of the first of the project's languages written in Han (ja, zh-Hans, zh-Hant, ko),
/// else of the system's language, else Simplified Chinese's, which has the most: Han unifies a
/// character Japanese and Chinese draw differently, and the face says which. Only the characters asked
/// for are put in the atlas (see <see cref="GuiRuntime.Want"/>), and for each such language of the
/// project its common characters as well, so its strings show without waiting a frame.
/// </para>
/// <para>
/// <b>Not the Indic scripts</b>, nor Sinhala, Burmese or Khmer: their letters are reordered and joined
/// into glyphs Unicode has no characters for, which only a shaping engine reaches, and Dear ImGui draws
/// a character at a time. Their languages are named in English instead.
/// </para>
/// </remarks>
internal static class EditorFonts
{
    /// <summary>Han and what is written with it: radicals, CJK punctuation, kana, Bopomofo, the ideographs, compatibility and full-width forms.</summary>
    private static readonly (char First, char Last)[] Han =
    [
        Run(0x2E80, 0x2FDF), Run(0x3000, 0x312F), Run(0x3190, 0x33FF), Run(0x3400, 0x4DBF), Run(0x4E00, 0x9FFF),
        Run(0xF900, 0xFAFF), Run(0xFE10, 0xFE1F), Run(0xFE30, 0xFE4F), Run(0xFF00, 0xFFEF),
    ];

    /// <summary>Hangul's jamo and syllables, then Han for its hanja.</summary>
    private static readonly (char First, char Last)[] Korean =
    [
        Run(0x1100, 0x11FF), Run(0x3130, 0x318F), Run(0xA960, 0xA97F), Run(0xAC00, 0xD7FF), .. Han,
    ];

    private static readonly Dictionary<string, IReadOnlyList<FallbackFont>> s_lists = [];

    /// <summary>A run of characters by their numbers, as these are characters the editor never writes.</summary>
    private static (char First, char Last) Run(int first, int last) => ((char)first, (char)last);

    /// <summary>The project's languages the fallbacks were last made for.</summary>
    private static string[] s_followed = [];

    /// <summary>Which of Chinese, Japanese and Korean a language is written in, or null.</summary>
    private enum Cjk
    {
        Japanese,
        Simplified,
        Traditional,
        Korean,
    }

    /// <summary>Noto Sans for each script it is shipped for, each merged whole.</summary>
    /// <param name="assets">The editor's assets folder.</param>
    public static IReadOnlyList<FallbackFont> Noto(string assets)
    {
        lock (s_lists)
        {
            return s_lists.TryGetValue(assets, out IReadOnlyList<FallbackFont>? known) ? known : s_lists[assets] = NotoIn(assets);
        }
    }

    private static IReadOnlyList<FallbackFont> NotoIn(string assets)
    {
        FallbackFont Of(string family, params (char First, char Last)[] ranges) =>
            new(Path.Combine(assets, "fonts", "Noto", family, $"{family}-Regular.ttf"), ranges);

        return
        [

            // Arabic, its supplement and extensions, and the joined forms TextOrder writes: the
            // letters' (Presentation Forms-A up to U+FBFF) and lam-alef's (Forms-B), not the ligatures.
            Of("NotoSansArabic", Run(0x0600, 0x06FF), Run(0x0750, 0x077F), Run(0x0870, 0x08FF), Run(0xFB50, 0xFBFF), Run(0xFE70, 0xFEFF)),
            Of("NotoSansHebrew", Run(0x0590, 0x05FF), Run(0xFB1D, 0xFB4F)),
            Of("NotoSansThai", Run(0x0E00, 0x0E7F)),
            Of("NotoSansLao", Run(0x0E80, 0x0EFF)),
            Of("NotoSansArmenian", Run(0x0530, 0x058F), Run(0xFB13, 0xFB17)),
            Of("NotoSansGeorgian", Run(0x10A0, 0x10FF), Run(0x1C90, 0x1CBF), Run(0x2D00, 0x2D2F)),
            Of("NotoSansEthiopic", Run(0x1200, 0x139F), Run(0x2D80, 0x2DDF), Run(0xAB00, 0xAB2F)),
        ];
    }

    /// <summary>
    /// Every fallback for a project in these languages: Noto's, then the system's CJK faces, the
    /// first Han language's first; the same list for the same languages, so the atlas is not built
    /// again for nothing.
    /// </summary>
    /// <param name="assets">The editor's assets folder.</param>
    /// <param name="languages">The project's languages, in its order.</param>
    /// <param name="system">The system's language, as <see cref="Localization.System"/> gives it; asked of the system where not given.</param>
    public static IReadOnlyList<FallbackFont> For(string assets, IReadOnlyList<string> languages, string? system = null)
    {
        Cjk first = languages.Select(CjkOf).FirstOrDefault(each => each is not null)
            ?? CjkOf(system ?? Localization.System())
            ?? Cjk.Simplified;
        string key = $"{assets}|{first}";
        lock (s_lists)
        {
            if (!s_lists.TryGetValue(key, out IReadOnlyList<FallbackFont>? list))
            {
                Cjk[] order = [first, .. new[] { Cjk.Simplified, Cjk.Japanese, Cjk.Traditional, Cjk.Korean }.Where(each => each != first)];
                list = s_lists[key] = [.. Noto(assets), .. order.SelectMany(SystemFaces)];
            }

            return list;
        }
    }

    /// <summary>
    /// Gives the interface the fallbacks for the project's languages, and asks for each Han
    /// language's common characters, when the languages change.
    /// </summary>
    public static void Follow(GuiRuntime gui, IReadOnlyList<Language> languages)
    {
        if (languages.Count == s_followed.Length && languages.Select(each => each.Code).SequenceEqual(s_followed))
        {
            return;
        }

        s_followed = [.. languages.Select(each => each.Code)];
        gui.SetFallbackFonts(For(Host.EditorAssets, s_followed));
        foreach (string code in s_followed)
        {
            GuiRuntime.Want(Common(code));
        }
    }

    /// <summary>
    /// The characters a Han language's text is mostly written in: its national standard's first
    /// level, read from its code page, with the standard's kana, symbols and full-width forms. Japanese
    /// is JIS X 0208's level one (Shift-JIS, 2,965 kanji), Simplified Chinese GB 2312's (3,755),
    /// Traditional Big5's common characters (5,401), and Korean KS X 1001's syllables (2,350).
    /// Nothing for any other language.
    /// </summary>
    public static string Common(string language)
    {
        (int codePage, byte firstLead, byte lastLead, byte firstTrail, byte lastTrail) = CjkOf(language) switch
        {
            Cjk.Japanese => (932, (byte)0x81, (byte)0x98, (byte)0x40, (byte)0xFC),
            Cjk.Simplified => (936, (byte)0xA1, (byte)0xD7, (byte)0xA1, (byte)0xFE),
            Cjk.Traditional => (950, (byte)0xA1, (byte)0xC6, (byte)0x40, (byte)0xFE),
            Cjk.Korean => (949, (byte)0xA1, (byte)0xC8, (byte)0xA1, (byte)0xFE),
            _ => (0, (byte)0, (byte)0, (byte)0, (byte)0),
        };
        if (codePage == 0)
        {
            return string.Empty;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Decoder decoder = Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, new DecoderReplacementFallback(string.Empty)).GetDecoder();
        var common = new StringBuilder();
        Span<byte> pair = stackalloc byte[2];
        Span<char> decoded = stackalloc char[4];
        for (int lead = firstLead; lead <= lastLead; lead++)
        {
            for (int trail = firstTrail; trail <= lastTrail; trail++)
            {
                pair[0] = (byte)lead;
                pair[1] = (byte)trail;
                decoder.Reset();
                int count = decoder.GetChars(pair, decoded, flush: true);
                // Past the scripts Roboto has, and not the Private Use Area, where GBK puts its
                // own characters and the icons are.
                if (count == 1 && decoded[0] >= 0x1100 && decoded[0] is < (char)0xE000 or > (char)0xF8FF)
                {
                    common.Append(decoded[0]);
                }
            }
        }

        return common.ToString();
    }

    /// <summary>Which of Chinese, Japanese and Korean a language code or culture name is, or null.</summary>
    /// <remarks>Chinese is Traditional where its script or region says so (zh-Hant, zh-TW, zh-HK, zh-MO), else Simplified.</remarks>
    private static Cjk? CjkOf(string? code)
    {
        string[] parts = code?.Split('-', '_') ?? [];
        return parts.FirstOrDefault() switch
        {
            "ja" => Cjk.Japanese,
            "ko" => Cjk.Korean,
            "zh" => parts.Any(part => part is "Hant" or "TW" or "HK" or "MO") ? Cjk.Traditional : Cjk.Simplified,
            _ => null,
        };
    }

    /// <summary>
    /// The system's faces for one of them, in the order to try: each system's own interface face first.
    /// A face whose file is not there is passed over by the interface.
    /// </summary>
    private static IEnumerable<FallbackFont> SystemFaces(Cjk script)
    {
        (char First, char Last)[] ranges = script == Cjk.Korean ? Korean : Han;
        foreach ((string path, string family) in Candidates(script))
        {
            yield return new FallbackFont(path, ranges, OnDemand: true, Family: family);
        }
    }

    private static IEnumerable<(string Path, string Family)> Candidates(Cjk script)
    {
        if (OperatingSystem.IsWindows())
        {
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            (string, string)[] faces = script switch
            {
                Cjk.Japanese => [("YuGothR.ttc", "Yu Gothic UI"), ("meiryo.ttc", "Meiryo UI"), ("msgothic.ttc", "MS UI Gothic")],
                Cjk.Simplified => [("msyh.ttc", "Microsoft YaHei UI"), ("simsun.ttc", "SimSun")],
                Cjk.Traditional => [("msjh.ttc", "Microsoft JhengHei UI"), ("mingliu.ttc", "MingLiU")],
                _ => [("malgun.ttf", "Malgun Gothic"), ("gulim.ttc", "Gulim")],
            };
            return faces.Select(face => (Path.Combine(fonts, face.Item1), face.Item2));
        }

        if (OperatingSystem.IsMacOS())
        {
            const string Fonts = "/System/Library/Fonts";

            // Hiragino Sans's files are named in Japanese; its regular weight's ends in W3. Not
            // PingFang, the system's own Chinese face: macOS 26 keeps it in a private framework, drawn
            // by Apple's hvgl outlines alone, which the rasterizer cannot read.
            string hiragino = Directory.Exists(Fonts) ? Directory.EnumerateFiles(Fonts, "*W3.ttc").FirstOrDefault() ?? string.Empty : string.Empty;
            (string, string)[] faces = script switch
            {
                Cjk.Japanese => [(hiragino, "Hiragino Sans")],
                Cjk.Simplified => [("Hiragino Sans GB.ttc", "Hiragino Sans GB"), ("STHeiti Light.ttc", "Heiti SC")],
                Cjk.Traditional => [("STHeiti Light.ttc", "Heiti TC")],
                _ => [("AppleSDGothicNeo.ttc", "Apple SD Gothic Neo")],
            };
            return faces.Select(face => (Path.Combine(Fonts, face.Item1), face.Item2));
        }

        string region = script switch
        {
            Cjk.Japanese => "JP",
            Cjk.Simplified => "SC",
            Cjk.Traditional => "TC",
            _ => "KR",
        };
        string[] folders = ["/usr/share/fonts/opentype/noto", "/usr/share/fonts/noto-cjk", "/usr/share/fonts/google-noto-cjk", "/usr/share/fonts/OTF"];
        return folders.Select(folder => (Path.Combine(folder, "NotoSansCJK-Regular.ttc"), $"Noto Sans CJK {region}"));
    }
}
