using System.Numerics;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A prefab a game loads to make instances of: loaded once and held for each load, with what it is
/// drawn with; an instance built at the entity it gave, under its parent and where it was asked to
/// be, whether its prefab had loaded or was still loading; despawned whole; and what it was drawn
/// with gone with its last instance and its last load.
/// </summary>
public sealed class PrefabLoadTests : IDisposable
{
    private const string Lamp = "prefabs/lamp.prefab";
    private const string Checker = "textures/checker.png";
    private const string Shape = "models/pyramid.gltf#Mesh0/Primitive0";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-prefab-load-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public PrefabLoadTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prefabs"));
        Directory.CreateDirectory(Path.Combine(_root, "textures"));
        File.Copy(Path.Combine(Repository(), "assets", "textures", "checker.png"), Path.Combine(_root, Checker));
        File.WriteAllText(Path.Combine(_root, Lamp), SceneJson.ToJson(LampPrefab()));
    }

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

    private static string Repository([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

    /// <summary>A lamp: its stand, drawn with the cube in a checkered surface and twice the size, and a bulb under it.</summary>
    private static SceneDocument LampPrefab()
    {
        var prefab = new SceneDocument();
        prefab.Assets.Add(new SceneAsset { Name = "Cube", Kind = SceneAssetKind.Mesh });
        prefab.Assets.Add(new SceneAsset { Name = "Checker", Kind = SceneAssetKind.Image, Path = Checker });
        prefab.Assets.Add(new SceneAsset { Name = "Checkered", Kind = SceneAssetKind.Material, Material = new SceneMaterial { Texture = "Checker" } });
        prefab.Entities.Add(new SceneEntity { Id = 10, Name = "Lamp", Mesh = "Cube", Material = "Checkered", Components = [Placed(scale: 2f)] });
        prefab.Entities.Add(new SceneEntity { Id = 11, Name = "Bulb", Parent = 0, Components = [Placed(scale: 1f)] });
        return prefab;
    }

    private static SceneComponent Placed(float scale) =>
        new()
        {
            Name = "Transform",
            Fields =
            [
                new SceneField("translation.x", [0]),
                new SceneField("translation.y", [0]),
                new SceneField("translation.z", [0]),
                new SceneField("rotation.x", [0]),
                new SceneField("rotation.y", [0]),
                new SceneField("rotation.z", [0]),
                new SceneField("rotation.w", [1]),
                new SceneField("scale.x", [scale]),
                new SceneField("scale.y", [scale]),
                new SceneField("scale.z", [scale]),
            ],
        };

    private World Game()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        return world;
    }

    /// <summary>Frames until <paramref name="done"/> says so, or long enough that it never will.</summary>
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

    private static bool There(World world, ulong entity)
    {
        try
        {
            _ = world.EntityName(entity);
            return true;
        }
        catch (AbyssException)
        {
            return false;
        }
    }

    private static ulong ChildOf(World world, ulong parent, string name)
    {
        using Query query = world.CreateQuery(world.Transform().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            foreach (ulong entity in chunk.Entities)
            {
                if (world.ParentOf(entity) == parent && world.EntityName(entity) == name)
                {
                    return entity;
                }
            }
        }

        return 0;
    }

    private static Thrust ThrustOf(World world, ulong wanted)
    {
        using Query query = world.CreateQuery(world.Component<Thrust>().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<Thrust> thrusts = chunk.GetReadOnlySpan<Thrust>(0);
            for (int at = 0; at < entities.Length; at++)
            {
                if (entities[at] == wanted)
                {
                    return thrusts[at];
                }
            }
        }

        throw new InvalidOperationException("it has no thrust");
    }

    /// <summary>
    /// The same prefab loaded twice is one id held twice, loading and then loaded with what it is
    /// drawn with; given back twice it is gone, and a third time is refused.
    /// </summary>
    [Fact]
    public void APrefabIsOneIdHeldForEachLoad()
    {
        World world = Game();
        PrefabId first = world.LoadPrefab(Lamp);
        PrefabId second = world.LoadPrefab(Lamp);

        Assert.Equal(first, second);
        Assert.Equal("prefab 1", first.ToString());
        Assert.Equal(AssetState.Loading, world.StateOf(first));

        Until(world, () => world.StateOf(first) == AssetState.Loaded);
        Assert.Equal(AssetState.Loaded, world.StateOf(world.LoadImage(Checker)));

        world.Release(first);
        Assert.Equal(AssetState.Loaded, world.StateOf(second));
        world.Release(second);
        Assert.Equal(AssetState.Unloaded, world.StateOf(first));
        Assert.Throws<InvalidOperationException>(() => world.Release(first));
        Assert.Throws<InvalidOperationException>(() => world.Instantiate(first, Vector3.Zero, Quaternion.Identity));
    }

    /// <summary>
    /// An instance is built at the entity it gave: its top named as the prefab's, its bulb under it,
    /// where it was asked to be and turned as asked, its scale the prefab's; under a parent when given.
    /// </summary>
    [Fact]
    public void AnInstanceIsBuiltAtTheEntityItGave()
    {
        World world = Game();
        PrefabId lamp = world.LoadPrefab(Lamp);
        Until(world, () => world.StateOf(lamp) == AssetState.Loaded);

        Quaternion turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f);
        ulong root = world.Instantiate(lamp, new Vector3(1f, 2f, 3f), turned);

        Assert.Equal("Lamp", world.EntityName(root));
        Assert.Null(world.ParentOf(root));
        Assert.NotEqual(0UL, ChildOf(world, root, "Bulb"));
        Assert.NotNull(world.MeshOf(root));

        HandlePlacement placed = Assert.Single(world.Placements([root]));
        Assert.Equal(new Vector3(1f, 2f, 3f), placed.Translation);
        Assert.Equal(turned.Y, placed.Rotation.Y, 5);
        Assert.Equal(new Vector3(2f), placed.Scale);

        ulong under = world.Instantiate(lamp, Vector3.UnitX, Quaternion.Identity, parent: root);
        Assert.Equal(root, world.ParentOf(under));
        Assert.NotEqual(root, under);
    }

    /// <summary>
    /// An instance asked for under a parent is built there, never among the entities with no parent:
    /// it takes no place in their order, and theirs stays as it was.
    /// </summary>
    [Fact]
    public void AnInstanceUnderAParentIsNeverARoot()
    {
        World world = Game();
        PrefabId lamp = world.LoadPrefab(Lamp);
        Until(world, () => world.StateOf(lamp) == AssetState.Loaded);
        ComponentId order = world.ComponentByName("RootOrder")!.Value;

        ulong first = world.Instantiate(lamp, Vector3.Zero, Quaternion.Identity);
        ulong second = world.Instantiate(lamp, Vector3.Zero, Quaternion.Identity);
        world.OrderRoots([second, first]);
        ulong under = world.Instantiate(lamp, Vector3.Zero, Quaternion.Identity, parent: first);

        Assert.Equal(first, world.ParentOf(under));
        Assert.DoesNotContain(order, world.ComponentsOf(under));
        ulong[] listed = [first, under, second];
        world.SortAsHierarchy(listed);
        Assert.Equal([second, first, under], listed);
    }

    /// <summary>
    /// An instance of a prefab still loading is not there until the prefab has loaded, and is built
    /// at the entity it gave then; despawned before, it never is.
    /// </summary>
    [Fact]
    public void AnInstanceOfAPrefabStillLoadingIsBuiltOnceItHas()
    {
        World world = Game();
        PrefabId lamp = world.LoadPrefab(Lamp);
        ulong root = world.Instantiate(lamp, Vector3.Zero, Quaternion.Identity);
        ulong gone = world.Instantiate(lamp, Vector3.Zero, Quaternion.Identity);
        world.Release(lamp);

        Assert.False(There(world, root));

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(gone);
        world.Apply(commands);

        Until(world, () => There(world, root));
        Assert.Equal("Lamp", world.EntityName(root));
        Assert.False(There(world, gone));

        // Built, the last instance gave back its hold: the prefab is gone.
        Assert.Equal(AssetState.Unloaded, world.StateOf(lamp));
    }

    /// <summary>
    /// An instance despawned while its prefab is still loading is never built, though the prefab is
    /// still held and loads: what it held is given back, and the prefab goes with its last load.
    /// </summary>
    [Fact]
    public void AnInstanceDespawnedWhileItsPrefabLoadsIsNeverBuilt()
    {
        World world = Game();
        PrefabId lamp = world.LoadPrefab(Lamp);
        ulong gone = world.Instantiate(lamp, Vector3.Zero, Quaternion.Identity);

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(gone);
        world.Apply(commands);

        Until(world, () => world.StateOf(lamp) == AssetState.Loaded);
        world.SceneLoader.Step();
        Assert.False(There(world, gone));

        world.Release(lamp);
        Assert.Equal(AssetState.Unloaded, world.StateOf(lamp));
    }

    /// <summary>
    /// A buffer builds an instance where it was recorded, so what was recorded after it finds it: a
    /// component given to its top. A system that did not declare instancing may not record one.
    /// </summary>
    [Fact]
    public void ABufferBuildsAnInstanceWhereItWasRecorded()
    {
        World world = Game();
        ComponentType<Thrust> thrust = Thrust.Register(world);
        PrefabId lamp = world.LoadPrefab(Lamp);
        Until(world, () => world.StateOf(lamp) == AssetState.Loaded);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong root = commands.Instantiate(lamp, Vector3.Zero, Quaternion.Identity);
        ComponentBatch batch = commands.AddComponents(world.CreateArchetype(thrust.Id), [root]);
        batch.GetSpan<Thrust>(0)[0] = new Thrust { Speed = 5f, Enabled = true };
        Assert.Equal(2, commands.Count);
        world.Apply(commands);

        Assert.Equal(5f, ThrustOf(world, root).Speed);
        Assert.True(commands.IsEmpty);

        var undeclared = new CommandBuffer(world, "Spawner", StructuralAccess.None.AndDespawn);
        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => undeclared.Instantiate(lamp, Vector3.Zero, Quaternion.Identity));
        Assert.Contains("AndInstantiate", refused.Message, StringComparison.Ordinal);
        Assert.True(new CommandBuffer(world, "Spawner", StructuralAccess.None.AndInstantiate).Instantiate(lamp, Vector3.Zero, Quaternion.Identity) != 0);
    }

    /// <summary>
    /// A buffer cleared before it applies builds nothing, and gives back what its instances held: the
    /// prefab goes with its last load.
    /// </summary>
    [Fact]
    public void ABufferClearedBuildsNothing()
    {
        World world = Game();
        PrefabId lamp = world.LoadPrefab(Lamp);
        Until(world, () => world.StateOf(lamp) == AssetState.Loaded);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong root = commands.Instantiate(lamp, Vector3.Zero, Quaternion.Identity);
        commands.Clear();
        world.Release(lamp);

        Assert.False(There(world, root));
        Assert.Equal(AssetState.Unloaded, world.StateOf(lamp));
    }

    /// <summary>
    /// What an instance is drawn with stays while it does - the prefab given back - and goes with it:
    /// despawning its top takes all of it, the bulb too.
    /// </summary>
    [Fact]
    public void WhatAnInstanceIsDrawnWithGoesWithIt()
    {
        World world = Game();
        PrefabId lamp = world.LoadPrefab(Lamp);
        Until(world, () => world.StateOf(lamp) == AssetState.Loaded);

        ImageId checker = world.LoadImage(Checker);
        world.Release(checker);
        ulong root = world.Instantiate(lamp, Vector3.Zero, Quaternion.Identity);
        ulong bulb = ChildOf(world, root, "Bulb");
        world.Release(lamp);

        world.Tick();
        world.Tick();
        Assert.Equal(AssetState.Loaded, world.StateOf(checker));

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(root);
        world.Apply(commands);
        Assert.False(There(world, bulb));

        Until(world, () => world.StateOf(checker) == AssetState.Unloaded);
    }

    /// <summary>A prefab that is not there fails, saying why; an instance of it is never built, and it can still be given back.</summary>
    [Fact]
    public void APrefabThatIsNotThereFails()
    {
        LogReader reader = LogReader.FromNow();
        World world = Game();
        PrefabId missing = world.LoadPrefab("prefabs/missing.prefab");
        ulong root = world.Instantiate(missing, Vector3.Zero, Quaternion.Identity);

        Until(world, () => world.StateOf(missing) == AssetState.Failed);
        world.SceneLoader.Step();
        Assert.False(There(world, root));

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "prefab" && entry.Severity == LogSeverity.Error && entry.Message.StartsWith("prefabs/missing.prefab could not be loaded", StringComparison.Ordinal));

        world.Release(missing);
        Assert.Equal(AssetState.Unloaded, world.StateOf(missing));
    }

    /// <summary>The loader forgetting what a game loaded - Stop - forgets its prefabs too.</summary>
    [Fact]
    public void StopForgetsThePrefabs()
    {
        World world = Game();
        PrefabId lamp = world.LoadPrefab(Lamp);
        world.SceneLoader.Forget();
        Assert.Equal(AssetState.Unloaded, world.StateOf(lamp));
        Assert.NotEqual(lamp, world.LoadPrefab(Lamp));
    }

    /// <summary>
    /// A game's scene lets go of what it loaded once its entities hold it, so it goes when the scene
    /// is unloaded; the editor's keeps it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AScenesLoadLetsGoOfWhatItLoadedInAGame(bool game)
    {
        // The lamp, and a pyramid drawn with the model's mesh, which is loaded by its path.
        Directory.CreateDirectory(Path.Combine(_root, "models"));
        File.Copy(Path.Combine(Repository(), "assets", "models", "pyramid.gltf"), Path.Combine(_root, "models", "pyramid.gltf"));
        SceneDocument scenery = LampPrefab();
        scenery.Assets.Add(new SceneAsset { Name = "Pyramid", Kind = SceneAssetKind.Mesh, Path = Shape });
        scenery.Entities.Add(new SceneEntity { Id = 12, Name = "Pyramid", Mesh = "Pyramid", Material = "Checkered", Components = [Placed(scale: 1f)] });
        File.WriteAllText(Path.Combine(_root, "lamp.scene"), SceneJson.ToJson(scenery));
        World world = Game().WithModels(_root);
        Assert.True(world.SceneLoader.LetsGo, "a game's scenes let go of what they loaded unless told otherwise");
        world.SceneLoader.LetsGo = game;

        SceneId scene = world.SceneLoader.Load("lamp.scene", SceneMode.Additive);
        Until(world, () => world.SceneLoader.StateOf(scene) == SceneState.Active);

        ImageId checker = world.LoadImage(Checker);
        world.Release(checker);
        MeshId shape = world.LoadMesh(Shape);
        world.Release(shape);
        Until(world, () => world.StateOf(checker) == AssetState.Loaded && world.StateOf(shape) == AssetState.Loaded);

        world.SceneLoader.Unload(scene);
        Until(world, () => world.SceneLoader.StateOf(scene) == SceneState.None);
        for (int frame = 0; frame < 3; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
        }

        Assert.Equal(game ? AssetState.Unloaded : AssetState.Loaded, world.StateOf(checker));
        Assert.Equal(game ? AssetState.Unloaded : AssetState.Loaded, world.StateOf(shape));
    }
}
