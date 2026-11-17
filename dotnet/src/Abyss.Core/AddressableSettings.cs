using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// A game's groups of addressable assets, each built into a pack of its own:
/// <c>settings/addressables.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is in a group is said by the asset</b>, in its sidecar or its folder's, as its address is
/// (<see cref="AssetAddress.Group"/>), so moving the file keeps it in its group. This file holds the
/// groups themselves, in the order Window ▸ Addressables lists them, so one with nothing in it yet is
/// kept. <see cref="AssetAddress.DefaultGroup"/> is always there and is never listed: what is in it
/// goes into the game's main pack, <see cref="Pack.Main"/>, with the build's scenes.
/// </para>
/// <para>
/// <b>Each other group is a pack beside the main one</b>, named after it — <c>Level 2</c> is
/// <c>level2.abypack</c> (<see cref="PackNames"/>) — which a built game mounts as it starts; or, for
/// one of <see cref="AddOns"/>, a pack that does not ship with the game, built into a folder of its
/// own for the game to attach later (<see cref="AddOnList"/>).
/// </para>
/// </remarks>
public sealed class AddressableSettings
{
    /// <summary>The file, under <see cref="BuildSettings.FolderName"/>.</summary>
    public const string FileName = "addressables.json";

    /// <summary>What it is called in a game's folder: <c>settings/addressables.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version this build writes, and the newest it reads: 2 writes each group as an object, which says whether it is an add-on; 1 wrote names.</summary>
    public const int CurrentVersion = 2;

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The groups besides <see cref="AssetAddress.DefaultGroup"/>, in their order, each once.</summary>
    public List<string> Groups { get; } = [];

    /// <summary>
    /// The groups built into add-ons: packs that do not ship with the game, which it attaches once it
    /// has them — downloaded, put beside it by a store, or given — each among <see cref="Groups"/>.
    /// </summary>
    public HashSet<string> AddOns { get; } = new(StringComparer.Ordinal);

    /// <summary>Where a game keeps them: <c>settings/addressables.json</c> in its folder.</summary>
    /// <param name="game">The game's folder, the one its assets are in.</param>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's groups, from its folder; none for a game with no file.</summary>
    /// <exception cref="FormatException">The file is not groups this build reads.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static AddressableSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new AddressableSettings();
    }

    /// <summary>Groups from their text.</summary>
    /// <exception cref="FormatException">It is not groups this build reads, saying why.</exception>
    public static AddressableSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssAddressables", out JsonElement version)
                || version.ValueKind != JsonValueKind.Number)
            {
                throw new FormatException("it does not say which version of a game's groups it is (\"abyssAddressables\")");
            }

            if (!version.TryGetInt32(out int number) || number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {version.GetRawText()}, and this build reads up to {CurrentVersion}");
            }

            var settings = new AddressableSettings();
            if (root.TryGetProperty("groups", out JsonElement groups) && groups.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement group in groups.EnumerateArray())
                {
                    if (group.ValueKind == JsonValueKind.String && group.GetString() is { } named)
                    {
                        settings.Add(named);
                    }
                    else if (group.ValueKind == JsonValueKind.Object
                        && group.TryGetProperty("name", out JsonElement name)
                        && name.ValueKind == JsonValueKind.String
                        && name.GetString() is { } called
                        && settings.Add(called)
                        && group.TryGetProperty("addOn", out JsonElement addOn)
                        && addOn.ValueKind == JsonValueKind.True)
                    {
                        settings.AddOns.Add(called.Trim());
                    }
                }
            }

            return settings;
        }
        catch (JsonException error)
        {
            throw new FormatException($"it cannot be read: {error.Message}", error);
        }
    }

    /// <summary>
    /// Every group of a game, in the order Window ▸ Addressables lists them: <see cref="AssetAddress.DefaultGroup"/>
    /// first, then those its file lists, then any a file or folder names that it does not, by name.
    /// </summary>
    /// <param name="game">The game's folder; empty for none, which lists only what the files name.</param>
    /// <param name="database">Its assets, whose sidecars say what group each is in.</param>
    /// <exception cref="FormatException">The game's file is not groups this build reads.</exception>
    public static IReadOnlyList<string> GroupsOf(string game, AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(database);

        AddressableSettings listed = game.Length > 0 ? Read(game) : new AddressableSettings();
        return [AssetAddress.DefaultGroup, .. listed.Groups, .. database.Groups.Where(group => group != AssetAddress.DefaultGroup && !listed.Groups.Contains(group, StringComparer.Ordinal))];
    }

    /// <summary>Adds a group at the end, trimmed; nothing for one there already, the default, or nothing.</summary>
    /// <returns>Whether it was added.</returns>
    public bool Add(string group)
    {
        ArgumentNullException.ThrowIfNull(group);

        string named = group.Trim();
        if (named.Length == 0 || named == AssetAddress.DefaultGroup || Groups.Contains(named, StringComparer.Ordinal))
        {
            return false;
        }

        Groups.Add(named);
        return true;
    }

    /// <summary>The groups as the words the file holds.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssAddressables", CurrentVersion);
            writer.WriteStartArray("groups");
            foreach (string group in Groups)
            {
                writer.WriteStartObject();
                writer.WriteString("name", group);
                if (AddOns.Contains(group))
                {
                    writer.WriteBoolean("addOn", true);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Writes them into a game's folder, making its settings folder if it has none.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>
    /// What pack each group is built into: <see cref="AssetAddress.DefaultGroup"/> the main pack,
    /// <see cref="Pack.Main"/>, and each other its name in lower case, its letters and digits alone —
    /// <c>Level 2</c> is <c>level2.abypack</c> — numbered where two would be one, or one would be the
    /// main pack's.
    /// </summary>
    /// <param name="groups">The groups, the default among them or not, in their order.</param>
    public static IReadOnlyDictionary<string, string> PackNames(IEnumerable<string> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        var names = new Dictionary<string, string>(StringComparer.Ordinal) { [AssetAddress.DefaultGroup] = Pack.Main };
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Pack.Main };
        foreach (string group in groups)
        {
            if (names.ContainsKey(group))
            {
                continue;
            }

            string stem = string.Concat(group.Where(char.IsLetterOrDigit)).ToLowerInvariant();
            if (stem.Length == 0)
            {
                stem = "group";
            }

            string name = $"{stem}.abypack";
            for (int number = 2; !taken.Add(name); number++)
            {
                name = $"{stem}{number}.abypack";
            }

            names[group] = name;
        }

        return names;
    }
}
