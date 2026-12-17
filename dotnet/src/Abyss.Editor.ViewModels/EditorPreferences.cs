using System.Text.Json;
using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a person sets of the editor itself, whatever project it opens - Edit > Preferences - kept in
/// a file of theirs, <see cref="DefaultFile"/>: where the package registry is, whether a package nobody it trusts
/// signed is added without asking, where screenshots and videos go, when the open scene is backed up, and what a
/// new script holds.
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
                AllowUnsignedPackages = read.RootElement.TryGetProperty("allowUnsignedPackages", out JsonElement unsigned) && unsigned.ValueKind == JsonValueKind.True;
                ScreenshotsFolder = read.RootElement.TryGetProperty("screenshots", out JsonElement screenshots) && screenshots.ValueKind == JsonValueKind.String && screenshots.GetString() is { Length: > 0 } shots ? shots : null;
                VideosFolder = read.RootElement.TryGetProperty("videos", out JsonElement videos) && videos.ValueKind == JsonValueKind.String && videos.GetString() is { Length: > 0 } kept ? kept : null;
                Backups = read.RootElement.TryGetProperty("sceneBackups", out JsonElement backups) && backups.ValueKind == JsonValueKind.String && BackupsNamed(backups.GetString()) is { } mode ? mode : DefaultBackups;
                NewScripts = read.RootElement.TryGetProperty("newScripts", out JsonElement scripts) && scripts.ValueKind == JsonValueKind.String && ScriptsNamed(scripts.GetString()) is { } kind ? kind : DefaultNewScripts;
                PreviewShape = read.RootElement.TryGetProperty("previewShape", out JsonElement shape) && shape.ValueKind == JsonValueKind.String && Named<PreviewShape>(shape.GetString()) is { } named ? named : DefaultPreviewShape;
            }
        }
        catch (Exception unread) when (unread is JsonException or IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, "editor", $"the editor's preferences at {File} cannot be read, so it starts from none: {unread.Message}");
        }
    }

    /// <summary>Where a person's own are kept: <c>%LOCALAPPDATA%\AbyssEngine\editor.json</c>, <c>~/.local/share/AbyssEngine/editor.json</c>.</summary>
    public static string DefaultFile { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "editor.json");

    /// <summary>
    /// Where the editor keeps its windows' layout, beside <see cref="DefaultFile"/>: never in the
    /// editor's own folder, which a Mac's app seals (<see cref="EditorBundle"/>).
    /// </summary>
    public static string LayoutFile { get; } = Path.Combine(Path.GetDirectoryName(DefaultFile)!, "layout.ini");

    /// <summary>The file they are kept in, whole.</summary>
    public string File { get; }

    /// <summary>The folder the package registry is in, as chosen; null for <see cref="PackageRegistry.DefaultFolder"/>.</summary>
    public string? RegistryFolder { get; private set; }

    /// <summary>The folder the package registry is in: the one chosen, or the default.</summary>
    public string Registry => RegistryFolder ?? PackageRegistry.DefaultFolder;

    /// <summary>Says where the package registry is from now on - a folder a team shares, say - or, for null, the default; written at once.</summary>
    /// <exception cref="IOException">The preferences could not be written.</exception>
    public void SetRegistryFolder(string? folder)
    {
        RegistryFolder = folder is { Length: > 0 } chosen ? Path.GetFullPath(chosen) : null;
        Write();
    }

    /// <summary>
    /// Whether a package's file no key the editor trusts signed is added to the registry without asking, and its
    /// Signature in the Package Manager is no warning.
    /// </summary>
    public bool AllowUnsignedPackages { get; private set; }

    /// <summary>Says whether a package's file no trusted key signed is added without asking from now on; written at once.</summary>
    /// <exception cref="IOException">The preferences could not be written.</exception>
    public void SetAllowUnsignedPackages(bool allow)
    {
        AllowUnsignedPackages = allow;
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

    /// <summary>When the open scene is backed up unless a person says otherwise: every ten minutes and at Play.</summary>
    public const SceneBackupMode DefaultBackups = SceneBackupMode.EveryTenMinutesAndAtPlay;

    /// <summary>When the open scene's unsaved changes are backed up; see <see cref="SceneBackups"/>.</summary>
    public SceneBackupMode Backups { get; private set; } = DefaultBackups;

    /// <summary>Says when the open scene is backed up from now on; written at once.</summary>
    /// <exception cref="IOException">The preferences could not be written.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is none of <see cref="SceneBackupMode"/>.</exception>
    public void SetBackups(SceneBackupMode mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "not a way of backing scenes up");
        }

        Backups = mode;
        Write();
    }

    /// <summary>What a new script holds unless a person says otherwise: a component, a system and a plugin.</summary>
    public const NewScriptKind DefaultNewScripts = NewScriptKind.ComponentSystemAndPlugin;

    /// <summary>What the Project panel's C# Script holds.</summary>
    public NewScriptKind NewScripts { get; private set; } = DefaultNewScripts;

    /// <summary>Says what a new script holds from now on; written at once.</summary>
    /// <exception cref="IOException">The preferences could not be written.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is none of <see cref="NewScriptKind"/>.</exception>
    public void SetNewScripts(NewScriptKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a kind of script");
        }

        NewScripts = kind;
        Write();
    }

    /// <summary>What a material's preview shows it on unless a person says otherwise: a sphere.</summary>
    public const PreviewShape DefaultPreviewShape = PreviewShape.Sphere;

    /// <summary>What a material's preview in the Inspector shows it on.</summary>
    public PreviewShape PreviewShape { get; private set; } = DefaultPreviewShape;

    /// <summary>Says what a material's preview shows it on from now on; written at once.</summary>
    /// <exception cref="IOException">The preferences could not be written.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shape"/> is none of <see cref="ViewModels.PreviewShape"/>.</exception>
    public void SetPreviewShape(PreviewShape shape)
    {
        if (!Enum.IsDefined(shape))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "not a shape a material is shown on");
        }

        PreviewShape = shape;
        Write();
    }

    /// <summary>What a file's word for a choice means; null for a word it does not know.</summary>
    private static T? Named<T>(string? word)
        where T : struct, Enum =>
        Enum.GetValues<T>().Where(choice => Word(choice) == word).Select(choice => (T?)choice).FirstOrDefault();

    /// <summary>What a file's word for what a new script holds means; null for a word it does not know.</summary>
    private static NewScriptKind? ScriptsNamed(string? word) =>
        Enum.GetValues<NewScriptKind>().Where(kind => Word(kind) == word).Select(kind => (NewScriptKind?)kind).FirstOrDefault();

    /// <summary>What a file says for a choice: its name in camel case, <c>emptyClass</c>.</summary>
    private static string Word<T>(T choice)
        where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(choice.ToString());

    /// <summary>What a file's word for when scenes are backed up means; null for a word it does not know.</summary>
    private static SceneBackupMode? BackupsNamed(string? word) =>
        Enum.GetValues<SceneBackupMode>().Where(mode => BackupsWord(mode) == word).Select(mode => (SceneBackupMode?)mode).FirstOrDefault();

    /// <summary>What a file says for <paramref name="mode"/>: its name in camel case, <c>everyTenMinutes</c>.</summary>
    private static string BackupsWord(SceneBackupMode mode) => JsonNamingPolicy.CamelCase.ConvertName(mode.ToString());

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

        if (AllowUnsignedPackages)
        {
            writer.WriteBoolean("allowUnsignedPackages", true);
        }

        if (ScreenshotsFolder is { } shots)
        {
            writer.WriteString("screenshots", shots);
        }

        if (VideosFolder is { } videos)
        {
            writer.WriteString("videos", videos);
        }

        if (Backups != DefaultBackups)
        {
            writer.WriteString("sceneBackups", BackupsWord(Backups));
        }

        if (NewScripts != DefaultNewScripts)
        {
            writer.WriteString("newScripts", Word(NewScripts));
        }

        if (PreviewShape != DefaultPreviewShape)
        {
            writer.WriteString("previewShape", Word(PreviewShape));
        }

        writer.WriteEndObject();
    }
}
