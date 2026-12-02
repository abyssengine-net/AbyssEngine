using System.Text.RegularExpressions;

namespace Abyss.Core;

/// <summary>
/// A stylesheet's file: <c>.css</c>, CSS as a web page's is, read by bevy_flair. A UI document names
/// the sheets it is styled by, and the project names a theme beneath them all in
/// <see cref="UiSettings"/>; a rule selects an element by its type - <c>button</c>, <c>text</c> -
/// its classes, its name, and its state - <c>:hover</c>, <c>:active</c>, <c>:focus</c> - and sets
/// what it looks like and how it is laid out, with transitions and <c>@keyframes</c>, and the
/// sounds it makes as it is used, by <c>@sound</c> and <c>sound-enter</c>.
/// </summary>
/// <remarks>
/// An element's own values, as its document gives them, are beneath every rule: what a rule stops
/// setting goes back to them, as the hover on a button ends.
/// </remarks>
public static partial class StyleSheetFiles
{
    /// <summary>The extension a stylesheet has.</summary>
    public const string Extension = ".css";

    /// <summary>Whether a path names a stylesheet, by its extension.</summary>
    public static bool Is(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The images a stylesheet's rules name, as the sheet writes them: each <c>url()</c> or string
    /// naming an image, or a localized asset, outside its <c>@font-face</c> and <c>@import</c> rules,
    /// as <c>background-image: url("panel.png");</c> and <c>-bevy-image: "/ui/flag.localized";</c>
    /// do; <see cref="Resolved"/> gives the file each names. The engine reads each as it reads an
    /// image, its import in a built game's pack, so a build packs each with the sheet.
    /// </summary>
    public static IEnumerable<string> ImagesNamedIn(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match named in Named().Matches(NotRules().Replace(css, " ")))
        {
            string path = named.Groups["url"].Success ? named.Groups["url"].Value.Trim().Trim('"', '\'').Trim() : named.Groups["quoted"].Value.Trim();
            if ((TextureImporter.IsImage(path) || path.EndsWith(LocalizedAsset.Extension, StringComparison.OrdinalIgnoreCase)) && found.Add(path))
            {
                yield return path;
            }
        }
    }

    /// <summary>
    /// The sound files a stylesheet names, as the sheet writes them: each its <c>@sound</c> rules'
    /// <c>src</c> names, and each its rules' <c>sound-enter</c>, <c>sound-leave</c>,
    /// <c>sound-change</c> and <c>sound-submit</c> name by a <c>url()</c> or a string, each once;
    /// <see cref="Resolved"/> gives the file each names. The engine plays each by its path, from a
    /// built game's pack, so a build packs each with the sheet.
    /// </summary>
    public static IEnumerable<string> SoundsNamedIn(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match declared in SoundFiles().Matches(Comments().Replace(css, " ")))
        {
            foreach (Match named in Named().Matches(declared.Groups["value"].Value))
            {
                string path = named.Groups["url"].Success ? named.Groups["url"].Value.Trim().Trim('"', '\'').Trim() : named.Groups["quoted"].Value.Trim();
                if ((AudioImport.IsAudio(path) || path.EndsWith(LocalizedAsset.Extension, StringComparison.OrdinalIgnoreCase)) && found.Add(path))
                {
                    yield return path;
                }
            }
        }
    }

    /// <summary>
    /// The names a stylesheet's <c>@sound</c> rules give their sounds, in order, each once: what its
    /// rules, and those of the sheets beside it on a document, name a sound by.
    /// </summary>
    public static IEnumerable<string> SoundNamesIn(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        return SoundRules().Matches(Comments().Replace(css, " "))
            .Select(rule => rule.Groups["name"].Value)
            .Distinct(StringComparer.Ordinal);
    }

    /// <summary>
    /// What a sheet at <paramref name="sheet"/> writes to name <paramref name="path"/>, a file under
    /// the asset root, as a rule newly naming it does: from the sheet's folder, <c>tap.ogg</c> beside
    /// it and <c>../audio/tap.ogg</c> elsewhere; a package's file by its whole name.
    /// </summary>
    public static string FromSheet(string sheet, string path)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(path);
        return Written(sheet, path, path.Replace('\\', '/').Split("://")[^1].Split('/')[^1]);
    }

    /// <summary>
    /// The path under the asset root of the file a sheet at <paramref name="sheet"/> names as
    /// <paramref name="written"/>, as bevy_flair reads it and as a web page's sheet is read: from the
    /// root of the sheet's own files after a slash, <c>/ui/panel.png</c>; a package's,
    /// <c>acme.demo://ui/panel.png</c>, as it is; and otherwise from the sheet's folder, so a sheet
    /// in <c>ui</c> naming <c>panel.png</c> and <c>../fonts/a.ttf</c> names <c>ui/panel.png</c> and
    /// <c>fonts/a.ttf</c> (bevy_flair_css_parser 0.9.0, <c>src/utils.rs:9-17</c>, from the sheet's
    /// folder; bevy_asset 0.20.1, <c>src/path.rs:352-372</c>). A package's sheet names its own
    /// package's files so.
    /// </summary>
    /// <param name="sheet">The sheet's path: <c>ui/menu.css</c>, or <c>acme.demo://ui/menu.css</c> for a package's.</param>
    /// <param name="written">What the sheet writes: <c>panel.png</c>.</param>
    public static string Resolved(string sheet, string written)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(written);
        string path = written.Trim().Replace('\\', '/');
        if (path.Contains("://", StringComparison.Ordinal))
        {
            return path;
        }

        (string source, string inside) = Split(sheet.Replace('\\', '/'));
        if (path.StartsWith('/'))
        {
            return source + Normalized(path);
        }

        int slash = inside.LastIndexOf('/');
        return source + Normalized(slash < 0 ? path : inside[..(slash + 1)] + path);
    }

    /// <summary>
    /// What a sheet at <paramref name="sheet"/> writes to name <paramref name="path"/> where it wrote
    /// <paramref name="like"/>, as it wrote that: in the same folder, the same way with the new name;
    /// from the root after a slash where it was so; and otherwise from the sheet's folder. A file of
    /// another package's, or of the game's from a package's sheet, by its whole name.
    /// </summary>
    /// <param name="sheet">The sheet's path.</param>
    /// <param name="path">The file to name, under the asset root: <c>ui/flag.localized</c>.</param>
    /// <param name="like">What the sheet wrote naming the file it named before: <c>flag.png</c>.</param>
    public static string Written(string sheet, string path, string like)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(like);
        string was = Resolved(sheet, like);
        int folder = was.LastIndexOf('/') + 1;
        int written = like.Replace('\\', '/').LastIndexOf('/') + 1;
        if (path.LastIndexOf('/') + 1 == folder && string.Equals(path[..folder], was[..folder], StringComparison.OrdinalIgnoreCase))
        {
            return like[..written] + path[folder..];
        }

        (string sheetSource, string inside) = Split(sheet.Replace('\\', '/'));
        (string fileSource, string file) = Split(path.Replace('\\', '/'));
        if (!string.Equals(sheetSource, fileSource, StringComparison.OrdinalIgnoreCase) || like.Contains("://", StringComparison.Ordinal))
        {
            return path;
        }

        if (like.TrimStart().StartsWith('/'))
        {
            return "/" + file;
        }

        string[] from = inside.Split('/')[..^1];
        string[] to = file.Split('/');
        int same = 0;
        while (same < from.Length && same < to.Length - 1 && string.Equals(from[same], to[same], StringComparison.OrdinalIgnoreCase))
        {
            same++;
        }

        return string.Concat(Enumerable.Repeat("../", from.Length - same)) + string.Join('/', to[same..]);
    }

    /// <summary>A path's source, <c>acme.demo://</c> or nothing for the game's own, and the rest.</summary>
    private static (string Source, string Inside) Split(string path)
    {
        int at = path.IndexOf("://", StringComparison.Ordinal);
        return at < 0 ? (string.Empty, path) : (path[..(at + 3)], path[(at + 3)..]);
    }

    /// <summary>A path with no <c>.</c> and as few <c>..</c> as it can have, as Bevy normalizes one: one going above its root keeps them.</summary>
    private static string Normalized(string path)
    {
        var parts = new List<string>();
        foreach (string part in path.Split('/'))
        {
            if (part is "" or ".")
            {
                continue;
            }

            if (part == ".." && parts.Count > 0 && parts[^1] != "..")
            {
                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            parts.Add(part);
        }

        return string.Join('/', parts);
    }

    /// <summary>What names no image a rule draws: a comment, an <c>@font-face</c> rule and an <c>@import</c>.</summary>
    [GeneratedRegex("""/\*.*?\*/|@font-face\s*\{[^}]*\}|@import[^;]*;""", RegexOptions.Singleline)]
    private static partial Regex NotRules();

    [GeneratedRegex("""url\(\s*(?<url>[^)]*)\)|["'](?<quoted>[^"']+)["']""")]
    private static partial Regex Named();

    /// <summary>A comment.</summary>
    [GeneratedRegex("""/\*.*?\*/""", RegexOptions.Singleline)]
    private static partial Regex Comments();

    /// <summary>An <c>@sound</c> rule's start, and the name it gives its sound.</summary>
    [GeneratedRegex("""@sound\s+(?<name>[\w-]+)\s*\{""", RegexOptions.IgnoreCase)]
    private static partial Regex SoundRules();

    /// <summary>
    /// The value of a sound property, or of an <c>@sound</c>'s <c>src</c> - inside its block, so not a
    /// font face's - to the declaration's end.
    /// </summary>
    [GeneratedRegex("""(?:\bsound-(?:enter|leave|change|submit)|(?<=@sound\s+[\w-]+\s*\{[^}]*)\bsrc)\s*:\s*(?<value>[^;}]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex SoundFiles();

    /// <summary>
    /// The sheet a document at <paramref name="document"/> is made with beside it: the same name,
    /// <c>.css</c> for <c>.ui</c>.
    /// </summary>
    public static string BesideDocument(string document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Path.ChangeExtension(document, Extension).Replace('\\', '/');
    }

    /// <summary>
    /// What Create's Style Sheet makes: a rule for each kind of thing a sheet says, written out as an
    /// example to change - a class, a button's states with a transition between them, and text.
    /// </summary>
    public static string New() => """
        /* A stylesheet: what a UI document that names it in its Inspector looks like. A rule selects
           elements by their type (button, text), their classes (.name), their names (#Name) and
           their state (:hover, :active, :focus, :disabled), and sets what they look like. */

        .panel {
            padding: 24px;
            row-gap: 12px;
            border-radius: 12px;
            background-color: #1b1f2bcc;
        }

        button {
            padding: 12px 32px;
            border-radius: 8px;
            background-color: #f2c14e;
            transition: background-color 0.15s;
        }

        button:hover {
            background-color: #ffd56e;
        }

        button:active {
            background-color: #d9a730;
        }

        text {
            color: #f3efe6;
        }

        """.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// The look of a document <see cref="UiDocumentFiles.New(string, string?)"/> makes, as the sheet
    /// beside it holds it - its title, and a button lit as the pointer is over it and darker as it is
    /// pressed - where the document keeps its layout.
    /// </summary>
    public static string Starter() => """
        /* The look of the UI document beside this sheet, by its elements' classes: the document keeps
           where each element is, and this what it looks like. */

        .title {
            font-size: 64px;
            color: #f3efe6;
        }

        .button {
            border-radius: 10px;
            background-color: #f2c14e;
            transition: background-color 0.15s;
        }

        .button:hover {
            background-color: #ffd56e;
        }

        .button:active {
            background-color: #d9a730;
        }

        .button-label {
            font-size: 32px;
            color: #1b1f2b;
        }

        """.Replace("\r\n", "\n", StringComparison.Ordinal);
}
