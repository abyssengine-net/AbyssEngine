using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The JSON files of other programs' that the editor keeps something in, in a game's folder: VS Code's
/// settings, an agent's servers. Merged, never overwritten: the editor's part changed, everything else
/// kept as it was.
/// </summary>
internal static class JsonFiles
{
    /// <summary>Where what is said of the files comes from in the log.</summary>
    private const string Source = "editor";

    private static readonly JsonDocumentOptions Read = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, IndentSize = 4 };

    /// <summary>
    /// Reads the file at <paramref name="path"/>, or none, lets <paramref name="fill"/> change it, and
    /// writes it where it changed anything. One that cannot be read, or holds comments that writing it
    /// again would lose, is left as it is, and the log says what to change in it by hand.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="name">What the log calls it, such as <c>.vscode/settings.json</c>.</param>
    /// <param name="fill">Changes the file's object, and says what it changed, one line each; nothing for nothing.</param>
    /// <returns>Whether the file holds what <paramref name="fill"/> wanted, written now or already.</returns>
    public static bool Merge(string path, string name, Func<JsonObject, List<string>> fill)
    {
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
                return false;
            }

            List<string> changed = fill(root);
            if (changed.Count == 0)
            {
                return true;
            }

            if (text is not null && HasComments(text))
            {
                Log.Write(LogSeverity.Info, Source, $"{name} has comments, which writing it again would lose, so it is left as it is: add {string.Join(", ", changed)} to it yourself");
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, root.ToJsonString(Written).ReplaceLineEndings("\n") + "\n");
            return true;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{name} could not be written: {refused.Message}");
            return false;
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
