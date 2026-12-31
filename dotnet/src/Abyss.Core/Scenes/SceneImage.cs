using System.Buffers.Binary;
using System.Text;

namespace Abyss.Core.Scenes;

/// <summary>
/// A scene as a built game reads it: the components of each group of entities a column at a time, in
/// the engine's own bytes, with what cannot be bytes alongside.
/// </summary>
/// <remarks>
/// <para>
/// Entities with the same components form a group, and each byte-based component
/// (<see cref="ComponentTraits.PlainData"/>) is one column of the group: every entity's value in a row,
/// laid out as a spawn lays it out. A load spawns a group a few entities at a time and copies each
/// column into the spawn as one block, where a scene file is written field by field. What is not bytes
/// sits beside the columns: each entity's name, parent and what it draws, the values of components
/// Bevy or a plugin creates, which are added with defaults and overwritten, and the enums a file sets in
/// a byte-based component, which its layout does not describe, set once its column has spawned it.
/// </para>
/// <para>
/// Each component's layout (size, and its fields' names, kinds, offsets and counts) is stored with a
/// hash. A component with the same layout as when the image was written is copied whole; one that
/// changed since, as a game's components change between a build and a patch, is copied field by field
/// by name, with a renamed field found by its former name, an added field starting as a new one does,
/// and a removed one reported in a note.
/// </para>
/// <para>
/// It is written from the scene's file, with prefab instances built in and every mark a load adds (an
/// entity's name in its file, its prefab), so loading the image gives the same scene as loading the
/// file. See <see cref="Write"/> and
/// <see cref="SceneFile.Apply(World, SceneImage, SceneId, AssetDatabase)"/>; <see cref="SceneLoader"/>
/// reads either.
/// </para>
/// <para>
/// The file is little-endian: a 64-byte header (<c>ABYSCENE</c>, the version, the counts of entities,
/// components, assets, groups, value records and strings, each section's offset, and the file length);
/// then the components, each with its name, whether it is plain data, its size, field count and
/// layout hash, then its fields; the assets, each with its kind, name, path, identity and, for a
/// material, its description; the entities, sixteen bytes each (name, parent, mesh, material); the
/// groups, each with its components, its members and a column per plain-data component, aligned to
/// eight bytes; the value records, each an entity, a component, its field values and its enums; and
/// the strings, each zero-terminated.
/// </para>
/// </remarks>
public sealed class SceneImage
{
    /// <summary>The image version this build writes and reads; an image of any other is refused.</summary>
    public const int CurrentVersion = 1;

    /// <summary>What says nothing in a reference to a string, an entity or an asset.</summary>
    internal const uint None = uint.MaxValue;

    /// <summary>How long the header is.</summary>
    internal const int HeaderSize = 64;

    private readonly byte[] _bytes;
    private readonly int[] _strings;

    private SceneImage(
        byte[] bytes,
        int[] strings,
        ImageComponent[] components,
        SceneAsset[] assets,
        ImageEntity[] entities,
        ImageGroup[] groups,
        ImageValues[] values)
    {
        _bytes = bytes;
        _strings = strings;
        Components = components;
        Assets = assets;
        Entities = entities;
        Groups = groups;
        Values = values;
    }

    /// <summary>The eight bytes an image starts with.</summary>
    internal static ReadOnlySpan<byte> Magic => "ABYSCENE"u8;

    /// <summary>How many entities it builds.</summary>
    public int EntityCount => Entities.Length;

    internal ImageComponent[] Components { get; }

    internal SceneAsset[] Assets { get; }

    internal ImageEntity[] Entities { get; }

    internal ImageGroup[] Groups { get; }

    /// <summary>The values of Bevy's and a plugin's components, by entity, in the order of the entities.</summary>
    internal ImageValues[] Values { get; }

    /// <summary>Whether these bytes start as an image does: what tells one from a scene's text.</summary>
    public static bool Is(ReadOnlySpan<byte> start) => start.StartsWith(Magic);

    /// <summary>
    /// Writes a scene's image: its prefab instances built, each entity planned as a load in
    /// <paramref name="world"/> would plan it, and its components laid out as that world lays them out.
    /// </summary>
    /// <remarks>
    /// The world is the one whose components the image will hold: a game's, with its components
    /// registered, as the editor's is. Nothing is spawned in it; components a scene names that nothing
    /// declares are kept there, as a load keeps them.
    /// </remarks>
    /// <param name="world">The world whose components the image lays out.</param>
    /// <param name="document">The scene, as its file holds it.</param>
    /// <param name="prefabs">Where the prefabs it instances are read from.</param>
    /// <param name="output">Where the image goes.</param>
    /// <param name="packing">
    /// What a pack does to the scene after its prefab instances are built in and before layout: renaming
    /// its assets as the pack names them, making a model's material the scene's own. The document passed is
    /// the scene's and its instances', and the caller may change it.
    /// </param>
    /// <returns>How many entities it holds, and what could not be written exactly.</returns>
    /// <exception cref="SceneFormatException">The document is not a version this build applies.</exception>
    public static SceneImageWritten Write(
        World world,
        SceneDocument document,
        IPrefabSource prefabs,
        Stream output,
        Action<SceneDocument>? packing = null) =>
        SceneFile.WriteImage(world, document, prefabs, output, packing);

    /// <summary>Reads an image from a stream, all of it.</summary>
    /// <exception cref="SceneFormatException">The bytes are not an image this build reads.</exception>
    public static SceneImage Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return Read(copy.ToArray());
    }

    /// <summary>Reads an image from its bytes, which it keeps.</summary>
    /// <exception cref="SceneFormatException">The bytes are not an image this build reads.</exception>
    public static SceneImage Read(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new Reader(bytes).Image();
    }

    /// <summary>The text a string reference names, or null for <see cref="None"/>.</summary>
    internal string? Text(uint reference) =>
        reference == None ? null : Encoding.UTF8.GetString(Utf8(reference));

    /// <summary>A string's bytes, without the zero after them.</summary>
    internal ReadOnlySpan<byte> Utf8(uint reference)
    {
        int at = _strings[(int)reference * 2];
        int length = _strings[((int)reference * 2) + 1];
        return _bytes.AsSpan(at, length);
    }

    /// <summary>A string's bytes with the zero after them, as the engine takes a name.</summary>
    internal ReadOnlySpan<byte> Terminated(uint reference)
    {
        int at = _strings[(int)reference * 2];
        int length = _strings[((int)reference * 2) + 1];
        return _bytes.AsSpan(at, length + 1);
    }

    /// <summary>A column of a group: so many bytes from where it starts in the image.</summary>
    internal ReadOnlySpan<byte> Column(int at, int length) => _bytes.AsSpan(at, length);

    /// <summary>A field's values in a value record.</summary>
    internal ReadOnlySpan<byte> Bytes(int at, int length) => _bytes.AsSpan(at, length);

    /// <summary>
    /// The hash of a component's layout an image carries: its size and every field's name, place,
    /// kind and count, in the order the engine reports them - sixteen bytes of SHA-256.
    /// </summary>
    internal static byte[] LayoutHash(int size, IEnumerable<(string Name, int Offset, FieldKind Kind, int Count)> fields)
    {
        using var hashed = new MemoryStream();
        var number = new byte[4];

        void Put(int value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(number, value);
            hashed.Write(number);
        }

        Put(size);
        foreach ((string name, int offset, FieldKind kind, int count) in fields)
        {
            hashed.Write(Encoding.UTF8.GetBytes(name));
            hashed.WriteByte(0);
            Put(offset);
            Put((int)kind);
            Put(count);
        }

        return Digests.Sha256(hashed.ToArray())[..16];
    }

    /// <summary>Reads an image's sections, checking every count and reference against what is there.</summary>
    private sealed class Reader(byte[] bytes)
    {
        private readonly byte[] _bytes = bytes;
        private int[] _strings = [];

        public SceneImage Image()
        {
            if (_bytes.Length < HeaderSize || !Is(_bytes))
            {
                throw new SceneFormatException("This is not a scene image: it does not start with ABYSCENE.");
            }

            int version = Int(8);
            if (version != CurrentVersion)
            {
                throw new SceneFormatException(
                    $"This scene image is version {version} and this build reads version {CurrentVersion} alone.");
            }

            int entities = Count(12, "entities");
            int components = Count(16, "components");
            int assets = Count(20, "assets");
            int groups = Count(24, "groups");
            int values = Count(28, "value records");
            int strings = Count(32, "strings");

            if (Int(60) != _bytes.Length)
            {
                throw new SceneFormatException(
                    $"This scene image says it is {Int(60)} bytes long and it is {_bytes.Length}: it is cut short or has more after it.");
            }

            _strings = Strings(Section(56), strings);
            ImageComponent[] componentTable = ComponentTable(Section(36), components);
            SceneAsset[] assetTable = AssetTable(Section(40), assets);
            ImageEntity[] entityTable = EntityTable(Section(44), entities, assets);
            ImageGroup[] groupTable = GroupTable(Section(48), groups, componentTable, entities);
            ImageValues[] valueTable = ValueTable(Section(52), values, componentTable, entities);

            return new SceneImage(_bytes, _strings, componentTable, assetTable, entityTable, groupTable, valueTable);
        }

        private int Int(int at)
        {
            if (at < 0 || at > _bytes.Length - 4)
            {
                throw new SceneFormatException($"This scene image ends at byte {_bytes.Length}, inside what it says is there.");
            }

            return BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(at, 4));
        }

        private uint UInt(int at) => (uint)Int(at);

        private float Float(int at) => BitConverter.Int32BitsToSingle(Int(at));

        private int Count(int at, string what)
        {
            int count = Int(at);
            if (count < 0 || count > _bytes.Length)
            {
                throw new SceneFormatException($"This scene image says it holds {(uint)count} {what}, more than it could.");
            }

            return count;
        }

        /// <summary>
        /// A component's size or a field's place in it: never past the image's end for a component
        /// made from bytes, which is in the image as bytes; for another, which never is, only never
        /// less than nothing, so a big one - a particle emitter - is read beside a small scene.
        /// </summary>
        private int Measure(int at, bool plain, string what)
        {
            if (plain)
            {
                return Count(at, what);
            }

            int measured = Int(at);
            if (measured < 0)
            {
                throw new SceneFormatException($"This scene image says it holds {(uint)measured} {what}, less than none.");
            }

            return measured;
        }

        private int Section(int at)
        {
            int start = Int(at);
            if (start < HeaderSize || start > _bytes.Length)
            {
                throw new SceneFormatException($"A section of this scene image starts at byte {(uint)start}, outside it.");
            }

            return start;
        }

        private ReadOnlySpan<byte> Span(int at, int length)
        {
            if (at < 0 || length < 0 || at > _bytes.Length - length)
            {
                throw new SceneFormatException($"This scene image ends at byte {_bytes.Length}, inside what it says is there.");
            }

            return _bytes.AsSpan(at, length);
        }

        private int[] Strings(int at, int count)
        {
            var table = new int[count * 2];
            int heap = at + (count * 8);

            for (int i = 0; i < count; i++)
            {
                int start = Int(at + (i * 8));
                int length = Int(at + (i * 8) + 4);

                // Its bytes and the zero after them, inside the file.
                ReadOnlySpan<byte> held = Span(heap + start, length + 1);
                if (held[^1] != 0)
                {
                    throw new SceneFormatException("A string in this scene image is not followed by a zero.");
                }

                table[i * 2] = heap + start;
                table[(i * 2) + 1] = length;
            }

            return table;
        }

        private string? Text(uint reference)
        {
            if (reference == None)
            {
                return null;
            }

            if (reference >= _strings.Length / 2)
            {
                throw new SceneFormatException($"This scene image names string {reference}, and it holds {_strings.Length / 2}.");
            }

            return Encoding.UTF8.GetString(_bytes, _strings[(int)reference * 2], _strings[((int)reference * 2) + 1]);
        }

        private string Name(uint reference, string what) =>
            Text(reference) ?? throw new SceneFormatException($"A {what} in this scene image has no name.");

        private ImageComponent[] ComponentTable(int at, int count)
        {
            var table = new ImageComponent[count];

            for (int i = 0; i < count; i++)
            {
                string name = Name(UInt(at), "component");
                bool plain = (UInt(at + 4) & 1) != 0;
                bool list = (UInt(at + 4) & 2) != 0;
                int size = Measure(at + 8, plain || list, "bytes of a component");
                int fields = Count(at + 12, "fields of a component");
                byte[] hash = Span(at + 16, 16).ToArray();
                at += 32;

                var described = new ImageField[fields];
                for (int f = 0; f < fields; f++)
                {
                    string field = Name(UInt(at), "field");
                    int offset = Measure(at + 4, plain || list, "bytes into a component");
                    uint kind = UInt(at + 8);
                    int values = Count(at + 12, "values of a field");
                    at += 16;

                    if (kind == (uint)FieldKind.Entity || !Enum.IsDefined((FieldKind)kind))
                    {
                        throw new SceneFormatException($"'{name}.{field}' is of kind {kind}, which this build does not know.");
                    }

                    described[f] = new ImageField(field, offset, (FieldKind)kind, values);
                }

                table[i] = new ImageComponent(name, plain, size, hash, described) { List = list };
            }

            return table;
        }

        private SceneAsset[] AssetTable(int at, int count)
        {
            var table = new SceneAsset[count];

            for (int i = 0; i < count; i++)
            {
                uint kind = UInt(at);
                string name = Name(UInt(at + 4), "asset");
                string? path = Text(UInt(at + 8));
                var guid = new AssetGuid(new Guid(Span(at + 12, 16)));
                bool described = UInt(at + 28) != 0;
                at += 32;

                if (kind > (uint)SceneAssetKind.Prefab)
                {
                    throw new SceneFormatException($"The asset '{name}' is of kind {kind}, which this build does not know.");
                }

                SceneMaterial? material = null;
                if (described)
                {
                    uint flags = UInt(at + 64);
                    uint alpha = UInt(at + 68);
                    if (alpha > (uint)AlphaKind.Multiply)
                    {
                        throw new SceneFormatException($"The material '{name}' is drawn {alpha}, which this build does not know.");
                    }

                    uint uv1 = UInt(at + 92);
                    if ((uv1 & ~(uint)MaterialFiles.AllStandardTextures) != 0)
                    {
                        throw new SceneFormatException($"The material '{name}' lays textures {uv1} by the second UV set, which this build does not know.");
                    }

                    material = new SceneMaterial
                    {
                        Red = Float(at),
                        Green = Float(at + 4),
                        Blue = Float(at + 8),
                        Alpha = Float(at + 12),
                        EmissiveRed = Float(at + 16),
                        EmissiveGreen = Float(at + 20),
                        EmissiveBlue = Float(at + 24),
                        EmissiveAlpha = Float(at + 28),
                        Metallic = Float(at + 32),
                        Roughness = Float(at + 36),
                        Reflectance = Float(at + 40),
                        AlphaCutoff = Float(at + 44),
                        TilingX = Float(at + 48),
                        TilingY = Float(at + 52),
                        OffsetX = Float(at + 56),
                        OffsetY = Float(at + 60),
                        Unlit = (flags & 1) != 0,
                        DoubleSided = (flags & 2) != 0,
                        FlipNormalMapY = (flags & 4) != 0,
                        Transparency = (AlphaKind)alpha,
                        Texture = Text(UInt(at + 72)),
                        EmissiveTexture = Text(UInt(at + 76)),
                        MetallicRoughnessTexture = Text(UInt(at + 80)),
                        NormalMapTexture = Text(UInt(at + 84)),
                        OcclusionTexture = Text(UInt(at + 88)),
                        Uv1Textures = (StandardTextures)uv1,
                    };
                    at += 96;
                }

                table[i] = new SceneAsset { Name = name, Kind = (SceneAssetKind)kind, Path = path, Guid = guid, Material = material };
            }

            return table;
        }

        private ImageEntity[] EntityTable(int at, int count, int assets)
        {
            var table = new ImageEntity[count];
            ReadOnlySpan<byte> held = Span(at, count * 16);

            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> entity = held.Slice(i * 16, 16);
                uint name = BinaryPrimitives.ReadUInt32LittleEndian(entity);
                int parent = BinaryPrimitives.ReadInt32LittleEndian(entity[4..]);
                int mesh = BinaryPrimitives.ReadInt32LittleEndian(entity[8..]);
                int material = BinaryPrimitives.ReadInt32LittleEndian(entity[12..]);

                if (name != None && name >= _strings.Length / 2)
                {
                    throw new SceneFormatException($"Entity {i} of this scene image is named by string {name}, and it holds {_strings.Length / 2}.");
                }

                if (parent < -1 || parent >= count || mesh < -1 || mesh >= assets || material < -1 || material >= assets)
                {
                    throw new SceneFormatException($"Entity {i} of this scene image names a parent or an asset it does not hold.");
                }

                table[i] = new ImageEntity(name, parent, mesh, material);
            }

            return table;
        }

        private ImageGroup[] GroupTable(int at, int count, ImageComponent[] components, int entities)
        {
            var table = new ImageGroup[count];

            for (int i = 0; i < count; i++)
            {
                int held = Count(at, "components of a group");
                int members = Count(at + 4, "members of a group");
                at += 8;

                var ids = new int[held];
                for (int c = 0; c < held; c++)
                {
                    ids[c] = Index(UInt(at + (c * 4)), components.Length, "component");
                    if (!components[ids[c]].Plain)
                    {
                        throw new SceneFormatException($"A group of this scene image has a column of '{components[ids[c]].Name}', which is not made from bytes.");
                    }
                }

                at += held * 4;

                var listed = new int[members];
                for (int m = 0; m < members; m++)
                {
                    listed[m] = Index(UInt(at + (m * 4)), entities, "entity");
                }

                at += members * 4;

                var columns = new int[held];
                for (int c = 0; c < held; c++)
                {
                    at = Aligned(at);
                    int length = components[ids[c]].Size * members;
                    Span(at, length);
                    columns[c] = at;
                    at += length;
                }

                table[i] = new ImageGroup(ids, listed, columns);
            }

            return table;
        }

        private ImageValues[] ValueTable(int at, int count, ImageComponent[] components, int entities)
        {
            var table = new ImageValues[count];
            int last = -1;

            for (int i = 0; i < count; i++)
            {
                int entity = Index(UInt(at), entities, "entity");
                int component = Index(UInt(at + 4), components.Length, "component");
                int fields = Count(at + 8, "fields of a value record");
                int choices = Count(at + 12, "choices of a value record");
                at += 16;

                if (entity < last)
                {
                    throw new SceneFormatException("The value records of this scene image are not in the order of its entities.");
                }

                last = entity;
                ImageComponent described = components[component];

                var given = new ImageFieldValues[fields];
                for (int f = 0; f < fields; f++)
                {
                    int field = Index(UInt(at), described.Fields.Length, "field");
                    int values = Count(at + 4, "values of a field");
                    int length = values * described.Fields[field].Kind.SizeOf();
                    Span(at + 8, length);
                    given[f] = new ImageFieldValues(field, at + 8, values);
                    at += 8 + ((length + 3) & ~3);
                }

                var chosen = new (string Path, string Choice)[choices];
                for (int c = 0; c < choices; c++)
                {
                    chosen[c] = (Text(UInt(at)) ?? string.Empty, Name(UInt(at + 4), "choice"));
                    at += 8;
                }

                table[i] = new ImageValues(entity, component, given, chosen);
            }

            return table;
        }

        private static int Index(uint index, int count, string what)
        {
            if (index >= count)
            {
                throw new SceneFormatException($"This scene image names {what} {index}, and it holds {count}.");
            }

            return (int)index;
        }
    }

    /// <summary>Where the next column starts: on an eight-byte boundary from the start of the image.</summary>
    internal static int Aligned(int at) => (at + 7) & ~7;
}

/// <summary>What writing a scene's image did.</summary>
/// <param name="Entities">How many entities it holds, its prefab instances built.</param>
/// <param name="Notes">What could not be written exactly, in words, as a load of the file would say it.</param>
public sealed record SceneImageWritten(int Entities, IReadOnlyList<string> Notes);

/// <summary>One component an image holds: its name, whether it is made from bytes, and its layout.</summary>
internal sealed record ImageComponent(string Name, bool Plain, int Size, byte[] Hash, ImageField[] Fields)
{
    /// <summary>Whether it is a list, its size and fields its item's.</summary>
    public bool List { get; init; }
}

/// <summary>One field of a component as the image lays it out.</summary>
internal readonly record struct ImageField(string Name, int Offset, FieldKind Kind, int Count);

/// <summary>
/// One entity of an image: its name, its parent among the image's entities, and the meshes and
/// materials it draws with among its assets; <c>-1</c> for none.
/// </summary>
internal readonly record struct ImageEntity(uint Name, int Parent, int Mesh, int Material);

/// <summary>One set of components: its members, and where each component's column starts in the image.</summary>
internal sealed record ImageGroup(int[] Components, int[] Members, int[] Columns);

/// <summary>What one entity holds of one component Bevy or a plugin makes: some fields' values and some choices.</summary>
internal sealed record ImageValues(int Entity, int Component, ImageFieldValues[] Fields, (string Path, string Choice)[] Choices);

/// <summary>One field's values in a value record: where its bytes start in the image, and how many there are.</summary>
internal readonly record struct ImageFieldValues(int Field, int At, int Count);
