using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a game's folder tells VS Code: that the engine's own files are JSON, and which extensions
/// the game's code wants — <c>.vscode/settings.json</c> and <c>.vscode/extensions.json</c>, kept in
/// step as the editor opens the game.
/// </summary>
/// <remarks>
/// <para>
/// <b>Merged, never overwritten.</b> Only what is missing is added: an ending another setting already
/// maps keeps its mapping, an extension someone listed as unwanted is not suggested, and nothing else
/// in either file is touched. A file with nothing missing is not written at all.
/// </para>
/// <para>
/// <b>A file with comments is left as it is</b> where something is missing, as VS Code allows them and
/// writing the file again would lose them; the log says what to add.
/// </para>
/// </remarks>
public static class CodeEditorSettings
{
    /// <summary>The folder VS Code reads a workspace's settings from.</summary>
    public const string Folder = ".vscode";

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

    /// <summary>Brings both files in <paramref name="home"/> up to date, as the class's notes say; what cannot be written is said in the log.</summary>
    /// <param name="home">The game's folder.</param>
    public static void Write(string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);

        string folder = Path.Combine(home, Folder);
        Merge(Path.Combine(folder, "settings.json"), Associate);
        Merge(Path.Combine(folder, "extensions.json"), root => Recommend(root, Directory.Exists(Path.Combine(home, "rust"))));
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
