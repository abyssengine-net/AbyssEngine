using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>A component a game might declare: how often it makes something, and the prefab it makes.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Spawner
{
    /// <summary>Seconds between one and the next.</summary>
    public float Every;

    /// <summary>What it makes.</summary>
    public PrefabRef Enemy;
}

/// <summary>
/// A field naming a prefab: one field of two numbers, its identity's halves, shown as a slot; written
/// in a scene as the file it names, found by its path when its identity is lost; and loaded as a
/// game loads a prefab - as an address and a label are, in the folders and from a pack.
/// </summary>
public sealed class PrefabRefTests : IDisposable
{
    private const string Lamp = "prefabs/lamp.prefab";
    private const string Post = "prefabs/post.prefab";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-prefab-ref-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public PrefabRefTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "prefabs"));
        Directory.CreateDirectory(Path.Combine(_root, "assets", "textures"));
        File.WriteAllText(Path.Combine(Assets, Lamp), SceneJson.ToJson(Named("Lamp")));
        File.WriteAllText(Path.Combine(Assets, Post), SceneJson.ToJson(Named("Post")));
        File.WriteAllText(Path.Combine(Assets, "textures", "glow.png"), "not read");
    }

    private string Assets => Path.Combine(_root, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A prefab of one entity, called <paramref name="name"/>, where it is put.</summary>
    private static SceneDocument Named(string name)
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 7,
            Name = name,
            Components = [new SceneComponent { Name = "Transform", Fields = [new SceneField("scale.x", [1]), new SceneField("scale.y", [1]), new SceneField("scale.z", [1])] }],
        });
        return prefab;
    }

    private World Game(string? assets = null, bool folders = true)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets ?? Assets) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        Spawner.Register(world);
        if (folders)
        {
            world.SceneLoader.Database = AssetDatabase.Open(Assets);
            world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        }

        return world;
    }

    private static void Until(World world, Func<bool> done)
    {
        for (int frame = 0; frame < 2_000 && !done(); frame++)
        {
            world.SceneLoader.Step();
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.True(done(), "it never happened");
    }

    private static ulong SpawnerWith(World world, Spawner value)
    {
        Archetype holder = world.CreateArchetype(world.Transform().Id, world.GlobalTransform().Id, world.Component<Spawner>().Id);
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(holder, 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        batch.GetSpan<Spawner>(2)[0] = value;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static Spawner Read(World world, ulong entity)
    {
        var bytes = new byte[Marshal.SizeOf<Spawner>()];
        world.ReadComponent(entity, world.Component<Spawner>().Id, bytes);
        return MemoryMarshal.Read<Spawner>(bytes);
    }

    /// <summary>
    /// The generator describes a <see cref="PrefabRef"/> as one field of two whole numbers where it
    /// is, and hints it is a prefab; the world registers it so.
    /// </summary>
    [Fact]
    public void APrefabFieldIsOneFieldOfTwoNumbers()
    {
        ComponentFieldSpec enemy = Assert.Single(Spawner.AbyssFields.ToArray(), field => field.Name == "Enemy");
        Assert.Equal((FieldKind.U64, 2, 8), (enemy.Kind, enemy.Count, enemy.Offset));
        FieldHint hint = Assert.Single(Spawner.AbyssHints.ToArray());
        Assert.Equal(("Enemy", FieldAsset.Prefab), (hint.Field, hint.Asset));

        using World world = World.Create();
        ComponentType<Spawner> spawner = Spawner.Register(world);
        ComponentField registered = Assert.Single(world.LayoutOf(spawner.Id)!.Fields, field => field.Name == "Enemy");
        Assert.Equal((FieldKind.U64, 2), (registered.Kind, registered.Count));
        Assert.Equal(FieldAsset.Prefab, Assert.Single(world.HintsOf(spawner.Id)).Asset);
    }

    /// <summary>
    /// An identity's halves are the bytes .NET writes a <see cref="Guid"/> in, read little-endian, and
    /// make it again; and every struct holding one is laid out as those halves, as the engine reads
    /// its field of two whole numbers, a string's entry after them.
    /// </summary>
    [Fact]
    public void AnIdentityIsLaidOutAsItsTwoHalves()
    {
        // Guid.Parse("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b").ToByteArray() is 2e 3c 8a 0f 1d 7b 5f 4e 9a 6b 8c 7d 6e 5f 4a 3b.
        var id = new AssetGuid(Guid.Parse("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b"));
        Assert.Equal((0x4e5f7b1d0f8a3c2eUL, 0x3b4a5f6e7d8c6b9aUL), (id.Low, id.High));
        Assert.Equal(id, AssetGuid.FromHalves(id.Low, id.High));
        Assert.Equal((0UL, 0UL), (AssetGuid.None.Low, AssetGuid.None.High));

        static (ulong Low, ulong High) Halves<T>(T held)
            where T : unmanaged
        {
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in held));
            return (BitConverter.ToUInt64(bytes), BitConverter.ToUInt64(bytes[8..]));
        }

        Assert.Equal((id.Low, id.High), Halves(new PrefabRef(id)));
        Assert.Equal((id.Low, id.High), Halves(new FileRef(id)));
        Assert.Equal((id.Low, id.High), Halves(new AssetRef<int>(id)));
        Assert.Equal((id.Low, id.High), Halves(new PrefabInstance(id)));
        var said = new LocalizedString(id, 5);
        Assert.Equal((id.Low, id.High), Halves(said));
        Assert.Equal(5UL, BitConverter.ToUInt64(MemoryMarshal.AsBytes(new ReadOnlySpan<LocalizedString>(in said))[16..]));
        Assert.Equal(24, Marshal.SizeOf<LocalizedString>());
        Assert.Equal((16, 16), (Marshal.SizeOf<PrefabRef>(), Marshal.SizeOf<FileRef>()));
    }

    /// <summary>A reference holds an identity as its two halves, as the prefab marker does; none is none.</summary>
    [Fact]
    public void AReferenceHoldsAnIdentity()
    {
        var id = new AssetGuid(Guid.NewGuid());
        var held = new PrefabRef(id);
        var marker = new PrefabInstance(id);

        Assert.Equal(id, held.Id);
        Assert.Equal((marker.Low, marker.High), (held.Low, held.High));
        Assert.Equal(held, new PrefabRef(held.Low, held.High));
        Assert.True(held == new PrefabRef(id));
        Assert.True(held != PrefabRef.None);
        Assert.False(held.IsNone);
        Assert.True(PrefabRef.None.IsNone);
        Assert.True(new PrefabRef(AssetGuid.None).IsNone);
        Assert.False(new PrefabRef(1, 0).IsNone);
        Assert.False(new PrefabRef(0, 1).IsNone);
        Assert.Equal(AssetGuid.None, PrefabRef.None.Id);
        Assert.Equal(id.ToString(), held.ToString());
        Assert.Equal("none", PrefabRef.None.ToString());
        Assert.Equal(held.GetHashCode(), new PrefabRef(id).GetHashCode());
        Assert.True(held.Equals((object)new PrefabRef(id)));
    }

    /// <summary>
    /// A scene writes a field naming a prefab as the file - its path, then its identity - not as two
    /// numbers; read back and built, the component names the same prefab. A field naming none is not
    /// written, as any default is not.
    /// </summary>
    [Fact]
    public void AFieldNamingAPrefabIsWrittenAsTheFile()
    {
        World source = Game();
        AssetDatabase database = source.SceneLoader.Database;
        AssetGuid lamp = database.IdOf(Lamp);
        ulong named = SpawnerWith(source, new Spawner { Every = 2f, Enemy = new PrefabRef(lamp) });
        ulong none = SpawnerWith(source, new Spawner { Every = 3f });

        SceneDocument document = SceneFile.Capture(source, [named, none], database).Document;
        string json = SceneJson.ToJson(document);

        Assert.Contains($$"""
            "Enemy": {
            """, json, StringComparison.Ordinal);
        Assert.Contains($"\"prefab\": \"{Lamp}\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"guid\": \"{lamp}\"", json, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "\"Enemy\""));
        SceneField field = Assert.Single(document.Entities[0].Components.Single(component => component.Name == "Spawner").Fields, field => field.Name == "Enemy");
        Assert.Equal(new SceneReference(FieldAsset.Prefab, Lamp, lamp), field.Reference);

        World target = Game();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json), target.SceneLoader.Database);

        Assert.Equal(lamp, Read(target, load.Entities[0]).Enemy.Id);
        Assert.Equal(2f, Read(target, load.Entities[0]).Every);
        Assert.True(Read(target, load.Entities[1]).Enemy.IsNone);
        Assert.Equal(json, SceneJson.ToJson(SceneFile.Capture(target, [.. load.Entities], target.SceneLoader.Database).Document));
    }

    /// <summary>
    /// A field whose identity is no file's now - its sidecar was lost, and its file given another - is
    /// found by the path the scene wrote; one whose identity is known keeps it wherever the file is;
    /// and with no folders to look in, the identity is kept as written.
    /// </summary>
    [Fact]
    public void AFieldWhoseIdentityIsLostIsFoundByItsPath()
    {
        World world = Game();
        AssetGuid lamp = world.SceneLoader.Database.IdOf(Lamp);
        AssetGuid post = world.SceneLoader.Database.IdOf(Post);
        var lost = new AssetGuid(Guid.NewGuid());

        string json = $$"""
            {
              "abyssScene": 1,
              "entities": [
                { "name": "Lost", "components": { "Spawner": { "Every": 1, "Enemy": { "prefab": "{{Lamp}}", "guid": "{{lost}}" } } } },
                { "name": "Moved", "components": { "Spawner": { "Enemy": { "prefab": "prefabs/old.prefab", "guid": "{{post}}" } } } },
                { "name": "Pathed", "components": { "Spawner": { "Enemy": { "prefab": "{{Lamp}}" } } } },
                { "name": "Nowhere", "components": { "Spawner": { "Enemy": { "prefab": null, "guid": "{{lost}}" } } } }
              ]
            }
            """;

        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse(json), world.SceneLoader.Database);
        Assert.Equal(lamp, Read(world, load.Entities[0]).Enemy.Id);
        Assert.Equal(post, Read(world, load.Entities[1]).Enemy.Id);
        Assert.Equal(lamp, Read(world, load.Entities[2]).Enemy.Id);
        Assert.Equal(lost, Read(world, load.Entities[3]).Enemy.Id);

        World bare = Game(Path.Combine(_root, "bare"), folders: false);
        SceneLoad kept = SceneFile.Apply(bare, SceneJson.Parse(json));
        Assert.Equal(lost, Read(bare, kept.Entities[0]).Enemy.Id);
        Assert.True(Read(bare, kept.Entities[2]).Enemy.IsNone);

        Assert.Throws<SceneFormatException>(() => SceneJson.Parse("""
            { "abyssScene": 1, "entities": [ { "components": { "Spawner": { "Enemy": { "prefab": 3 } } } } ] }
            """));
    }

    /// <summary>
    /// A game loads the prefab a field names, as it loads one by its path: the same id for the same
    /// prefab, and an instance made of it; a field naming none is refused, saying so.
    /// </summary>
    [Fact]
    public void AGameLoadsThePrefabAFieldNames()
    {
        World world = Game();
        var assets = new AssetAccess(world);
        PrefabRef lamp = new(world.SceneLoader.Database.IdOf(Lamp));

        PrefabId loaded = assets.LoadPrefab(lamp);
        Assert.Equal(loaded, world.LoadPrefab(Lamp));
        Until(world, () => world.StateOf(loaded) == AssetState.Loaded);

        ulong made = world.Instantiate(loaded, System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity);
        Until(world, () => world.EntityName(made) == "Lamp");

        ArgumentException refused = Assert.Throws<ArgumentException>(() => assets.LoadPrefab(PrefabRef.None));
        Assert.Contains("names no prefab", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game loads by an address - a prefab's, a mesh's after it with #, a scene's - and by a path
    /// where nothing has the address; and every addressable prefab with a label, in order of their
    /// paths, leaving out what else has it.
    /// </summary>
    [Fact]
    public void AGameLoadsByAddressAndByLabel()
    {
        World world = Game();
        AssetDatabase database = world.SceneLoader.Database;
        database.SetAddress(Lamp, new AssetAddress("lamp", ["lights"]));
        database.SetAddress(Post, new AssetAddress("street/post", ["lights", "street"]));
        database.SetAddress("textures/glow.png", new AssetAddress("glow", ["lights"]));
        var assets = new AssetAccess(world);

        Assert.Equal(Lamp, world.Addressed("lamp"));
        Assert.Null(world.Addressed(Lamp));
        Assert.Equal(Post, world.PathByAddress("street/post"));
        Assert.Equal($"{Post}#Mesh0", world.PathByAddress("street/post#Mesh0"));
        Assert.Equal("models/x.gltf#Mesh0", world.PathByAddress("models/x.gltf#Mesh0"));
        Assert.Equal([Lamp, Post, "textures/glow.png"], world.Labeled("lights"));

        PrefabId byAddress = assets.LoadPrefab(new PrefabAddress("lamp"));
        Assert.Equal(byAddress, world.LoadPrefab(Lamp));
        Assert.Equal(byAddress, assets.LoadPrefab(new PrefabAddress(Lamp)));

        IReadOnlyList<PrefabId> lights = assets.LoadPrefabs(new LabelName("lights"));
        Assert.Equal([byAddress, world.LoadPrefab(Post)], lights);
        Assert.Empty(assets.LoadPrefabs(new LabelName("nothing")));
        Until(world, () => lights.All(prefab => world.StateOf(prefab) == AssetState.Loaded));

        File.WriteAllText(Path.Combine(Assets, "level.scene"), SceneJson.ToJson(Named("Level")));
        database.Refresh();
        database.SetAddress("level.scene", new AssetAddress("first level"));
        SceneId scene = new SceneAccess(world).Load(new SceneAddress("first level"), SceneMode.Additive);
        Until(world, () => world.SceneLoader.StateOf(scene) == SceneState.Active);
        Assert.Equal("level.scene", world.ScenePath(scene));
    }

    /// <summary>
    /// A built game, with no folders, finds what a pack holds through its catalog: a prefab by its
    /// address, by the identity a field holds, and by a label.
    /// </summary>
    [Fact]
    public void ABuiltGameFindsThroughTheCatalog()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress(Lamp, new AssetAddress("lamp", ["lights"]));
        AssetGuid lamp = database.IdOf(Lamp);
        AssetGuid post = database.IdOf(Post);

        string pack = Path.Combine(_root, "game.abypack");
        using (World packing = World.Create())
        using (PackWriter writer = PackWriter.Create(pack, new AssetGuid(Guid.NewGuid())))
        {
            packing.Transform();
            foreach ((string path, AssetGuid id) in new[] { (Lamp, lamp), (Post, post) })
            {
                using var image = new MemoryStream();
                SceneImage.Write(packing, SceneJson.Parse(File.ReadAllText(Path.Combine(Assets, path))), PrefabSource.None, image);
                writer.Add(id, 0, PackEntryKind.Prefab, path, image.ToArray());
            }

            AssetCatalog catalog = AssetCatalog.Of(database, [Lamp, Post]);
            writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, System.Text.Encoding.UTF8.GetBytes(catalog.ToJson()));
            writer.Finish();
        }

        World world = Game(Path.Combine(_root, "player"), folders: false);
        Directory.CreateDirectory(Path.Combine(_root, "player"));
        Assert.Equal(3, world.MountPack(pack));

        Assert.Equal(Lamp, world.Addressed("lamp"));
        Assert.Equal([Lamp], world.Labeled("lights"));
        Assert.Equal(Post, world.PathOf(post));

        PrefabId byField = world.LoadPrefab(new PrefabRef(post));
        PrefabId byAddress = new AssetAccess(world).LoadPrefab(new PrefabAddress("lamp"));
        Until(world, () => world.StateOf(byField) == AssetState.Loaded && world.StateOf(byAddress) == AssetState.Loaded);
        Assert.Equal(byField, world.LoadPrefab(Post));
    }

    /// <summary>A pack's catalog this build cannot read is said in the log, and finds nothing.</summary>
    [Fact]
    public void ACatalogThatCannotBeReadIsSaid()
    {
        string pack = Path.Combine(_root, "odd.abypack");
        using (PackWriter writer = PackWriter.Create(pack, new AssetGuid(Guid.NewGuid())))
        {
            writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, "{ \"abyssCatalog\": 9 }"u8);
            writer.Finish();
        }

        LogReader reader = LogReader.FromNow();
        World world = Game(Path.Combine(_root, "player"), folders: false);
        Directory.CreateDirectory(Path.Combine(_root, "player"));
        world.MountPack(pack);

        Assert.Null(world.Addressed("lamp"));
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "address" && entry.Severity == LogSeverity.Warning && entry.Message.Contains("is from a later build", StringComparison.Ordinal));
    }
}
