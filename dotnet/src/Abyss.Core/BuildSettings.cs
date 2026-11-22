using System.Text.Json;

namespace Abyss.Core;

/// <summary>A scene in a build: the file, by its path under the assets and its identity, and whether it goes in.</summary>
/// <param name="Path">The scene, as its path under the assets: <c>scenes/orbit.scene</c>.</param>
/// <param name="Guid">Its identity, which finds it where it has been moved; <see cref="AssetGuid.None"/> for none.</param>
/// <param name="Enabled">Whether it is in the build; one unticked stays in the list and out of the game.</param>
public sealed record BuildScene(string Path, AssetGuid Guid, bool Enabled = true)
{
    /// <summary>The scene's key, which finds it by its identity wherever it is now, then by its path: what the player opens first.</summary>
    public SceneAddress Key => new(Path, Guid.Known ? Guid.ToString() : null);
}

/// <summary>
/// What a build makes of a game: what it is called, the window it opens, and the scenes in it, the
/// first of which it opens — <c>settings/build.json</c> in the game's folder, beside its assets.
/// </summary>
/// <remarks>
/// <para>
/// <b>Beside the assets, not among them:</b> the Project panel does not list it and nothing loads it as
/// an asset. A build copies it into the game's pack, where the player reads it first.
/// </para>
/// <para>
/// <b>Each scene by identity as well as path</b>, so a scene moved or renamed stays in the build.
/// </para>
/// <para>
/// Written and read by hand, as a scene file is: reflection does not survive ahead-of-time compilation,
/// and the format outlives the class.
/// </para>
/// </remarks>
public sealed class BuildSettings
{
    /// <summary>The folder beside the assets a game keeps its settings in.</summary>
    public const string FolderName = "settings";

    /// <summary>The file, under <see cref="FolderName"/>.</summary>
    public const string FileName = "build.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/build.json</c>.</summary>
    public const string PathName = FolderName + "/" + FileName;

    /// <summary>The version this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The width a window opens at when nothing says otherwise.</summary>
    public const int DefaultWidth = 1280;

    /// <summary>The height a window opens at when nothing says otherwise.</summary>
    public const int DefaultHeight = 720;

    /// <summary>What the game is called: its window's title; empty for its assembly's name.</summary>
    public string Product { get; set; } = string.Empty;

    /// <summary>How wide its window opens, in logical pixels.</summary>
    public int Width { get; set; } = DefaultWidth;

    /// <summary>How tall its window opens, in logical pixels.</summary>
    public int Height { get; set; } = DefaultHeight;

    /// <summary>
    /// Whether a build for Android makes an App Bundle, <c>.aab</c>, the file Google Play takes and
    /// makes each phone's app from, rather than an APK a phone installs. Build And Run always makes an
    /// APK, to install.
    /// </summary>
    public bool AndroidAppBundle { get; set; }

    /// <summary>The Google Play track an upload goes to unless a game says: internal testing.</summary>
    public const string DefaultAndroidTrack = "internal";

    /// <summary>
    /// The Google Play tracks an upload may go to, as Google Play's API names them: <c>internal</c> (internal
    /// testing), <c>alpha</c> (closed testing), <c>beta</c> (open testing) and <c>production</c>.
    /// </summary>
    public static IReadOnlyList<string> AndroidTracks { get; } = [DefaultAndroidTrack, "alpha", "beta", "production"];

    /// <summary>
    /// Whether an App Bundle is uploaded to Google Play once it is made, to <see cref="AndroidTrack"/>, with Player's
    /// Google Play key; only with <see cref="AndroidAppBundle"/>.
    /// </summary>
    public bool AndroidUpload { get; set; }

    /// <summary>The Google Play track an upload goes to, one of <see cref="AndroidTracks"/>.</summary>
    public string AndroidTrack { get; set; } = DefaultAndroidTrack;

    /// <summary>
    /// Whether a build for iOS is for an iPhone or an iPad, signed for the developer's team, rather
    /// than for the Simulator on this Mac, which needs no team; the Simulator unless a game says.
    /// </summary>
    public bool IOSDevice { get; set; }

    /// <summary>
    /// Whether a build for iOS makes an <c>.ipa</c> for App Store Connect, signed for the App Store
    /// with the team's Apple Distribution certificate, rather than an app to install. Build And Run
    /// always makes an app, for the Simulator or the device as <see cref="IOSDevice"/> says.
    /// </summary>
    public bool IOSAppStore { get; set; }

    /// <summary>
    /// Whether a build for App Store Connect is sent there once it is made, with the Apple Account
    /// signed in to Xcode, rather than left as an <c>.ipa</c> to send; only with <see cref="IOSAppStore"/>.
    /// </summary>
    public bool IOSUpload { get; set; }

    /// <summary>The scenes in the build, in its order: the first ticked is the one the game opens.</summary>
    public List<BuildScene> Scenes { get; } = [];

    /// <summary>The scene a built game opens: the first one ticked; null for none.</summary>
    public BuildScene? FirstScene => Scenes.Find(scene => scene.Enabled);

    /// <summary>Where a game keeps its settings: <c>settings/build.json</c> in its folder.</summary>
    /// <param name="game">The game's folder, the one its assets are in.</param>
    public static string FileIn(string game) => System.IO.Path.Combine(game, FolderName, FileName);

    /// <summary>A game's settings, from its folder; for a game with none, a build of nothing.</summary>
    /// <param name="game">The game's folder, the one its assets are in.</param>
    /// <exception cref="FormatException">The file is not settings this build reads.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static BuildSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new BuildSettings();
    }

    /// <summary>Settings from their text.</summary>
    /// <exception cref="FormatException">It is not settings this build reads, saying why.</exception>
    public static BuildSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssBuild", out JsonElement version)
                || version.ValueKind != JsonValueKind.Number)
            {
                throw new FormatException("it does not say which version of a build's settings it is (\"abyssBuild\")");
            }

            if (!version.TryGetInt32(out int number) || number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {version.GetRawText()}, and this build reads up to {CurrentVersion}");
            }

            var settings = new BuildSettings();
            if (root.TryGetProperty("product", out JsonElement product))
            {
                settings.Product = product.GetString() ?? string.Empty;
            }

            if (root.TryGetProperty("window", out JsonElement window))
            {
                settings.Width = Size(window, "width", DefaultWidth);
                settings.Height = Size(window, "height", DefaultHeight);
            }

            if (root.TryGetProperty("android", out JsonElement android))
            {
                settings.AndroidAppBundle = android.TryGetProperty("appBundle", out JsonElement bundle) && bundle.ValueKind == JsonValueKind.True;
                settings.AndroidUpload = android.TryGetProperty("upload", out JsonElement upload) && upload.ValueKind == JsonValueKind.True;

                // A track Google Play does not name is internal testing, the one no player sees.
                string? track = JsonFiles.StringOrNull(android, "track");
                settings.AndroidTrack = track is not null && AndroidTracks.Contains(track) ? track : DefaultAndroidTrack;
            }

            if (root.TryGetProperty("ios", out JsonElement ios))
            {
                settings.IOSDevice = ios.TryGetProperty("device", out JsonElement device) && device.ValueKind == JsonValueKind.True;
                settings.IOSAppStore = ios.TryGetProperty("appStore", out JsonElement store) && store.ValueKind == JsonValueKind.True;
                settings.IOSUpload = ios.TryGetProperty("upload", out JsonElement upload) && upload.ValueKind == JsonValueKind.True;
            }

            if (root.TryGetProperty("scenes", out JsonElement scenes))
            {
                foreach (JsonElement scene in scenes.EnumerateArray())
                {
                    string path = scene.TryGetProperty("path", out JsonElement named) ? named.GetString() ?? string.Empty : string.Empty;
                    if (path.Length == 0)
                    {
                        throw new FormatException("a scene in it names no path");
                    }

                    AssetGuid guid = scene.TryGetProperty("guid", out JsonElement id) ? AssetGuid.Parse(id.GetString()) : AssetGuid.None;
                    bool enabled = !scene.TryGetProperty("enabled", out JsonElement ticked) || ticked.GetBoolean();
                    settings.Scenes.Add(new BuildScene(path, guid, enabled));
                }
            }

            return settings;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new FormatException($"it is not a build's settings: {refused.Message}", refused);
        }
    }

    /// <summary>The settings as their file holds them: only what differs from what a build assumes, and every scene.</summary>
    public string ToJson()
    {
        return JsonFiles.FileText(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssBuild", CurrentVersion);
            if (Product.Length > 0)
            {
                writer.WriteString("product", Product);
            }

            if (Width != DefaultWidth || Height != DefaultHeight)
            {
                writer.WriteStartObject("window");
                writer.WriteNumber("width", Width);
                writer.WriteNumber("height", Height);
                writer.WriteEndObject();
            }

            if (AndroidAppBundle || AndroidUpload || AndroidTrack != DefaultAndroidTrack)
            {
                writer.WriteStartObject("android");
                if (AndroidAppBundle)
                {
                    writer.WriteBoolean("appBundle", true);
                }

                if (AndroidUpload)
                {
                    writer.WriteBoolean("upload", true);
                }

                if (AndroidTrack != DefaultAndroidTrack)
                {
                    writer.WriteString("track", AndroidTrack);
                }

                writer.WriteEndObject();
            }

            if (IOSDevice || IOSAppStore || IOSUpload)
            {
                writer.WriteStartObject("ios");
                if (IOSDevice)
                {
                    writer.WriteBoolean("device", true);
                }

                if (IOSAppStore)
                {
                    writer.WriteBoolean("appStore", true);
                }

                if (IOSUpload)
                {
                    writer.WriteBoolean("upload", true);
                }

                writer.WriteEndObject();
            }

            writer.WriteStartArray("scenes");
            foreach (BuildScene scene in Scenes)
            {
                writer.WriteStartObject();
                writer.WriteString("path", scene.Path);
                if (scene.Guid.Known)
                {
                    writer.WriteString("guid", scene.Guid.ToString());
                }

                if (!scene.Enabled)
                {
                    writer.WriteBoolean("enabled", false);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }, JsonFiles.Options);
    }

    /// <summary>Writes the settings into a game's folder, making its settings folder if it has none.</summary>
    /// <param name="game">The game's folder, the one its assets are in.</param>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>
    /// The settings with each scene named by the path it is at now — found by its identity where it
    /// was moved — as a build packs them; one that is nowhere keeps the path it had.
    /// </summary>
    /// <param name="database">The game's assets.</param>
    public BuildSettings Resolved(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        var resolved = new BuildSettings { Product = Product, Width = Width, Height = Height, AndroidAppBundle = AndroidAppBundle, AndroidUpload = AndroidUpload, AndroidTrack = AndroidTrack, IOSDevice = IOSDevice, IOSAppStore = IOSAppStore, IOSUpload = IOSUpload };
        foreach (BuildScene scene in Scenes)
        {
            string path = database.Resolve(scene.Guid, scene.Path) ?? scene.Path;
            resolved.Scenes.Add(scene with { Path = path, Guid = scene.Guid.Known ? scene.Guid : database.IdOf(path) });
        }

        return resolved;
    }

    private static int Size(JsonElement window, string name, int fallback) =>
        window.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int size) && size > 0 ? size : fallback;
}
