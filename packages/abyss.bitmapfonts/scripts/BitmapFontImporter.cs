using Abyss.Core;

namespace Abyss.BitmapFonts;

/// <summary>Which letters of a bitmap font the text's color tints.</summary>
public enum LetterTint
{
    /// <summary>Those whose pixels are all white, their shape in their alpha, as a font's letters are; one in colors, an icon, keeps its own.</summary>
    WhiteLetters,

    /// <summary>All of them: each picture times the text's color.</summary>
    All,

    /// <summary>None: each drawn in its own colors, whatever the text's.</summary>
    None,
}

/// <summary>How a bitmap font is imported, as its Inspector shows it.</summary>
[ImportSettings]
public partial struct BitmapFontSettings
{
    /// <summary>Which letters the text's color tints.</summary>
    [Tooltip("Which letters the text's color tints: those whose pixels are all white, as a font's letters are, all of them, or none")]
    public LetterTint Tint = LetterTint.WhiteLetters;

    /// <summary>As a font's letters are tinted.</summary>
    public BitmapFontSettings()
    {
    }
}

/// <summary>
/// Imports a bitmap font of BMFont's text format, <c>.fnt</c>, and its pages into a font, which a
/// style sheet's <c>@font-face</c> names by the file: what BMFont, Hiero and most font tools export.
/// </summary>
/// <remarks>
/// Each <c>char</c> is a letter, its picture on its page, standing <c>base</c> pixels below the line's
/// top; each <c>kerning</c> moves one letter nearer the one before it. A page is read as its picture is:
/// its own size, whatever <c>scaleW</c> and <c>scaleH</c> say.
/// </remarks>
[Imports(".fnt", Version = 1, Title = "Bitmap Font")]
public sealed class BitmapFontImporter : FileImporter<BitmapFontSettings>
{
    /// <inheritdoc/>
    public override void Import(ImportContext context, in BitmapFontSettings settings)
    {
        ArgumentNullException.ThrowIfNull(context);
        string text = context.ReadText();
        if (text.StartsWith("BMF", StringComparison.Ordinal) || text.TrimStart().StartsWith('<'))
        {
            throw new InvalidDataException("it is BMFont's binary or XML format; this package reads its text format, which BMFont saves with File Format: Text");
        }

        Dictionary<string, string> info = [];
        Dictionary<string, string> common = [];
        Dictionary<int, string> pages = [];
        List<Dictionary<string, string>> letters = [];
        List<Dictionary<string, string>> kerning = [];
        foreach (string line in text.Split('\n'))
        {
            (string tag, Dictionary<string, string> said) = Read(line);
            switch (tag)
            {
                case "info":
                    info = said;
                    break;
                case "common":
                    common = said;
                    break;
                case "page" when Number(said, "id") is var id && said.TryGetValue("file", out string? file):
                    pages[id] = file;
                    break;
                case "char":
                    letters.Add(said);
                    break;
                case "kerning":
                    kerning.Add(said);
                    break;
            }
        }

        int lineHeight = Number(common, "lineHeight");
        int baseline = Number(common, "base");
        int size = Math.Abs(Number(info, "size"));
        string family = info.TryGetValue("face", out string? face) && face.Length > 0 ? face : context.Name;
        var font = new ImageFont(family, size == 0 ? lineHeight : size, baseline, lineHeight - baseline);

        Dictionary<int, int> paged = pages.ToDictionary(page => page.Key, page => font.Page(context.Beside(page.Value)));
        bool? tinted = settings.Tint switch
        {
            LetterTint.All => true,
            LetterTint.None => false,
            _ => null,
        };
        foreach (Dictionary<string, string> letter in letters)
        {
            int page = Number(letter, "page");
            int width = Number(letter, "width");
            int height = Number(letter, "height");
            if (width > 0 && height > 0 && !paged.ContainsKey(page))
            {
                context.Warn($"letter {Number(letter, "id")} is on page {page}, which the file does not name, so it is left out");
                continue;
            }

            font.Letter(
                Number(letter, "id"),
                paged.GetValueOrDefault(page),
                Number(letter, "x"),
                Number(letter, "y"),
                width,
                height,
                Number(letter, "xoffset"),
                baseline - Number(letter, "yoffset"),
                Number(letter, "xadvance"),
                tinted);
        }

        foreach (Dictionary<string, string> pair in kerning)
        {
            font.Kerning(Number(pair, "first"), Number(pair, "second"), Number(pair, "amount"));
        }

        if (font.Count == 0)
        {
            context.Warn("it has no letters");
        }

        context.AddFont("Font", font);
    }

    /// <summary>A line's tag and its <c>key=value</c> pairs, a value in quotes keeping its spaces.</summary>
    private static (string Tag, Dictionary<string, string> Said) Read(string line)
    {
        Dictionary<string, string> said = new(StringComparer.Ordinal);
        string rest = line.Trim();
        int space = rest.IndexOf(' ', StringComparison.Ordinal);
        string tag = space < 0 ? rest : rest[..space];
        int at = space < 0 ? rest.Length : space;
        while (at < rest.Length)
        {
            while (at < rest.Length && rest[at] == ' ')
            {
                at++;
            }

            int equals = rest.IndexOf('=', at);
            if (equals < 0)
            {
                break;
            }

            string key = rest[at..equals].Trim();
            at = equals + 1;
            string value;
            if (at < rest.Length && rest[at] == '"')
            {
                int close = rest.IndexOf('"', at + 1);
                close = close < 0 ? rest.Length : close;
                value = rest[(at + 1)..close];
                at = close + 1;
            }
            else
            {
                int end = rest.IndexOf(' ', at);
                end = end < 0 ? rest.Length : end;
                value = rest[at..end];
                at = end;
            }

            said[key] = value;
        }

        return (tag, said);
    }

    /// <summary>The whole number a line says for <paramref name="key"/>, the first of a list such as <c>padding=1,1,1,1</c>; 0 where it says none.</summary>
    private static int Number(Dictionary<string, string> said, string key) =>
        said.TryGetValue(key, out string? value) && int.TryParse(value.Split(',')[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int number)
            ? number
            : 0;
}
