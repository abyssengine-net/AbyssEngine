using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary><c>Drift</c> as a scene's image was written with it: how high, how fast, and where in its round.</summary>
[AbyssComponent(Name = "Drift")]
[StructLayout(LayoutKind.Sequential)]
public partial struct DriftWritten
{
    /// <summary>How high.</summary>
    public float Height;

    /// <summary>How fast.</summary>
    public float Speed;

    /// <summary>Where in its round.</summary>
    public float Phase;
}

/// <summary>
/// <c>Drift</c> laid out otherwise since: a field before the rest, its height renamed, its speed a
/// double, and where it is in its round gone.
/// </summary>
[AbyssComponent(Name = "Drift")]
[StructLayout(LayoutKind.Sequential)]
public partial struct DriftSince
{
    /// <summary>How far it leans, new since.</summary>
    public float Tilt;

    /// <summary>How high, as it is called now.</summary>
    [FormerlySerializedAs("Height")]
    public float Lift;

    /// <summary>How fast, as a double now.</summary>
    public double Speed;
}

/// <summary><c>Drift</c> renamed since the image was written, saying what it was called.</summary>
[AbyssComponent]
[FormerlySerializedAs("Drift")]
[StructLayout(LayoutKind.Sequential)]
public partial struct Drifting
{
    /// <summary>How high.</summary>
    public float Height;

    /// <summary>How fast.</summary>
    public float Speed;

    /// <summary>Where in its round.</summary>
    public float Phase;
}

/// <summary>
/// A scene's image: written from its file, read back, and built into the world its file builds -
/// its prefab instances in it, its components copied a column at a time, one laid out otherwise
/// since carried field by field by name, one nothing declares kept - and refused where its bytes
/// are not an image this build reads.
/// </summary>
public sealed class SceneImageTests : IDisposable
{
    /// <summary>Prefabs a test wrote, found by the identity each was given.</summary>
    private sealed class Shelf : IPrefabSource
    {
        private readonly Dictionary<AssetGuid, SceneDocument> _held = [];

        public AssetGuid Add(SceneDocument prefab)
        {
            var id = new AssetGuid(Guid.NewGuid());
            _held[id] = prefab;
            return id;
        }

        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            if (_held.TryGetValue(id, out SceneDocument? found))
            {
                why = string.Empty;
                return found;
            }

            why = "nothing on this shelf has that identity";
            return null;
        }
    }

    /// <summary>
    /// A root with two pyramids under it, each drawn with the engine's cube in a red of the scene's
    /// own, its textures laid four by two and moved, its normal map and occlusion by the second UV set, and drifting, the second
    /// saved hidden, and a sun switched off, its brightness set.
    /// </summary>
    private const string Pyramids = """
        {
          "abyssScene": 1,
          "assets": [
            { "name": "Cube", "kind": "mesh" },
            { "name": "red", "kind": "material", "color": [1, 0, 0, 1], "roughness": 0.25, "tiling": [4, 2], "offset": [0.5, 0.25], "uv1Textures": ["normal", "occlusion"], "vertexColors": true }
          ],
          "entities": [
            { "id": 101, "name": "Root", "visibility": "Inherited", "transform": { "translation.y": 1.5 } },
            { "id": 102, "name": "Pyramid 1", "parent": 0, "mesh": "Cube", "material": "red",
              "transform": { "translation.x": -3.5, "scale.x": 0.5 },
              "components": { "Drift": { "Height": 0.25, "Speed": 2, "Phase": 1 } } },
            { "id": 103, "name": "Pyramid 2", "parent": 0, "mesh": "Cube", "material": "red", "visibility": "Hidden",
              "transform": { "translation.z": 4.25 },
              "components": { "Drift": { "Height": 0.5, "Speed": 3, "Phase": 2 } } },
            { "id": 104, "name": "Sun", "visibility": "Hidden", "transform": { "translation.y": 9 },
              "components": { "DirectionalLight": { "illuminance": 1234, "shadow_depth_bias": 0.25 } } }
          ]
        }
        """;

    private readonly Shelf _shelf = new();
    private readonly List<World> _worlds = [];
    private readonly string _assets = Path.Combine(Path.GetTempPath(), $"abyss-image-{Guid.NewGuid():N}");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_assets, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A world with the engine's meshes, and <c>Drift</c> as it was written unless told otherwise.</summary>
    private World Ready(bool drift = true, string? assets = null)
    {
        World world = World.Create(new WorldSetup { Assets = assets is null ? new AssetSetup() : new AssetSetup(assets) });
        _worlds.Add(world);
        if (drift)
        {
            DriftWritten.Register(world);
        }

        return world;
    }

    /// <summary>A scene's image as <paramref name="world"/> lays it out, written and read back.</summary>
    private SceneImage Image(World world, SceneDocument document, out SceneImageWritten written)
    {
        using var bytes = new MemoryStream();
        written = SceneImage.Write(world, document, _shelf, bytes);
        return SceneImage.Read(bytes.ToArray());
    }

    private byte[] Bytes(World world, SceneDocument document)
    {
        using var bytes = new MemoryStream();
        SceneImage.Write(world, document, _shelf, bytes);
        return bytes.ToArray();
    }

    /// <summary>A scene as a save writes it, every prefab it instances found on the shelf.</summary>
    private string Written(World world, SceneId scene) =>
        SceneJson.ToJson(SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document);

    /// <summary>
    /// An image builds the world its file builds: written down again, the two are the same, value
    /// for value - the pyramids under their root, drawn, drifting, and the sun switched off and as
    /// bright as it was - with nothing said of either.
    /// </summary>
    [Fact]
    public void AnImageBuildsTheWorldItsFileBuilds()
    {
        SceneDocument document = SceneJson.Parse(Pyramids);

        World fromFile = Ready();
        SceneLoad file = SceneFile.Apply(fromFile, document, fromFile.CreateScene(), AssetDatabase.Empty, _shelf);

        World fromImage = Ready();
        SceneImage image = Image(Ready(), document, out SceneImageWritten written);
        SceneLoad built = SceneFile.Apply(fromImage, image, fromImage.CreateScene(), AssetDatabase.Empty);

        Assert.Equal((4, 4), (written.Entities, image.EntityCount));
        Assert.Empty(written.Notes);
        Assert.Empty(file.Notes);
        Assert.Empty(built.Notes);
        Assert.Equal(Written(fromFile, file.Scene), Written(fromImage, built.Scene));
        Assert.Equal(["Pyramid 1", "Pyramid 2", "Root", "Sun"], built.Named.Keys.Order());
        Assert.Equal(built.Named["Root"], fromImage.ParentOf(built.Named["Pyramid 2"]));
        Assert.Contains("\"illuminance\": 1234", Written(fromImage, built.Scene), StringComparison.Ordinal);
        Assert.Contains("\"shadow_depth_bias\": 0.25", Written(fromImage, built.Scene), StringComparison.Ordinal);
        Assert.Contains("\"tiling\": [4, 2]", Written(fromImage, built.Scene), StringComparison.Ordinal);
        Assert.Contains("\"offset\": [0.5, 0.25]", Written(fromImage, built.Scene), StringComparison.Ordinal);
        Assert.Contains("\"uv1Textures\": [\"normal\", \"occlusion\"]", Written(fromImage, built.Scene), StringComparison.Ordinal);
        Assert.Contains("\"vertexColors\": true", Written(fromImage, built.Scene), StringComparison.Ordinal);

        // A mesh saved hidden stays hidden, its mesh given after its visibility was set.
        ComponentId visibility = fromImage.ComponentByName("Visibility")!.Value;
        Assert.Equal("\"Hidden\"", fromImage.ChoicesIn(built.Named["Pyramid 2"], visibility)[""]);
        Assert.Equal("\"Hidden\"", fromFile.ChoicesIn(file.Named["Pyramid 2"], fromFile.ComponentByName("Visibility")!.Value)[""]);
        Assert.Equal("\"Inherited\"", fromImage.ChoicesIn(built.Named["Pyramid 1"], visibility)[""]);
    }

    /// <summary>
    /// An optional number - a UI element's aspect ratio - which a file holds bare, as Bevy writes one,
    /// is set as the enum it is from the file and from its image, with nothing said of either.
    /// </summary>
    [Fact]
    public void AnOptionalNumberWrittenBareIsSetFromAFileAndItsImage()
    {
        SceneDocument document = SceneJson.Parse("""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Panel", "components": { "Node": { "aspect_ratio": 1.5, "width": { "Px": 10.0 } } } }
              ]
            }
            """);

        World fromFile = Ready(drift: false);
        SceneLoad file = SceneFile.Apply(fromFile, document, fromFile.CreateScene(), AssetDatabase.Empty, _shelf);
        World fromImage = Ready(drift: false);
        SceneImage image = Image(Ready(drift: false), document, out SceneImageWritten written);
        SceneLoad built = SceneFile.Apply(fromImage, image, fromImage.CreateScene(), AssetDatabase.Empty);

        Assert.Empty(file.Notes);
        Assert.Empty(written.Notes);
        Assert.Empty(built.Notes);
        foreach ((World world, SceneLoad load) in new[] { (fromFile, file), (fromImage, built) })
        {
            IReadOnlyDictionary<string, string> choices = world.ChoicesIn(load.Named["Panel"], world.ComponentByName("Node")!.Value);
            Assert.Equal(1.5, double.Parse(choices["aspect_ratio"], System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// The enum a file sets in a component made from bytes - who moves a networked entity - is set
    /// from its image as from the file, though its column holds no enums, beside the values of an
    /// entity's other components, with nothing said of either.
    /// </summary>
    [Fact]
    public void AnEnumInAComponentMadeFromBytesIsSetFromItsImage()
    {
        SceneDocument document = SceneJson.Parse("""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Runner", "visibility": "Hidden",
                  "components": { "Networked": { "movement": "Predicted" }, "Drift": { "Height": 0.5 } } },
                { "id": 2, "name": "Crate", "components": { "Networked": { "movement": "Owner" } } },
                { "id": 3, "name": "Wall", "components": { "Networked": {} } }
              ]
            }
            """);

        World fromFile = Ready();
        SceneLoad file = SceneFile.Apply(fromFile, document, fromFile.CreateScene(), AssetDatabase.Empty, _shelf);
        World fromImage = Ready();
        SceneImage image = Image(Ready(), document, out SceneImageWritten written);
        SceneLoad built = SceneFile.Apply(fromImage, image, fromImage.CreateScene(), AssetDatabase.Empty);

        Assert.Empty(file.Notes);
        Assert.Empty(written.Notes);
        Assert.Empty(built.Notes);
        Assert.Equal(Written(fromFile, file.Scene), Written(fromImage, built.Scene));
        foreach ((World world, SceneLoad load) in new[] { (fromFile, file), (fromImage, built) })
        {
            ComponentId networked = world.Networked().Id;
            Assert.Equal(NetMovement.Predicted, Read<Networked>(world, load.Named["Runner"], networked).Movement);
            Assert.Equal(NetMovement.Owner, Read<Networked>(world, load.Named["Crate"], networked).Movement);
            Assert.Equal(NetMovement.Server, Read<Networked>(world, load.Named["Wall"], networked).Movement);
            Assert.Equal(0.5f, Read<DriftWritten>(world, load.Named["Runner"], world.Component<DriftWritten>().Id).Height);
            Assert.Equal("\"Hidden\"", world.ChoicesIn(load.Named["Runner"], world.ComponentByName("Visibility")!.Value)[""]);
        }
    }

    /// <summary>
    /// A number written bare where an enum that is no optional one is - a width of 320, not 320
    /// pixels - is refused by the file and its image alike, said as a load says it.
    /// </summary>
    [Fact]
    public void ABareNumberWhereAnEnumIsIsRefusedByTheFileAndItsImageAlike()
    {
        SceneDocument document = SceneJson.Parse("""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Panel", "components": { "Node": { "width": 320.0 } } }
              ]
            }
            """);

        World fromFile = Ready(drift: false);
        SceneLoad file = SceneFile.Apply(fromFile, document, fromFile.CreateScene(), AssetDatabase.Empty, _shelf);
        Image(Ready(drift: false), document, out SceneImageWritten written);

        Assert.Contains("'width'", Assert.Single(file.Notes), StringComparison.Ordinal);
        Assert.Equal(file.Notes, written.Notes);
        Assert.Equal("\"Auto\"", fromFile.ChoicesIn(file.Named["Panel"], fromFile.ComponentByName("Node")!.Value)["width"]);
    }

    /// <summary>
    /// What a load would refuse is refused in the image, and said as a load says it: a field the
    /// component does not have.
    /// </summary>
    [Fact]
    public void WhatTheFileCannotSayIsSaidAsItsLoadSaysIt()
    {
        SceneDocument document = SceneJson.Parse(Pyramids.Replace("\"Phase\": 1", "\"Wobble\": 1", StringComparison.Ordinal));

        World fromFile = Ready();
        SceneLoad file = SceneFile.Apply(fromFile, document);
        Image(Ready(), document, out SceneImageWritten written);

        Assert.Equal(file.Notes, written.Notes);
        Assert.Contains("no field called 'Wobble'", Assert.Single(written.Notes), StringComparison.Ordinal);
    }

    /// <summary>
    /// The prefab instances a scene holds are built into its image: loaded with no prefab to read,
    /// each is an instance of its prefab, its parts the prefab's, with what the scene changed in it,
    /// as its file builds them.
    /// </summary>
    [Fact]
    public void PrefabInstancesAreBuiltIntoTheImage()
    {
        var lamp = new SceneDocument();
        lamp.Entities.Add(new SceneEntity { Id = 1001, Name = "Lamp", Components = [Placed(0, 1, 0)] });
        lamp.Entities.Add(new SceneEntity { Id = 1002, Name = "Bulb", Parent = 0, Components = [Placed(0, 2, 0)] });
        lamp.Entities.Add(new SceneEntity { Id = 1003, Name = "Shade", Parent = 0, Components = [Placed(0, 3, 0)] });
        AssetGuid lamps = _shelf.Add(lamp);

        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset { Name = "lamp", Kind = SceneAssetKind.Prefab, Path = "prefabs/lamp.prefab", Guid = lamps });
        document.Entities.Add(new SceneEntity { Id = 7, Prefab = "lamp" });
        document.Entities.Add(new SceneEntity
        {
            Id = 8,
            Name = "Spare",
            Prefab = "lamp",
            Overrides = [new SceneOverride { Id = 1002, Components = [Placed(0, 8, 0)] }],
        });

        World fromFile = Ready();
        SceneLoad file = SceneFile.Apply(fromFile, document, fromFile.CreateScene(), AssetDatabase.Empty, _shelf);

        World fromImage = Ready();
        SceneLoad built = SceneFile.Apply(fromImage, Image(Ready(), document, out _), fromImage.CreateScene(), AssetDatabase.Empty);

        Assert.Equal(6, built.Entities.Count);
        Assert.Equal([lamps, lamps], SceneFile.Instanced(fromImage, [.. built.Entities]).Values);
        Assert.Equal(4, SceneFile.Parts(fromImage, [.. built.Entities]).Count);
        Assert.Equal(Written(fromFile, file.Scene), Written(fromImage, built.Scene));
    }

    /// <summary>
    /// A component laid out otherwise since the image was written is carried field by field by
    /// name: a field renamed by the name it had, a field made a double as a double, a field added
    /// as it starts, and one gone said in a note.
    /// </summary>
    [Fact]
    public void AComponentLaidOutOtherwiseIsCarriedByName()
    {
        SceneImage image = Image(Ready(), SceneJson.Parse(Pyramids), out _);

        World since = Ready(drift: false);
        ComponentId drift = DriftSince.Register(since).Id;
        SceneLoad built = SceneFile.Apply(since, image, since.CreateScene(), AssetDatabase.Empty);

        Assert.Contains("'Drift' has no field called 'Phase' in this world, so that value was dropped", built.Notes);
        DriftSince first = Read<DriftSince>(since, built.Named["Pyramid 1"], drift);
        DriftSince second = Read<DriftSince>(since, built.Named["Pyramid 2"], drift);
        Assert.Equal((0f, 0.25f, 2d), (first.Tilt, first.Lift, first.Speed));
        Assert.Equal((0f, 0.5f, 3d), (second.Tilt, second.Lift, second.Speed));
    }

    /// <summary>
    /// An image's components as a world has them, found by one build, are what the next build of it
    /// takes, carried and noted as they were, while the world declares what it did then; a component
    /// registered since has them found again, and another image never takes them.
    /// </summary>
    [Fact]
    public void AnImagesComponentsAreFoundOnceWhileTheWorldDeclaresTheSame()
    {
        SceneImage image = Image(Ready(), SceneJson.Parse(Pyramids), out _);
        SceneImage other = Image(Ready(), SceneJson.Parse(Pyramids), out _);
        World since = Ready(drift: false);
        ComponentId drift = DriftSince.Register(since).Id;

        SceneFile.ImageComponents? Built(SceneImage built, SceneFile.ImageComponents? known)
        {
            var building = new SceneFile.ImageBuilding(since, built, since.CreateScene(), AssetDatabase.Empty) { Known = known };
            building.Step(static () => false);
            SceneLoad load = building.Result!;
            Assert.Equal(["'Drift' has no field called 'Phase' in this world, so that value was dropped"], load.Notes);
            Assert.Equal(0.25f, Read<DriftSince>(since, load.Named["Pyramid 1"], drift).Lift);
            return building.Components;
        }

        SceneFile.ImageComponents found = Built(image, null)!;
        Assert.Same(found, Built(image, found));
        Assert.NotSame(found, Built(other, found));

        Drifting.Register(since);
        Assert.NotSame(found, Built(image, found));
    }

    /// <summary>A component renamed since the image was written is found by the name it says it had, its values whole.</summary>
    [Fact]
    public void AComponentRenamedIsFoundByTheNameItHad()
    {
        SceneImage image = Image(Ready(), SceneJson.Parse(Pyramids), out _);

        World renamed = Ready(drift: false);
        ComponentId drifting = Drifting.Register(renamed).Id;
        SceneLoad built = SceneFile.Apply(renamed, image, renamed.CreateScene(), AssetDatabase.Empty);

        Assert.Empty(built.Notes);
        Drifting first = Read<Drifting>(renamed, built.Named["Pyramid 1"], drifting);
        Assert.Equal((0.25f, 2f, 1f), (first.Height, first.Speed, first.Phase));
    }

    /// <summary>
    /// A component nothing declares where the image is loaded is kept on its entities with what the
    /// image holds of it, as a scene's file keeps one, and written down again as it was.
    /// </summary>
    [Fact]
    public void AComponentNothingDeclaresIsKept()
    {
        SceneImage image = Image(Ready(), SceneJson.Parse(Pyramids), out _);

        World without = Ready(drift: false);
        SceneLoad built = SceneFile.Apply(without, image, without.CreateScene(), AssetDatabase.Empty);

        Assert.Contains(built.Notes, note => note.StartsWith("nothing in this world declares 'Drift'", StringComparison.Ordinal));
        string written = Written(without, built.Scene);
        Assert.Contains("\"Drift\": {", written, StringComparison.Ordinal);
        Assert.Contains("\"Phase\": 2", written, StringComparison.Ordinal);
    }

    /// <summary>
    /// What is not an image this build reads is refused, saying why: another file, a later version or
    /// an earlier one, one cut short, and one naming a parent it does not hold.
    /// </summary>
    [Fact]
    public void WhatIsNotAnImageIsRefused()
    {
        byte[] bytes = Bytes(Ready(), SceneJson.Parse(Pyramids));

        Assert.True(SceneImage.Is(bytes));
        Assert.False(SceneImage.Is(System.Text.Encoding.UTF8.GetBytes(Pyramids)));
        Assert.Contains("ABYSCENE", Refused(System.Text.Encoding.UTF8.GetBytes(Pyramids)), StringComparison.Ordinal);

        byte[] later = [.. bytes];
        BinaryPrimitives.WriteInt32LittleEndian(later.AsSpan(8), SceneImage.CurrentVersion + 1);
        Assert.Contains($"version {SceneImage.CurrentVersion + 1}", Refused(later), StringComparison.Ordinal);
        byte[] earlier = [.. bytes];
        BinaryPrimitives.WriteInt32LittleEndian(earlier.AsSpan(8), SceneImage.CurrentVersion - 1);
        Assert.Contains($"version {SceneImage.CurrentVersion - 1} and this build reads version {SceneImage.CurrentVersion} alone", Refused(earlier), StringComparison.Ordinal);

        Assert.Contains("cut short", Refused(bytes[..^1]), StringComparison.Ordinal);

        byte[] orphan = [.. bytes];
        int entities = BinaryPrimitives.ReadInt32LittleEndian(orphan.AsSpan(44));
        BinaryPrimitives.WriteInt32LittleEndian(orphan.AsSpan(entities + 16 + 4), 99);
        Assert.Contains("names a parent or an asset it does not hold", Refused(orphan), StringComparison.Ordinal);

        static string Refused(byte[] bytes) => Assert.Throws<SceneFormatException>(() => SceneImage.Read(bytes)).Message;
    }

    /// <summary>
    /// An image that says what cannot be is refused, saying why: a string with no zero after it, a
    /// column of a component that is not made from bytes, value records out of their entities'
    /// order, a field of a kind this build does not know, and a material laying a texture by the
    /// second UV set that is no slot of its.
    /// </summary>
    [Theory]
    [InlineData("no zero", "not followed by a zero")]
    [InlineData("a column of a type", "not made from bytes")]
    [InlineData("out of order", "not in the order of its entities")]
    [InlineData("an unknown kind", "which this build does not know")]
    [InlineData("a slot past the five", "lays textures 32 by the second UV set, which this build does not know")]
    public void AnImageSayingWhatCannotBeIsRefused(string broken, string said)
    {
        byte[] bytes = Bytes(Ready(), SceneJson.Parse(Pyramids));
        int components = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(36));

        switch (broken)
        {
            case "no zero":
                // The first string's zero: its length past where the strings' bytes start.
                int strings = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(56));
                int count = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(32));
                int length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(strings + 4));
                bytes[strings + (count * 8) + length] = (byte)'x';
                break;

            case "a column of a type":
                // The first component is the first group's first column's.
                bytes[components + 4] = 0;
                break;

            case "a slot past the five":
                // The material red's, after its twenty-three numbers: each asset is 32 bytes, and
                // a material's 96 more.
                int at = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(40));
                while (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 28)) == 0)
                {
                    at += 32;
                }

                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at + 32 + 92), 32);
                break;

            case "out of order":
                // The first record said to be the last entity's, before the others.
                int values = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(52));
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(values), 3);
                break;

            default:
                // The first component's first field.
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(components + 32 + 8), 99);
                break;
        }

        Assert.Contains(said, Assert.Throws<SceneFormatException>(() => SceneImage.Read(bytes)).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A component not made from bytes is never in the image as bytes, so it may be bigger than the
    /// image is, as a particle emitter is beside a small scene; one made from bytes, laid out in
    /// columns, may not; and none is less than no bytes.
    /// </summary>
    [Fact]
    public void OnlyAComponentMadeFromBytesIsNeverBiggerThanTheImage()
    {
        byte[] bytes = Bytes(Ready(), SceneJson.Parse(Pyramids));
        int at = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(36));
        int count = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16));
        int? plain = null;
        int? other = null;
        for (int i = 0; i < count; i++)
        {
            int fields = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at + 12));
            if ((bytes[at + 4] & 1) != 0)
            {
                plain ??= at;
            }
            else if (fields > 0)
            {
                other ??= at;
            }

            at += 32 + (fields * 16);
        }

        Assert.NotNull(plain);
        Assert.NotNull(other);

        byte[] big = [.. bytes];
        BinaryPrimitives.WriteInt32LittleEndian(big.AsSpan(other.Value + 8), bytes.Length + 1);
        BinaryPrimitives.WriteInt32LittleEndian(big.AsSpan(other.Value + 32 + 4), bytes.Length + 1);
        Assert.NotNull(SceneImage.Read(big));

        byte[] column = [.. bytes];
        BinaryPrimitives.WriteInt32LittleEndian(column.AsSpan(plain.Value + 8), bytes.Length + 1);
        Assert.Contains("bytes of a component, more than it could", Assert.Throws<SceneFormatException>(() => SceneImage.Read(column)).Message, StringComparison.Ordinal);

        byte[] less = [.. bytes];
        BinaryPrimitives.WriteInt32LittleEndian(less.AsSpan(other.Value + 8), -1);
        Assert.Contains("bytes of a component, less than none", Assert.Throws<SceneFormatException>(() => SceneImage.Read(less)).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The loader reads a scene's image as a game loads any scene, told from a file by how it starts:
    /// nothing of it seen until all of it is there, and then all of it.
    /// </summary>
    [Fact]
    public void TheLoaderBuildsAnImageAsItBuildsAFile()
    {
        Directory.CreateDirectory(Path.Combine(_assets, "scenes"));
        File.WriteAllBytes(Path.Combine(_assets, "scenes", "pyramids.abyscene"), Bytes(Ready(), SceneJson.Parse(Pyramids)));

        World world = Ready(assets: _assets);
        world.SceneLoader.Budget = TimeSpan.Zero;
        SceneId scene = world.SceneLoader.Load("scenes/pyramids.abyscene", SceneMode.Additive);

        // By the clock, not a count of steps: the file is read on a thread of its own, which other
        // tests running beside this one can hold up.
        int seen = -1;
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && world.SceneLoader.StateOf(scene) != SceneState.Active)
        {
            world.SceneLoader.Step();
            if (world.SceneLoader.StateOf(scene) == SceneState.Loading)
            {
                using Query query = world.CreateQuery(world.Component<DriftWritten>().Read());
                seen = Math.Max(seen, query.Resolve().EntityCount);
            }

            Thread.Sleep(0);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        Assert.Equal(0, seen);
        Assert.Equal(4, world.EntitiesIn(scene).Length);
        using Query shown = world.CreateQuery(world.Component<DriftWritten>().Read());
        Assert.Equal(2, shown.Resolve().EntityCount);
    }

    private static SceneComponent Placed(double x, double y, double z) =>
        new()
        {
            Name = "Transform",
            Fields =
            [
                new SceneField("translation.x", [x]),
                new SceneField("translation.y", [y]),
                new SceneField("translation.z", [z]),
            ],
        };

    /// <summary>A component's value as an entity holds it.</summary>
    private static T Read<T>(World world, ulong entity, ComponentId component)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, component, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
