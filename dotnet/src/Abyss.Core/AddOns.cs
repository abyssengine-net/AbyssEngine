using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// Whose a pack is: the game a build made it for, and the pack's own identity, new each time it is
/// built. Written into every pack a build makes, under a name no asset has.
/// </summary>
/// <param name="Game">The game's identity, <see cref="ProjectStamp.Game"/>; none for a game that has none.</param>
/// <param name="Pack">The pack's own: what says two files are the same build of it.</param>
/// <param name="Group">The Addressables group it was built of: <see cref="AssetAddress.DefaultGroup"/> for the main pack.</param>
public readonly record struct PackStamp(AssetGuid Game, AssetGuid Pack, string Group)
{
    /// <summary>What it is called in a pack.</summary>
    public const string Name = "#stamp";

    /// <summary>The version this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>A pack's stamp; null for one no build stamped — written by hand, or by an engine from before stamps.</summary>
    public static PackStamp? Of(Pack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);

        try
        {
            if (pack.Find(Name).Kind != PackEntryKind.Settings || pack.Read(Name) is not { } bytes)
            {
                return null;
            }

            using JsonDocument document = JsonDocument.Parse(bytes);
            JsonElement root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("abyssPack", out JsonElement version) && version.TryGetInt32(out int number) && number is >= 1 and <= CurrentVersion
                ? new PackStamp(Identity(root, "game"), Identity(root, "pack"), root.TryGetProperty("group", out JsonElement group) && group.ValueKind == JsonValueKind.String ? group.GetString()! : string.Empty)
                : null;
        }
        catch (Exception unread) when (unread is JsonException or Abyss.Native.AbyssException)
        {
            return null;
        }
    }

    /// <summary>The stamp as the words a pack keeps it in.</summary>
    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssPack", CurrentVersion);
            writer.WriteString("game", Game.ToString());
            writer.WriteString("pack", Pack.ToString());
            writer.WriteString("group", Group ?? string.Empty);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    private static AssetGuid Identity(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? AssetGuid.Parse(value.GetString()) : AssetGuid.None;
}

/// <summary>
/// A pack that does not ship with its game — an Addressables group built as an add-on, or one
/// language's strings of the string tables in such a group — as the game's build lists it: its
/// file, the length and SHA-256 a file downloaded or given is checked against before it is
/// attached, and what it holds.
/// </summary>
/// <param name="Name">Its group, <c>Level 2</c>; for one language's strings, the group and the language, <c>Dialogs (ru)</c>.</param>
/// <param name="File">Its file's name on the player's computer: <c>level2.abypack</c>.</param>
/// <param name="Size">Its file's length, in bytes.</param>
/// <param name="Sha256">Its file's SHA-256, in lowercase hexadecimal.</param>
public sealed record AddOn(string Name, string File, long Size, string Sha256)
{
    /// <summary>The identity its stamp gives the pack: the one build of it the list names.</summary>
    public AssetGuid Pack { get; init; }

    /// <summary>Its file's name where it is hosted, with its hash — <c>level2_3f9a1c2bd4e5f607.abypack</c> — or null where it is <see cref="File"/>.</summary>
    public string? Hosted { get; init; }

    /// <summary>What it is downloaded as: <see cref="Hosted"/>, or <see cref="File"/>.</summary>
    public string HostedFile => Hosted ?? File;

    /// <summary>The language whose strings it holds, <c>ru</c>, of its group's string tables; null for a group's own pack.</summary>
    public string? Language { get; init; }

    /// <summary>The Addressables group it was built from: its <see cref="Name"/>, or, for one language's strings, the group whose tables they are.</summary>
    public string Group
    {
        get => _group ?? Name;
        init => _group = value == Name ? null : value;
    }

    private readonly string? _group;

    /// <summary>What a language's strings of a group's tables are called as an add-on: <c>Dialogs (ru)</c>.</summary>
    public static string NameOf(string group, string language)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(language);
        return $"{group} ({language})";
    }

    /// <summary>
    /// What it holds that a game asks for: each addressable asset by path and identity, with its
    /// address and labels, so <see cref="PackAccess.AddOnOf"/> and a load needing it name the add-on
    /// before it is on the computer. What its assets need is not listed: only they reach it.
    /// </summary>
    public AssetCatalog Catalog { get; init; } = AssetCatalog.Empty;
}

/// <summary>
/// The add-ons a game's build made: <c>catalog.json</c>, or <c>catalog_1.23.1.json</c>, in the folder
/// the build writes them into, uploaded with them, and the same list in the game's main pack, which a
/// game reads as it starts.
/// </summary>
public sealed class AddOnList
{
    /// <summary>What it is called beside the add-ons, read by every version of the game; and in the player's folder, where the game keeps the one it read.</summary>
    public const string FileName = "catalog.json";

    /// <summary>What it is called in the main pack.</summary>
    public const string PackedName = "#addons";

    /// <summary>What the list a version of the game reads is called, <c>catalog_1.23.1.json</c>, sorted beside <see cref="FileName"/> and every other version's.</summary>
    public static string FileFor(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return $"catalog_{version}.json";
    }

    /// <summary>
    /// The folder a game looks for add-ons in as it starts: <c>addons</c> beside its main pack, where a
    /// store installs what the player has, and in the player's own folder, where what it downloads goes.
    /// </summary>
    public const string FolderName = "addons";

    /// <summary>The version this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The add-ons of a game, in the order its groups are listed.</summary>
    /// <param name="game">The game's identity; none for a game that has none.</param>
    /// <param name="addOns">Its add-ons, each by its own name.</param>
    public AddOnList(AssetGuid game, IReadOnlyList<AddOn> addOns)
    {
        ArgumentNullException.ThrowIfNull(addOns);
        Game = game;
        AddOns = addOns;
    }

    /// <summary>A game with no add-ons.</summary>
    public static AddOnList Empty { get; } = new(AssetGuid.None, []);

    /// <summary>The game's identity, as every pack of its builds is stamped.</summary>
    public AssetGuid Game { get; }

    /// <summary>When the build that made it ran: of two lists, the newer is the one a game goes by.</summary>
    public DateTimeOffset Built { get; init; } = DateTimeOffset.MinValue;

    /// <summary>Its add-ons, in the order its groups are listed.</summary>
    public IReadOnlyList<AddOn> AddOns { get; }

    /// <summary>The list a pack holds: a game's main pack's; <see cref="Empty"/> for one that holds none.</summary>
    /// <exception cref="FormatException">It holds one this build does not read.</exception>
    public static AddOnList Read(Pack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);

        return pack.Find(PackedName).Kind == PackEntryKind.Settings && pack.Read(PackedName) is { } bytes
            ? Parse(Encoding.UTF8.GetString(bytes))
            : Empty;
    }

    /// <summary>A list from its words.</summary>
    /// <exception cref="FormatException">The words are not a list this build reads, saying why.</exception>
    public static AddOnList Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssContent", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of a game's add-ons it is (\"abyssContent\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            List<AddOn> addOns = [];
            if (root.TryGetProperty("addOns", out JsonElement listed) && listed.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement addOn in listed.EnumerateArray())
                {
                    string name = Text(addOn, "name") ?? throw new FormatException("an add-on has no name");
                    string file = Text(addOn, "file") ?? throw new FormatException($"the add-on {name} has no file");
                    long size = addOn.TryGetProperty("size", out JsonElement length) && length.TryGetInt64(out long bytes) && bytes >= 0
                        ? bytes
                        : throw new FormatException($"the add-on {name} says no size");
                    string sha256 = Text(addOn, "sha256") is { Length: 64 } hash ? hash.ToLowerInvariant() : throw new FormatException($"the add-on {name} says no SHA-256");
                    addOns.Add(new AddOn(name, file, size, sha256)
                    {
                        Pack = AssetGuid.Parse(Text(addOn, "pack")),
                        Hosted = Text(addOn, "hosted"),
                        Language = Text(addOn, "language"),
                        Group = Text(addOn, "group") ?? name,
                        Catalog = addOn.TryGetProperty("catalog", out JsonElement catalog) && catalog.ValueKind == JsonValueKind.Object
                            ? AssetCatalog.Parse(catalog.GetRawText())
                            : AssetCatalog.Empty,
                    });
                }
            }

            DateTimeOffset built = Text(root, "built") is { } when && DateTimeOffset.TryParse(when, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out DateTimeOffset at)
                ? at
                : DateTimeOffset.MinValue;
            return new AddOnList(AssetGuid.Parse(Text(root, "game")), addOns) { Built = built };
        }
        catch (JsonException error)
        {
            throw new FormatException($"it cannot be read: {error.Message}", error);
        }
    }

    /// <summary>The list as the words its file and the main pack hold.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssContent", CurrentVersion);
            writer.WriteString("game", Game.ToString());
            if (Built != DateTimeOffset.MinValue)
            {
                writer.WriteString("built", Built.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            }

            writer.WriteStartArray("addOns");
            foreach (AddOn addOn in AddOns)
            {
                writer.WriteStartObject();
                writer.WriteString("name", addOn.Name);
                writer.WriteString("file", addOn.File);
                if (addOn.Hosted is { } hosted)
                {
                    writer.WriteString("hosted", hosted);
                }

                if (addOn.Language is { } language)
                {
                    writer.WriteString("language", language);
                    writer.WriteString("group", addOn.Group);
                }

                writer.WriteNumber("size", addOn.Size);
                writer.WriteString("sha256", addOn.Sha256);
                writer.WriteString("pack", addOn.Pack.ToString());
                writer.WritePropertyName("catalog");
                using (JsonDocument catalog = JsonDocument.Parse(addOn.Catalog.ToJson()))
                {
                    catalog.RootElement.WriteTo(writer);
                }
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>
    /// Whether a file is the add-on the list names: as long as it says, and of the SHA-256 it says,
    /// read whole to say it.
    /// </summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static bool Matches(AddOn addOn, string file)
    {
        ArgumentNullException.ThrowIfNull(addOn);
        ArgumentException.ThrowIfNullOrEmpty(file);

        using FileStream read = System.IO.File.OpenRead(file);
        return read.Length == addOn.Size && Convert.ToHexStringLower(Digests.Sha256(read)) == addOn.Sha256;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>A world's add-ons: the list its main pack holds, and whose each pack mounted is.</summary>
public sealed partial class World
{
    private const string AddOnSource = "add-ons";

    /// <summary>The stamp of each pack mounted, in the order <see cref="Packs"/> has them; null for one with none.</summary>
    private readonly List<PackStamp?> _stamps = [];

    private AddOnList _addOns = AddOnList.Empty;

    /// <summary>The project's add-ons while the editor plays the game with them; null while it does not.</summary>
    private AddOnList? _simulated;

    /// <summary>Those of <see cref="_simulated"/> attached: all of them, or those the game has downloaded as it plays.</summary>
    private readonly HashSet<string> _simulatedAttached = new(StringComparer.Ordinal);

    /// <summary>The files the add-ons not attached as the editor plays hold, by path: what no load finds.</summary>
    private Dictionary<string, AddOn> _hidden = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The string tables whose strings in a language an add-on not attached holds, as the editor plays the game: what its strings leave out.</summary>
    private HashSet<(AssetGuid Table, string Language)> _hiddenStrings = [];

    /// <summary>
    /// The add-ons the game's main pack lists — the first pack mounted — which its build made apart,
    /// for it to attach once it has them; the project's, while the editor plays the game
    /// (<see cref="SimulateAddOns"/>); none for a game playing from its folders otherwise.
    /// </summary>
    public AddOnList AddOns => _simulated ?? _addOns;

    /// <summary>Whether the editor plays the game with the project's add-ons, each attached or not until the game downloads it.</summary>
    internal bool Simulating => _simulated is not null;

    /// <summary>
    /// Plays the game with the project's add-ons, as the editor's Play does: <paramref name="list"/> is
    /// the project's add-on groups, each with its files' catalog, every one attached, as the Game
    /// panel's Add-ons at Attached has them, or none, as a new player has them at To Download, so a
    /// load of what only one holds finds nothing and says which add-on. A download takes as long as the
    /// add-on's size at <paramref name="bytesPerSecond"/> — at once for 0 — and attaches it from the
    /// project. Null stops, the game's folders read as they are.
    /// </summary>
    public void SimulateAddOns(AddOnList? list, bool attached, long bytesPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytesPerSecond);

        _simulated = list;
        _simulatedAttached.Clear();
        if (list is not null && attached)
        {
            _simulatedAttached.UnionWith(list.AddOns.Select(addOn => addOn.Name));
        }

        Hide();
        Downloads.Simulate(list is null ? null : bytesPerSecond);
    }

    /// <summary>Attaches an add-on as the editor plays the game, downloaded: what is in it is found from now on.</summary>
    internal void AttachSimulated(string name)
    {
        _simulatedAttached.Add(name);
        Hide();
    }

    /// <summary>Takes an add-on away as the editor plays the game, as Remove does; says whether it was attached.</summary>
    internal bool DetachSimulated(string name)
    {
        bool was = _simulatedAttached.Remove(name);
        Hide();
        return was;
    }

    /// <summary>Whether no load finds the file at <paramref name="path"/>: an add-on not attached holds it, as the editor plays the game.</summary>
    internal bool Hidden(string path) => HiddenIn(path) is not null;

    /// <summary>
    /// The add-on not attached that holds the file at <paramref name="path"/> as the editor plays the
    /// game, a path in the project or in the add-on's file (<see cref="InAddOn"/>), which no load
    /// finds; null for one a load finds.
    /// </summary>
    internal AddOn? HiddenIn(string path) => _hidden.Count > 0 && _hidden.TryGetValue(path, out AddOn? addOn) ? addOn : null;

    /// <summary>Whether a string table's strings in a language are left out as the editor plays the game: an add-on not attached holds them.</summary>
    internal bool HidesStrings(AssetGuid table, string language) =>
        _hiddenStrings.Count > 0 && _hiddenStrings.Contains((table, language.ToLowerInvariant()));

    private void Hide()
    {
        var hidden = new Dictionary<string, AddOn>(StringComparer.OrdinalIgnoreCase);
        HashSet<(AssetGuid, string)> strings = [];
        foreach (AddOn addOn in _simulated?.AddOns.Where(addOn => !_simulatedAttached.Contains(addOn.Name)) ?? [])
        {
            foreach (CatalogEntry entry in addOn.Catalog.Entries)
            {
                // A language's strings of its tables are left out; the tables, as files, are found.
                if (addOn.Language is { } language)
                {
                    strings.Add((entry.Id, language.ToLowerInvariant()));
                    continue;
                }

                hidden[entry.Path] = addOn;
                hidden[Within(addOn, entry.Path)] = addOn;
            }
        }

        _hidden = hidden;
        bool changed = !strings.SetEquals(_hiddenStrings);
        _hiddenStrings = strings;
        if (changed)
        {
            _localization?.Retable();
            Relocalize();
        }
    }

    /// <summary>
    /// What a load of the file at <paramref name="path"/> reads: the path, or, for a file of an add-on
    /// not attached as the editor plays the game, the path in the add-on's file, which the loader
    /// finds nothing at, as a built game finds it in no pack; said in the log naming the add-on.
    /// </summary>
    internal string Reachable(string path)
    {
        if (_hidden.Count == 0 || !_hidden.TryGetValue(AssetDatabase.Source(path), out AddOn? addOn) || path.StartsWith(addOn.File + "/", StringComparison.Ordinal))
        {
            return path;
        }

        Log.Write(LogSeverity.Warning, AddOnSource, $"'{path}' is in the add-on {addOn.Name}, {addOn.File}, which is not attached: the game attaches it once it has it");
        return Within(addOn, path);
    }

    /// <summary>A file of an add-on as a path in the add-on's file — <c>levels.abypack/levels/Gallery.scene</c> — which no load finds in the project.</summary>
    private static string Within(AddOn addOn, string path) => $"{addOn.File}/{path}";

    /// <summary>Whether a build of an add-on is attached: a pack mounted whose stamp says it is the game's, of the add-on's group; as the editor plays the game, one of the project's attached.</summary>
    public bool IsAttached(AddOn addOn)
    {
        ArgumentNullException.ThrowIfNull(addOn);

        return _simulated is not null
            ? _simulatedAttached.Contains(addOn.Name)
            : _stamps.Exists(stamp => stamp is { } held && held.Group == addOn.Name && held.Game == GameIdentity);
    }

    /// <summary>The game's identity, as its main pack — the first mounted — is stamped; none for a game playing from its folders, or a pack with no stamp.</summary>
    internal AssetGuid GameIdentity => _stamps.Count > 0 && _stamps[0] is { } main ? main.Game : AssetGuid.None;

    /// <summary>Whether the build of an add-on its list names is attached: a pack mounted whose stamp is that build's.</summary>
    internal bool IsCurrent(AddOn addOn) =>
        _simulated is not null
            ? _simulatedAttached.Contains(addOn.Name)
            : addOn.Pack.Known && _stamps.Exists(stamp => stamp is { } held && held.Pack == addOn.Pack && held.Game == GameIdentity);

    /// <summary>The paths of the packs mounted that are builds of an add-on, by their stamps, the first mounted first.</summary>
    internal List<string> AttachedFrom(AddOn addOn)
    {
        List<string> paths = [];
        for (int at = 0; at < _stamps.Count; at++)
        {
            if (_stamps[at] is { } held && held.Group == addOn.Name && held.Game == GameIdentity)
            {
                paths.Add(_packs[at].Path);
            }
        }

        return paths;
    }

    /// <summary>Goes by another list of the game's add-ons from now on: one its content address gave, or one kept from it.</summary>
    internal void ListAddOns(AddOnList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        _addOns = list;
    }

    /// <summary>
    /// Why the pack at <paramref name="path"/> is not one the game attaches, or null where it is: a
    /// pack another game's build made, or one no build stamped, where the game's own are stamped.
    /// </summary>
    /// <exception cref="Abyss.Native.AbyssException">It is not a pack this build reads.</exception>
    public string? WhyNotAttached(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (_stamps.Count == 0 || _stamps[0] is not { Game.Known: true } main)
        {
            return null;
        }

        using Pack pack = Pack.Open(System.IO.Path.GetFullPath(path));
        return PackStamp.Of(pack) switch
        {
            null => $"{System.IO.Path.GetFileName(path)} was made by no build of this game",
            { } stamp when stamp.Game != main.Game => $"{System.IO.Path.GetFileName(path)} is another game's pack",
            _ => null,
        };
    }

    /// <summary>The add-on listed as holding an asset — by its identity, else its address — that is not attached; null for none.</summary>
    public AddOn? Unattached(AssetGuid id, string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        foreach (AddOn addOn in AddOns.AddOns)
        {
            if (((id.Known ? addOn.Catalog.PathOf(id) : null) ?? addOn.Catalog.Addressed(address)) is not null && !IsAttached(addOn))
            {
                return addOn;
            }
        }

        return null;
    }

    /// <summary>
    /// The path an add-on not attached lists for an identity or an address, said in the log as the
    /// add-on to attach: what a load finds nothing for in the packs mounted. As the editor plays the
    /// game, the path is in the add-on's file, <c>levels.abypack/levels/Gallery.scene</c>, so the
    /// project's file is not found either. Null where none lists it.
    /// </summary>
    private string? InAddOn(AssetGuid id, string address)
    {
        if (Unattached(id, address) is not { } addOn)
        {
            return null;
        }

        Log.Write(LogSeverity.Warning, AddOnSource, $"'{address}' is in the add-on {addOn.Name}, {addOn.File}, which is not attached: the game attaches it once it has it");
        string? path = (id.Known ? addOn.Catalog.PathOf(id) : null) ?? addOn.Catalog.Addressed(address);
        return _simulated is not null && path is not null ? Within(addOn, path) : path;
    }

    /// <summary>Keeps a pack just mounted's stamp, and the first's list of add-ons; a list this build cannot read is said, and lists none.</summary>
    private void Stamped(Pack pack)
    {
        _stamps.Add(PackStamp.Of(pack));
        if (_stamps.Count == 1)
        {
            _addOns = Listed(pack);
        }
    }

    /// <summary>Forgets the stamp of a pack taken away, and the list where it was the first.</summary>
    private void Unstamped(int at)
    {
        _stamps.RemoveAt(at);
        if (at == 0)
        {
            _addOns = _packs.Count > 0 ? Listed(_packs[0]) : AddOnList.Empty;
        }
    }

    private static AddOnList Listed(Pack pack)
    {
        try
        {
            return AddOnList.Read(pack);
        }
        catch (Exception refused) when (refused is FormatException or Abyss.Native.AbyssException)
        {
            Log.Write(LogSeverity.Warning, AddOnSource, $"{pack.Path}'s list of add-ons could not be read, so the game has none: {refused.Message}");
            return AddOnList.Empty;
        }
    }
}
