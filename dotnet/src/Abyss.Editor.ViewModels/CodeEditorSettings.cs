using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a game's folder tells VS Code: that the engine's own files are JSON, what the engine adds to
/// CSS, and which extensions the game's code wants. Kept in <c>.vscode/settings.json</c>,
/// <c>.vscode/extensions.json</c> and <see cref="CssData"/>, and updated when the editor opens the
/// game.
/// </summary>
/// <remarks>
/// The settings and the extensions are merged, never overwritten: only what is missing is added, so a
/// file ending another setting already maps keeps its mapping, an extension listed as unwanted is not
/// suggested, and nothing else is touched; a file with nothing missing is not written. A file with
/// comments, which VS Code allows, is left alone even when something is missing, since rewriting it
/// would lose them; the log says what to add. <see cref="CssData"/> is the engine's own, written
/// again whenever it says something else.
/// </remarks>
public static class CodeEditorSettings
{
    /// <summary>The folder VS Code reads a workspace's settings from.</summary>
    public const string Folder = ".vscode";

    /// <summary>
    /// The file in <see cref="Folder"/> that tells VS Code's CSS support what the engine adds to CSS:
    /// <c>@sound</c> and the sound properties, described where the pointer rests on them, offered as
    /// they are typed, and not marked unknown. The settings' <c>css.customData</c> names it.
    /// </summary>
    public const string CssData = "abyss.css-data.json";

    /// <summary>What <c>css.customData</c> names <see cref="CssData"/> by: from the game's folder, as VS Code reads a workspace's paths.</summary>
    public const string CssDataSetting = Folder + "/" + CssData;

    /// <summary>The manual's section on a stylesheet's sounds, which each description links to.</summary>
    private static readonly Uri SoundsPage = new(AbyssSite.Default, "docs/manual/ui/style-sheets#sounds");

    /// <summary>The CSS properties the engine adds, each with what it does: what <see cref="CssData"/> describes.</summary>
    public static IReadOnlyList<(string Name, string Description)> CssProperties { get; } =
    [
        ("sound-enter", "The sound an element plays as it takes this rule's state or class, such as :hover, :active, :checked or .low. A name an @sound gives, a sound file by url(), or none."),
        ("sound-leave", "The sound an element plays as it loses this rule's state or class. A name an @sound gives, a sound file by url(), or none."),
        ("sound-change", "The sound an element plays as the player changes its value: a slider at each step, a dropdown's pick. A name an @sound gives, a sound file by url(), or none."),
        ("sound-submit", "The sound a text or number field plays as the player presses Enter in it. A name an @sound gives, a sound file by url(), or none."),
    ];

    /// <summary>The at-rules the engine adds, each with what it does: what <see cref="CssData"/> describes.</summary>
    public static IReadOnlyList<(string Name, string Description)> CssAtRules { get; } =
    [
        ("@sound", "Names a sound for the rules of this sheet, and of every document it styles: @sound tap { src: url(\"tap.ogg\"); volume: 0.5; bus: \"UI\"; }. With several src files, one is picked at random each time. volume is 0 to 1; bus names a bus of the mix, Master where none."),
    ];

    private const string Source = "editor";

    /// <summary>The endings of the engine's files that are JSON: scenes, prefabs, documents, clips, controllers, materials, data assets, string tables, localized assets and every file's settings beside it.</summary>
    public static IReadOnlyList<string> JsonEndings { get; } =
    [
        SceneFile.SceneExtension,
        SceneFile.PrefabExtension,
        UiDocumentFiles.Extension,
        AnimationClipFiles.Extension,
        ControllerFiles.Extension,
        MaterialFiles.Extension,
        DataAssetFile.Extension,
        StringTable.Extension,
        LocalizedAsset.Extension,
        AssetDatabase.Sidecar,
    ];

    /// <summary>The C# extension, which every game's scripts want.</summary>
    public const string CSharp = "ms-dotnettools.csharp";

    /// <summary>rust-analyzer, which a game with Rust of its own wants.</summary>
    public const string Rust = "rust-lang.rust-analyzer";

    private static readonly JsonDocumentOptions Read = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, IndentSize = 4 };

    /// <summary>As <see cref="Written"/>, its quotes and apostrophes as they are, so the CSS in a description reads as written.</summary>
    private static readonly JsonSerializerOptions WrittenPlainly = new()
    {
        WriteIndented = true,
        IndentSize = 4,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Brings the files in <paramref name="home"/> up to date, as the class's notes say; what cannot be written is said in the log.</summary>
    /// <param name="home">The game's folder.</param>
    public static void Write(string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);

        string folder = Path.Combine(home, Folder);
        Merge(Path.Combine(folder, "settings.json"), root => [.. Associate(root), .. UseCssData(root)]);
        Merge(Path.Combine(folder, "extensions.json"), root => Recommend(root, Directory.Exists(Path.Combine(home, "rust"))));
        WriteCssData(Path.Combine(folder, CssData));
    }

    /// <summary>Adds <see cref="CssDataSetting"/> to <c>css.customData</c> where it is not there; what it added. A setting that is no list is left as it is.</summary>
    internal static List<string> UseCssData(JsonObject root)
    {
        if (root["css.customData"] is null)
        {
            root["css.customData"] = new JsonArray();
        }

        if (root["css.customData"] is not JsonArray data
            || data.Any(each => each?.GetValueKind() == JsonValueKind.String && string.Equals(each.GetValue<string>(), CssDataSetting, StringComparison.OrdinalIgnoreCase)))
        {
            return [];
        }

        data.Add((JsonNode)JsonValue.Create(CssDataSetting));
        return [$"css.customData: {CssDataSetting}"];
    }

    /// <summary>
    /// What <see cref="CssData"/> holds: VS Code's custom data for CSS, version 1.1, describing
    /// <see cref="CssProperties"/> and <see cref="CssAtRules"/>, each linking to the manual.
    /// </summary>
    public static string CssDataText()
    {
        JsonArray Described(IEnumerable<(string Name, string Description)> each, bool none) => [.. each.Select(item =>
        {
            var described = new JsonObject
            {
                ["name"] = item.Name,
                ["description"] = item.Description,
            };
            if (none)
            {
                described["values"] = new JsonArray(new JsonObject { ["name"] = "none", ["description"] = "No sound." });
            }

            described["references"] = new JsonArray(new JsonObject { ["name"] = "Abyss Engine manual", ["url"] = SoundsPage.ToString() });
            return (JsonNode)described;
        })];

        var root = new JsonObject
        {
            ["version"] = 1.1,
            ["properties"] = Described(CssProperties, none: true),
            ["atDirectives"] = Described(CssAtRules, none: false),
        };
        return root.ToJsonString(WrittenPlainly).ReplaceLineEndings("\n") + "\n";
    }

    /// <summary>Writes <see cref="CssDataText"/> to <paramref name="path"/> where it holds something else, or nothing.</summary>
    private static void WriteCssData(string path)
    {
        string text = CssDataText();
        try
        {
            if (File.Exists(path) && File.ReadAllText(path) == text)
            {
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{Folder}/{CssData} could not be written: {refused.Message}");
        }
    }

    /// <summary>Adds each JSON ending <c>files.associations</c> does not map yet; what it added.</summary>
    internal static List<string> Associate(JsonObject root)
    {
        if (root["files.associations"] is not JsonObject associations)
        {
            associations = [];
            root["files.associations"] = associations;
        }

        List<string> added = [];
        foreach (string ending in JsonEndings)
        {
            string pattern = $"*{ending}";
            if (!associations.ContainsKey(pattern))
            {
                associations[pattern] = "json";
                added.Add(pattern);
            }
        }

        return added;
    }

    /// <summary>Adds each extension the game wants that is neither suggested nor unwanted yet; what it added.</summary>
    internal static List<string> Recommend(JsonObject root, bool rust)
    {
        if (root["recommendations"] is not JsonArray recommendations)
        {
            recommendations = [];
            root["recommendations"] = recommendations;
        }

        HashSet<string> named = new(StringComparer.OrdinalIgnoreCase);
        foreach (string list in (string[])["recommendations", "unwantedRecommendations"])
        {
            if (root[list] is JsonArray ids)
            {
                named.UnionWith(ids.Select(id => id?.GetValueKind() == JsonValueKind.String ? id.GetValue<string>() : null).OfType<string>());
            }
        }

        List<string> added = [];
        foreach (string id in rust ? [CSharp, Rust] : (string[])[CSharp])
        {
            if (named.Add(id))
            {
                recommendations.Add((JsonNode)JsonValue.Create(id));
                added.Add(id);
            }
        }

        return added;
    }

    /// <summary>Reads the file at <paramref name="path"/>, or none, lets <paramref name="fill"/> add to it, and writes it where it added anything.</summary>
    private static void Merge(string path, Func<JsonObject, List<string>> fill)
    {
        string name = $"{Folder}/{Path.GetFileName(path)}";
        try
        {
            string? text = File.Exists(path) ? File.ReadAllText(path) : null;
            JsonObject root;
            try
            {
                root = text is null ? [] : JsonNode.Parse(text, documentOptions: Read) as JsonObject ?? throw new JsonException("it holds no object");
            }
            catch (JsonException unread)
            {
                Log.Write(LogSeverity.Warning, Source, $"{name} is left as it is: it could not be read ({unread.Message})");
                return;
            }

            List<string> added = fill(root);
            if (added.Count == 0)
            {
                return;
            }

            if (text is not null && HasComments(text))
            {
                Log.Write(LogSeverity.Info, Source, $"{name} has comments, which writing it again would lose, so it is left as it is: add {string.Join(", ", added)} to it yourself");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, root.ToJsonString(Written).ReplaceLineEndings("\n") + "\n");
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{name} could not be written: {refused.Message}");
        }
    }

    /// <summary>Whether JSON text holds a comment, as VS Code's files may.</summary>
    private static bool HasComments(string text)
    {
        var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(text), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow, AllowTrailingCommas = true });
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.Comment)
            {
                return true;
            }
        }

        return false;
    }
}
