using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Project Settings' Add-ons: the content address a built game downloads add-ons from, whether it
/// reads the list there at startup, and how they are tried on this computer by the editor's server
/// and by Play.
/// </summary>
/// <remarks>
/// <para>
/// The settings are <c>settings/addons.json</c> (<see cref="AddOnSettings"/>), read when a game opens
/// and written as each field is released. An unreadable file is left alone, and the page says why
/// and changes nothing.
/// </para>
/// <para>
/// The Test Server is this computer's, kept in the project's cache folder (<see cref="TestingFile"/>),
/// not the game's. Serve Add-ons has the editor's <see cref="Server"/> serve the game's <c>builds</c>
/// folder to the network, as a host does, which Build And Run points the game at (<see cref="RunOf"/>,
/// <see cref="ContentFor"/>), a phone at this computer's address on it; its Speed throttles each
/// add-on sent, including those Play downloads.
/// </para>
/// <para>
/// Play uses the project's add-on groups as the game's add-ons (<see cref="ProjectAddOns"/>), all
/// attached, or none with the Game panel's To Download (<see cref="PlayToDownload"/>), as a new player
/// has them; <see cref="Retell"/> tells the world when Play starts and stops.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class AddOnSettingsViewModel : IDisposable
{
    private const string Source = "add-ons";

    /// <summary>The file in the project's cache folder that keeps the Test Server and Play's add-ons.</summary>
    public const string TestingFile = "addon-testing.json";

    private readonly IEngineGateway? _engine;
    private AddOnSettings _settings = new();
    private string _home = string.Empty;
    private bool _opened;
    private (DateTime Written, string Version) _version = (DateTime.MinValue, PlayerSettings.DefaultVersion);
    private (DateTime Written, IReadOnlySet<string> Groups) _groups = (DateTime.MinValue, new HashSet<string>());
    private bool _serve;
    private long _speed;
    private bool _toDownload;

    /// <summary>Settings that tell the world nothing, as a test makes them.</summary>
    public AddOnSettingsViewModel()
    {
    }

    /// <summary>Settings that tell <paramref name="engine"/>'s world the project's add-ons as Play starts and stops.</summary>
    public AddOnSettingsViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>The speeds the Test Server sends an add-on at, in bytes a second, fastest first: as fast as it can, then 16, 4 and 1 MB a second.</summary>
    public static IReadOnlyList<long> Speeds { get; } = [0, 16L << 20, 4L << 20, 1L << 20];

    /// <summary>The project's assets, which Play's add-ons are made of.</summary>
    public Func<AssetDatabase> DatabaseOf { get; set; } = () => AssetDatabase.Empty;

    /// <summary>The editor's server, serving the game's builds while <see cref="Serve"/> is on, and a web build Build And Run plays.</summary>
    public AddOnServer Server { get; } = new();

    /// <summary>Whether a game is open, whose settings these are.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why they cannot be changed now - no game open, or its file could not be read - or null when they can.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose add-ons these would be" : Problem;

    /// <summary>Why the game's settings could not be read, said in amber on the page; null when they could.</summary>
    public string? Problem { get; private set; }

    /// <summary>Where the add-ons are, <c>{platform}</c> in it for the platform's folder; empty for none.</summary>
    public string Address => _settings.Address;

    /// <summary>Whether a built game reads the list at the address as it starts.</summary>
    public bool CheckOnStart => _settings.CheckOnStart;

    /// <summary>Whether add-ons are named on the host with their hash, and each version of the game reads a list of its own, as the game's settings say.</summary>
    public bool HashedNames => _settings.HashedNames;

    /// <summary>The game's version, as Player says it; read again as its file changes.</summary>
    public string Version
    {
        get
        {
            string file = PlayerSettings.FileIn(_home);
            DateTime written = HasGame && File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
            if (written != _version.Written)
            {
                string version = PlayerSettings.DefaultVersion;
                try
                {
                    version = written == DateTime.MinValue ? version : PlayerSettings.Read(_home).Version;
                }
                catch (Exception refused) when (refused is FormatException or IOException)
                {
                    // Player's page says why; the version is the one a game with none has.
                }

                _version = (written, version);
            }

            return _version.Version;
        }
    }

    /// <summary>The list a build of this version writes beside its add-ons: <c>catalog.json</c>, or <c>catalog_1.23.1.json</c>.</summary>
    public string ListName => _settings.ListFor(Version);

    /// <summary>What is wrong with the settings, said in amber under the address; null for nothing.</summary>
    public string? AddressProblem => _settings.WhyNot(Version);

    /// <summary>The address as a build for <paramref name="platform"/> reads it - its folder in place of <c>{platform}</c>, the game's version of <c>{version}</c> - or null where there is none, or it is not one.</summary>
    /// <param name="platform">The platform's build folder: <c>win64</c>.</param>
    public Uri? AddressFor(string platform) => _settings.AddressFor(platform, Version);

    /// <summary>Reads the settings of the game at <paramref name="home"/>: what opening a game does. The game open already is not read again.</summary>
    /// <param name="home">The game's folder; empty for none.</param>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        if (_opened && home == _home)
        {
            return;
        }

        _opened = true;
        _home = home;
        Problem = null;
        try
        {
            _settings = home.Length > 0 ? AddOnSettings.Read(home) : new AddOnSettings();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            _settings = new AddOnSettings();
            Problem = $"{AddOnSettings.PathName} could not be read, so it is left as it is and a built game downloads no add-on: {refused.Message}";
        }

        ReadTesting();
        Server.Stop();
        Served();
    }

    /// <summary>Whether the game has add-on groups, as Window > Addressables says; read again as its file changes.</summary>
    public bool HasAddOns => AddOnGroups.Count > 0;

    /// <summary>The game's add-on groups, by name, as Window > Addressables says; read again as its file changes.</summary>
    public IReadOnlySet<string> AddOnGroups
    {
        get
        {
            string file = AddressableSettings.FileIn(_home);
            DateTime written = HasGame && File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
            if (written != _groups.Written)
            {
                IReadOnlySet<string> groups = new HashSet<string>();
                try
                {
                    groups = written == DateTime.MinValue ? groups : AddressableSettings.Read(_home).AddOns;
                }
                catch (Exception refused) when (refused is FormatException or IOException)
                {
                    // Window > Addressables says why; the game has none.
                }

                _groups = (written, groups);
            }

            return _groups.Groups;
        }
    }

    /// <summary>Whether Build And Run points the game it starts at the editor's <see cref="Server"/> for its add-ons, which serves the game's <c>builds</c> folder to the network.</summary>
    public bool Serve => _serve;

    /// <summary>How many bytes a second the Test Server sends an add-on at, and Play downloads one at: one of <see cref="Speeds"/>, 0 as fast as it can.</summary>
    public long Speed => _speed;

    /// <summary>Whether Play has none of the game's add-ons attached until it downloads them, as a new player; else every one, as the project has them.</summary>
    public bool PlayToDownload => _toDownload;

    /// <summary>Downloads the add-ons from <paramref name="address"/>, trimmed; none for empty.</summary>
    public void SetAddress(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        string trimmed = address.Trim();
        if (WhyNot is not null || trimmed == _settings.Address)
        {
            return;
        }

        _settings.Address = trimmed;
        Changed();
    }

    /// <summary>Has a built game read the list at the address as it starts, or not.</summary>
    public void SetCheckOnStart(bool check)
    {
        if (WhyNot is not null || check == _settings.CheckOnStart)
        {
            return;
        }

        _settings.CheckOnStart = check;
        Changed();
    }

    /// <summary>Names add-ons on the host with their hash and gives each version a list of its own, or names them as on the player's computer with one list for every version.</summary>
    public void SetHashedNames(bool hashed)
    {
        if (WhyNot is not null || hashed == _settings.HashedNames)
        {
            return;
        }

        _settings.HashedNames = hashed;
        Changed();
    }

    /// <summary>Serves the game's builds, and points each game Build And Run starts at them for its add-ons, or not; kept for the next time the project opens.</summary>
    public void SetServe(bool serve)
    {
        if (!HasGame || serve == _serve)
        {
            return;
        }

        _serve = serve;
        WriteTesting();
        Served();
    }

    /// <summary>Sends each add-on at <paramref name="speed"/> bytes a second, and has Play download one at it: one of <see cref="Speeds"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A speed not one of <see cref="Speeds"/>.</exception>
    public void SetSpeed(long speed)
    {
        if (!Speeds.Contains(speed))
        {
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "A speed the Test Server does not have.");
        }

        if (!HasGame || speed == _speed)
        {
            return;
        }

        _speed = speed;
        Server.Speed = speed;
        WriteTesting();
    }

    /// <summary>Has Play attach none of the game's add-ons until it downloads them, or every one; kept for the next time the project opens. Told to the world at the next Play.</summary>
    public void SetPlayToDownload(bool toDownload)
    {
        if (!HasGame || toDownload == _toDownload)
        {
            return;
        }

        _toDownload = toDownload;
        WriteTesting();
    }

    /// <summary>
    /// Tells the world the project's add-ons as Play starts, every one attached, or none at
    /// <see cref="PlayToDownload"/>, each downloaded at <see cref="Speed"/>; and, stopped, that it has
    /// none. A game with no add-on groups is told none.
    /// </summary>
    public void Retell(bool playing)
    {
        AddOnList? list = playing && HasAddOns ? ProjectAddOns() : null;
        bool attached = !_toDownload;
        long speed = _speed;
        _engine?.Post(world => world.SimulateAddOns(list, attached, speed));
    }

    /// <summary>
    /// The game's add-ons as Play has them: each add-on group of the project, in Window >
    /// Addressables' order, with the files it holds as its catalog, none built, so none named by a
    /// pack or a hash. Its size is what a player downloads, as the last build for this computer's
    /// platform listed it; for one not built yet, its files' length and that of what they name.
    /// </summary>
    public AddOnList ProjectAddOns()
    {
        AssetDatabase database = DatabaseOf();
        AssetGuid game = AssetGuid.None;
        IReadOnlyList<string> groups = [];
        try
        {
            groups = AddressableSettings.GroupsOf(_home, database);
            game = HasGame ? ProjectStamp.Read(_home)?.Game ?? AssetGuid.None : AssetGuid.None;
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            Log.Write(LogSeverity.Warning, Source, $"the game's add-on groups could not be read, so it plays with none: {refused.Message}");
        }

        IReadOnlySet<string> addOns = AddOnGroups;
        IReadOnlyDictionary<string, string> files = AddressableSettings.PackNames(groups);
        AddOnList? built = LastBuilt();
        List<AddOn> listed = [];
        IReadOnlyList<string> languages = Languages();
        foreach (string group in groups.Where(addOns.Contains))
        {
            List<string> paths = [.. database.Addresses.Where(held => held.Address.Group == group).Select(held => held.Path)];
            List<string> tables = [.. paths.Where(path => path.EndsWith(StringTable.Extension, StringComparison.OrdinalIgnoreCase))];
            List<string> others = [.. paths.Except(tables)];
            if (others.Count > 0 || tables.Count == 0 || languages.Count == 0)
            {
                long size = built?.AddOns.FirstOrDefault(addOn => addOn.Name == group)?.Size ?? SizeOf(database, others);
                listed.Add(new AddOn(group, files[group], size, string.Empty) { Catalog = AssetCatalog.Of(database, languages.Count == 0 ? paths : others) });
            }

            // Its string tables' strings, an add-on for each language that has any of them, as the build makes them.
            List<(AssetGuid Id, StringTable Strings)> read = [.. tables.Select(path => Read(database, path)).OfType<(AssetGuid, StringTable)>()];
            foreach (string language in languages)
            {
                byte[] packed = StringTable.Pack(language, read);
                if (packed.Length <= 4 || System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(packed) == 0)
                {
                    continue;
                }

                string name = AddOn.NameOf(group, language);
                string file = $"{Path.GetFileNameWithoutExtension(files[group])}-{language.ToLowerInvariant()}{Path.GetExtension(files[group])}";
                long size = built?.AddOns.FirstOrDefault(addOn => addOn.Name == name)?.Size ?? packed.Length;
                listed.Add(new AddOn(name, file, size, string.Empty) { Language = language, Group = group, Catalog = AssetCatalog.Of(database, tables) });
            }
        }

        return new AddOnList(game, listed);
    }

    /// <summary>The game's languages, where it is localized; none where it is not, or its settings cannot be read.</summary>
    private IReadOnlyList<string> Languages()
    {
        try
        {
            return HasGame && File.Exists(LocalizationSettings.FileIn(_home)) && LocalizationSettings.Read(_home) is { Localized: true } localization
                ? localization.Languages
                : [];
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            return [];
        }
    }

    /// <summary>A string table of the project's, with its identity; null where it cannot be read.</summary>
    private static (AssetGuid Id, StringTable Strings)? Read(AssetDatabase database, string path)
    {
        try
        {
            return database.FileOf(path) is { } file ? (database.IdOf(path), StringTable.Parse(File.ReadAllText(file))) : null;
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            return null;
        }
    }

    /// <summary>The list of add-ons the last build for this computer's platform wrote beside them; null where there is none, or it cannot be read.</summary>
    private AddOnList? LastBuilt()
    {
        if (!HasGame)
        {
            return null;
        }

        string folder = PackBuilder.AddOnsBeside(GameBuilder.FolderFor(_home));
        foreach (string name in new[] { _settings.ListFor(Version), AddOnList.FileName })
        {
            string file = Path.Combine(folder, name);
            try
            {
                if (File.Exists(file))
                {
                    return AddOnList.Parse(File.ReadAllText(file));
                }
            }
            catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
            {
                // The project's files are gone by instead.
            }
        }

        return null;
    }

    /// <summary>
    /// What an add-on not yet built is taken to weigh: the length of its files, and of everything
    /// their scenes and prefabs name, followed through, as the build packs them with it.
    /// </summary>
    private static long SizeOf(AssetDatabase database, IEnumerable<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>(paths);
        long size = 0;
        while (queue.TryDequeue(out string? path))
        {
            if (!seen.Add(path) || database.FileOf(path) is not { } file || !File.Exists(file))
            {
                continue;
            }

            size += new FileInfo(file).Length;
            if (!path.EndsWith(Abyss.Core.Scenes.SceneFile.SceneExtension, StringComparison.OrdinalIgnoreCase)
                && !path.EndsWith(Abyss.Core.Scenes.SceneFile.PrefabExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                foreach (string next in SceneReferences.Reached(Abyss.Core.Scenes.SceneJson.Parse(File.ReadAllText(file)), database))
                {
                    queue.Enqueue(next);
                }
            }
            catch (Exception unread) when (unread is Abyss.Core.Scenes.SceneFormatException or JsonException or IOException)
            {
                // Weighed as its own file alone.
            }
        }

        return size;
    }

    /// <summary>
    /// What Build And Run starts for a game just built: a desktop game's executable, with
    /// <c>--content http://127.0.0.1:8790/win64-addons/</c> while <see cref="Serve"/> is on and the
    /// build made add-ons, so it downloads them from the editor's <see cref="Server"/> as from a host;
    /// a web game's page as the server serves it, <c>?content=/web-addons/</c> after it so. The server
    /// is started for a web game whatever <see cref="Serve"/> says, as a page loads nothing opened as
    /// a file; null where it could not be.
    /// </summary>
    /// <param name="built">The game's build.</param>
    public (string Start, string? Arguments)? RunOf(GameBuilt built)
    {
        ArgumentNullException.ThrowIfNull(built);
        if (built.Executable is not { } executable)
        {
            return null;
        }

        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(built.Folder));
        string addOns = built.Pack?.AddOns is { Length: > 0 } made ? made : PackBuilder.AddOnsBeside(folder);
        bool web = executable.EndsWith(".html", StringComparison.OrdinalIgnoreCase);

        (string root, bool served) = ServedFrom(folder, addOns);
        if (!web && !served)
        {
            return (executable, null);
        }

        if (!Started(root))
        {
            return web ? null : (executable, null);
        }

        Uri address = Server.Address!;
        string content = $"/{Uri.EscapeDataString(Path.GetFileName(addOns))}/";
        if (web)
        {
            string page = string.Join('/', Path.GetRelativePath(root, executable).Split(Path.DirectorySeparatorChar).Select(Uri.EscapeDataString));
            return (served ? $"{address}{page}?content={content}" : $"{address}{page}", null);
        }

        return (executable, $"--content {address.ToString().TrimEnd('/')}{content}");
    }

    /// <summary>
    /// Where a game built for a phone, or its simulator, downloads its add-ons from, for Build And
    /// Run to give it as <c>--content</c>: the editor's <see cref="Server"/>, while <see cref="Serve"/>
    /// is on and the build made add-ons, <c>http://192.168.1.20:8790/ios-addons/</c> at this
    /// computer's address on the network for a <paramref name="device"/>, which cannot reach this
    /// computer's own; null where the game downloads them as it ships, or the server could not be
    /// reached.
    /// </summary>
    /// <param name="built">The game's build.</param>
    /// <param name="device">Whether it plays on a device, not on this computer.</param>
    public string? ContentFor(GameBuilt built, bool device)
    {
        ArgumentNullException.ThrowIfNull(built);
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(built.Folder));
        string addOns = built.Pack?.AddOns is { Length: > 0 } made ? made : PackBuilder.AddOnsBeside(folder);
        (string root, bool served) = ServedFrom(folder, addOns);
        if (!served || !Started(root))
        {
            return null;
        }

        if ((device ? Server.NetworkAddress : Server.Address) is not { } address)
        {
            Log.Write(LogSeverity.Warning, Source, "the game downloads its add-ons as it ships: this computer has no address on a network for the device to reach the editor's server at");
            return null;
        }

        return $"{address.ToString().TrimEnd('/')}/{Uri.EscapeDataString(Path.GetFileName(addOns))}/";
    }

    /// <summary>
    /// The folder a build of <paramref name="folder"/> is served from, beside its add-ons in
    /// <paramref name="addOns"/>, and whether they are served: while <see cref="Serve"/> is on, and
    /// they are there.
    /// </summary>
    private (string Root, bool Served) ServedFrom(string folder, string addOns)
    {
        string root = Path.GetDirectoryName(folder) ?? folder;
        bool served = _serve && Directory.Exists(addOns) && Path.GetDirectoryName(Path.GetFullPath(addOns)) is { } beside && Same(beside, root);
        return (root, served);
    }

    /// <summary>Stops the editor's server.</summary>
    public void Dispose() => Server.Dispose();

    private static bool Same(string one, string other) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>The server serving the game's builds while <see cref="Serve"/> is on; stopped otherwise.</summary>
    private void Served()
    {
        if (!_serve || !HasGame)
        {
            Server.Stop();
            return;
        }

        Started(Path.Combine(_home, GameBuilder.BuildsFolder));
    }

    /// <summary>Has the server serve <paramref name="root"/>, started where it was not, to the network while <see cref="Serve"/> is on; says whether it serves it.</summary>
    private bool Started(string root)
    {
        Server.Speed = _speed;
        Server.Slows = AddOnFile;
        try
        {
            Server.Start(root, network: _serve);
            return true;
        }
        catch (System.Net.Sockets.SocketException refused)
        {
            Log.Write(LogSeverity.Error, Source, $"the editor's server could not be started on this computer: {refused.Message}");
            return false;
        }
    }

    /// <summary>Whether a file the server sends is an add-on's, or a list of them: in a folder a build made its add-ons in, <c>win64-addons</c>, which the Test Server's speed slows.</summary>
    private static bool AddOnFile(string file) =>
        Path.GetFileName(Path.GetDirectoryName(file))?.EndsWith("-addons", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Reads the Test Server and Play's add-ons from the project's cache folder: as they start where none is kept, or it cannot be read.</summary>
    private void ReadTesting()
    {
        (_serve, _speed, _toDownload) = (false, 0, false);
        if (!HasGame || TextureCache.MakeFolder(_home, out _) is not { } cache)
        {
            return;
        }

        string file = Path.Combine(cache, TestingFile);
        try
        {
            if (!File.Exists(file))
            {
                return;
            }

            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(file));
            if (read.RootElement is not { ValueKind: JsonValueKind.Object } root)
            {
                return;
            }

            _serve = root.TryGetProperty("serve", out JsonElement serve) && serve.ValueKind == JsonValueKind.True;
            _speed = root.TryGetProperty("speed", out JsonElement speed) && speed.ValueKind == JsonValueKind.Number && speed.TryGetInt64(out long bytes) && Speeds.Contains(bytes) ? bytes : 0;
            _toDownload = root.TryGetProperty("play", out JsonElement play) && play.ValueKind == JsonValueKind.String && play.GetString() == "toDownload";
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{TestingFile} could not be read, so the Test Server is off and Play has every add-on: {refused.Message}");
        }
    }

    /// <summary>Keeps the Test Server and Play's add-ons in the project's cache folder.</summary>
    private void WriteTesting()
    {
        if (TextureCache.MakeFolder(_home, out _) is not { } cache)
        {
            return;
        }

        string file = Path.Combine(cache, TestingFile);
        try
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteBoolean("serve", _serve);
                writer.WriteNumber("speed", _speed);
                writer.WriteString("play", _toDownload ? "toDownload" : "attached");
                writer.WriteEndObject();
            }

            File.WriteAllBytes(file, stream.ToArray());
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{TestingFile} could not be written, so the next start has the Test Server off and every add-on: {refused.Message}");
        }
    }

    private void Changed()
    {
        try
        {
            _settings.Write(_home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{AddOnSettings.PathName} could not be written: {refused.Message}");
        }
    }
}
