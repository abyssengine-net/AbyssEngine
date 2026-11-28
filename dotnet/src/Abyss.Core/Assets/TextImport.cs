using System.Text.Json;

namespace Abyss.Core;

/// <summary>What a text file is imported as: nothing a game reads, or the license of what it is beside.</summary>
public enum TextImportAs
{
    /// <summary>Nothing: a note the project keeps, which a build leaves out.</summary>
    None,

    /// <summary>A license, whose text a build writes into the notices beside the game.</summary>
    License,
}

/// <summary>
/// How a text file - a <c>.txt</c> or a <c>.md</c> - is imported, as its inspector's Import As says:
/// as nothing, which every one is until somebody says otherwise, or as a license, whose text every
/// build of the game writes into the third-party notices beside it, under what it covers.
/// </summary>
/// <remarks>
/// Kept in the file's sidecar, in its <c>import</c> block: <c>"importAs": "License"</c>, and, each only
/// where typed, <c>"covers": "Bytesized"</c>, <c>"licenseName": "OFL-1.1"</c> and
/// <c>"licenseUrl": "https://..."</c>. A file imported as nothing says none of it.
/// </remarks>
/// <param name="As">What it is imported as.</param>
/// <param name="Covers">What the license covers, as the notices list it; empty for the folder it is in.</param>
/// <param name="License">The license's name, an SPDX name or its own: <c>OFL-1.1</c>; empty for none.</param>
/// <param name="Url">Where what it covers comes from; empty for nowhere.</param>
public sealed record TextImport(TextImportAs As, string Covers, string License, string Url)
{
    /// <summary>What a text file nobody configured is: nothing.</summary>
    public static TextImport Default { get; } = new(TextImportAs.None, string.Empty, string.Empty, string.Empty);

    /// <summary>Whether it says nothing a file nobody configured does not: what it covers, its name and its address are a license's.</summary>
    public bool SaysNothing => As == TextImportAs.None;

    /// <summary>Whether a build writes its text into the notices.</summary>
    public bool IsLicense => As == TextImportAs.License;

    /// <summary>The extensions of the files imported as text, lower case with their dot.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".txt", ".md"];

    /// <summary>Whether a path is a text file's, by its extension.</summary>
    public static bool IsText(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What the license covers, as the notices list it: what was typed, or the name of the folder the
    /// file is in - <c>Bytesized</c> for <c>fonts/Bytesized/OFL.txt</c> - or, for one in no folder, its
    /// own name without its extension.
    /// </summary>
    /// <param name="path">The file, by its path under the asset root.</param>
    public string CoversFor(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (Covers.Trim() is { Length: > 0 } typed)
        {
            return typed;
        }

        string folder = Path.GetFileName(Path.GetDirectoryName(path.Replace("://", "/", StringComparison.Ordinal)) ?? string.Empty);
        return folder.Length > 0 ? folder : Path.GetFileNameWithoutExtension(path);
    }

    /// <summary>Writes what it says into a sidecar's import block: nothing for a file imported as nothing.</summary>
    internal void Write(Utf8JsonWriter writer)
    {
        if (SaysNothing)
        {
            return;
        }

        writer.WriteString("importAs", As.ToString());
        Say(writer, "covers", Covers);
        Say(writer, "licenseName", License);
        Say(writer, "licenseUrl", Url);
    }

    /// <summary>
    /// What a sidecar's import block says of a text file; <see cref="Default"/> where it says nothing
    /// of one, and where what it is imported as cannot be read, said in the notes.
    /// </summary>
    internal static TextImport Read(JsonElement root, string relative, List<string> notes)
    {
        if (!root.TryGetProperty("import", out JsonElement import)
            || import.ValueKind != JsonValueKind.Object
            || !import.TryGetProperty("importAs", out JsonElement value))
        {
            return Default;
        }

        if (value.ValueKind != JsonValueKind.String
            || !Enum.TryParse(value.GetString(), ignoreCase: false, out TextImportAs read)
            || !Enum.IsDefined(read)
            || int.TryParse(value.GetString(), out _))
        {
            notes.Add($"'{relative}' asks to be imported as {value.GetRawText()}, which is not None or License");
            return Default;
        }

        return read == TextImportAs.None
            ? Default
            : new TextImport(read, Words(import, "covers"), Words(import, "licenseName"), Words(import, "licenseUrl"));
    }

    private static void Say(Utf8JsonWriter writer, string key, string value)
    {
        if (value.Trim() is { Length: > 0 } said)
        {
            writer.WriteString(key, said);
        }
    }

    private static string Words(JsonElement import, string key) =>
        import.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : string.Empty;
}
