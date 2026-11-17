using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a person sets of the editor itself, whatever project it opens — Edit ▸ Preferences — kept in
/// a file of theirs, <see cref="DefaultFile"/>: where the package registry is, and where screenshots and videos go.
/// </summary>
/// <remarks>Read as it is made, and written each time something is set; a file that cannot be read is as one that says nothing.</remarks>
public sealed class EditorPreferences
{
    private const int Version = 1;

    /// <summary>The preferences at <paramref name="file"/>, read where it is there.</summary>
    public EditorPreferences(string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        File = Path.GetFullPath(file);
        try
        {
            if (System.IO.File.Exists(File))
            {
                using JsonDocument read = JsonDocument.Parse(System.IO.File.ReadAllBytes(File));
                RegistryFolder = read.RootElement.TryGetProperty("registry", out JsonElement registry) && registry.ValueKind == JsonValueKind.String && registry.GetString() is { Length: > 0 } folder ? folder : null;
                ScreenshotsFolder = read.RootElement.TryGetProperty("screenshots", out JsonElement screenshots) && screenshots.ValueKind == JsonValueKind.String && screenshots.GetString() is { Length: > 0 } shots ? shots : null;
                VideosFolder = read.RootElement.TryGetProperty("videos", out JsonElement videos) && videos.ValueKind == JsonValueKind.String && videos.GetString() is { Length: > 0 } kept ? kept : null;
            }
        }
        catch (Exception unread) when (unread is JsonException or IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, "editor", $"the editor's preferences at {File} cannot be read, so it starts from none: {unread.Message}");
        }
    }

    /// <summary>Where a person's own are kept: <c>%LOCALAPPDATA%\AbyssEngine\editor.json</c>, <c>~/.local/share/AbyssEngine/editor.json</c>.</summary>
    public static string DefaultFile { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "editor.json");

    /// <summary>The file they are kept in, whole.</summary>
    public string File { get; }

    /// <summary>The folder the package registry is in, as chosen; null for <see cref="PackageRegistry.DefaultFolder"/>.</summary>
    public string? RegistryFolder { get; private set; }

    /// <summary>The folder the package registry is in: the one chosen, or the default.</summary>
    public string Registry => RegistryFolder ?? PackageRegistry.DefaultFolder;

    /// <summary>Says where the package registry is from now on — a folder a team shares, say — or, for null, the default; written at once.</summary>
    /// <exception cref="IOException">The preferences could not be written.</exception>
    public void SetRegistryFolder(string? folder)
    {
        RegistryFolder = folder is { Length: > 0 } chosen ? Path.GetFullPath(chosen) : null;
        Write();
    }

    /// <summary>The folder screenshots go in, as chosen; null for <see cref="ScreenshotViewModel.DefaultRoot"/>.</summary>
    public string? ScreenshotsFolder { get; private set; }

    /// <summary>The folder screenshots go in, a folder for each game made in it: the one chosen, or <c>Pictures/AbyssEngine</c>.</summary>
    public string Screenshots => ScreenshotsFolder ?? ScreenshotViewModel.DefaultRoot;

    /// <summary>Says where screenshots go from now on or, for null, back in <c>Pictures/AbyssEngine</c>; written at once.</summary>
    /// <exception cref="IOException">The preferences could not be written.</exception>
    public void SetScreenshotsFolder(string? folder)
    {
        ScreenshotsFolder = folder is { Length: > 0 } chosen ? Path.GetFullPath(chosen) : null;
        Write();
    }

    /// <summary>The folder videos go in, as chosen; null for <see cref="VideoViewModel.DefaultRoot"/>.</summary>
    public string? VideosFolder { get; private set; }

    /// <summary>The folder videos go in, a folder for each game made in it: the one chosen, or <c>Videos/AbyssEngine</c>.</summary>
    public string Videos => VideosFolder ?? VideoViewModel.DefaultRoot;

    /// <summary>Says where videos go from now on or, for null, back in <c>Videos/AbyssEngine</c>; written at once.</summary>
    /// <exception cref="IOException">The preferences could not be written.</exception>
    public void SetVideosFolder(string? folder)
    {
        VideosFolder = folder is { Length: > 0 } chosen ? Path.GetFullPath(chosen) : null;
        Write();
    }

    private void Write()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        using var stream = new FileStream(File, FileMode.Create, FileAccess.Write);
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        writer.WriteStartObject();
        writer.WriteNumber("abyssEditor", Version);
        if (RegistryFolder is { } folder)
        {
            writer.WriteString("registry", folder);
        }

        if (ScreenshotsFolder is { } shots)
        {
            writer.WriteString("screenshots", shots);
        }

        if (VideosFolder is { } videos)
        {
            writer.WriteString("videos", videos);
        }

        writer.WriteEndObject();
    }
}
