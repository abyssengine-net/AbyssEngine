using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A test list whose items name other entities: a hub's spokes, and how heavy each is.</summary>
[AbyssList]
public partial struct TestSpoke
{
    /// <summary>The entity it reaches.</summary>
    public EntityRef Target;

    /// <summary>How heavy.</summary>
    public float Weight;
}

/// <summary>
/// A list in a scene: its file writes how many items and what of each differs from a new one, and
/// its image the items whole; each builds the list it was written from, an item's entity named by
/// the scene, an item laid out otherwise carried by name, a field renamed found by the name it had;
/// a list no code declares is kept and comes back; and a prefab's instance writes only the items it
/// changed.
/// </summary>
public sealed class ListSceneTests : IDisposable
{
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
            why = _held.ContainsKey(id) ? string.Empty : "nothing on this shelf has that identity";
            return _held.GetValueOrDefault(id);
        }
    }

    private readonly Shelf _shelf = new();
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        TestWaypoint.Register(world);
        TestSpoke.Register(world);
        return world;
    }

    private static TestWaypoint Point(float x, float wait = 0.5f) => new() { Position = new Vector3(x, 0f, 0f), Wait = wait };

    private static (float X, float Wait)[] Held(World world, ulong entity) =>
        [.. world.ListOf<TestWaypoint>(entity).ToArray().Select(point => (point.Position.X, point.Wait))];

    /// <summary>An entity carrying a path of these points, alone in a scene.</summary>
    private static (SceneId Scene, ulong Entity) Pathed(World world, params TestWaypoint[] points)
    {
        SceneId scene = world.CreateScene();
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.List<TestWaypoint>().Id), 1, scene).Entities[0];
        world.Apply(commands);
        world.SetList(entity, world.List<TestWaypoint>(), points);
        return (scene, entity);
    }

    private SceneDocument Captured(World world, SceneId scene) =>
        SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;

    private SceneImage Image(World world, SceneDocument document)
    {
        using var bytes = new MemoryStream();
        SceneImageWritten written = SceneImage.Write(world, document, _shelf, bytes);
        Assert.Empty(written.Notes);
        return SceneImage.Read(bytes.ToArray());
    }

    /// <summary>
    /// A scene's file writes a list as how many items it holds and each field of each that differs
    /// from what a new item starts as; read back, from the file and from its image, it is the list
    /// it was written from.
    /// </summary>
    [Fact]
    public void ASceneKeepsAListByWhatDiffersFromANewItem()
    {
        World world = Ready();
        (SceneId scene, _) = Pathed(world, Point(1f), Point(2f, wait: 3f));

        SceneDocument document = Captured(world, scene);
        SceneComponent written = Assert.Single(Assert.Single(document.Entities).Components, component => component.Name == "TestWaypoint");
        Assert.Equal(["Count", "[0].Position.X", "[1].Position.X", "[1].Wait"], written.Fields.Select(field => field.Name));
        string json = SceneJson.ToJson(document);
        Assert.Contains("\"[1].Wait\": 3", json, StringComparison.Ordinal);

        World fromFile = Ready();
        SceneLoad file = SceneFile.Apply(fromFile, SceneJson.Parse(json), fromFile.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Empty(file.Notes);
        Assert.Equal([(1f, 0.5f), (2f, 3f)], Held(fromFile, Assert.Single(file.Entities)));

        World fromImage = Ready();
        SceneLoad built = SceneFile.Apply(fromImage, Image(Ready(), document), fromImage.CreateScene(), AssetDatabase.Empty);
        Assert.Empty(built.Notes);
        Assert.Equal([(1f, 0.5f), (2f, 3f)], Held(fromImage, Assert.Single(built.Entities)));

        Assert.Equal(SceneJson.ToJson(Captured(fromFile, file.Scene)), SceneJson.ToJson(Captured(fromImage, built.Scene)));
    }

    /// <summary>
    /// An item's entity is the id the scene gives it, in the file, and its place in the image; built,
    /// each names the entity built for it.
    /// </summary>
    [Fact]
    public void AnItemsEntityIsTheOneTheSceneNames()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity { Id = 11, Name = "First" });
        document.Entities.Add(new SceneEntity { Id = 12, Name = "Second" });
        document.Entities.Add(new SceneEntity
        {
            Id = 10,
            Name = "Hub",
            Components =
            [
                new SceneComponent
                {
                    Name = "TestSpoke",
                    Fields = [new("Count", [3]), SceneField.Naming("[0].Target", 12), new("[0].Weight", [2]), SceneField.Naming("[2].Target", 11)],
                },
            ],
        });

        foreach (bool fromImage in new[] { false, true })
        {
            World world = Ready();
            SceneLoad load = fromImage
                ? SceneFile.Apply(world, Image(Ready(), document), world.CreateScene(), AssetDatabase.Empty)
                : SceneFile.Apply(world, document, world.CreateScene(), AssetDatabase.Empty, _shelf);
            Assert.Empty(load.Notes);

            TestSpoke[] spokes = world.ListOf<TestSpoke>(load.Named["Hub"]).ToArray();
            Assert.Equal([load.Named["Second"], 0UL, load.Named["First"]], spokes.Select(spoke => spoke.Target.Entity));
            Assert.Equal([2f, 0f, 0f], spokes.Select(spoke => spoke.Weight));

            SceneComponent again = Assert.Single(Captured(world, load.Scene).Entities.Single(entity => entity.Name == "Hub").Components, component => component.Name == "TestSpoke");
            Assert.Equal(["Count", "[0].Target", "[0].Weight", "[2].Target"], again.Fields.Select(field => field.Name));
        }
    }

    /// <summary>
    /// An item's entity that went and came back with a snapshot put back, under another number, is
    /// named as it is now; one that never went is left as it was.
    /// </summary>
    [Fact]
    public void AnItemsEntityIsPointedAtTheOneThatCameBack()
    {
        World world = Ready();
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] made = commands.Spawn(world.CreateArchetype(world.Transform().Id), 3).Entities.ToArray();
        world.Apply(commands);
        (ulong hub, ulong gone, ulong stays) = (made[0], made[1], made[2]);
        world.AddComponent(hub, world.List<TestSpoke>().Id);
        world.SetList(hub, world.List<TestSpoke>(), [new TestSpoke { Target = new EntityRef(gone) }, new TestSpoke { Target = new EntityRef(stays), Weight = 1f }]);

        using WorldSnapshot snapshot = world.Snapshot();
        CommandBuffer despawn = world.CreateCommandBuffer();
        despawn.Despawn(gone);
        world.Apply(despawn);
        SnapshotRestore restored = snapshot.Restore();
        ulong back = Assert.Single(restored.Respawned).Is;

        Assert.NotEqual(gone, back);
        Assert.Equal([back, stays], world.ListOf<TestSpoke>(hub).ToArray().Select(spoke => spoke.Target.Entity));
    }

    /// <summary>An item laid out otherwise since its image was written is carried by its fields' names; a field gone is said.</summary>
    [Fact]
    public void AnImagesItemsAreCarriedByNameOntoAnItemLaidOutOtherwise()
    {
        World writing = Ready();
        (SceneId scene, _) = Pathed(writing, Point(1f, wait: 2f), Point(3f, wait: 4f));
        SceneImage image = Image(writing, Captured(writing, scene));

        World reading = World.Create();
        _worlds.Add(reading);
        reading.RegisterList<Reordered>([new("Wait", 0, FieldKind.F64, 1), new("Label", 8, FieldKind.I32, 1)], [], "TestWaypoint", new Reordered { Wait = 0, Label = 7, Pad = 0 });

        SceneLoad built = SceneFile.Apply(reading, image, reading.CreateScene(), AssetDatabase.Empty);
        Assert.Contains(built.Notes, note => note.Contains("Position.X", StringComparison.Ordinal));
        Assert.Equal([(2.0, 7), (4.0, 7)], reading.ListOf<Reordered>(Assert.Single(built.Entities)).ToArray().Select(item => (item.Wait, item.Label)));
    }

    private struct Reordered
    {
        public double Wait;
        public int Label;
        public int Pad;
    }

    /// <summary>A field of a list's item renamed is found by the name it had, the scene written before.</summary>
    [Fact]
    public void AnItemsFieldRenamedIsFoundByTheNameItHad()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.RegisterList<Renamed>([new("Pause", 0, FieldKind.F32, 1)], [new FieldHint("Pause") { FormerNames = ["Wait"] }], "Path", new Renamed { Pause = 0f });

        SceneDocument document = SceneJson.Parse("""
            { "abyssScene": 14, "entities": [ { "id": 1, "name": "Walker", "components": { "Path": { "Count": 2, "[1].Wait": 1.5 } } } ] }
            """);
        SceneLoad load = SceneFile.Apply(world, document);
        Assert.Empty(load.Notes);
        Assert.Equal([0f, 1.5f], world.ListOf<Renamed>(Assert.Single(load.Entities)).ToArray().Select(item => item.Pause));
    }

    private struct Renamed
    {
        public float Pause;
    }

    /// <summary>
    /// A list no code declares is kept as what the scene holds of it, written again as it was read;
    /// declared again, its items come back.
    /// </summary>
    [Fact]
    public void AListNoCodeDeclaresIsKeptAndComesBack()
    {
        World world = World.Create();
        _worlds.Add(world);
        const string Scene = """
            { "abyssScene": 14, "entities": [ { "id": 1, "name": "Walker", "components": { "TestWaypoint": { "Count": 2, "[0].Wait": 1.5, "[1].Position.X": 4 } } } ] }
            """;

        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse(Scene), world.CreateScene(), AssetDatabase.Empty, _shelf);
        ulong walker = Assert.Single(load.Entities);
        ComponentId kept = world.MissingNamed("TestWaypoint")!.Value;
        SceneComponent again = Assert.Single(Captured(world, load.Scene).Entities[0].Components, component => component.Name == "TestWaypoint");
        Assert.Equal(["Count", "[0].Wait", "[1].Position.X"], again.Fields.Select(field => field.Name));

        ListType<TestWaypoint> path = TestWaypoint.Register(world);
        world.MoveComponent(kept, path.Id);
        Assert.Equal([(0f, 1.5f), (4f, 0.5f)], Held(world, walker));
    }

    /// <summary>
    /// An instance of a prefab holding a list writes only the items' fields it changed — one set back
    /// to what a new item starts as among them — and loaded again, holds them.
    /// </summary>
    [Fact]
    public void AnInstanceWritesOnlyTheItemsItChanged()
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 1,
            Name = "Walker",
            Components = [new SceneComponent { Name = "TestWaypoint", Fields = [new("Count", [2]), new("[0].Position.X", [1]), new("[1].Position.X", [2]), new("[1].Wait", [3])] }],
        });
        AssetGuid walker = _shelf.Add(prefab);

        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "walker", Kind = SceneAssetKind.Prefab, Path = "prefabs/walker.prefab", Guid = walker });
        scene.Entities.Add(new SceneEntity { Prefab = "walker" });

        World world = Ready();
        SceneId placed = world.CreateScene();
        SceneLoad load = SceneFile.Apply(world, scene, placed, AssetDatabase.Empty, _shelf);
        ulong root = load.Named["Walker"];
        Assert.Equal([(1f, 0.5f), (2f, 3f)], Held(world, root));

        Assert.DoesNotContain(Captured(world, placed).Entities[0].Components, component => component.Name == "TestWaypoint");

        DynamicList<TestWaypoint> list = world.ListOf<TestWaypoint>(root);
        list[0].Position.X = 9f;
        list[1].Wait = 0.5f;
        SceneDocument saved = Captured(world, placed);
        SceneComponent overridden = Assert.Single(saved.Entities[0].Components, component => component.Name == "TestWaypoint");
        Assert.Equal(["[0].Position.X", "[1].Wait"], overridden.Fields.Select(field => field.Name));

        World again = Ready();
        SceneLoad reloaded = SceneFile.Apply(again, SceneJson.Parse(SceneJson.ToJson(saved)), again.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Equal([(9f, 0.5f), (2f, 0.5f)], Held(again, reloaded.Named["Walker"]));

        // One item's field taken back to the prefab's, the other change kept.
        Assert.NotNull(SceneFile.Revert(world, root, "TestWaypoint", "[1].Wait", AssetDatabase.Empty, _shelf, SceneWriting.Default));
        ulong rebuilt = SceneFile.EntitiesIn(world, placed).Single(entity => world.EntityName(entity) == "Walker");
        Assert.Equal([(9f, 0.5f), (2f, 3f)], Held(world, rebuilt));
        _ = Unsafe.SizeOf<TestWaypoint>();
    }

    /// <summary>
    /// A prefab's file holds an item's number as the shortest text of a <c>float</c>, <c>0.1</c>,
    /// which read back is a number no <c>float</c> holds: an instance no one changed is no override
    /// of it, as an instance of a component's field is not. Every weight of a model's Blend Shapes
    /// that was not a whole number was one.
    /// </summary>
    [Fact]
    public void AnItemsNumberAsAFileWritesItIsNoOverride()
    {
        SceneDocument prefab = SceneJson.Parse("""
            {
              "abyssScene": 14,
              "entities": [
                { "id": 1, "name": "Walker", "components": { "TestWaypoint": { "Count": 2, "[0].Position.X": 0.3, "[1].Wait": 0.1 } } }
              ]
            }
            """);
        Assert.NotEqual(0.1, (double)0.1f);
        AssetGuid walker = _shelf.Add(prefab);
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "walker", Kind = SceneAssetKind.Prefab, Path = "prefabs/walker.prefab", Guid = walker });
        scene.Entities.Add(new SceneEntity { Prefab = "walker" });

        World world = Ready();
        SceneId placed = world.CreateScene();
        ulong root = SceneFile.Apply(world, scene, placed, AssetDatabase.Empty, _shelf).Named["Walker"];
        Assert.Equal([(0.3f, 0.5f), (0f, 0.1f)], Held(world, root));

        Assert.DoesNotContain(Captured(world, placed).Entities[0].Components, component => component.Name == "TestWaypoint");
        Assert.Empty(Captured(world, placed).Entities[0].Overrides);
        Assert.Empty(SceneFile.OverridesOf(world, root, AssetDatabase.Empty, _shelf, SceneWriting.Default)!);
    }
}
