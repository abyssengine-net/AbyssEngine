using System.Text.RegularExpressions;

namespace Abyss.Core;

/// <summary>
/// A font's file: <c>.ttf</c> or <c>.otf</c>, TrueType or OpenType, as bevy_text reads it. A
/// stylesheet draws text in it by naming it in an <c>@font-face</c> rule — by its path from the
/// sheet's folder, or from the asset root after a slash, as a web page's sheet names one; see
/// <see cref="StyleSheetFiles.Resolved"/> — and then the family that rule calls it in
/// <c>font-family</c>:
/// <code>
/// @font-face { font-family: "Pixel"; src: url("/fonts/Pixel.ttf"); }
/// .title { font-family: "Pixel"; }
/// </code>
/// A build packs it as it is, with the sheet that names it.
/// </summary>
public static partial class FontFiles
{
    /// <summary>The extensions a font has.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".ttf", ".otf"];

    /// <summary>Whether a path names a font, by its extension.</summary>
    public static bool Is(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Extensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The fonts a stylesheet's <c>@font-face</c> rules name, as the sheet writes them:
    /// <c>src: url("/fonts/Pixel.ttf");</c> and <c>src: "../fonts/Pixel.ttf";</c>;
    /// <see cref="StyleSheetFiles.Resolved"/> gives the file each names. A face of the system's,
    /// <c>src: local(...)</c>, names no file.
    /// </summary>
    public static IEnumerable<string> NamedIn(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        foreach (Match face in FaceRule().Matches(css))
        {
            if (SourceOf().Match(face.Groups["body"].Value) is not { Success: true } source)
            {
                continue;
            }

            string path = source.Groups["quoted"].Success ? source.Groups["quoted"].Value : source.Groups["url"].Value.Trim().Trim('"', '\'');
            if (path.Length > 0)
            {
                yield return path;
            }
        }
    }

    [GeneratedRegex("""@font-face\s*\{(?<body>[^}]*)\}""")]
    private static partial Regex FaceRule();

    [GeneratedRegex("""\bsrc\s*:\s*(?:url\(\s*(?<url>[^)]*)\)|["'](?<quoted>[^"']+)["'])""")]
    private static partial Regex SourceOf();
}
