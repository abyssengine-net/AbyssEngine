using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// Marks a struct as a kind of data asset, declared in a game's or a package's code: files of it,
/// <c>name.asset</c>, made from the Project panel's Create menu under <see cref="Menu"/>, edited in the
/// Inspector with its fields' rows, named by an <see cref="AssetRef{T}"/> field of a component, of
/// settings or of another data asset, packed with the game and read with
/// <see cref="World.Data{T}(AssetRef{T})"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Plain values</b>, as a component's are - numbers, enums, fixed lists, fixed text, masks of the
/// layers, and references to other assets - what its fields' initializers say where a file says
/// nothing of a field; a field renamed is found by <see cref="FormerlySerializedAsAttribute"/>.
/// </para>
/// </remarks>
/// <code>
/// [DataAsset("Physics Material 2D", Menu = "Physics 2D")]
/// public partial struct PhysicsMaterial2D
/// {
///     [Range(0, 1)] public float Friction = 0.4f;
///     [Range(0, 1)] public float Bounciness = 0f;
/// }
/// </code>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class DataAssetAttribute : Attribute
{
    /// <summary>A kind of data asset called <paramref name="title"/>, what Create offers and the Inspector heads it with.</summary>
    /// <param name="title">Its name: <c>Physics Material 2D</c>.</param>
    public DataAssetAttribute(string title) => Title = title;

    /// <summary>Its name, which Create offers and the Inspector heads one with.</summary>
    public string Title { get; }

    /// <summary>Where Create offers it, its parts joined by <c>/</c> - <c>Physics 2D</c> - or nothing for Create itself.</summary>
    public string? Menu { get; init; }
}

/// <summary>
/// A reference to a data asset of <typeparamref name="T"/>, by its identity: a slot in the Inspector
/// that takes only those, read with <see cref="World.Data{T}(AssetRef{T})"/>. Laid out as a
/// <see cref="PrefabRef"/> is, the identity's two halves.
/// </summary>
/// <typeparam name="T">The kind of data asset, a struct marked <see cref="DataAssetAttribute"/>.</typeparam>
[StructLayout(LayoutKind.Sequential)]
public readonly struct AssetRef<T> : IEquatable<AssetRef<T>>
    where T : unmanaged
{
    // Laid out as its two halves; see AssetGuid.Low.
    private readonly AssetGuid _id;

    /// <summary>A reference to the asset <paramref name="id"/>.</summary>
    public AssetRef(AssetGuid id) => _id = id;

    /// <summary>A reference made of its identity's two halves, as a field holds them.</summary>
    public AssetRef(ulong low, ulong high) => _id = AssetGuid.FromHalves(low, high);

    /// <summary>A reference to nothing.</summary>
    public static AssetRef<T> None => default;

    /// <summary>Whether it names nothing.</summary>
    public bool IsNone => !_id.Known;

    /// <summary>The identity of the asset it names.</summary>
    public AssetGuid Id => _id;

    /// <summary>The identity's first half, as the field holds it.</summary>
    public ulong Low => _id.Low;

    /// <summary>The identity's second half, as the field holds it.</summary>
    public ulong High => _id.High;

    /// <summary>Whether two name the same asset.</summary>
    public static bool operator ==(AssetRef<T> left, AssetRef<T> right) => left.Equals(right);

    /// <summary>Whether two name other assets.</summary>
    public static bool operator !=(AssetRef<T> left, AssetRef<T> right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(AssetRef<T> other) => _id == other._id;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is AssetRef<T> other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _id.GetHashCode();

    /// <inheritdoc/>
    public override string ToString() => IsNone ? "none" : Id.ToString();
}

/// <summary>A kind of data asset declared in code, described for an editor to make and show; see <see cref="World.DataAssetTypes"/>.</summary>
/// <param name="Title">Its name, which Create offers and the Inspector heads one with.</param>
/// <param name="Menu">Where Create offers it, its parts joined by <c>/</c>; empty for Create itself.</param>
/// <param name="Name">The struct's full name, which a file names it by and its component is registered by.</param>
/// <param name="Fields">Its fields, as its layout has them.</param>
/// <param name="Hints">What its fields' attributes say of showing them.</param>
/// <param name="Start">The bytes one starts as: its fields' initializers.</param>
public sealed record DataAssetType(string Title, string Menu, string Name, IReadOnlyList<ComponentField> Fields, IReadOnlyList<FieldHint> Hints, byte[] Start)
{
    /// <summary>Where Create offers it, its title last: <c>Physics 2D/Physics Material 2D</c>.</summary>
    public string MenuPath => Menu.Length == 0 ? Title : Menu + "/" + Title;
}

/// <summary>
/// A data asset as its file keeps it, <c>name.asset</c>:
/// <c>{"abyssAsset": 1, "type": "Abyss.Physics2D.PhysicsMaterial2D", "fields": {...}}</c>, its fields
/// as a settings file keeps them.
/// </summary>
public static class DataAssetFile
{
    /// <summary>What a data asset's file is called: <c>.asset</c>.</summary>
    public const string Extension = ".asset";

    /// <summary>The version of the file this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Whether <paramref name="path"/> is a data asset's file.</summary>
    public static bool Is(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>The kind of data asset a file says it is, by the struct's full name; null for text that does not say.</summary>
    public static string? TypeOf(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("type", out JsonElement type)
                && type.ValueKind == JsonValueKind.String
                    ? type.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The asset's bytes, made of its file: what one starts as, each field the file names written
    /// over it. A file of another kind, a version too new, or text that is no JSON is what one starts
    /// as, and why is said, as is a field that cannot be read.
    /// </summary>
    /// <param name="type">The kind, described.</param>
    /// <param name="json">The file's text.</param>
    /// <param name="where">What the file is called, for what is said.</param>
    /// <param name="idOf">What a path names, for a reference whose identity is not known; none where there is nothing to ask.</param>
    public static (byte[] Bytes, IReadOnlyList<string> Problems) Read(DataAssetType type, string json, string where, Func<string, AssetGuid>? idOf = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(json);
        byte[] bytes = (byte[])type.Start.Clone();
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssAsset", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                return (bytes, [$"{where} does not say which version of data asset it is (\"abyssAsset\"), so it is what a {type.Title} starts as"]);
            }

            if (number != CurrentVersion)
            {
                return (bytes, [$"{where} is version {number}, and this build reads version {CurrentVersion} alone, so it is what a {type.Title} starts as"]);
            }

            if (TypeOf(json) is not { } named || named != type.Name)
            {
                return (bytes, [$"{where} is a {TypeOf(json) ?? "kind it does not say"}, not a {type.Name}"]);
            }

            List<string> problems = [];
            if (root.TryGetProperty("fields", out JsonElement fields) && fields.ValueKind == JsonValueKind.Object)
            {
                StructFields.Read(fields, type.Fields, type.Hints, bytes, where, problems, idOf);
            }

            return (bytes, problems);
        }
        catch (JsonException refused)
        {
            return ((byte[])type.Start.Clone(), [$"{where} is not JSON, so it is what a {type.Title} starts as: {refused.Message}"]);
        }
    }

    /// <summary>The file of an asset whose bytes are <paramref name="bytes"/>: its kind, and every field in the order the struct has them.</summary>
    /// <param name="type">The kind, described.</param>
    /// <param name="bytes">Its bytes, as large as the struct.</param>
    /// <param name="pathOf">Where an asset a reference names is, written beside its identity; none where there is nothing to ask.</param>
    public static string Write(DataAssetType type, ReadOnlySpan<byte> bytes, Func<AssetGuid, string?>? pathOf = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssAsset", CurrentVersion);
            writer.WriteString("type", type.Name);
            writer.WriteStartObject("fields");
            StructFields.Write(writer, type.Fields, type.Hints, bytes, pathOf);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>A new asset of <paramref name="type"/>'s file: what one starts as.</summary>
    public static string New(DataAssetType type) => Write(type, type.Start);
}

/// <summary>
/// A data asset as a built game's pack carries it: its struct's bytes and the field table they were
/// written by - <c>ABDA</c>, a version, the kind's name, each field's name, offset, kind and count, and
/// the bytes - so a game reads it without parsing text, and one whose struct has changed since maps
/// each field it still has by name.
/// </summary>
public static class DataAssetBinary
{
    private const uint Magic = 0x41_44_42_41; // "ABDA", little-endian.
    private const uint Version = 1;

    /// <summary>The packed form of an asset of <paramref name="type"/> whose bytes are <paramref name="bytes"/>.</summary>
    public static byte[] Write(DataAssetType type, ReadOnlySpan<byte> bytes)
    {
        ArgumentNullException.ThrowIfNull(type);
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Magic);
            writer.Write(Version);
            Text(writer, type.Name);
            writer.Write((uint)type.Fields.Count);
            foreach (ComponentField field in type.Fields)
            {
                Text(writer, field.Name);
                writer.Write((uint)field.Offset);
                writer.Write((uint)field.Kind);
                writer.Write((uint)field.Count);
            }

            writer.Write((uint)bytes.Length);
            writer.Write(bytes);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// An asset of <paramref name="type"/>, from its packed form: its bytes as they are where its
    /// fields are laid out as the struct's are now, and otherwise each field the struct still has -
    /// by its name, or one it was called - over what one starts as; null and why for what is not one.
    /// </summary>
    public static (byte[]? Bytes, string? Problem) Read(DataAssetType type, ReadOnlySpan<byte> packed)
    {
        ArgumentNullException.ThrowIfNull(type);
        try
        {
            var at = new Reader(packed.ToArray());
            uint magic = at.UInt();
            uint version = at.UInt();
            if (magic != Magic || version != Version)
            {
                return (null, "it is not a data asset this build reads");
            }

            string name = at.Text();
            if (name != type.Name)
            {
                return (null, $"it is a {name}, not a {type.Name}");
            }

            int count = (int)at.UInt();
            var written = new List<ComponentField>(count);
            for (int i = 0; i < count; i++)
            {
                string field = at.Text();
                written.Add(new ComponentField(default, field, (int)at.UInt(), (FieldKind)at.UInt(), (int)at.UInt()));
            }

            byte[] held = at.Bytes((int)at.UInt());
            if (held.Length == type.Start.Length && written.Select(Shape).SequenceEqual(type.Fields.Select(Shape)))
            {
                return (held, null);
            }

            byte[] bytes = (byte[])type.Start.Clone();
            var now = type.Fields.ToDictionary(field => field.Name, StringComparer.Ordinal);
            foreach (ComponentField was in written)
            {
                if (!now.TryGetValue(was.Name, out ComponentField field)
                    && !(FieldHint.Renamed(type.Hints, was.Name) is { } renamed && now.TryGetValue(renamed, out field)))
                {
                    continue;
                }

                int from = was.Kind.SizeOf();
                int to = field.Kind.SizeOf();
                for (int i = 0; i < Math.Min(was.Count, field.Count) && was.Offset + ((i + 1) * from) <= held.Length; i++)
                {
                    FieldValue value = was.Kind.Decode(held.AsSpan(was.Offset + (i * from), from));
                    field.Kind.Encode(value, bytes.AsSpan(field.Offset + (i * to), to));
                }
            }

            return (bytes, null);
        }
        catch (Exception refused) when (refused is EndOfStreamException or ArgumentException or DecoderFallbackException)
        {
            return (null, "it is not a data asset this build reads");
        }
    }

    /// <summary>Where a field is and what it holds, whatever component it was described in.</summary>
    private static (string Name, int Offset, FieldKind Kind, int Count) Shape(ComponentField field) => (field.Name, field.Offset, field.Kind, field.Count);

    private static void Text(BinaryWriter writer, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        writer.Write((ushort)bytes.Length);
        writer.Write(bytes);
    }

    /// <summary>Reads what <see cref="Write"/> wrote, refusing to read past its end.</summary>
    private sealed class Reader(byte[] bytes)
    {
        private int _at;

        public uint UInt()
        {
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
            return value;
        }

        public string Text() => Encoding.UTF8.GetString(Take(BinaryPrimitives.ReadUInt16LittleEndian(Take(2))));

        public byte[] Bytes(int length) => Take(length).ToArray();

        private ReadOnlySpan<byte> Take(int length)
        {
            if (length < 0 || _at + length > bytes.Length)
            {
                throw new EndOfStreamException();
            }

            ReadOnlySpan<byte> taken = bytes.AsSpan(_at, length);
            _at += length;
            return taken;
        }
    }
}

public sealed unsafe partial class World
{
    /// <summary>The kinds of data asset code declares, by their full names.</summary>
    private readonly Dictionary<string, RegisteredData> _dataAssets = new(StringComparer.Ordinal);

    /// <summary>Each data asset read, by its identity: what <see cref="Data{T}(AssetRef{T})"/> gives until <see cref="ForgetData()"/>.</summary>
    private readonly Dictionary<AssetGuid, (Type Kind, byte[] Bytes)> _dataRead = [];

    /// <summary>Where each data asset an import made is kept in the editor, by its path, <c>items.csv#Sword</c>, and its file's own for the first.</summary>
    private readonly Dictionary<string, string> _importedData = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Registers a kind of data asset: as a component nothing carries, so its fields are described
    /// and shown as a component's are, and listed among the world's <see cref="DataAssetTypes"/>.
    /// What the generator behind <see cref="DataAssetAttribute"/> calls; a game's or a package's
    /// registration calls that. The same struct again is the registration it had.
    /// </summary>
    /// <typeparam name="T">The struct.</typeparam>
    /// <param name="fields">Where its fields are, measured.</param>
    /// <param name="hints">What its fields' attributes say of showing them.</param>
    /// <param name="name">Its full name, which a file names it by and its component is registered by.</param>
    /// <param name="title">Its name, which Create offers.</param>
    /// <param name="menu">Where Create offers it, its parts joined by <c>/</c>; empty for Create itself.</param>
    /// <param name="start">What one starts as.</param>
    /// <returns>The struct, as a component of this world.</returns>
    public ComponentType<T> RegisterDataAsset<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string name,
        string title,
        string menu,
        in T start)
        where T : unmanaged
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(menu);

        if (_dataAssets.TryGetValue(name, out RegisteredData? held) && held.Type == typeof(T))
        {
            return new ComponentType<T>(held.Component.Value);
        }

        ComponentType<T> described = RegisterComponent<T>(fields, hints, name, start);
        var type = new DataAssetType(
            title.Trim(),
            string.Join("/", menu.Split('/').Select(part => part.Trim()).Where(part => part.Length > 0)),
            name,
            LayoutOf(described.Id)?.Fields ?? [],
            HintsOf(described.Id),
            StartOf(described.Id));
        _dataAssets[name] = new RegisteredData(typeof(T), type, described.Id);
        lock (_assets)
        {
            _dataRead.Clear();
        }

        DataAssetsVersion++;
        return described;
    }

    /// <summary>A number that changes whenever a kind of data asset is registered or let go of, for an editor to see the list has.</summary>
    public int DataAssetsVersion { get; private set; }

    /// <summary>The kinds of data asset code declares, described for an editor, in the order of where Create offers them.</summary>
    public IReadOnlyList<DataAssetType> DataAssetTypes()
    {
        ThrowIfDisposed();
        return [.. _dataAssets.Values.Select(held => held.Described).OrderBy(type => type.MenuPath, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The data asset <paramref name="asset"/> names, read the first time it is asked for - from the
    /// pack the game plays from, or its file - and kept: a copy of its struct.
    /// </summary>
    /// <remarks>
    /// Safe from any system, parallel ones included: a read is made once, under the world's assets.
    /// A field its file cannot say is what it starts as, and said once in the log.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no kind of data asset registered here, or the asset is another kind, or cannot be read.</exception>
    /// <exception cref="KeyNotFoundException">It names nothing, or nothing the game has.</exception>
    public T Data<T>(AssetRef<T> asset)
        where T : unmanaged
    {
        ThrowIfDisposed();
        return MemoryMarshal.Read<T>(DataBytes(typeof(T), asset.Id));
    }

    /// <summary>The data asset <paramref name="asset"/> names, as <see cref="Data{T}(AssetRef{T})"/> reads it; false where it names nothing or nothing that can be read.</summary>
    public bool TryData<T>(AssetRef<T> asset, out T value)
        where T : unmanaged
    {
        try
        {
            value = Data(asset);
            return true;
        }
        catch (Exception refused) when (refused is KeyNotFoundException or InvalidOperationException)
        {
            value = default;
            return false;
        }
    }

    /// <summary>
    /// The data asset a key names, <c>Addresses.Items.Data.Sword</c>, read the first time it is asked
    /// for and kept, as <see cref="Data{T}(AssetRef{T})"/> reads one: a copy of its struct.
    /// </summary>
    /// <remarks>Safe from any system, parallel ones included.</remarks>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no kind of data asset registered here, or the asset is another kind, or cannot be read.</exception>
    /// <exception cref="KeyNotFoundException">It names nothing the game has.</exception>
    public T Data<T>(DataAddress<T> key)
        where T : unmanaged
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(key);
        return MemoryMarshal.Read<T>(DataBytes(typeof(T), DataIdOf(key)));
    }

    /// <summary>The data asset a key names, as <see cref="Data{T}(DataAddress{T})"/> reads it; false where it names nothing or nothing that can be read.</summary>
    public bool TryData<T>(DataAddress<T> key, out T value)
        where T : unmanaged
    {
        try
        {
            value = Data(key);
            return true;
        }
        catch (Exception refused) when (refused is KeyNotFoundException or InvalidOperationException)
        {
            value = default;
            return false;
        }
    }

    /// <summary>
    /// Says the data asset an import made, <c>items.csv#Sword</c>, is kept at <paramref name="artifact"/>,
    /// a <c>.asset</c> file: what a read of it reads, read again where it has been. Said of the file's
    /// own path too for the first thing its import made. The editor's, as each import lands.
    /// </summary>
    /// <param name="path">What it is named: <c>items.csv#Sword</c>, or the file's own path.</param>
    /// <param name="artifact">The whole path of the file it is kept in.</param>
    public void UseImportedData(string path, string artifact)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        lock (_assets)
        {
            _importedData[path] = artifact;
            _dataRead.Clear();
        }
    }

    /// <summary>The identity of the data asset a key names: its own, or, for a key of an address alone, what its address is the path of.</summary>
    private AssetGuid DataIdOf<T>(DataAddress<T> key)
        where T : unmanaged
    {
        if (key.Asset is { Known: true } asset)
        {
            return asset;
        }

        string path = PathByAddress(key.Address);
        if (SceneLoader.Database.IdOf(path) is { Known: true } id)
        {
            return id;
        }

        for (int at = _catalogs.Count - 1; at >= 0; at--)
        {
            if (_catalogs[at].IdOf(path) is { Known: true } packed)
            {
                return packed;
            }
        }

        throw new KeyNotFoundException($"No data asset the game has is at {key.Address}.");
    }

    /// <summary>Has the next <see cref="Data{T}(AssetRef{T})"/> of the asset <paramref name="id"/> read it again: what the editor does as its file changes.</summary>
    public void ForgetData(AssetGuid id)
    {
        lock (_assets)
        {
            _dataRead.Remove(id);
        }
    }

    /// <summary>Has the next <see cref="Data{T}(AssetRef{T})"/> of every asset read it again.</summary>
    public void ForgetData()
    {
        lock (_assets)
        {
            _dataRead.Clear();
        }
    }

    /// <summary>Whether <paramref name="component"/> names a kind of data asset, which no entity carries.</summary>
    internal bool IsDataAssetComponent(string component) => _dataAssets.ContainsKey(component);

    private byte[] DataBytes(Type kind, AssetGuid id)
    {
        RegisteredData registered = _dataAssets.Values.FirstOrDefault(held => held.Type == kind)
            ?? throw new InvalidOperationException($"{kind.Name} is no kind of data asset registered in this world: mark it [DataAsset], and build the game with the engine's source generator.");
        if (!id.Known)
        {
            throw new KeyNotFoundException($"The reference names no {registered.Described.Title}.");
        }

        lock (_assets)
        {
            if (_dataRead.TryGetValue(id, out (Type Kind, byte[] Bytes) kept))
            {
                return kept.Kind == kind
                    ? kept.Bytes
                    : throw new InvalidOperationException($"{PathOf(id) ?? id.ToString()} is a {_dataAssets.Values.FirstOrDefault(held => held.Type == kept.Kind)?.Described.Name ?? kept.Kind.Name}, not a {registered.Described.Name}.");
            }

            string path = PathOf(id) ?? throw new KeyNotFoundException($"No asset the game has is {id}, which a reference to a {registered.Described.Title} names.");
            byte[] bytes;
            if (Packed(path) is { Kind: PackEntryKind.DataAsset } packed && packed.Pack.Read(path) is { } written)
            {
                (byte[]? read, string? problem) = DataAssetBinary.Read(registered.Described, written);
                bytes = read ?? throw new InvalidOperationException($"{path} cannot be read: {problem}.");
            }
            else if ((_importedData.TryGetValue(path, out string? imported) ? imported : DataAssetFile.Is(path) ? SceneLoader.Database.FileOf(path) : null) is { } file && File.Exists(file))
            {
                string text = File.ReadAllText(file);
                if (DataAssetFile.TypeOf(text) is { } other && other != registered.Described.Name)
                {
                    throw new InvalidOperationException($"{path} is a {other}, not a {registered.Described.Name}.");
                }

                (bytes, IReadOnlyList<string> problems) = DataAssetFile.Read(registered.Described, text, path, SceneLoader.Database.IdOf);

                foreach (string problem in problems)
                {
                    Log.Write(LogSeverity.Warning, "assets", problem);
                }
            }
            else
            {
                throw new KeyNotFoundException($"{path}, a {registered.Described.Title}, is in neither the game's packs nor its folders.");
            }

            _dataRead[id] = (kind, bytes);
            return bytes;
        }
    }

    /// <summary>Lets go of the kinds of data asset an assembly declared, so it can be unloaded; see <see cref="ForgetTypesFrom"/>.</summary>
    private void ForgetDataAssetsFrom(System.Reflection.Assembly assembly)
    {
        foreach (string name in _dataAssets.Where(pair => pair.Value.Type.Assembly == assembly).Select(pair => pair.Key).ToList())
        {
            _dataAssets.Remove(name);
            DataAssetsVersion++;
        }

        lock (_assets)
        {
            _dataRead.Clear();
        }
    }

    /// <summary>The types of the kinds of data asset an assembly declared.</summary>
    private IEnumerable<Type> DataAssetsDeclaredBy(System.Reflection.Assembly assembly) =>
        [.. _dataAssets.Values.Select(held => held.Type).Where(type => type.Assembly == assembly)];

    /// <summary>
    /// Kinds of data asset found by the types of the same build loaded again from now on; what was
    /// read of them read again as it is next asked for. See <see cref="AdoptTypes"/>.
    /// </summary>
    private void AdoptDataAssets(Dictionary<Type, Type> twins)
    {
        foreach ((string name, RegisteredData held) in _dataAssets.Where(pair => twins.ContainsKey(pair.Value.Type)).ToList())
        {
            _dataAssets[name] = held with { Type = twins[held.Type] };
        }

        lock (_assets)
        {
            _dataRead.Clear();
        }
    }

    /// <summary>A kind of data asset as this world registered it.</summary>
    private sealed record RegisteredData(Type Type, DataAssetType Described, ComponentId Component);
}
