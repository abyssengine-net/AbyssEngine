#nullable enable

// What Abyss.Web.targets runs once wasm-bindgen has written a game's modules and their scripts: the page
// a browser plays it on - one of the engine's templates, dotnet/build/player-web/templates/<name>, or
// the game's own web/index.html, its title, colors, icon and badge filled in - and abyss-web.js, from
// dotnet/build/player-web/page, which answers what a module asks of the page and plays the game, told
// what the build knows of it; each script pointed at it for the calls of WASI its module makes; each
// of the game's packages' web folders in packages/<id> beside the page, their scripts named for the
// page to load; the page's half of the game's [JSExport] methods, game.js and game.d.ts; and, last,
// the game's own web folder over all of it, as the page's own files, its scripts named for the page
// to load, a file of the same name as one the build wrote taking its place. Compiled by MSBuild's
// RoslynCodeTaskFactory as the build starts, against .NET Standard.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class AbyssWriteWebPage : Task
{
    /// <summary>The module WASI's calls are imported from, as wasm-bindgen writes their import.</summary>
    public const string Wasi = "wasi_snapshot_preview1";

    /// <summary>The page's own script, which answers them and plays the game.</summary>
    public const string Runtime = "abyss-web.js";

    /// <summary>
    /// A module's script with each interface it imports, of WASI's second version or the engine's
    /// own - <c>import * as import5 from "wasi:http/types@0.2.0"</c>, as wasm-bindgen writes one -
    /// taken from the object abyss-web.js answers it with, named for it: <c>wasiHttpTypes</c>, and
    /// <c>abyssWebWebSocket</c> for the engine's <c>abyss:web/web-socket</c>. Its calls are named as
    /// WASI names them, <c>[method]fields.entries</c>, which a script can name only as an object's keys.
    /// </summary>
    public static string Interfaces(string bound) => System.Text.RegularExpressions.Regex.Replace(
        bound,
        "import \\* as (\\w+) from \"(wasi|abyss):([a-z-]+)/([a-z-]+)(@[0-9.]+)?\"",
        found => $"import {{ {found.Groups[2].Value}{Pascal(found.Groups[3].Value)}{Pascal(found.Groups[4].Value)} as {found.Groups[1].Value} }} from \"./{Runtime}\"");

    private static string Pascal(string name) => string.Concat(
        name.Split('-').Where(word => word.Length > 0).Select(word => char.ToUpperInvariant(word[0]) + word.Substring(1)));

    /// <summary>Where abyss-web.js says what the build knows of the game, as the engine ships it.</summary>
    public const string Built = "/* @ABYSS_BUILT@ */ { title: \"\", packs: [], graphics: [], scripts: [], sizes: {} }";

    // What text is drawn in on a light color and on a dark one, near black and near white.
    private static readonly (byte R, byte G, byte B) DarkInk = (0x1d, 0x1a, 0x24);
    private static readonly (byte R, byte G, byte B) LightInk = (0xf1, 0xee, 0xf6);
    private static readonly (byte R, byte G, byte B) DarkOnAccent = (0x16, 0x13, 0x1c);
    private static readonly (byte R, byte G, byte B) White = (0xff, 0xff, 0xff);

    /// <summary>The folder of the page's script: <c>dotnet/build/player-web/page</c>.</summary>
    [Required]
    public string Template { get; set; } = "";

    /// <summary>The page written: a template's index.html, or the game's own web/index.html.</summary>
    [Required]
    public string Page { get; set; } = "";

    /// <summary>Where the game is built, wasm-bindgen's scripts already in it.</summary>
    [Required]
    public string Output { get; set; } = "";

    /// <summary>
    /// The graphics APIs the game was built for, <c>webgpu</c> and <c>webgl2</c>, a module each,
    /// whose script wasm-bindgen called <c>game-&lt;api&gt;.js</c>; the page plays the one the
    /// browser draws through.
    /// </summary>
    [Required]
    public string[] Graphics { get; set; } = [];

    /// <summary>What the page is titled: the game's name.</summary>
    [Required]
    public string Title { get; set; } = "";

    /// <summary>The packs the page fetches, by their file names, the main one first.</summary>
    public string[] Packs { get; set; } = [];

    /// <summary>The game's web folder, the page's own files, its scripts among them, copied over what the build writes; none where it has none.</summary>
    public string Web { get; set; } = "";

    /// <summary>The game's packages folder, each package's web folder in it; none where it has none.</summary>
    public string Packages { get; set; } = "";

    /// <summary>The ids of the packages the build leaves out, a semicolon between each, whose scripts the page loads none of (Abyss.Packages.targets).</summary>
    public string LeftOut { get; set; } = "";

    /// <summary>
    /// The engine's source generator's AbyssGameScript.g.cs, as the compiler wrote it to disk for
    /// a web build: the text of game.js and game.d.ts between its marks; none where the game has no
    /// [JSImport] or [JSExport] method.
    /// </summary>
    public string GameScript { get; set; } = "";

    /// <summary>The page's background, <c>#rrggbb</c>, as Player says; dark where it says none.</summary>
    public string Background { get; set; } = "";

    /// <summary>The page's accent, its bar and buttons, <c>#rrggbb</c>, as Player says.</summary>
    public string Accent { get; set; } = "";

    /// <summary>Whether the page says it was made with the engine, where its template has the line.</summary>
    public bool Badge { get; set; } = true;

    /// <summary>The game's icon, its Player icon's image: the page's and its tab's; none where it has none.</summary>
    public string Icon { get; set; } = "";

    /// <summary>The scripts the page loads before the game starts, by name: the game's, then each package's as <c>&lt;id&gt;/&lt;name&gt;</c>.</summary>
    [Output]
    public string[] Scripts { get; set; } = [];

    public override bool Execute()
    {
        try
        {
            foreach (string api in Graphics)
            {
                string script = Path.Combine(Output, $"game-{api}.js");
                string bound = File.ReadAllText(script);
                File.WriteAllText(script, Interfaces(bound.Replace($"from \"{Wasi}\"", $"from \"./{Runtime}\"")), new UTF8Encoding(false));
            }

            // The scripts the page loads before the game starts: those at the top of the game's web
            // folder, but what stands in for the build's own scripts; then each package's, in
            // packages/<id> beside the page, so two packages' Ads.js never meet.
            var built = new HashSet<string>(Graphics.Select(api => $"game-{api}").Append("game").Append(Path.GetFileNameWithoutExtension(Runtime)), StringComparer.OrdinalIgnoreCase);
            bool web = Web.Length > 0 && Directory.Exists(Web);
            var scripts = new List<string>(web ? TopScripts(Web).Where(name => !built.Contains(name)) : []);
            string packagesFolder = Path.Combine(Output, "packages");
            if (Directory.Exists(packagesFolder))
            {
                Directory.Delete(packagesFolder, recursive: true);
            }

            if (Packages.Length > 0 && Directory.Exists(Packages))
            {
                var leftOut = new HashSet<string>(LeftOut.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
                foreach (string package in Directory.GetDirectories(Packages).OrderBy(path => path, StringComparer.Ordinal))
                {
                    string scriptsOf = Path.Combine(package, "web");
                    if (!Directory.Exists(scriptsOf) || leftOut.Contains(Path.GetFileName(package)))
                    {
                        continue;
                    }

                    string id = Path.GetFileName(package);
                    CopyFolder(scriptsOf, Path.Combine(packagesFolder, id), skip: null);
                    scripts.AddRange(TopScripts(scriptsOf).Select(name => $"{id}/{name}"));
                }
            }

            Scripts = [.. scripts];

            // The page's script, told what the build knows of the game.
            string runtime = File.ReadAllText(Path.Combine(Template, Runtime));
            if (!runtime.Contains(Built))
            {
                Log.LogError($"{Runtime} has no place for what the build knows of the game ({Built})");
                return false;
            }

            // And the size of each module and pack, which the page counts how far along it is by: a
            // server that compresses them, or sends them in chunks, says another or none.
            IEnumerable<string> files = Graphics.Select(api => $"game-{api}_bg.wasm").Concat(Packs);
            string sizes = "{" + string.Join(", ", files
                .Select(file => (Name: file, Path: Path.Combine(Output, file)))
                .Where(file => File.Exists(file.Path))
                .Select(file => $"{Quoted(file.Name)}: {new FileInfo(file.Path).Length.ToString(CultureInfo.InvariantCulture)}")) + "}";
            string known = "{ \"title\": " + Quoted(Title) + ", \"packs\": " + Listed(Packs) + ", \"graphics\": " + Listed(Graphics) + ", \"scripts\": " + Listed(Scripts) + ", \"sizes\": " + sizes + " }";
            File.WriteAllText(Path.Combine(Output, Runtime), runtime.Replace(Built, known), new UTF8Encoding(false));

            // The page's half of the game's [JSExport] methods, between the marks JSGenerator writes.
            if (GameScript.Length > 0 && File.Exists(GameScript))
            {
                string generated = File.ReadAllText(GameScript);
                File.WriteAllText(Path.Combine(Output, "game.js"), Between(generated, "/*abyss:game.js", "abyss:game.js*/"), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(Output, "game.d.ts"), Between(generated, "/*abyss:game.d.ts", "abyss:game.d.ts*/"), new UTF8Encoding(false));
            }

            // The icon, the page's and its tab's, by the extension of its image.
            string iconTag = string.Empty;
            string faviconTag = string.Empty;
            string? iconFile = null;
            if (Icon.Length > 0 && File.Exists(Icon))
            {
                iconFile = "icon" + Path.GetExtension(Icon).ToLowerInvariant();
                File.Copy(Icon, Path.Combine(Output, iconFile), overwrite: true);
                iconTag = $"<img class=\"icon\" src=\"{iconFile}\" alt=\"\">";
                faviconTag = $"<link rel=\"icon\" href=\"{iconFile}\">";
            }

            (byte R, byte G, byte B) background = Color(Background) ?? (0x14, 0x12, 0x1a);
            (byte R, byte G, byte B) accent = Color(Accent) ?? (0x8b, 0x6c, 0xf0);
            (byte R, byte G, byte B) ink = Light(background) ? DarkInk : LightInk;
            (byte R, byte G, byte B) muted = Mixed(ink, background, 0.45);
            (byte R, byte G, byte B) onAccent = Light(accent) ? DarkOnAccent : White;

            string page = File.ReadAllText(Page)
                .Replace("@ABYSS_TITLE@", Escaped(Title))
                .Replace("@ABYSS_FAVICON@", faviconTag)
                .Replace("@ABYSS_ICON@", iconTag)
                .Replace("@ABYSS_BACKGROUND@", Hex(background))
                .Replace("@ABYSS_ACCENT@", Hex(accent))
                .Replace("@ABYSS_ON_ACCENT@", Hex(onAccent))
                .Replace("@ABYSS_INK@", Hex(ink))
                .Replace("@ABYSS_MUTED@", Hex(muted))
                .Replace("@ABYSS_BADGE@", Badge ? string.Empty : "hidden");
            File.WriteAllText(Path.Combine(Output, "index.html"), page, new UTF8Encoding(false));

            // Last, the game's web folder over what the build wrote, as the page's own files, a file of
            // the same name in it taking the place of the build's; but its own page, which is written
            // as the page where Player picks it, and left out where Player picks another.
            if (web)
            {
                var writes = new HashSet<string>(Graphics.SelectMany(api => new[] { $"game-{api}.js", $"game-{api}_bg.wasm" }).Concat(Packs).Concat([Runtime, "game.js", "game.d.ts"]), StringComparer.OrdinalIgnoreCase);
                if (iconFile is not null)
                {
                    writes.Add(iconFile);
                }

                string own = Path.Combine(Web, "index.html");
                foreach (string replaced in CopyFolder(Web, Output, skip: own).Where(writes.Contains))
                {
                    Log.LogMessage(MessageImportance.High, $"abyss: web/{replaced} takes the place of the build's own");
                }

                if (File.Exists(own) && !string.Equals(Path.GetFullPath(own), Path.GetFullPath(Page), StringComparison.OrdinalIgnoreCase))
                {
                    Log.LogWarning($"{Title}'s web/index.html is left out, as Player picks another page: pick Own Page in Player's Web for the game to play on it.");
                }
            }

            return true;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            Log.LogError($"The game's web page could not be written into {Output}: {failed.Message}");
            return false;
        }
    }

    /// <summary>
    /// Copies every file under <paramref name="from"/> to its place under <paramref name="to"/>, but
    /// <paramref name="skip"/>; and says which it copied, by their paths under it.
    /// </summary>
    private static List<string> CopyFolder(string from, string to, string? skip)
    {
        var copied = new List<string>();
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
        {
            if (skip is not null && string.Equals(Path.GetFullPath(file), Path.GetFullPath(skip), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relative = file.Substring(from.TrimEnd('\\', '/').Length + 1);
            string into = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(into)!);
            File.Copy(file, into, overwrite: true);
            copied.Add(relative.Replace('\\', '/'));
        }

        return copied;
    }

    /// <summary>The scripts at the top of a web folder, by name: what a class's [JSImport] methods call.</summary>
    private static IEnumerable<string> TopScripts(string web) =>
        Directory.GetFiles(web, "*.js").Select(Path.GetFileNameWithoutExtension).OrderBy(name => name, StringComparer.Ordinal)!;

    /// <summary>A color written <c>#rrggbb</c> or <c>#rgb</c>; null for anything else.</summary>
    private static (byte R, byte G, byte B)? Color(string text)
    {
        string hex = text.Trim().TrimStart('#');
        if (hex.Length == 3)
        {
            hex = string.Concat(hex.Select(digit => new string(digit, 2)));
        }

        return hex.Length == 6 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)
            ? ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : null;
    }

    /// <summary>Whether text is read better on it dark: its relative luminance above the middle.</summary>
    private static bool Light((byte R, byte G, byte B) color)
    {
        static double Linear(byte channel)
        {
            double c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B)) > 0.4;
    }

    private static (byte R, byte G, byte B) Mixed((byte R, byte G, byte B) a, (byte R, byte G, byte B) b, double toward) =>
        ((byte)Math.Round(a.R + ((b.R - a.R) * toward)), (byte)Math.Round(a.G + ((b.G - a.G) * toward)), (byte)Math.Round(a.B + ((b.B - a.B) * toward)));

    private static string Hex((byte R, byte G, byte B) color) => $"#{color.R:x2}{color.G:x2}{color.B:x2}";

    /// <summary>The text between <paramref name="start"/>'s line and <paramref name="end"/>; empty where the marks are not there.</summary>
    private static string Between(string text, string start, string end)
    {
        int from = text.IndexOf(start, StringComparison.Ordinal);
        int to = text.IndexOf(end, StringComparison.Ordinal);
        if (from < 0 || to < from)
        {
            return "";
        }

        int line = text.IndexOf('\n', from);
        return line < 0 || line > to ? "" : text.Substring(line + 1, to - line - 1);
    }

    /// <summary>Names as a JSON array of strings.</summary>
    private static string Listed(IEnumerable<string> names) => "[" + string.Join(", ", names.Select(Quoted)) + "]";

    /// <summary>Text as a JSON string.</summary>
    private static string Quoted(string text)
    {
        var quoted = new StringBuilder("\"");
        foreach (char c in text)
        {
            quoted.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                < ' ' => $"\\u{(int)c:x4}",
                _ => c.ToString(),
            });
        }

        return quoted.Append('"').ToString();
    }

    /// <summary>Text as HTML holds it, in an element or a script's string alike: nothing in it read as markup.</summary>
    private static string Escaped(string text) => text
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("`", "&#96;");
}
