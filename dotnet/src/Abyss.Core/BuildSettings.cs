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
/// What a build makes of a game: its scenes, the first of which it opens, and the ways it is built
/// (<see cref="BuildProfile"/>), in <c>settings/build.json</c> in the game's folder beside its assets. The game's name
/// and window are Player's (<see cref="PlayerSettings"/>).
/// </summary>
/// <remarks>
/// It sits beside the assets, not among them: the Project panel does not list it and nothing loads it
/// as an asset; a build copies it into the game's pack, where the player reads it first, as the profile
/// built makes it (<see cref="For"/>): its scenes, and which profile it is. Each scene is stored by
/// identity as well as path, so a moved or renamed scene stays in the build. It is read and written by
/// hand, like a scene file, since reflection does not survive ahead-of-time compilation and the format
/// outlives the class.
/// </remarks>
public sealed class BuildSettings
{
    /// <summary>The folder beside the assets a game keeps its settings in.</summary>
    public const string FolderName = "settings";

    /// <summary>The file, under <see cref="FolderName"/>.</summary>
    public const string FileName = "build.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/build.json</c>.</summary>
    public const string PathName = FolderName + "/" + FileName;

    /// <summary>The version this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The Google Play track an upload goes to unless a game says: internal testing.</summary>
    public const string DefaultAndroidTrack = "internal";

    /// <summary>
    /// The Google Play tracks an upload may go to, as Google Play's API names them: <c>internal</c> (internal
    /// testing), <c>alpha</c> (closed testing), <c>beta</c> (open testing) and <c>production</c>.
    /// </summary>
    public static IReadOnlyList<string> AndroidTracks { get; } = [DefaultAndroidTrack, "alpha", "beta", "production"];

    /// <summary>
    /// The ways the game is built, as Build Settings lists them; null where the game has never changed
    /// them, and the editor lists one for each platform it knows, so a platform it comes to know later
    /// reaches the game too. Written once they change.
    /// </summary>
    public List<BuildProfile>? Profiles { get; set; }

    /// <summary>The scenes in the build, in its order: the first ticked is the one the game opens. A profile can have its own (<see cref="BuildProfile.Scenes"/>).</summary>
    public List<BuildScene> Scenes { get; } = [];

    /// <summary>The scene a built game opens: the first one ticked; null for none.</summary>
    public BuildScene? FirstScene => Scenes.Find(scene => scene.Enabled);

    /// <summary>
    /// The profile a pack's settings were made for, by its id, which a built game reads as its own
    /// (<see cref="GameApplication.Profile"/>); null in a game's folder, where every profile is.
    /// </summary>
    public string? PackedFor { get; set; }

    /// <summary>
    /// The online project a pack's game is linked to, which a built game hosts through the engine's relay as, and lists
    /// its lobbies under; null in a game's folder, whose <c>settings/project.json</c> says it.
    /// </summary>
    public Guid? OnlineProject { get; set; }

    /// <summary>The scenes a build of <paramref name="profile"/> holds, in its order: its own, or the game's; the game's for none.</summary>
    public IReadOnlyList<BuildScene> ScenesOf(BuildProfile? profile) => profile?.Scenes ?? Scenes;

    /// <summary>The scene a build of <paramref name="profile"/> opens: the first of its scenes ticked; null for none.</summary>
    public BuildScene? FirstSceneOf(BuildProfile? profile) => ScenesOf(profile).FirstOrDefault(scene => scene.Enabled);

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

            if (!version.TryGetInt32(out int number) || number != CurrentVersion)
            {
                throw new FormatException($"it is version {version.GetRawText()}, and this build reads version {CurrentVersion} alone");
            }

            var settings = new BuildSettings
            {
                PackedFor = JsonFiles.StringOrNull(root, "packedFor"),
                OnlineProject = Guid.TryParse(JsonFiles.StringOrNull(root, "onlineProject"), out Guid online) ? online : null,
            };
            if (root.TryGetProperty("profiles", out JsonElement profiles))
            {
                settings.Profiles = [];
                foreach (JsonElement entry in profiles.EnumerateArray())
                {
                    BuildProfile profile = BuildProfile.Parse(entry);
                    if (settings.Profiles.Exists(each => each.Id == profile.Id))
                    {
                        throw new FormatException($"two profiles in it have the id '{profile.Id}'");
                    }

                    settings.Profiles.Add(profile);
                }
            }

            if (root.TryGetProperty("scenes", out JsonElement scenes))
            {
                settings.Scenes.AddRange(ScenesFrom(scenes));
            }

            return settings;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new FormatException($"it is not a build's settings: {refused.Message}", refused);
        }
    }

    /// <summary>The settings as their file holds them: the profiles once they changed, and every scene.</summary>
    public string ToJson()
    {
        return JsonFiles.FileText(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssBuild", CurrentVersion);
            if (PackedFor is not null)
            {
                writer.WriteString("packedFor", PackedFor);
            }

            if (OnlineProject is { } online)
            {
                writer.WriteString("onlineProject", online.ToString("D"));
            }

            if (Profiles is not null)
            {
                writer.WriteStartArray("profiles");
                foreach (BuildProfile profile in Profiles)
                {
                    profile.Write(writer);
                }

                writer.WriteEndArray();
            }

            WriteScenes(writer, Scenes);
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
    /// The settings a build of <paramref name="profile"/> packs, which its game reads: its scenes, and its id
    /// (<see cref="PackedFor"/>); no profiles, as the game is one of them. The game's scenes for none.
    /// </summary>
    public BuildSettings For(BuildProfile? profile)
    {
        var packed = new BuildSettings { PackedFor = profile?.Id };
        packed.Scenes.AddRange(ScenesOf(profile));
        return packed;
    }

    /// <summary>
    /// The settings with each scene named by the path it is at now - found by its identity where it
    /// was moved - as a build packs them; one that is nowhere keeps the path it had. The profiles are the
    /// same ones, their own scenes named so in place.
    /// </summary>
    /// <param name="database">The game's assets.</param>
    public BuildSettings Resolved(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        var resolved = new BuildSettings { Profiles = Profiles, PackedFor = PackedFor, OnlineProject = OnlineProject };
        resolved.Scenes.AddRange(Scenes.Select(scene => Resolved(scene, database)));
        foreach (BuildProfile profile in Profiles ?? [])
        {
            if (profile.Scenes is { } own)
            {
                for (int at = 0; at < own.Count; at++)
                {
                    own[at] = Resolved(own[at], database);
                }
            }
        }

        return resolved;
    }

    /// <summary>The scenes of a list in a build's settings: a profile's own, or the game's.</summary>
    /// <exception cref="FormatException">A scene in it names no path.</exception>
    internal static List<BuildScene> ScenesFrom(JsonElement list)
    {
        List<BuildScene> scenes = [];
        foreach (JsonElement scene in list.EnumerateArray())
        {
            string path = scene.TryGetProperty("path", out JsonElement named) ? named.GetString() ?? string.Empty : string.Empty;
            if (path.Length == 0)
            {
                throw new FormatException("a scene in it names no path");
            }

            AssetGuid guid = scene.TryGetProperty("guid", out JsonElement id) ? AssetGuid.Parse(id.GetString()) : AssetGuid.None;
            bool enabled = !scene.TryGetProperty("enabled", out JsonElement ticked) || ticked.GetBoolean();
            scenes.Add(new BuildScene(path, guid, enabled));
        }

        return scenes;
    }

    /// <summary>Writes a list of scenes as <c>scenes</c>: each by its path, its identity where known, and unticked where it is.</summary>
    internal static void WriteScenes(Utf8JsonWriter writer, IEnumerable<BuildScene> scenes)
    {
        writer.WriteStartArray("scenes");
        foreach (BuildScene scene in scenes)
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
    }

    private static BuildScene Resolved(BuildScene scene, AssetDatabase database)
    {
        string path = database.Resolve(scene.Guid, scene.Path) ?? scene.Path;
        return scene with { Path = path, Guid = scene.Guid.Known ? scene.Guid : database.IdOf(path) };
    }
}
