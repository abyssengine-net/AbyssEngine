using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using Identified = (
    Abyss.Core.AssetGuid Id,
    Abyss.Core.ImportSettings Settings,
    Abyss.Core.AssetAddress? Address,
    Abyss.Core.ClipSettings Clips,
    Abyss.Core.MaterialRemap Materials,
    Abyss.Core.AudioImport Audio,
    Abyss.Core.SpriteSheet Sprites,
    Abyss.Core.ModelNames Named,
    Abyss.Core.TextImport Text,
    Abyss.Core.TexturePlatforms Platforms);

namespace Abyss.Core;

/// <summary>A file's identity, which outlives where the file happens to sit.</summary>
/// <remarks>
/// Unlike a <see cref="MeshId"/>, <see cref="MaterialId"/> or <see cref="ImageId"/>, indices one world built,
/// it means nothing at runtime and everything in a file: what a scene writes of a model and still finds
/// after it moved. Held as two halves of eight bytes, a <see cref="Guid"/>'s bytes read little-endian, so a
/// struct holding one (<see cref="PrefabRef"/>, <see cref="LocalizedString"/>) is laid out as two numbers.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct AssetGuid : IEquatable<AssetGuid>
{
    private readonly ulong _low;
    private readonly ulong _high;

    /// <summary>The identity <paramref name="value"/> is, minted once and never changed.</summary>
    public AssetGuid(Guid value)
    {
        Span<byte> bytes = stackalloc byte[16];
        value.TryWriteBytes(bytes);
        _low = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        _high = BinaryPrimitives.ReadUInt64LittleEndian(bytes[8..]);
    }

    private AssetGuid(ulong low, ulong high)
    {
        _low = low;
        _high = high;
    }

    /// <summary>The identity that names nothing.</summary>
    public static AssetGuid None => default;

    /// <summary>The identity, as a <see cref="Guid"/>.</summary>
    public Guid Value
    {
        get
        {
            Span<byte> bytes = stackalloc byte[16];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, _low);
            BinaryPrimitives.WriteUInt64LittleEndian(bytes[8..], _high);
            return new Guid(bytes);
        }
    }

    /// <summary>Whether this names anything.</summary>
    public bool Known => _low != 0 || _high != 0;

    /// <summary>Its first eight bytes, as a field that names an asset holds them.</summary>
    public ulong Low => _low;

    /// <summary>Its last eight bytes, as a field that names an asset holds them.</summary>
    public ulong High => _high;

    /// <summary>The identity of the two halves a field holds.</summary>
    public static AssetGuid FromHalves(ulong low, ulong high) => new(low, high);

    /// <summary>
    /// The identity of what an importer made of the file <paramref name="file"/> under
    /// <paramref name="label"/>, <c>items.csv#Sword</c>: the same at every build and wherever the file
    /// moves, so a reference to it holds as a file's does.
    /// </summary>
    /// <param name="file">The identity of the file imported.</param>
    /// <param name="label">What the import called it among what it made.</param>
    public static AssetGuid OfPart(AssetGuid file, string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        byte[] hash = Digests.Sha256(System.Text.Encoding.UTF8.GetBytes($"{file}#{label}"));
        return new AssetGuid(new Guid(hash.AsSpan(0, 16)));
    }

    /// <summary>Two names of one identity.</summary>
    public static bool operator ==(AssetGuid left, AssetGuid right) => left.Equals(right);

    /// <summary>Two names of different identities.</summary>
    public static bool operator !=(AssetGuid left, AssetGuid right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(AssetGuid other) => _low == other._low && _high == other._high;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is AssetGuid other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_low, _high);

    /// <summary>The form a file carries: thirty-two hex digits, no braces and no dashes.</summary>
    public override string ToString() => Value.ToString("N");

    /// <summary>Reads one back, or <see cref="None"/> if the text is not one.</summary>
    /// <param name="text">The text to read.</param>
    public static AssetGuid Parse(string? text) =>
        Guid.TryParseExact(text, "N", out Guid parsed) || Guid.TryParse(text, out parsed)
            ? new AssetGuid(parsed)
            : None;
}

/// <summary>The name and kind of every file under the asset root.</summary>
/// <remarks>
/// <para>
/// A path is not an identity: a scene naming <c>models/pyramid.gltf#Mesh0/Primitive0</c> would silently
/// lose the model when it moved. Bevy addresses assets by path, and its <c>AssetId::Uuid</c> is for
/// assets registered in code (bevy_asset 0.20.1, <c>src/id.rs:36</c>), so identities are the engine's own.
/// </para>
/// <para>
/// The identity lives in the engine's own sidecar, not Bevy's <c>.meta</c>: a meta picks its loader by a
/// type-name string (bevy_asset 0.20.1, <c>src/server/mod.rs:1438</c>), fails the load when it does not
/// parse (<c>:1419</c>), is read by default (<c>src/lib.rs:323</c>), and has a format Bevy may change
/// (<c>src/meta.rs:31</c>). The sidecar also holds the file's import settings, one per file, since Bevy
/// loads a path once and ignores a second call's settings (<c>src/server/mod.rs:1787</c>), and its
/// address and labels (<see cref="AddressOf"/>).
/// </para>
/// <para>A scan and three dictionaries: nothing is watched, cached or processed; rescan after a change.</para>
/// </remarks>
public sealed class AssetDatabase
{
    /// <summary>The extension of the file that holds a source's identity: not <c>.meta</c>, which Bevy reads as its own.</summary>
    public const string Sidecar = ".abyss";

    /// <summary>The version of the sidecar format this build writes and reads.</summary>
    /// <remarks>
    /// A sidecar of any other is refused rather than misread, and left as it is, so no two files are handed one
    /// identity.
    /// </remarks>
    public const int SidecarVersion = 1;

    private readonly Dictionary<string, AssetGuid> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<AssetGuid, string> _byId = [];

    private readonly Dictionary<string, ImportSettings> _settings =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where files that have moved used to be, and who they are; see <see cref="IdOf"/>.</summary>
    private readonly Dictionary<string, AssetGuid> _formerly = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The addressable files, by path; see <see cref="AddressOf"/>.</summary>
    private readonly Dictionary<string, AssetAddress> _addresses = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How each model whose clips say anything has them imported, by path; see <see cref="ClipsOf"/>.</summary>
    private readonly Dictionary<string, ClipSettings> _clips = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A model's clips and its meshes' parts by their names, as its import found them, by its path: see <see cref="ClipNamesOf"/> and <see cref="MeshPartsOf"/>.</summary>
    private readonly Dictionary<string, ModelNames> _named = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What importers made that a slot names by identity, <c>items.csv#Sword</c> - data assets and
    /// sounds - by their identities, as they were last worked out: each trusted only while its path
    /// still has that identity, and all worked out again from what the sidecars say where one is not
    /// there.
    /// </summary>
    private readonly Dictionary<AssetGuid, string> _parts = [];

    /// <summary>Each part's identity, by its file's and its label, worked out once: what <see cref="AssetGuid.OfPart"/> gives.</summary>
    private readonly Dictionary<(AssetGuid File, string Label), AssetGuid> _partIds = [];

    /// <summary>What each model any of whose materials is given a file is drawn with, by path; see <see cref="MaterialsOf"/>.</summary>
    private readonly Dictionary<string, MaterialRemap> _materials = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How each sound clip whose settings say anything is kept, by path; see <see cref="AudioOf"/>.</summary>
    private readonly Dictionary<string, AudioImport> _audio = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The Sprite Mode and slices of each image whose sidecar says either, by path; see <see cref="SpritesOf"/>.</summary>
    private readonly Dictionary<string, SpriteSheet> _sprites = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What each text file imported as something is imported as, by path; see <see cref="TextImportOf"/>.</summary>
    private readonly Dictionary<string, TextImport> _texts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What each texture some platform overrides is imported as there, by path; see <see cref="PlatformsOf"/>.</summary>
    private readonly Dictionary<string, TexturePlatforms> _platforms = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The addressable folders, by path; see <see cref="FolderOf"/>.</summary>
    private readonly Dictionary<string, AssetAddress> _folders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The identity in each folder's sidecar, kept as it is written again.</summary>
    private readonly Dictionary<string, AssetGuid> _folderIds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each address's file, the first by path where two have one; made when first asked, and again after a change.</summary>
    private Dictionary<string, string>? _addressed;

    /// <summary>Every addressable file, its own or through its folder; made when first asked, and again after a change.</summary>
    private List<(string Path, AssetAddress Address)>? _effective;

    /// <summary>Each addressable file's key, as a game's code names it; made when first asked, and again after a change.</summary>
    private Dictionary<string, string>? _keys;

    /// <summary>
    /// How many times the addresses have changed: a file ticked, renamed or labeled, or the folder read
    /// again. What lists them asks it, and lists them again when it has moved.
    /// </summary>
    public int AddressVersion { get; private set; }

    /// <summary>The packages whose files are known too, by id, and the folder of each that its files are in; see <see cref="UsePackages"/>.</summary>
    private readonly SortedDictionary<string, string> _packages = new(StringComparer.Ordinal);

    /// <summary>Each package's namespace, by its id, where it names one: what its keys are in; see <see cref="NamePackages"/>.</summary>
    private Dictionary<string, string> _namespaces = new(StringComparer.Ordinal);

    private AssetDatabase(string root) => Root = root;

    /// <summary>The folder every path is relative to, but a package's; see <see cref="UsePackages"/>.</summary>
    public string Root { get; }

    /// <summary>The packages whose files are known too, each by id, and the folder its files are in.</summary>
    public IReadOnlyDictionary<string, string> Packages => _packages;

    /// <summary>
    /// Knows the files of <paramref name="packages"/> too, from the next <see cref="Refresh"/> on, in place of any
    /// it knew: each under its own folder (a package's <c>assets</c>, or <c>shaders</c>), named after the
    /// package's id, <c>acme.physics://models/rock.glb</c> (<see cref="PackagePath"/>). None without a root.
    /// </summary>
    /// <returns>Whether that is other packages than it knew, so it is worth reading again.</returns>
    public bool UsePackages(IEnumerable<(string Id, string Folder)> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);

        SortedDictionary<string, string> now = new(StringComparer.Ordinal);
        if (Root.Length > 0)
        {
            foreach ((string id, string folder) in packages)
            {
                if (PackagePath.IsId(id))
                {
                    now[id] = Path.GetFullPath(folder);
                }
            }
        }

        if (now.Count == _packages.Count && now.All(package => _packages.TryGetValue(package.Key, out string? was) && string.Equals(was, package.Value, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        _packages.Clear();
        foreach ((string id, string folder) in now)
        {
            _packages[id] = folder;
        }

        return true;
    }

    /// <summary>
    /// Says each package's namespace, by its id, which its keys are in: <c>Acme.Demo.Addresses.Rock</c>
    /// (<see cref="KeyOf(string)"/>). A package not named is in the namespace its id spells
    /// (<see cref="PackageManifest.NamespaceOf"/>).
    /// </summary>
    public void NamePackages(IReadOnlyDictionary<string, string> namespaces)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        _namespaces = new Dictionary<string, string>(namespaces, StringComparer.Ordinal);
        _keys = null;
    }

    /// <summary>
    /// The file on the disk a path names, without its label: under <see cref="Root"/>, or under its
    /// package's folder; null for a database with no root, or a path in a package it does not know.
    /// </summary>
    public string? FileOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        (string? package, string inside) = PackagePath.Split(Source(path));
        string? folder = package is null ? (Root.Length > 0 ? Root : null) : _packages.GetValueOrDefault(package);
        return folder is null ? null : Path.Combine(folder, inside.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>The file on the disk a path names: as <see cref="FileOf"/> finds it, or under <see cref="Root"/> as it is written where that finds none.</summary>
    public string OnDisk(string path) => FileOf(path) ?? Path.Combine(Root, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// The folder a path is in on the disk and its path there: <see cref="Root"/> and the path as it
    /// is, or its package's folder and the path after its id. A path in a package not known is in
    /// the root, as it is written.
    /// </summary>
    public (string Root, string Inside) Located(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        (string? package, string inside) = PackagePath.Split(path);
        return package is not null && _packages.TryGetValue(package, out string? folder) ? (folder, inside) : (Root, path);
    }

    /// <summary>The project's root and each package's folder, each with what its paths start with: nothing for the root, a package's id and <c>://</c> for a package's.</summary>
    private IEnumerable<(string Prefix, string Folder)> Folders()
    {
        yield return (string.Empty, Root);
        foreach ((string id, string folder) in _packages)
        {
            if (Directory.Exists(folder))
            {
                yield return (PackagePath.Join(id, string.Empty), folder);
            }
        }
    }

    /// <summary>How many files are known.</summary>
    public int Count => _byPath.Count;

    /// <summary>
    /// Anything that went wrong during the last scan, never fatal: a sidecar that cannot be read or written
    /// costs that one file its identity, and its path still works.
    /// </summary>
    public IReadOnlyList<string> Notes { get; private set; } = [];

    /// <summary>Scans a folder, giving every file in it an identity and keeping the ones it has.</summary>
    /// <param name="root">The asset root.</param>
    /// <param name="mint">Whether to write a sidecar for a file that has none; false for a read-only scan, as a game's.</param>
    /// <exception cref="DirectoryNotFoundException">The root does not exist.</exception>
    public static AssetDatabase Open(string root, bool mint = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);

        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"The asset root '{root}' does not exist.");
        }

        var database = new AssetDatabase(Path.GetFullPath(root));
        database.Refresh(mint);
        return database;
    }

    /// <summary>An empty database, for a caller with no folder to scan: scenes read and written by paths alone.</summary>
    public static AssetDatabase Empty { get; } = new(string.Empty);

    /// <summary>Scans the root again, keeping the identities of files that are still there.</summary>
    /// <param name="mint">Whether to give a file with no sidecar one.</param>
    public void Refresh(bool mint = true)
    {
        // Where everything was, to see what has moved since.
        Dictionary<string, AssetGuid> before = new(_byPath, StringComparer.OrdinalIgnoreCase);

        _byPath.Clear();
        _byId.Clear();
        _settings.Clear();
        _addresses.Clear();
        _clips.Clear();
        _named.Clear();
        _materials.Clear();
        _audio.Clear();
        _sprites.Clear();
        _texts.Clear();
        _platforms.Clear();
        _folders.Clear();
        _folderIds.Clear();
        AddressesChanged();

        if (Root.Length == 0)
        {
            Notes = [];
            return;
        }

        List<string> notes = [];

        var found = new List<(string File, string Relative, Identified Said)>();
        foreach ((string prefix, string folder) in Folders())
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                if (!Path.GetExtension(file).Equals(Sidecar, StringComparison.OrdinalIgnoreCase))
                {
                    // Forward slashes and relative, because that is what a path means everywhere
                    // else in this engine: the asset root is Bevy's and Bevy joins with forward
                    // slashes. A package's after its id.
                    string relative = prefix + Path.GetRelativePath(folder, file).Replace('\\', '/');
                    found.Add((file, relative, Identify(file, relative, mint, notes)));
                }
            }
        }

        // Which of several files with one identity keeps it, decided before any is taken, as the order
        // they were found in is the file system's: by name on Windows, so a copy named before its
        // original would otherwise take the original's identity and address.
        var keepers = new Dictionary<AssetGuid, string>();
        foreach (IGrouping<AssetGuid, (string File, string Relative, Identified Said)> sharing in found
            .Where(each => each.Said.Id.Known)
            .GroupBy(each => each.Said.Id)
            .Where(sharing => sharing.Skip(1).Any()))
        {
            keepers[sharing.Key] = Keeper([.. sharing.Select(each => (each.File, each.Relative))], sharing.Key, before);
        }

        foreach ((string file, string relative, Identified said) in found)
        {
            Take(file, relative, said, keepers.GetValueOrDefault(said.Id), mint, notes);
        }

        ReadFolders(notes);
        Remember(before);
        Notes = notes;
    }

    /// <summary>
    /// Which of several files sharing <paramref name="id"/> keeps it: the one the database knew by it before
    /// this scan, as a file copied beside it while the editor runs was not; else the one made first, the
    /// file or its sidecar, as a copy made outside the editor is made new; else the first by its path.
    /// </summary>
    private static string Keeper(IReadOnlyList<(string File, string Relative)> sharing, AssetGuid id, Dictionary<string, AssetGuid> before)
    {
        foreach ((_, string relative) in sharing)
        {
            if (before.TryGetValue(relative, out AssetGuid was) && was == id)
            {
                return relative;
            }
        }

        return sharing
            .OrderBy(each => Made(each.File))
            .ThenBy(each => each.Relative, StringComparer.Ordinal)
            .First()
            .Relative;
    }

    /// <summary>When a file was made: the earlier of it and its sidecar; the latest time there is where neither says.</summary>
    private static DateTime Made(string file)
    {
        DateTime made = DateTime.MaxValue;
        foreach (string path in new[] { file, SidecarFor(file) })
        {
            try
            {
                if (File.Exists(path) && CreatedAt(path) is var created && created < made)
                {
                    made = created;
                }
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                // Unreadable times say nothing: the path decides.
            }
        }

        return made;
    }

    /// <summary>
    /// When a file was made. .NET on Linux reads no birth time: it gives the older of the last write and the last
    /// change, and a copy that keeps its original's last write, as <c>cp -p</c> and file managers make one, then has
    /// its original's time. On a Mac, a copy is a clone that keeps its original's birth time, as .NET's
    /// <c>File.Copy</c> and Finder's Duplicate make one. So on both the time is read through the engine, which knows
    /// when such a copy was made.
    /// </summary>
    private static DateTime CreatedAt(string path)
    {
        if ((OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            && Abyss.Native.AbyssFfi.abyss_file_made(path, out long nanoseconds, out byte found) == Abyss.Native.AbyssStatus.Ok
            && found != 0)
        {
            return DateTime.UnixEpoch.AddTicks(nanoseconds / 100);
        }

        return File.GetCreationTimeUtc(path);
    }

    /// <summary>
    /// Knows the file <paramref name="file"/> by <paramref name="relative"/>, as its sidecar <paramref name="said"/>;
    /// one whose identity <paramref name="keeper"/>, another file, keeps given its own where <paramref name="mint"/>
    /// says to.
    /// </summary>
    private void Take(string file, string relative, Identified said, string? keeper, bool mint, List<string> notes)
    {
        (AssetGuid id, ImportSettings settings, AssetAddress? address, ClipSettings clips, MaterialRemap materials, AudioImport audio, SpriteSheet sprites, ModelNames named, TextImport text, TexturePlatforms platforms) = said;

        if (!id.Known)
        {
            return;
        }

        if (keeper is not null && keeper != relative)
        {
            // Two files with one identity, as copying a file with its sidecar makes: the one that keeps it was
            // chosen (see Keeper), and this one mints its own, not addressable, so one address does not name
            // two files.
            notes.Add($"'{relative}' has the same id as '{keeper}', so it was given a new one");
            id = Mint(file, relative, settings, notes, clips: clips, materials: materials, audio: audio, sprites: sprites, named: named, text: text, platforms: platforms);
            address = null;

            if (!id.Known)
            {
                return;
            }
        }

        _byPath[relative] = id;
        _byId[id] = relative;

        if (!settings.SaysNothing)
        {
            _settings[relative] = settings;
        }

        if (address is not null)
        {
            _addresses[relative] = address;
        }

        if (!clips.SaysNothing)
        {
            _clips[relative] = clips;
        }

        if (!named.SaysNothing)
        {
            _named[relative] = named;
        }

        if (!materials.SaysNothing)
        {
            _materials[relative] = materials;
        }

        if (!audio.SaysNothing)
        {
            _audio[relative] = audio;
        }

        if (!sprites.SaysNothing)
        {
            _sprites[relative] = sprites;
        }

        if (!text.SaysNothing)
        {
            _texts[relative] = text;
        }

        if (!platforms.SaysNothing)
        {
            _platforms[relative] = platforms;
        }
    }

    /// <summary>The identity of a file, or <see cref="AssetGuid.None"/> if it is not known.</summary>
    /// <remarks>
    /// A file that moved, as a <see cref="Refresh"/> finds its identity elsewhere, is known by where it was too,
    /// while this database is open and nothing has taken the place: a scene loaded before the move names it
    /// by its old path, and a save must still write its identity. A file there now always answers for its
    /// path; one gone takes its old paths with it.
    /// </remarks>
    /// <param name="path">
    /// A path relative to the root, with forward slashes, with or without a sub-asset label: the file's
    /// identity, or, for a data asset or a sound an importer made of it, <c>items.csv#Sword</c>, that
    /// asset's own.
    /// </param>
    public AssetGuid IdOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string source = Source(path);
        if (!_byPath.TryGetValue(source, out AssetGuid id) && !_formerly.TryGetValue(source, out id))
        {
            return AssetGuid.None;
        }

        return Label(path) is { } label && MadeOwned(_byId.GetValueOrDefault(id) ?? source, label) ? PartOf(id, label) : id;
    }

    /// <summary>
    /// Where a file is now, or a data asset, a sound, a clip or a prefab an importer made of one, <c>items.csv#Sword</c>;
    /// <c>null</c> if nothing here carries that identity.
    /// </summary>
    /// <param name="id">The identity a file, a data asset or a sound was written down under.</param>
    public string? PathOf(AssetGuid id)
    {
        if (_byId.TryGetValue(id, out string? path))
        {
            return path;
        }

        lock (_parts)
        {
            if (_parts.TryGetValue(id, out string? part) && IdOf(part) == id)
            {
                return part;
            }

            _parts.Clear();
            foreach ((string named, AssetGuid owned) in Parts)
            {
                _parts[owned] = named;
            }

            return _parts.GetValueOrDefault(id);
        }
    }

    /// <summary>
    /// Everything importers made that has an identity of its own - each data asset, sound, clip and prefab, by its
    /// path, <c>items.csv#Sword</c>, and its identity - as the sidecars say: what the engine is told
    /// beside <see cref="Files"/>, so a slot naming one finds it.
    /// </summary>
    public IEnumerable<(string Path, AssetGuid Id)> Parts
    {
        get
        {
            List<(string Path, AssetGuid Id)> parts = [];
            foreach ((string source, ModelNames names) in _named)
            {
                foreach (MadeAsset made in names.Made)
                {
                    if (Owned(made.Kind) && _byPath.TryGetValue(source, out AssetGuid file))
                    {
                        parts.Add(($"{source}#{made.Label}", PartOf(file, made.Label)));
                    }
                }
            }

            return parts;
        }
    }

    /// <summary>Whether what an importer makes of <paramref name="kind"/> has an identity of its own, which a slot names it by: a data asset, a sound, a clip and a prefab.</summary>
    private static bool Owned(ImportedKind kind) => kind is ImportedKind.Data or ImportedKind.Sound or ImportedKind.Clip or ImportedKind.Prefab;

    /// <summary>Whether an importer made something with an identity of its own called <paramref name="label"/> of the file at <paramref name="source"/>, as its sidecar says.</summary>
    private bool MadeOwned(string source, string label)
    {
        foreach (MadeAsset made in NamesOf(source).Made)
        {
            if (Owned(made.Kind) && made.Label == label)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The identity of the part <paramref name="label"/> of the file <paramref name="file"/>, worked out once.</summary>
    private AssetGuid PartOf(AssetGuid file, string label)
    {
        lock (_partIds)
        {
            if (!_partIds.TryGetValue((file, label), out AssetGuid part))
            {
                part = AssetGuid.OfPart(file, label);
                _partIds[(file, label)] = part;
            }

            return part;
        }
    }

    /// <summary>Every file the database knows, by its path relative to the root and its identity, in no order.</summary>
    public IEnumerable<(string Path, AssetGuid Id)> Files => _byPath.Select(file => (file.Key, file.Value));

    /// <summary>
    /// How a file says it should be read, or <see cref="ImportSettings.NothingSaid"/>, also for a path nothing
    /// here knows. The label is ignored: settings belong to the file.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public ImportSettings SettingsOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        return _settings.TryGetValue(Source(path), out ImportSettings settings)
            ? settings
            : ImportSettings.NothingSaid;
    }

    /// <summary>
    /// Writes down how a file should be read, keeping its identity, or giving it one. Nothing loaded already
    /// changes: a handle keeps the settings it was made with, as Bevy's reload re-applies them
    /// (bevy_asset 0.20.1, <c>src/server/mod.rs:576-583</c>).
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    /// <param name="settings">How the file should be read from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool Set(string path, ImportSettings settings) => Set(path, settings, ClipsOf(path));

    /// <summary>
    /// How a model's clips are imported - whether at all, and which loop - or
    /// <see cref="ClipSettings.Default"/>. The label is ignored, as it is for <see cref="SettingsOf"/>.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public ClipSettings ClipsOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _clips.GetValueOrDefault(Source(path)) ?? ClipSettings.Default;
    }

    /// <summary>
    /// A model's clips by their names, as its import found them and its sidecar keeps them: what the
    /// build names the keys of its clips by, <c>Addresses.Fox.Walk</c>, which it cannot read from the
    /// model itself. None for a model not imported since, or with no clips.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public IReadOnlyList<string> ClipNamesOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return NamesOf(Source(path)).Clips;
    }

    /// <summary>
    /// A model's meshes' parts by their names, as its import found them and its sidecar keeps them:
    /// what the build names the keys of its meshes by, <c>Addresses.Models.Door.Meshes.Frame</c>,
    /// which it cannot read from the model itself. None for a model not imported since.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public IReadOnlyList<MeshPartName> MeshPartsOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return NamesOf(Source(path)).Meshes;
    }

    /// <summary>
    /// A model's materials by their labels and names, as its import found them and its sidecar keeps
    /// them: what the build names the keys of its materials by, <c>Addresses.Models.Door.Materials.Stone</c>,
    /// which it cannot read from the model itself. None for a model not imported since.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public IReadOnlyList<MaterialSlotName> MaterialSlotsOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return NamesOf(Source(path)).Materials;
    }

    /// <summary>
    /// A model's blend shapes by their names and places, as its import found them and its sidecar
    /// keeps them: what the build names their keys by, <c>Addresses.Face.BlendShapes.Smile</c>, which
    /// it cannot read from the model itself. None for a model not imported since, or with none.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public IReadOnlyList<BlendShapeName> BlendShapesOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return NamesOf(Source(path)).Shapes;
    }

    /// <summary>
    /// The bakers a model's meshes are baked by as it is imported, by their names, as its sidecar
    /// keeps them (<see cref="Schedule.BakeInEditor"/>): <c>abyss.physics3d</c> for the shapes its
    /// Mesh Collider 3Ds are made of. None for a model baked by none.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public IReadOnlyList<string> BakesOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return NamesOf(Source(path)).Bakes;
    }

    /// <summary>
    /// Writes down the bakers a model's meshes are baked by, keeping everything else its sidecar
    /// says; nothing is written where they are what it keeps already.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="bakes">The bakers' names, kept each once in the order of their names: each bakes a file of its own, so the order they are ticked in says nothing.</param>
    /// <returns>Whether they are written; a complaint is in <see cref="Notes"/> where they could not be.</returns>
    public bool SetBakes(string path, IReadOnlyList<string> bakes)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(bakes);

        string source = Source(path);
        ModelNames was = NamesOf(source);
        ModelNames names = was with { Bakes = [.. bakes.Where(baker => baker.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)] };
        if (was.Same(names))
        {
            return true;
        }

        bool held = _named.ContainsKey(source);
        if (names.SaysNothing)
        {
            _named.Remove(source);
        }
        else
        {
            _named[source] = names;
        }

        if (Set(source, SettingsOf(source), ClipsOf(source), MaterialsOf(source), AudioOf(source), SpritesOf(source)))
        {
            return true;
        }

        if (held)
        {
            _named[source] = was;
        }
        else
        {
            _named.Remove(source);
        }

        return false;
    }

    /// <summary>
    /// What a package's importer of a file is set to, its settings' fields as a JSON object, as its
    /// sidecar keeps them; null where nothing is set, which is the settings' own start.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public string? ImporterSettingsOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return NamesOf(Source(path)).Importer;
    }

    /// <summary>
    /// What a package's or the game's importer made of a file the last time it imported it, in order, as
    /// its sidecar keeps them: what its keys are made of. None for a file not imported by one.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public IReadOnlyList<MadeAsset> MadeOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return NamesOf(Source(path)).Made;
    }

    /// <summary>
    /// Writes down what an importer made of a file, keeping everything else its sidecar says; nothing is
    /// written where it is what it keeps already.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="made">What it made, in order.</param>
    /// <returns>Whether it is written; a complaint is in <see cref="Notes"/> where it could not be.</returns>
    public bool SetMade(string path, IReadOnlyList<MadeAsset> made)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(made);
        string source = Source(path);
        ModelNames was = NamesOf(source);
        return WriteNames(source, was, was with { Made = [.. made] });
    }

    /// <summary>
    /// Writes down what a package's importer of a file is set to, keeping everything else its sidecar
    /// says; nothing is written where it is what it keeps already.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="settings">The settings' fields as a JSON object; null for none set.</param>
    /// <returns>Whether they are written; a complaint is in <see cref="Notes"/> where they could not be.</returns>
    /// <exception cref="ArgumentException"><paramref name="settings"/> is not a JSON object.</exception>
    public bool SetImporterSettings(string path, string? settings)
    {
        ArgumentNullException.ThrowIfNull(path);
        string? compact = null;
        if (settings is not null)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(settings);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new ArgumentException("An importer's settings are a JSON object.", nameof(settings));
                }

                compact = Compact(document.RootElement);
            }
            catch (JsonException refused)
            {
                throw new ArgumentException($"An importer's settings are a JSON object: {refused.Message}", nameof(settings), refused);
            }
        }

        string source = Source(path);
        ModelNames was = NamesOf(source);
        return WriteNames(source, was, was with { Importer = compact });
    }

    /// <summary>
    /// Writes a file's sidecar with <paramref name="names"/> in place of <paramref name="was"/>, keeping
    /// everything else it says; nothing where they are the same, and <paramref name="was"/> kept where it
    /// could not be written.
    /// </summary>
    /// <returns>Whether it is written; a complaint is in <see cref="Notes"/> where it could not be.</returns>
    private bool WriteNames(string source, ModelNames was, ModelNames names)
    {
        if (was.Same(names))
        {
            return true;
        }

        bool held = _named.ContainsKey(source);
        if (names.SaysNothing)
        {
            _named.Remove(source);
        }
        else
        {
            _named[source] = names;
        }

        if (Set(source, SettingsOf(source), ClipsOf(source), MaterialsOf(source), AudioOf(source), SpritesOf(source)))
        {
            return true;
        }

        if (held)
        {
            _named[source] = was;
        }
        else
        {
            _named.Remove(source);
        }

        return false;
    }

    /// <summary>What a model's sidecar keeps of its import, by its path relative to the root.</summary>
    private ModelNames NamesOf(string source) => _named.GetValueOrDefault(source) ?? ModelNames.None;

    /// <summary>
    /// A video's sound tracks, as the editor read them from its header and its sidecar keeps them: what
    /// the build names the keys of its tracks by, <c>Addresses.Cutscenes.Intro.Tracks.Music</c>, which it
    /// cannot read from the video itself. None for a video not read since, or with no sound.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    public IReadOnlyList<VideoTrackName> VideoTracksOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return NamesOf(Source(path)).Tracks;
    }

    /// <summary>
    /// Writes down a video's sound tracks, as its header lists them, keeping everything else its
    /// sidecar says; nothing is written where they are what it keeps already, so a video read again
    /// unchanged leaves its sidecar alone.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="tracks">Its sound tracks, in the file's order: <see cref="VideoTrackName.Of"/>.</param>
    /// <returns>Whether they are written; a complaint is in <see cref="Notes"/> where they could not be.</returns>
    public bool SetVideoTracks(string path, IReadOnlyList<VideoTrackName> tracks)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(tracks);

        string source = Source(path);
        ModelNames was = NamesOf(source);
        ModelNames names = was with { Tracks = [.. tracks] };
        if (was.Same(names))
        {
            return true;
        }

        bool held = _named.ContainsKey(source);
        if (names.SaysNothing)
        {
            _named.Remove(source);
        }
        else
        {
            _named[source] = names;
        }

        if (Set(source, SettingsOf(source), ClipsOf(source), MaterialsOf(source), AudioOf(source), SpritesOf(source)))
        {
            _keys = null;
            return true;
        }

        if (held)
        {
            _named[source] = was;
        }
        else
        {
            _named.Remove(source);
        }

        return false;
    }

    /// <summary>
    /// Writes down a model's clips by their names, as its import found them, keeping everything else
    /// its sidecar says; nothing is written where they are what it keeps already, so a model imported
    /// again unchanged leaves its sidecar alone.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="names">Its clips' names, in the order its import found them.</param>
    /// <returns>Whether they are written; a complaint is in <see cref="Notes"/> where they could not be.</returns>
    public bool SetClipNames(string path, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(path);
        return SetModelNames(path, names, MeshPartsOf(path), MaterialSlotsOf(path), BlendShapesOf(path));
    }

    /// <summary>
    /// Writes down a model's clips, its meshes' parts and its materials by their names, as its import
    /// found them, keeping everything else its sidecar says; nothing is written where they are what
    /// it keeps already, so a model imported again unchanged leaves its sidecar alone.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="clips">Its clips' names, in the order its import found them.</param>
    /// <param name="meshes">Its meshes' parts, in the order its import found them: <see cref="MeshPartName.Of"/>.</param>
    /// <param name="materials">Its materials, in the order its import found them: <see cref="MaterialSlotName.Of"/>.</param>
    /// <param name="shapes">Its meshes' blend shapes, each once, in the order its import found them: <see cref="BlendShapeName.Of"/>.</param>
    /// <returns>Whether they are written; a complaint is in <see cref="Notes"/> where they could not be.</returns>
    public bool SetModelNames(string path, IReadOnlyList<string> clips, IReadOnlyList<MeshPartName> meshes, IReadOnlyList<MaterialSlotName> materials, IReadOnlyList<BlendShapeName>? shapes = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(materials);

        string source = Source(path);
        var names = new ModelNames([.. clips], [.. meshes], [.. materials]) { Bakes = NamesOf(source).Bakes, Shapes = [.. shapes ?? []], Tracks = NamesOf(source).Tracks, Importer = NamesOf(source).Importer, Made = NamesOf(source).Made };
        if (NamesOf(source).Same(names))
        {
            return true;
        }

        ModelNames? was = _named.GetValueOrDefault(source);
        if (!names.SaysNothing)
        {
            _named[source] = names;
        }
        else
        {
            _named.Remove(source);
        }

        if (Set(source, SettingsOf(source), ClipsOf(source), MaterialsOf(source), AudioOf(source), SpritesOf(source)))
        {
            _keys = null;
            return true;
        }

        if (was is null)
        {
            _named.Remove(source);
        }
        else
        {
            _named[source] = was;
        }

        return false;
    }

    /// <summary>
    /// Writes down how a file should be read and, for a model, how its clips are imported, keeping
    /// the identity it already has; see <see cref="Set(string, ImportSettings)"/>.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    /// <param name="settings">How the file should be read from now on.</param>
    /// <param name="clips">How its clips are imported from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool Set(string path, ImportSettings settings, ClipSettings clips) => Set(path, settings, clips, MaterialsOf(path));

    /// <summary>
    /// The material files a model's own materials are drawn as instead of as its import describes
    /// them, or <see cref="MaterialRemap.None"/>. The label is ignored, as it is for
    /// <see cref="SettingsOf"/>.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public MaterialRemap MaterialsOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _materials.GetValueOrDefault(Source(path)) ?? MaterialRemap.None;
    }

    /// <summary>
    /// Writes down how a file should be read and, for a model, how its clips are imported and what
    /// its materials are drawn as, keeping the identity it already has; see
    /// <see cref="Set(string, ImportSettings)"/>.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    /// <param name="settings">How the file should be read from now on.</param>
    /// <param name="clips">How its clips are imported from now on.</param>
    /// <param name="materials">What its materials are drawn as from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool Set(string path, ImportSettings settings, ClipSettings clips, MaterialRemap materials) =>
        Set(path, settings, clips, materials, AudioOf(path));

    /// <summary>
    /// How a sound clip is kept, or <see cref="AudioImport.Default"/>. The label is ignored, as it is
    /// for <see cref="SettingsOf"/>.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public AudioImport AudioOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _audio.GetValueOrDefault(Source(path)) ?? AudioImport.Default;
    }

    /// <summary>
    /// Writes down how a sound clip is kept, keeping the identity it already has and what else its
    /// sidecar says; see <see cref="Set(string, ImportSettings)"/>.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="audio">How the clip is kept from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool SetAudio(string path, AudioImport audio) =>
        Set(path, SettingsOf(path), ClipsOf(path), MaterialsOf(path), audio);

    /// <summary>
    /// Writes down everything a file's sidecar says of how it is read, keeping the identity it
    /// already has; see <see cref="Set(string, ImportSettings)"/>.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    /// <param name="settings">How the file should be read from now on.</param>
    /// <param name="clips">How its clips are imported from now on.</param>
    /// <param name="materials">What its materials are drawn as from now on.</param>
    /// <param name="audio">How a sound clip is kept from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool Set(string path, ImportSettings settings, ClipSettings clips, MaterialRemap materials, AudioImport audio) =>
        Set(path, settings, clips, materials, audio, SpritesOf(path));

    /// <summary>
    /// How an image is drawn as sprites - its Sprite Mode - and the slices it is cut into, or
    /// <see cref="SpriteSheet.None"/>. The label is ignored, as it is for <see cref="SettingsOf"/>.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public SpriteSheet SpritesOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _sprites.GetValueOrDefault(Source(path)) ?? SpriteSheet.None;
    }

    /// <summary>
    /// Writes down an image's Sprite Mode and slices, keeping the identity it already has and what
    /// else its sidecar says; see <see cref="Set(string, ImportSettings)"/>.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="sprites">Its Sprite Mode and slices from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool SetSprites(string path, SpriteSheet sprites) =>
        Set(path, SettingsOf(path), ClipsOf(path), MaterialsOf(path), AudioOf(path), sprites);

    /// <summary>What a text file is imported as, or <see cref="TextImport.Default"/>.</summary>
    /// <param name="path">A path relative to the root.</param>
    public TextImport TextImportOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _texts.GetValueOrDefault(Source(path)) ?? TextImport.Default;
    }

    /// <summary>
    /// Every text file imported as a license, each by its path and what it says of the license, in
    /// order of their paths: what a build writes into the notices beside the game.
    /// </summary>
    public IReadOnlyList<(string Path, TextImport License)> Licenses =>
        [.. _texts.Where(text => text.Value.IsLicense).OrderBy(text => text.Key, StringComparer.OrdinalIgnoreCase).Select(text => (text.Key, text.Value))];

    /// <summary>
    /// Writes down what a text file is imported as, keeping the identity it already has and what
    /// else its sidecar says; see <see cref="Set(string, ImportSettings)"/>.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="text">What it is imported as from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool SetTextImport(string path, TextImport text)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(text);

        string source = Source(path);
        TextImport? was = _texts.GetValueOrDefault(source);
        if (text.SaysNothing)
        {
            _texts.Remove(source);
        }
        else
        {
            _texts[source] = text;
        }

        if (Set(source, SettingsOf(source), ClipsOf(source), MaterialsOf(source), AudioOf(source), SpritesOf(source)))
        {
            return true;
        }

        if (was is null)
        {
            _texts.Remove(source);
        }
        else
        {
            _texts[source] = was;
        }

        return false;
    }

    /// <summary>What a texture is imported as on each platform that overrides its Default, or <see cref="TexturePlatforms.None"/>.</summary>
    /// <param name="path">A path relative to the root.</param>
    public TexturePlatforms PlatformsOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _platforms.GetValueOrDefault(Source(path)) ?? TexturePlatforms.None;
    }

    /// <summary>
    /// How a texture is imported for <paramref name="platform"/>: its settings with that platform's
    /// Max Size and Compression where its tab overrides them; see <see cref="TexturePlatforms.Apply"/>.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="platform">The platform it is imported for.</param>
    public ImportSettings SettingsFor(string path, TexturePlatform platform) =>
        PlatformsOf(path).Apply(SettingsOf(path), platform);

    /// <summary>
    /// Writes down what a texture is imported as on the platforms that override its Default, keeping
    /// the identity it already has and what else its sidecar says; see <see cref="Set(string, ImportSettings)"/>.
    /// </summary>
    /// <param name="path">A path relative to the root.</param>
    /// <param name="platforms">Its platforms' overrides from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool SetPlatforms(string path, TexturePlatforms platforms)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(platforms);

        string source = Source(path);
        TexturePlatforms? was = _platforms.GetValueOrDefault(source);
        Keep(source, platforms);
        if (Set(source, SettingsOf(source), ClipsOf(source), MaterialsOf(source), AudioOf(source), SpritesOf(source)))
        {
            return true;
        }

        Keep(source, was ?? TexturePlatforms.None);
        return false;

        void Keep(string at, TexturePlatforms kept)
        {
            if (kept.SaysNothing)
            {
                _platforms.Remove(at);
            }
            else
            {
                _platforms[at] = kept;
            }
        }
    }

    /// <summary>
    /// Writes down everything a file's sidecar says of how it is read, its slices too, keeping the
    /// identity it already has; see <see cref="Set(string, ImportSettings)"/>.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    /// <param name="settings">How the file should be read from now on.</param>
    /// <param name="clips">How its clips are imported from now on.</param>
    /// <param name="materials">What its materials are drawn as from now on.</param>
    /// <param name="audio">How a sound clip is kept from now on.</param>
    /// <param name="sprites">An image's Sprite Mode and slices from now on.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool Set(string path, ImportSettings settings, ClipSettings clips, MaterialRemap materials, AudioImport audio, SpriteSheet sprites)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(audio);
        ArgumentNullException.ThrowIfNull(sprites);

        string source = Source(path);
        if (Root.Length == 0)
        {
            return false;
        }

        string file = FileOf(source) ?? string.Empty;
        if (!File.Exists(file))
        {
            Note($"'{source}' is not in the project, so nothing was written for it");
            return false;
        }

        AssetGuid id = IdOf(source);
        if (!id.Known)
        {
            id = new AssetGuid(Guid.NewGuid());
        }

        if (!Write(file, id, settings, _addresses.GetValueOrDefault(source), source, out string? complaint, clips, materials, audio, sprites, NamesOf(source), TextImportOf(source), PlatformsOf(source)))
        {
            Note(complaint);
            return false;
        }

        _byPath[source] = id;
        _byId[id] = source;

        if (settings.SaysNothing)
        {
            _settings.Remove(source);
        }
        else
        {
            _settings[source] = settings;
        }

        if (clips.SaysNothing)
        {
            _clips.Remove(source);
        }
        else
        {
            _clips[source] = clips;
        }

        if (materials.SaysNothing)
        {
            _materials.Remove(source);
        }
        else
        {
            _materials[source] = materials;
        }

        if (audio.SaysNothing)
        {
            _audio.Remove(source);
        }
        else
        {
            _audio[source] = audio;
        }

        if (sprites.SaysNothing)
        {
            _sprites.Remove(source);
        }
        else
        {
            _sprites[source] = sprites;
        }

        return true;
    }

    /// <summary>
    /// What an addressable file or folder is loaded by, or null for one that is not addressable. A file
    /// inside an addressable folder is addressable through it, whatever its own sidecar says: the
    /// folder's address and its path inside it, with the folder's labels and group (<see cref="FolderOf"/>).
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label: a file's, or a folder's.</param>
    public AssetAddress? AddressOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Effective(Trimmed(Source(path)));
    }

    /// <summary>What the file or folder at exactly <paramref name="source"/> is loaded by: through its folder, or its own.</summary>
    private AssetAddress? Effective(string source)
    {
        if (Within(source) is string folder)
        {
            return Through(folder, source);
        }

        return _folders.TryGetValue(source, out AssetAddress? held) || _addresses.TryGetValue(source, out held) ? held : null;
    }

    /// <summary>
    /// The addressable folder <paramref name="path"/> is inside, and addressable through - the outermost,
    /// where one is inside another - or null for none.
    /// </summary>
    /// <param name="path">A file's or a folder's path relative to the root.</param>
    public string? FolderOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        return Within(Trimmed(Source(path)));
    }

    /// <summary>The outermost addressable folder exactly <paramref name="source"/> is inside; null for none.</summary>
    private string? Within(string source)
    {
        if (_folders.Count == 0)
        {
            return null;
        }

        for (int slash = source.IndexOf('/', StringComparison.Ordinal); slash > 0; slash = source.IndexOf('/', slash + 1))
        {
            if (_folders.ContainsKey(source[..slash]))
            {
                return source[..slash];
            }
        }

        return null;
    }

    /// <summary>
    /// Makes a file or a folder addressable, under an address, with labels and in a group, or, given null,
    /// not, keeping a file's identity and how it is read. Written at once: nothing is imported again. A
    /// folder's sidecar is beside it, <c>enemies.abyss</c>, made when it is ticked and taken away when not.
    /// </summary>
    /// <param name="path">A path relative to the root: a file's, with or without a sub-asset label, or a folder's.</param>
    /// <param name="address">What it is loaded by from now on, or null.</param>
    /// <returns>Whether it was written; a complaint is in <see cref="Notes"/> if it was not.</returns>
    public bool SetAddress(string path, AssetAddress? address)
    {
        ArgumentNullException.ThrowIfNull(path);

        string source = Trimmed(Source(path));
        if (Root.Length == 0)
        {
            return false;
        }

        string file = FileOf(source) ?? string.Empty;
        if (source.Length > 0 && Directory.Exists(file))
        {
            if (!WriteFolder(file, source, address, out string? why))
            {
                Note(why);
                return false;
            }

            if (address is null)
            {
                _folders.Remove(source);
            }
            else
            {
                _folders[source] = address;
            }

            AddressesChanged();
            return true;
        }

        if (!File.Exists(file))
        {
            Note($"'{source}' is not in the project, so nothing was written for it");
            return false;
        }

        AssetGuid id = IdOf(source);
        if (!id.Known)
        {
            id = new AssetGuid(Guid.NewGuid());
        }

        if (!Write(file, id, SettingsOf(source), address, source, out string? complaint, ClipsOf(source), MaterialsOf(source), AudioOf(source), SpritesOf(source), NamesOf(source), TextImportOf(source), PlatformsOf(source)))
        {
            Note(complaint);
            return false;
        }

        _byPath[source] = id;
        _byId[id] = source;

        if (address is null)
        {
            _addresses.Remove(source);
        }
        else
        {
            _addresses[source] = address;
        }

        AddressesChanged();
        return true;
    }

    /// <summary>
    /// Puts every file and folder of group <paramref name="from"/> in group <paramref name="to"/>: a
    /// group renamed, or one deleted, its entries going to <see cref="AssetAddress.DefaultGroup"/>.
    /// </summary>
    /// <returns>How many were moved; a complaint is in <see cref="Notes"/> for each that could not be.</returns>
    public int Regroup(string from, string to)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(to);

        int moved = 0;
        foreach ((string path, AssetAddress address) in _addresses.Concat(_folders).Where(held => held.Value.Group == from).ToList())
        {
            if (SetAddress(path, address.In(to)))
            {
                moved++;
            }
        }

        return moved;
    }

    /// <summary>
    /// The file an address names, or null for an address no file has. Where two files have one, the
    /// first by path, which <see cref="Repeated"/> says.
    /// </summary>
    /// <param name="address">The address, matched exactly.</param>
    public string? Addressed(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return Addressing().TryGetValue(address, out string? path) ? path : null;
    }

    /// <summary>
    /// What a game's code loads an addressable file by, as its build writes it from the sidecars:
    /// <c>Addresses.Scenes.Moons</c>. Null for a file that is not addressable, of a kind no key loads -
    /// a stylesheet, a UI document - or whose address another file has before it by path.
    /// </summary>
    /// <param name="path">A path relative to the root, with or without a sub-asset label.</param>
    public string? KeyOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Keys().TryGetValue(Trimmed(Source(path)), out string? key) ? key : null;
    }

    /// <summary>
    /// What a game's code loads a piece of an addressable model by, its clip or its mesh's part, as its
    /// build writes it: <c>Addresses.Models.Door.Meshes.Frame</c>. Null for a piece its sidecar does
    /// not name, and wherever <see cref="KeyOf(string)"/> is null for the model.
    /// </summary>
    /// <param name="path">The model's path relative to the root.</param>
    /// <param name="piece">A clip's name, <c>Walk</c>, or a mesh's part's label, <c>Mesh0/Primitive0</c>.</param>
    public string? KeyOf(string path, string piece)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(piece);
        return Keys().TryGetValue(Trimmed(Source(path)) + "#" + piece, out string? key) ? key : null;
    }

    /// <summary>What the localized asset at <paramref name="path"/> shows by default, as its file names it; null for any other file, or one that cannot be read.</summary>
    private string? LocalizedDefaultOf(string path)
    {
        if (!LocalizedAsset.Is(path) || FileOf(path) is not { } file)
        {
            return null;
        }

        try
        {
            return LocalizedAsset.Parse(File.ReadAllText(file)).Default.Path;
        }
        catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Every key the build writes, by the file it loads and by a model's piece after <c>#</c>, made again once anything they are named by changes.</summary>
    private Dictionary<string, string> Keys()
    {
        if (_keys is null)
        {
            // The game's keys, and each package's apart, in the package's namespace, as each is built.
            Dictionary<string, List<AddressEntry>> entries = new(StringComparer.Ordinal);
            foreach ((string file, AssetAddress address) in Addresses)
            {
                if ((AddressCodeNames.KindOf(file, LocalizedDefaultOf(file)) ?? AddressCodeNames.KindOfMade(MadeOf(file) is [var first, ..] ? first.Kind.ToString() : null)) is { } kind)
                {
                    string package = PackagePath.Split(file).Package ?? string.Empty;
                    if (!entries.TryGetValue(package, out List<AddressEntry>? own))
                    {
                        own = [];
                        entries[package] = own;
                    }

                    own.Add(new AddressEntry(address.Address, file, IdOf(file).ToString(), kind.Kind, kind.Word, ClipNamesOf(file), [.. MeshPartsOf(file).Select(part => new AddressMesh(part.Label, part.Mesh, part.Material))], [.. MaterialSlotsOf(file).Select(slot => new AddressMaterial(slot.Label, slot.Name))])
                    {
                        Shapes = [.. BlendShapesOf(file).Select(shape => new AddressShape(shape.Name, shape.Index))],
                        Tracks = [.. VideoTracksOf(file).Select(track => new AddressTrack(track.Name, track.Language, track.ByDefault))],
                    });
                }
            }

            _keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string package, List<AddressEntry> own) in entries)
            {
                string space = package.Length == 0 ? string.Empty : (_namespaces.GetValueOrDefault(package) ?? PackageManifest.NamespaceOf(package)) + ".";
                foreach ((string file, string named) in AddressCodeNames.KeysByPath(AddressCodeNames.Layout(own)))
                {
                    _keys[file] = space + named;
                }
            }
        }

        return _keys;
    }

    /// <summary>Whether more than one file has the address <paramref name="address"/>.</summary>
    public bool Repeated(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return Addresses.Count(held => held.Address.Address == address) > 1;
    }

    /// <summary>The addressable files with a label, their own or their folder's, by path, in order of their paths.</summary>
    /// <param name="label">The label, matched exactly.</param>
    public IReadOnlyList<string> Labeled(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return [.. Addresses.Where(held => held.Address.Labels.Contains(label, StringComparer.Ordinal)).Select(held => held.Path)];
    }

    /// <summary>Every label an addressable file or folder has, each once, in order.</summary>
    public IReadOnlyList<string> Labels =>
        [.. _addresses.Values.Concat(_folders.Values).SelectMany(held => held.Labels).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>Every group a file or a folder is in, each once, in order; <see cref="AssetAddress.DefaultGroup"/> only where something is in it.</summary>
    public IReadOnlyList<string> Groups =>
        [.. _addresses.Values.Concat(_folders.Values).Select(held => held.Group).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Every addressable file - on its own, or through its folder - by its path and what it is loaded
    /// by, in order of their paths: what a game finds by address.
    /// </summary>
    public IReadOnlyList<(string Path, AssetAddress Address)> Addresses
    {
        get
        {
            if (_effective is { } made)
            {
                return made;
            }

            List<(string Path, AssetAddress Address)> effective = [];
            foreach (string path in _byPath.Keys.Order(StringComparer.OrdinalIgnoreCase))
            {
                if (Effective(path) is { } address)
                {
                    effective.Add((path, address));
                }
            }

            _effective = effective;
            return effective;
        }
    }

    /// <summary>
    /// Every addressable entry, in order of their paths: a file addressable on its own, and a folder,
    /// which makes what is inside it addressable - not what is inside one (<see cref="Inside"/>).
    /// </summary>
    public IReadOnlyList<(string Path, AssetAddress Address, bool Folder)> Entries =>
        [.. _addresses.Select(held => (held.Key, held.Value, false))
            .Concat(_folders.Select(held => (held.Key, held.Value, true)))
            .Where(held => FolderOf(held.Item1) is null)
            .OrderBy(held => held.Item1, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The files an addressable folder makes addressable, by path and address, in order of their paths.</summary>
    /// <param name="folder">The folder's path relative to the root.</param>
    public IReadOnlyList<(string Path, AssetAddress Address)> Inside(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        string within = Trimmed(folder);
        return [.. Addresses.Where(held => string.Equals(Within(held.Path), within, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>A file's address through the folder it is in: the folder's and its path inside, or null where that cannot be one.</summary>
    private AssetAddress? Through(string folder, string file)
    {
        AssetAddress held = _folders[folder];
        string address = $"{held.Address}/{file[(folder.Length + 1)..]}";
        return AssetAddress.Problem(address) is null ? new AssetAddress(address, held.Labels, held.Group) : null;
    }

    /// <summary>A path with forward slashes and no slash at its end, as a folder's is kept.</summary>
    private static string Trimmed(string path) => path.Replace('\\', '/').TrimEnd('/');

    /// <summary>What finds by address is made again when next asked, and what lists addresses is told.</summary>
    private void AddressesChanged()
    {
        _addressed = null;
        _effective = null;
        _keys = null;
        AddressVersion++;
    }

    /// <summary>Each address's file, the first by path where two have one.</summary>
    private Dictionary<string, string> Addressing()
    {
        if (_addressed is { } made)
        {
            return made;
        }

        var addressed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string path, AssetAddress address) in Addresses)
        {
            addressed.TryAdd(address.Address, path);
        }

        _addressed = addressed;
        return addressed;
    }

    /// <summary>
    /// Writes a folder's sidecar - its identity, kept from the one it has, and what it is loaded by - or,
    /// for null, takes it away.
    /// </summary>
    private bool WriteFolder(string folder, string relative, AssetAddress? address, out string complaint)
    {
        string sidecar = SidecarFor(folder);
        if (address is null)
        {
            try
            {
                File.Delete(sidecar);
                complaint = string.Empty;
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                complaint = $"'{relative}' could not be written: {error.Message}";
                return false;
            }
        }

        if (!_folderIds.TryGetValue(relative, out AssetGuid id))
        {
            id = new AssetGuid(Guid.NewGuid());
            _folderIds[relative] = id;
        }

        return Write(folder, id, ImportSettings.NothingSaid, address, relative, out complaint);
    }

    /// <summary>Reads every folder's sidecar under the root and each package's: what makes a folder addressable.</summary>
    private void ReadFolders(List<string> notes)
    {
        foreach ((string prefix, string under) in Folders())
        {
            foreach (string folder in Directory.EnumerateDirectories(under, "*", SearchOption.AllDirectories))
            {
                ReadFolder(folder, prefix + Path.GetRelativePath(under, folder).Replace('\\', '/'), notes);
            }
        }
    }

    /// <summary>Reads the sidecar of <paramref name="folder"/>, known by <paramref name="relative"/>, if it has one.</summary>
    private void ReadFolder(string folder, string relative, List<string> notes)
    {
        string sidecar = SidecarFor(folder);
        if (!File.Exists(sidecar))
        {
            return;
        }

        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(sidecar));
            JsonElement root = read.RootElement;
            if (VersionOf(root) != SidecarVersion)
            {
                notes.Add($"'{relative}' has a sidecar of version {VersionOf(root)}, and this build reads version {SidecarVersion} alone, so it is not addressable here");
                return;
            }

            if (root.TryGetProperty("guid", out JsonElement guid) && AssetGuid.Parse(guid.GetString()) is { Known: true } id)
            {
                _folderIds[relative] = id;
            }

            if (ReadAddress(root, relative, notes) is { } address)
            {
                _folders[relative] = address;
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            notes.Add($"'{relative}' has a sidecar that could not be read: {error.Message}");
        }
    }

    /// <summary>
    /// Resolves a reference that may name a file by identity, by path, or by both: the identity wins, so a
    /// scene written before the file moved still opens; the path answers where there is no database or
    /// sidecar.
    /// </summary>
    /// <param name="id">The identity the reference carries, or <see cref="AssetGuid.None"/>.</param>
    /// <param name="path">The path the reference carries, or <c>null</c>.</param>
    /// <returns>The path to load, or <c>null</c> if the reference names nothing findable.</returns>
    public string? Resolve(AssetGuid id, string? path)
    {
        if (id.Known && PathOf(id) is string found)
        {
            // A label survives the move: the identity names the file and `#Mesh0/Primitive0` names
            // which piece of it, so only the part before the hash is what moved. A part with an
            // identity of its own - a data asset, a sound, a clip or a prefab an importer made - is
            // found by it label and all.
            return Label(found) is null && Label(path) is string label ? $"{found}#{label}" : found;
        }

        return path;
    }

    /// <summary>
    /// The file part of a path, without the sub-asset label a container path carries: the identity is the
    /// file's, the thing that can be moved.
    /// </summary>
    /// <param name="path">A path, with or without a label.</param>
    public static string Source(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        int hash = path.IndexOf('#', StringComparison.Ordinal);
        return hash < 0 ? path : path[..hash];
    }

    /// <summary>The sub-asset label of a path, or <c>null</c> if it names a whole file.</summary>
    /// <param name="path">A path, with or without a label.</param>
    public static string? Label(string? path)
    {
        if (path is null)
        {
            return null;
        }

        int hash = path.IndexOf('#', StringComparison.Ordinal);
        return hash < 0 || hash == path.Length - 1 ? null : path[(hash + 1)..];
    }

    /// <summary>
    /// Whether the sidecar of <paramref name="path"/> says what this database holds of it, word for
    /// word as it would write it: false for one something else wrote since - a merge, a tool, a person -
    /// which <see cref="Refresh"/> reads, and for a file or a folder this does not know.
    /// </summary>
    /// <param name="path">The file's or folder's path relative to the root, with forward slashes.</param>
    public bool Holds(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string source = Source(path);
        byte[] said;
        if (_byPath.TryGetValue(source, out AssetGuid id))
        {
            said = Said(id, SettingsOf(source), _addresses.GetValueOrDefault(source), ClipsOf(source), MaterialsOf(source), AudioOf(source), SpritesOf(source), NamesOf(source), TextImportOf(source), PlatformsOf(source));
        }
        else if (_folderIds.TryGetValue(source, out AssetGuid folder) && _folders.TryGetValue(source, out AssetAddress? address))
        {
            said = Said(folder, ImportSettings.NothingSaid, address, null, null, null, null, null, null, null);
        }
        else
        {
            return false;
        }

        try
        {
            return File.ReadAllBytes(SidecarFor(Path.Combine(Root, source.Replace('/', Path.DirectorySeparatorChar)))).AsSpan().SequenceEqual(said);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Where a source file's sidecar lives.</summary>
    /// <param name="file">The absolute path of the source file.</param>
    public static string SidecarFor(string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file + Sidecar;
    }

    /// <summary>
    /// Gives the copy of a file a sidecar of its own: the original's settings under an identity nothing else
    /// has, and no address until it is ticked, as a copy is another asset. A sidecar from a later build, or
    /// one that cannot be read, is not copied.
    /// </summary>
    /// <param name="from">The absolute path of the original.</param>
    /// <param name="to">The absolute path of its copy.</param>
    /// <returns>
    /// Why the copy was given none, or null when it was given one - or when the original has none to
    /// give, and the copy is given an identity when the project is next read, as any new file is.
    /// </returns>
    public static string? CopySidecar(string from, string to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        string sidecar = SidecarFor(from);
        if (!File.Exists(sidecar))
        {
            return null;
        }

        string name = Path.GetFileName(from);
        ImportSettings settings;
        ClipSettings clips;
        MaterialRemap materials;
        AudioImport audio;
        SpriteSheet sprites;
        ModelNames named;
        TextImport text;
        TexturePlatforms platforms;

        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(sidecar));
            JsonElement root = read.RootElement;

            if (VersionOf(root) is var version && version != SidecarVersion)
            {
                return $"{name}'s sidecar is of version {version}, and this build reads version {SidecarVersion} alone, so its copy was not given what it says";
            }

            settings = ReadSettings(root, name, []);
            clips = ReadClips(root, name, []);
            materials = MaterialRemap.Read(root, name, []);
            audio = AudioImport.Read(root, name, []);
            sprites = SpriteSheet.Read(root, name, []);
            named = ReadNamed(root);
            text = TextImport.Read(root, name, []);
            platforms = TexturePlatforms.Read(root, name, []);
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            return $"{name}'s sidecar could not be read: {error.Message}";
        }

        // Not its address: a copy is another asset, and one address naming two files is a load that
        // finds whichever comes first.
        return Write(to, new AssetGuid(Guid.NewGuid()), settings, null, Path.GetFileName(to), out string complaint, clips, materials, audio, sprites, named, text, platforms) ? null : complaint;
    }

    /// <summary>A model's clips and its meshes' parts by their names, as a sidecar keeps them; none for one that keeps none.</summary>
    private static ModelNames ReadNamed(JsonElement root)
    {
        IReadOnlyList<string> clips = root.TryGetProperty("clips", out JsonElement listed) && listed.ValueKind == JsonValueKind.Array
            ? [.. listed.EnumerateArray()
                .Where(clip => clip.ValueKind == JsonValueKind.String && clip.GetString() is { Length: > 0 })
                .Select(clip => clip.GetString()!)]
            : [];

        var meshes = new List<MeshPartName>();
        if (root.TryGetProperty("meshes", out JsonElement parts) && parts.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement part in parts.EnumerateArray())
            {
                if (part.ValueKind == JsonValueKind.Object
                    && part.TryGetProperty("label", out JsonElement label) && label.ValueKind == JsonValueKind.String && label.GetString() is { Length: > 0 } labeled)
                {
                    string mesh = part.TryGetProperty("mesh", out JsonElement named) && named.ValueKind == JsonValueKind.String ? named.GetString()! : string.Empty;
                    string? material = part.TryGetProperty("material", out JsonElement drawn) && drawn.ValueKind == JsonValueKind.String ? drawn.GetString() : null;
                    meshes.Add(new MeshPartName(labeled, mesh, material));
                }
            }
        }

        var materials = new List<MaterialSlotName>();
        if (root.TryGetProperty("materials", out JsonElement slots) && slots.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement slot in slots.EnumerateArray())
            {
                if (slot.ValueKind == JsonValueKind.Object
                    && slot.TryGetProperty("label", out JsonElement label) && label.ValueKind == JsonValueKind.String && label.GetString() is { Length: > 0 } labeled)
                {
                    materials.Add(new MaterialSlotName(labeled, slot.TryGetProperty("name", out JsonElement named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null));
                }
            }
        }

        IReadOnlyList<string> bakes = root.TryGetProperty("bake", out JsonElement baked) && baked.ValueKind == JsonValueKind.Array
            ? [.. baked.EnumerateArray()
                .Where(baker => baker.ValueKind == JsonValueKind.String && baker.GetString() is { Length: > 0 })
                .Select(baker => baker.GetString()!)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)]
            : [];

        var shapes = new List<BlendShapeName>();
        if (root.TryGetProperty("blendShapes", out JsonElement listedShapes) && listedShapes.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement shape in listedShapes.EnumerateArray())
            {
                if (shape.ValueKind == JsonValueKind.Object
                    && shape.TryGetProperty("name", out JsonElement named) && named.ValueKind == JsonValueKind.String && named.GetString() is { Length: > 0 } name)
                {
                    int index = shape.TryGetProperty("index", out JsonElement place) && place.ValueKind == JsonValueKind.Number && place.TryGetInt32(out int at) ? at : -1;
                    shapes.Add(new BlendShapeName(name, index));
                }
            }
        }

        var tracks = new List<VideoTrackName>();
        if (root.TryGetProperty("tracks", out JsonElement listedTracks) && listedTracks.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement track in listedTracks.EnumerateArray())
            {
                if (track.ValueKind == JsonValueKind.Object)
                {
                    tracks.Add(new VideoTrackName(
                        track.TryGetProperty("name", out JsonElement named) && named.ValueKind == JsonValueKind.String ? named.GetString()! : string.Empty,
                        track.TryGetProperty("language", out JsonElement spoken) && spoken.ValueKind == JsonValueKind.String ? spoken.GetString()! : string.Empty,
                        track.TryGetProperty("default", out JsonElement plays) && plays.ValueKind == JsonValueKind.True));
                }
            }
        }

        // Kept as written, without its spaces: the settings' fields, which their importer reads.
        string? importer = root.TryGetProperty("importer", out JsonElement set) && set.ValueKind == JsonValueKind.Object
            ? Compact(set)
            : null;

        var made = new List<MadeAsset>();
        if (root.TryGetProperty("made", out JsonElement listedMade) && listedMade.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement output in listedMade.EnumerateArray())
            {
                if (output.ValueKind == JsonValueKind.Object
                    && output.TryGetProperty("label", out JsonElement label) && label.ValueKind == JsonValueKind.String && label.GetString() is { Length: > 0 } labeled
                    && output.TryGetProperty("kind", out JsonElement kind) && kind.ValueKind == JsonValueKind.String && Enum.TryParse(kind.GetString(), out ImportedKind kinded))
                {
                    List<string> slices = [];
                    if (output.TryGetProperty("slices", out JsonElement sliced) && sliced.ValueKind == JsonValueKind.Array)
                    {
                        slices.AddRange(sliced.EnumerateArray().Where(slice => slice.ValueKind == JsonValueKind.String).Select(slice => slice.GetString()!).Where(slice => slice.Length > 0));
                    }

                    made.Add(new MadeAsset(labeled, kinded, slices)
                    {
                        DataType = output.TryGetProperty("type", out JsonElement type) && type.ValueKind == JsonValueKind.String && type.GetString() is { Length: > 0 } typed ? typed : null,
                    });
                }
            }
        }

        return clips.Count == 0 && meshes.Count == 0 && materials.Count == 0 && bakes.Count == 0 && shapes.Count == 0 && tracks.Count == 0 && importer is null && made.Count == 0
            ? ModelNames.None
            : new ModelNames(clips, meshes, materials) { Bakes = bakes, Shapes = shapes, Tracks = tracks, Importer = importer, Made = made };
    }

    /// <summary>A JSON value written without its spaces.</summary>
    private static string Compact(JsonElement element)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            element.WriteTo(writer);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>The version a sidecar says it is; zero for one that says none.</summary>
    private static int VersionOf(JsonElement root) =>
        root.TryGetProperty("version", out JsonElement stamped) && stamped.ValueKind == JsonValueKind.Number
            ? stamped.GetInt32()
            : 0;

    private static (AssetGuid Id, ImportSettings Settings, AssetAddress? Address, ClipSettings Clips, MaterialRemap Materials, AudioImport Audio, SpriteSheet Sprites, ModelNames Named, TextImport Text, TexturePlatforms Platforms) Identify(
        string file,
        string relative,
        bool mint,
        List<string> notes)
    {
        string sidecar = SidecarFor(file);

        if (File.Exists(sidecar))
        {
            try
            {
                using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(sidecar));
                JsonElement root = read.RootElement;
                int version = VersionOf(root);

                if (version != SidecarVersion)
                {
                    notes.Add(
                        $"'{relative}' has a sidecar of version {version}, and this build reads version {SidecarVersion} alone, " +
                        "so its identity was left alone and not used");
                    return (AssetGuid.None, ImportSettings.NothingSaid, null, ClipSettings.Default, MaterialRemap.None, AudioImport.Default, SpriteSheet.None, ModelNames.None, TextImport.Default, TexturePlatforms.None);
                }

                AssetGuid held = root.TryGetProperty("guid", out JsonElement guid)
                    ? AssetGuid.Parse(guid.GetString())
                    : AssetGuid.None;

                ImportSettings settings = ReadSettings(root, relative, notes);
                AssetAddress? address = ReadAddress(root, relative, notes);
                ClipSettings clips = ReadClips(root, relative, notes);
                MaterialRemap materials = MaterialRemap.Read(root, relative, notes);
                AudioImport audio = AudioImport.Read(root, relative, notes);
                SpriteSheet sprites = SpriteSheet.Read(root, relative, notes);
                ModelNames named = ReadNamed(root);
                TextImport text = TextImport.Read(root, relative, notes);
                TexturePlatforms platforms = TexturePlatforms.Read(root, relative, notes);

                if (held.Known)
                {
                    return (held, settings, address, clips, materials, audio, sprites, named, text, platforms);
                }

                notes.Add($"'{relative}' has a sidecar with no usable id in it");

                // The settings survive the identity being re-minted: what the file says about how
                // to read it is still true, whatever went wrong with the number beside it. Its
                // address too, which is written back beside the new identity.
                return mint
                    ? (Mint(file, relative, settings, notes, address, clips, materials, audio, sprites, named, text, platforms), settings, address, clips, materials, audio, sprites, named, text, platforms)
                    : (AssetGuid.None, settings, address, clips, materials, audio, sprites, named, text, platforms);
            }
            catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
            {
                notes.Add($"'{relative}' has a sidecar that could not be read: {error.Message}");
                return (AssetGuid.None, ImportSettings.NothingSaid, null, ClipSettings.Default, MaterialRemap.None, AudioImport.Default, SpriteSheet.None, ModelNames.None, TextImport.Default, TexturePlatforms.None);
            }
        }

        return mint
            ? (Mint(file, relative, ImportSettings.NothingSaid, notes), ImportSettings.NothingSaid, null, ClipSettings.Default, MaterialRemap.None, AudioImport.Default, SpriteSheet.None, ModelNames.None, TextImport.Default, TexturePlatforms.None)
            : (AssetGuid.None, ImportSettings.NothingSaid, null, ClipSettings.Default, MaterialRemap.None, AudioImport.Default, SpriteSheet.None, ModelNames.None, TextImport.Default, TexturePlatforms.None);
    }

    /// <summary>
    /// How a model's clips are imported, as its sidecar's import block says: <c>importAnimation</c>
    /// and <c>loop</c>; the defaults for a sidecar that says neither, and for what cannot be read,
    /// said in the notes.
    /// </summary>
    private static ClipSettings ReadClips(JsonElement root, string relative, List<string> notes)
    {
        if (!root.TryGetProperty("import", out JsonElement import) || import.ValueKind != JsonValueKind.Object)
        {
            return ClipSettings.Default;
        }

        bool imported = true;
        if (import.TryGetProperty("importAnimation", out JsonElement flag))
        {
            if (flag.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                imported = flag.GetBoolean();
            }
            else
            {
                notes.Add($"'{relative}' asks for an importAnimation of {flag.GetRawText()}, which is neither true nor false");
            }
        }

        List<string> looped = [];
        if (import.TryGetProperty("loop", out JsonElement loop))
        {
            if (loop.ValueKind == JsonValueKind.Array && loop.EnumerateArray().All(name => name.ValueKind == JsonValueKind.String))
            {
                looped.AddRange(loop.EnumerateArray().Select(name => name.GetString()!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
            }
            else
            {
                notes.Add($"'{relative}' lists the clips that loop as {loop.GetRawText()}, which is not a list of their names");
            }
        }

        var clips = new ClipSettings(imported, looped);
        if (import.TryGetProperty("events", out JsonElement events))
        {
            clips = clips with { Events = ClipSettings.ReadEvents(events, relative, notes) };
        }

        if (import.TryGetProperty("curves", out JsonElement curves))
        {
            clips = clips with { Curves = ClipSettings.ReadCurves(curves, relative, notes) };
        }

        if (import.TryGetProperty("markers", out JsonElement markers))
        {
            clips = clips with { Markers = ClipSettings.ReadMarkers(markers, relative, notes) };
        }

        if (import.TryGetProperty("skeleton", out JsonElement skeleton))
        {
            clips = clips with { Skeleton = AssetGuid.Parse(skeleton.ValueKind == JsonValueKind.String ? skeleton.GetString() : null) };
        }

        return clips.ReadRootMotion(import, relative, notes).ReadCuts(import, relative, notes);
    }

    /// <summary>
    /// What a sidecar says a file is loaded by: an <c>address</c>, and <c>labels</c> beside it; null for a file
    /// that is not addressable, or whose address cannot be used, said in the notes.
    /// </summary>
    private static AssetAddress? ReadAddress(JsonElement root, string relative, List<string> notes)
    {
        if (!root.TryGetProperty("address", out JsonElement value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String || value.GetString() is not string address || AssetAddress.Problem(address) is not null)
        {
            notes.Add($"'{relative}' has an address of {value.GetRawText()}, which cannot be used, so it is not addressable");
            return null;
        }

        List<string> labels = [];
        if (root.TryGetProperty("labels", out JsonElement listed))
        {
            if (listed.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement label in listed.EnumerateArray())
                {
                    if (label.ValueKind == JsonValueKind.String && label.GetString() is { } text && text.Trim().Length > 0)
                    {
                        labels.Add(text);
                    }
                    else
                    {
                        notes.Add($"'{relative}' has a label of {label.GetRawText()}, which is not a word, so it was left out");
                    }
                }
            }
            else
            {
                notes.Add($"'{relative}' has labels of {listed.GetRawText()}, which is not a list, so it has none");
            }
        }

        string? group = null;
        if (root.TryGetProperty("group", out JsonElement grouped))
        {
            if (grouped.ValueKind == JsonValueKind.String && grouped.GetString() is { } named && named.Trim().Length > 0)
            {
                group = named;
            }
            else
            {
                notes.Add($"'{relative}' has a group of {grouped.GetRawText()}, which is not a name, so it is in the default group");
            }
        }

        return new AssetAddress(address, labels, group);
    }

    /// <summary>
    /// What the import block says, anything unreadable reported and skipped: a setting this build does not
    /// know costs one texture its filter, not a scene that will not load.
    /// </summary>
    private static ImportSettings ReadSettings(
        JsonElement root,
        string relative,
        List<string> notes)
    {
        if (!root.TryGetProperty("import", out JsonElement import)
            || import.ValueKind != JsonValueKind.Object)
        {
            return ImportSettings.NothingSaid;
        }

        return new ImportSettings(
            Word(import, "axes", ImportAxes.AsFile, relative, notes),
            Word(import, "color", ImportColor.AsFormat, relative, notes),
            Word(import, "filter", ImportFilter.Default, relative, notes),
            Word(import, "wrap", ImportWrap.Default, relative, notes),
            Word(import, "mipmaps", ImportMipmaps.Default, relative, notes),
            Word(import, "mipFilter", ImportMipFilter.Default, relative, notes),
            Number(import, "maxSize", size => ImportSettings.MaxSizes.Contains(size), "a power of two from 32 to 8192", relative, notes),
            Number(import, "aniso", level => level is >= 1 and <= 16, "from 1 to 16", relative, notes),
            Word(import, "type", ImportTextureType.Default, relative, notes),
            Word(import, "compression", ImportCompression.Default, relative, notes),
            ScaleFactor(import, relative, notes),
            Word(import, "indexFormat", ImportIndexFormat.Auto, relative, notes),
            Word(import, "normals", ImportNormals.Default, relative, notes),
            SmoothingAngle(import, relative, notes),
            Word(import, "tangents", ImportTangents.Default, relative, notes),
            Flag(import, "preserveHierarchy", relative, notes),
            BlendShapes(import, relative, notes),
            Word(import, "blendShapeNormals", ImportShapeNormals.Default, relative, notes),
            Switched(import, "castShadows", relative, notes),
            Switched(import, "receiveShadows", relative, notes),
            Switched(import, "importCameras", relative, notes),
            Word(import, "shape", ImportShape.Flat, relative, notes),
            Number(import, "columns", count => count is >= 1 and <= ImportSettings.MostSlicesAcross, $"from 1 to {ImportSettings.MostSlicesAcross}", relative, notes),
            Number(import, "rows", count => count is >= 1 and <= ImportSettings.MostSlicesAcross, $"from 1 to {ImportSettings.MostSlicesAcross}", relative, notes),
            Word(import, "wrapV", ImportWrap.Default, relative, notes));
    }

    /// <summary>Import Blend Shapes as a sidecar gives it: left out for false, nothing said for true or none, and for one that is neither, said in the notes.</summary>
    private static uint BlendShapes(JsonElement import, string relative, List<string> notes) =>
        Flag(import, "importBlendShapes", relative, notes) == 0 && import.TryGetProperty("importBlendShapes", out JsonElement value) && value.ValueKind == JsonValueKind.False
            ? ImportSettings.LeaveOutBlendShapes
            : 0;

    /// <summary>A switch on unless a sidecar says false, as Cast Shadows is: <see cref="ImportSettings.Off"/> for false, nothing said for true or none, and for one that is neither, said in the notes.</summary>
    private static uint Switched(JsonElement import, string name, string relative, List<string> notes) =>
        Flag(import, name, relative, notes) == 0 && import.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.False
            ? ImportSettings.Off
            : 0;

    /// <summary>A yes or no as a sidecar gives it, held as one or zero; nothing said for none, or for one that is neither, said in the notes.</summary>
    private static uint Flag(JsonElement import, string name, string relative, List<string> notes)
    {
        if (!import.TryGetProperty(name, out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean() ? 1u : 0u;
        }

        notes.Add($"'{relative}' asks for a {name} of {value.GetRawText()}, which is neither true nor false");
        return 0;
    }

    /// <summary>A model's Scale Factor as a sidecar gives it, a number greater than zero, held as <see cref="ImportSettings.Scale"/> holds it; nothing said for none, or for one that is not, said in the notes.</summary>
    private static uint ScaleFactor(JsonElement import, string relative, List<string> notes)
    {
        if (!import.TryGetProperty("scale", out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out float factor) && float.IsFinite(factor) && factor > 0f)
        {
            return ImportSettings.ScaleOf(factor);
        }

        notes.Add($"'{relative}' asks for a scale of {value.GetRawText()}, which is not a number greater than zero");
        return 0;
    }

    /// <summary>A model's Smoothing Angle as a sidecar gives it, whole degrees from 0 to 180, held as <see cref="ImportSettings.SmoothingAngle"/> holds it; nothing said for none, or for one out of its range, said in the notes.</summary>
    private static uint SmoothingAngle(JsonElement import, string relative, List<string> notes)
    {
        if (!import.TryGetProperty("smoothingAngle", out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out uint degrees) && degrees <= 180)
        {
            return ImportSettings.SmoothingOf(degrees);
        }

        notes.Add($"'{relative}' asks for a smoothingAngle of {value.GetRawText()}, which is not whole degrees from 0 to 180");
        return 0;
    }

    /// <summary>
    /// One setting, read as the word it is written as: <c>"filter": "nearest"</c> survives an enum renumbered,
    /// and can be written by hand.
    /// </summary>
    private static T Word<T>(
        JsonElement import,
        string name,
        T fallback,
        string relative,
        List<string> notes)
        where T : struct, Enum
    {
        if (!import.TryGetProperty(name, out JsonElement value)
            || value.ValueKind != JsonValueKind.String)
        {
            return fallback;
        }

        string? said = value.GetString();

        if (Enum.TryParse(said, ignoreCase: true, out T parsed) && Enum.IsDefined(parsed))
        {
            return parsed;
        }

        notes.Add($"'{relative}' asks for a {name} of '{said}', which this build does not know");
        return fallback;
    }

    /// <summary>A count a sidecar gives, or zero - nothing said - for none, or for one out of its range, said in the notes.</summary>
    private static uint Number(
        JsonElement import,
        string name,
        Func<uint, bool> allowed,
        string range,
        string relative,
        List<string> notes)
    {
        if (!import.TryGetProperty(name, out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out uint count) && allowed(count))
        {
            return count;
        }

        notes.Add($"'{relative}' asks for a {name} of {value.GetRawText()}, which is not {range}");
        return 0;
    }

    private static AssetGuid Mint(
        string file,
        string relative,
        ImportSettings settings,
        List<string> notes,
        AssetAddress? address = null,
        ClipSettings? clips = null,
        MaterialRemap? materials = null,
        AudioImport? audio = null,
        SpriteSheet? sprites = null,
        ModelNames? named = null,
        TextImport? text = null,
        TexturePlatforms? platforms = null)
    {
        var id = new AssetGuid(Guid.NewGuid());

        if (Write(file, id, settings, address, relative, out string? complaint, clips, materials, audio, sprites, named, text, platforms))
        {
            return id;
        }

        notes.Add(complaint);
        return AssetGuid.None;
    }

    /// <summary>Writes a whole sidecar, replacing whatever was there.</summary>
    private static bool Write(
        string file,
        AssetGuid id,
        ImportSettings settings,
        AssetAddress? address,
        string relative,
        out string complaint,
        ClipSettings? clips = null,
        MaterialRemap? materials = null,
        AudioImport? audio = null,
        SpriteSheet? sprites = null,
        ModelNames? named = null,
        TextImport? text = null,
        TexturePlatforms? platforms = null)
    {
        try
        {
            File.WriteAllBytes(SidecarFor(file), Said(id, settings, address, clips, materials, audio, sprites, named, text, platforms));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            complaint = $"'{relative}' could not be written: {error.Message}";
            return false;
        }

        complaint = string.Empty;
        return true;
    }

    /// <summary>A whole sidecar, as <see cref="Write"/> writes it and <see cref="Holds"/> compares one on disk with it.</summary>
    private static byte[] Said(
        AssetGuid id,
        ImportSettings settings,
        AssetAddress? address,
        ClipSettings? clips,
        MaterialRemap? materials,
        AudioImport? audio,
        SpriteSheet? sprites,
        ModelNames? named,
        TextImport? text,
        TexturePlatforms? platforms)
    {
        clips ??= ClipSettings.Default;
        materials ??= MaterialRemap.None;
        audio ??= AudioImport.Default;
        sprites ??= SpriteSheet.None;
        text ??= TextImport.Default;
        platforms ??= TexturePlatforms.None;
        using var stream = new MemoryStream();

        // Relaxed, as a scene is, so an address or a label in any language reads as itself.
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", SidecarVersion);
            writer.WriteString("guid", id.ToString());

            // Omitted when there is nothing to say, so a diff shows only what somebody chose.
            if (!settings.SaysNothing || !clips.SaysNothing || !materials.SaysNothing || !audio.SaysNothing || !sprites.SaysNothing || !text.SaysNothing || !platforms.SaysNothing)
            {
                writer.WriteStartObject("import");
                Say(writer, "axes", settings.Axes, ImportAxes.AsFile);
                Say(writer, "color", settings.Color, ImportColor.AsFormat);
                Say(writer, "filter", settings.Filter, ImportFilter.Default);
                Say(writer, "wrap", settings.Wrap, ImportWrap.Default);
                Say(writer, "wrapV", settings.WrapV, ImportWrap.Default);
                Say(writer, "mipmaps", settings.Mipmaps, ImportMipmaps.Default);
                Say(writer, "mipFilter", settings.MipFilter, ImportMipFilter.Default);
                Say(writer, "type", settings.TextureType, ImportTextureType.Default);
                Say(writer, "compression", settings.Compression, ImportCompression.Default);
                Say(writer, "shape", settings.Shape, ImportShape.Flat);

                if (settings.Columns != 0)
                {
                    writer.WriteNumber("columns", settings.Columns);
                }

                if (settings.Rows != 0)
                {
                    writer.WriteNumber("rows", settings.Rows);
                }

                if (settings.MaxSize != 0)
                {
                    writer.WriteNumber("maxSize", settings.MaxSize);
                }

                if (settings.Aniso != 0)
                {
                    writer.WriteNumber("aniso", settings.Aniso);
                }

                if (settings.Scale != 0)
                {
                    writer.WriteNumber("scale", settings.ScaleFactor);
                }

                Say(writer, "indexFormat", settings.IndexFormat, ImportIndexFormat.Auto);
                Say(writer, "normals", settings.Normals, ImportNormals.Default);

                if (settings.SmoothingAngle != 0)
                {
                    writer.WriteNumber("smoothingAngle", settings.SmoothingDegrees);
                }

                Say(writer, "tangents", settings.Tangents, ImportTangents.Default);

                if (settings.KeepsHierarchy)
                {
                    writer.WriteBoolean("preserveHierarchy", true);
                }

                if (!settings.ImportsBlendShapes)
                {
                    writer.WriteBoolean("importBlendShapes", false);
                }

                Say(writer, "blendShapeNormals", settings.BlendShapeNormals, ImportShapeNormals.Default);

                if (!settings.CastsShadows)
                {
                    writer.WriteBoolean("castShadows", false);
                }

                if (!settings.ReceivesShadows)
                {
                    writer.WriteBoolean("receiveShadows", false);
                }

                if (!settings.ImportsCameras)
                {
                    writer.WriteBoolean("importCameras", false);
                }

                if (!clips.Import)
                {
                    writer.WriteBoolean("importAnimation", false);
                }

                if (clips.Looped.Count > 0)
                {
                    writer.WriteStartArray("loop");
                    foreach (string name in clips.Looped)
                    {
                        writer.WriteStringValue(name);
                    }

                    writer.WriteEndArray();
                }

                clips.WriteEvents(writer);
                clips.WriteCurves(writer);
                clips.WriteMarkers(writer);
                clips.WriteRootMotion(writer);
                clips.WriteCuts(writer);
                if (clips.Skeleton.Known)
                {
                    writer.WriteString("skeleton", clips.Skeleton.ToString());
                }

                materials.Write(writer);
                audio.Write(writer);
                sprites.Write(writer);
                text.Write(writer);
                platforms.Write(writer);
                writer.WriteEndObject();
            }

            // A model's clips by their names, as its import found them: what the build names the
            // keys of its clips by, which it cannot read from the model itself.
            if (named is { Clips.Count: > 0 })
            {
                writer.WriteStartArray("clips");
                foreach (string clip in named.Clips)
                {
                    writer.WriteStringValue(clip);
                }

                writer.WriteEndArray();
            }

            // And its meshes' parts, for the keys of its meshes, each by its label and the names of
            // its mesh and its material.
            if (named is { Meshes.Count: > 0 })
            {
                writer.WriteStartArray("meshes");
                foreach (MeshPartName part in named.Meshes)
                {
                    writer.WriteStartObject();
                    writer.WriteString("label", part.Label);
                    if (part.Mesh.Length > 0)
                    {
                        writer.WriteString("mesh", part.Mesh);
                    }

                    if (part.Material is not null)
                    {
                        writer.WriteString("material", part.Material);
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            // And its materials, for the keys of its materials, each by its label and its name.
            if (named is { Materials.Count: > 0 })
            {
                writer.WriteStartArray("materials");
                foreach (MaterialSlotName slot in named.Materials)
                {
                    writer.WriteStartObject();
                    writer.WriteString("label", slot.Label);
                    if (slot.Name is not null)
                    {
                        writer.WriteString("name", slot.Name);
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            // And its blend shapes, for their keys, each by its name and its place on its mesh.
            if (named is { Shapes.Count: > 0 })
            {
                writer.WriteStartArray("blendShapes");
                foreach (BlendShapeName shape in named.Shapes)
                {
                    writer.WriteStartObject();
                    writer.WriteString("name", shape.Name);
                    writer.WriteNumber("index", shape.Index);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            // A video's sound tracks, for their keys, each by its name, its language and whether it
            // plays by default, as its header lists them.
            if (named is { Tracks.Count: > 0 })
            {
                writer.WriteStartArray("tracks");
                foreach (VideoTrackName track in named.Tracks)
                {
                    writer.WriteStartObject();
                    writer.WriteString("name", track.Name);
                    writer.WriteString("language", track.Language);
                    writer.WriteBoolean("default", track.ByDefault);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            // And what a package's importer of it is set to.
            if (named is { Importer: { } importer })
            {
                writer.WritePropertyName("importer");
                writer.WriteRawValue(importer);
            }

            // And what it made, which its key is the kind of where it is addressable.
            if (named is { Made.Count: > 0 })
            {
                writer.WriteStartArray("made");
                foreach (MadeAsset output in named.Made)
                {
                    writer.WriteStartObject();
                    writer.WriteString("label", output.Label);
                    writer.WriteString("kind", output.Kind.ToString());
                    if (output.DataType is { } type)
                    {
                        writer.WriteString("type", type);
                    }

                    if (output.Slices.Count > 0)
                    {
                        writer.WriteStartArray("slices");
                        foreach (string slice in output.Slices)
                        {
                            writer.WriteStringValue(slice);
                        }

                        writer.WriteEndArray();
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            // And what packages bake of its meshes as it is imported, by the bakers' names.
            if (named is { Bakes.Count: > 0 })
            {
                writer.WriteStartArray("bake");
                foreach (string baker in named.Bakes)
                {
                    writer.WriteStringValue(baker);
                }

                writer.WriteEndArray();
            }

            // After the import block, and only for a file that is addressable, so a sidecar nobody
            // ticked is the one it always was.
            if (address is not null)
            {
                writer.WriteString("address", address.Address);

                if (address.Labels.Count > 0)
                {
                    writer.WriteStartArray("labels");
                    foreach (string label in address.Labels)
                    {
                        writer.WriteStringValue(label);
                    }

                    writer.WriteEndArray();
                }

                if (!address.InDefault)
                {
                    writer.WriteString("group", address.Group);
                }
            }

            writer.WriteEndObject();
            writer.Flush();
        }

        return stream.ToArray();
    }

    /// <summary>Writes one setting, unless it is the one that means nothing was said.</summary>
    private static void Say<T>(Utf8JsonWriter writer, string name, T value, T nothing)
        where T : struct, Enum
    {
        if (!value.Equals(nothing))
        {
            writer.WriteString(name, value.ToString().ToLowerInvariant());
        }
    }

    /// <summary>
    /// Keeps where each file that has moved since the last scan was, and forgets the old places
    /// that are taken now or whose file has gone.
    /// </summary>
    private void Remember(Dictionary<string, AssetGuid> before)
    {
        foreach ((string path, AssetGuid id) in before)
        {
            if (!_byPath.ContainsKey(path) && _byId.ContainsKey(id))
            {
                _formerly[path] = id;
            }
        }

        foreach (string path in _formerly.Keys.ToList())
        {
            if (_byPath.ContainsKey(path) || !_byId.ContainsKey(_formerly[path]))
            {
                _formerly.Remove(path);
            }
        }
    }

    /// <summary>Adds a complaint to <see cref="Notes"/>, which is otherwise the scan's own.</summary>
    private void Note(string complaint) => Notes = [.. Notes, complaint];
}
