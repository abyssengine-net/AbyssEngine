using System.Text.Encodings.Web;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>What the engine's JSON files share: how they are written, and how one says which version of its kind it is.</summary>
internal static class JsonFiles
{
    /// <summary>Indented, with <c>\n</c> line ends, and characters past ASCII written as they are: how a settings file is written.</summary>
    internal static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Indented, with <c>\n</c> line ends, and characters past ASCII escaped: how a file with no text of a person's is written.</summary>
    internal static readonly JsonWriterOptions Escaped = new() { Indented = true, NewLine = "\n" };

    /// <summary>
    /// The version a file of <paramref name="what"/> says it is by <paramref name="marker"/>, one this build reads: from 1
    /// to <paramref name="current"/>.
    /// </summary>
    /// <exception cref="FormatException">It says no version, or one this build does not read.</exception>
    internal static int VersionOf(JsonElement root, string marker, string what, int current)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(marker, out JsonElement version)
            || !version.TryGetInt32(out int number))
        {
            throw new FormatException($"it does not say which version of {what} it is (\"{marker}\")");
        }

        if (number < 1 || number > current)
        {
            throw new FormatException($"it is version {number}, and this build reads up to {current}");
        }

        return number;
    }

    /// <summary>The string the object <paramref name="element"/>'s <paramref name="name"/> holds; null where it holds none, or something else.</summary>
    internal static string? StringOrNull(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>What <paramref name="write"/> writes with <paramref name="options"/>, as UTF-8.</summary>
    internal static byte[] Bytes(Action<Utf8JsonWriter> write, JsonWriterOptions options = default)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            write(writer);
        }

        return stream.ToArray();
    }

    /// <summary>What <paramref name="write"/> writes with <paramref name="options"/>, as text.</summary>
    internal static string Text(Action<Utf8JsonWriter> write, JsonWriterOptions options = default) =>
        System.Text.Encoding.UTF8.GetString(Bytes(write, options));

    /// <summary>What <paramref name="write"/> writes with <paramref name="options"/>, as a file's text: its last line ended.</summary>
    internal static string FileText(Action<Utf8JsonWriter> write, JsonWriterOptions options = default) => Text(write, options) + "\n";
}
