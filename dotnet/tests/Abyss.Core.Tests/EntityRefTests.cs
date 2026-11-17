using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A component a game might declare: how fast it follows, and what.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Follower
{
    /// <summary>Meters a second.</summary>
    public float Speed;

    /// <summary>What it follows.</summary>
    public EntityRef Target;
}

/// <summary>
/// A field naming an entity: one whole number, the entity's own, shown as a slot; saved by the
/// entity's scene id and given the entity back on a load, within a prefab's instance first.
/// </summary>
public sealed class EntityRefTests : IDisposable
{
    /// <summary>What the car's three entities are called inside its own document.</summary>
    private const ulong Car = 2001;
    private const ulong Wheel = 2002;
    private const ulong Light = 2003;

    private readonly Shelf _shelf = new();
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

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

        public void Put(AssetGuid id, SceneDocument prefab) => _held[id] = prefab;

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

    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        Follower.Register(world);
        return world;
    }

    private static SceneComponent Following(ulong target, double speed = 1) => new()
    {
        Name = "Follower",
        Fields = [new SceneField("Speed", [speed]), SceneField.Naming("Target", target)],
    };

    /// <summary>
    /// A car: its body the root, following its light; a wheel under it following the body; and a light
    /// under that following the wheel, as fast as <paramref name="light"/>.
    /// </summary>
    private static SceneDocument CarDocument(double light = 1)
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity { Id = Car, Name = "Car", Components = [Following(Light)] });
        prefab.Entities.Add(new SceneEntity { Id = Wheel, Name = "Wheel", Parent = 0, Components = [Following(Car)] });
        prefab.Entities.Add(new SceneEntity { Id = Light, Name = "Light", Parent = 1, Components = [Following(Wheel, light)] });
        return prefab;
    }

    private AssetGuid CarPrefab() => _shelf.Add(CarDocument());

    /// <summary>A leader, a tail following it, and a follower of the tail under the leader.</summary>
    private SceneLoad Trio(World world) => SceneFile.Apply(
        world,
        SceneJson.Parse($$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "entities": [
                { "id": 11, "name": "Leader", "components": { "Follower": { "Speed": 1.0 } } },
                { "id": 12, "name": "Tail", "components": { "Follower": { "Speed": 1.0, "Target": { "entity": 11 } } } },
                { "id": 13, "name": "Under", "parent": 0, "components": { "Follower": { "Speed": 1.0, "Target": { "entity": 11 } } } }
              ]
            }
            """),
        world.CreateScene(),
        AssetDatabase.Empty,
        _shelf);

    private static SceneDocument Scene(AssetGuid car, params SceneEntity[] entities)
    {
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "car", Kind = SceneAssetKind.Prefab, Path = "prefabs/car.prefab", Guid = car });
        scene.Entities.AddRange(entities);
        return scene;
    }

    private static Follower Read(World world, ulong entity)
    {
        var bytes = new byte[Marshal.SizeOf<Follower>()];
        world.ReadComponent(entity, world.Component<Follower>().Id, bytes);
        return MemoryMarshal.Read<Follower>(bytes);
    }

    private static void Write(World world, ulong entity, Follower value)
    {
        var bytes = new byte[Marshal.SizeOf<Follower>()];
        MemoryMarshal.Write(bytes, in value);
        world.WriteComponent(entity, world.Component<Follower>().Id, 0, bytes);
    }

    /// <summary>The one entity called <paramref name="name"/> directly under <paramref name="parent"/>.</summary>
    private static ulong Under(World world, SceneLoad load, ulong parent, string name) =>
        Assert.Single(load.Entities, entity => world.ParentOf(entity) == parent && world.EntityName(entity) == name);

    /// <summary>Every entity called <paramref name="name"/> with no parent, in the order built.</summary>
    private static ulong[] Roots(World world, SceneLoad load, string name) =>
        [.. load.Entities.Where(entity => world.ParentOf(entity) is null && world.EntityName(entity) == name)];

    private string Saved(World world, SceneLoad load, out IReadOnlyList<string> notes)
    {
        SceneCapture capture = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), AssetDatabase.Empty, _shelf);
        notes = capture.Notes;
        return SceneJson.ToJson(capture.Document);
    }

    /// <summary>
    /// A seat, a variant of a chair whose cushion it makes follow the lamp of the room it is in,
    /// placed in each of two rooms: each cushion follows its own room's lamp, as an instance's parts
    /// look in the instances around them before the scene.
    /// </summary>
    [Fact]
    public void AVariantsPartsLookInTheInstanceAroundIt()
    {
        World world = Ready();
        var chair = new SceneDocument();
        chair.Entities.Add(new SceneEntity { Id = 301, Name = "Chair", Components = [Following(0)] });
        chair.Entities.Add(new SceneEntity { Id = 302, Name = "Cushion", Parent = 0, Components = [Following(0)] });
        AssetGuid chairs = _shelf.Add(chair);
        var seat = new SceneDocument();
        seat.Assets.Add(new SceneAsset { Name = "chair", Kind = SceneAssetKind.Prefab, Path = "prefabs/chair.prefab", Guid = chairs });
        seat.Entities.Add(new SceneEntity
        {
            Id = 311,
            Name = "Seat",
            Prefab = "chair",
            Overrides = [new SceneOverride { Id = 302, Components = [Following(502)] }],
        });
        AssetGuid seats = _shelf.Add(seat);
        var room = new SceneDocument();
        room.Assets.Add(new SceneAsset { Name = "seat", Kind = SceneAssetKind.Prefab, Path = "prefabs/seat.prefab", Guid = seats });
        room.Entities.Add(new SceneEntity { Id = 501, Name = "Room", Components = [Following(0)] });
        room.Entities.Add(new SceneEntity { Id = 502, Name = "Lamp", Parent = 0, Components = [Following(0)] });
        room.Entities.Add(new SceneEntity { Id = 503, Parent = 0, Prefab = "seat" });
        AssetGuid rooms = _shelf.Add(room);
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "room", Kind = SceneAssetKind.Prefab, Path = "prefabs/room.prefab", Guid = rooms });
        scene.Entities.Add(new SceneEntity { Id = 7, Prefab = "room" });
        scene.Entities.Add(new SceneEntity { Id = 8, Prefab = "room" });

        SceneLoad load = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);

        ulong[] tops = Roots(world, load, "Room");
        Assert.Equal(2, tops.Length);
        foreach (ulong top in tops)
        {
            ulong cushion = Under(world, load, Under(world, load, top, "Seat"), "Cushion");
            Assert.Equal(Under(world, load, top, "Lamp"), Read(world, cushion).Target.Entity);
        }
    }

    /// <summary>
    /// A scene writes a field naming one of its entities as that entity's id, and a load gives the
    /// field the entity of that id, whatever its number is now; one naming an id the scene has none of
    /// is none, said so; and saved again, the file is what it was.
    /// </summary>
    [Fact]
    public void AFieldNamesAnEntityOfTheSceneByItsId()
    {
        SceneDocument document = SceneJson.Parse($$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "entities": [
                { "id": 11, "name": "Leader", "components": { "Follower": { "Speed": 2.0 } } },
                { "id": 12, "name": "Tail", "components": { "Follower": { "Speed": 2.0, "Target": { "entity": 11 } } } },
                { "id": 13, "name": "Lost", "components": { "Follower": { "Speed": 2.0, "Target": { "entity": 99 } } } }
              ]
            }
            """);
        Assert.Equal((true, 11UL), (document.Entities[1].Components[0].Fields[1].Entity, document.Entities[1].Components[0].Fields[1].Values[0].ToUInt64()));

        World world = Ready();
        SceneLoad load = SceneFile.Apply(world, document, world.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Equal(load.Named["Leader"], Read(world, load.Named["Tail"]).Target.Entity);
        Assert.True(Read(world, load.Named["Leader"]).Target.IsNone);
        Assert.True(Read(world, load.Named["Lost"]).Target.IsNone);
        Assert.Contains("'Follower.Target' names entity 99, which the scene has none of, so it names none", Assert.Single(load.Notes), StringComparison.Ordinal);

        string saved = Saved(world, load, out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Contains("\"Target\": {\n            \"entity\": 11\n          }", saved.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(saved, "\"Target\""));
    }

    /// <summary>
    /// Two entities of one file with one id, as a file edited by hand, or merged from two that each
    /// added one, can have them, are said so as it loads, the scene's own and a prefab's, and are
    /// built all the same.
    /// </summary>
    [Fact]
    public void TwoEntitiesOfAFileWithOneIdAreSaid()
    {
        AssetGuid lamp = _shelf.Add(SceneJson.Parse($$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "entities": [
                { "id": 1, "name": "Lamp" },
                { "id": 2, "name": "Bulb", "parent": 0 },
                { "id": 2, "parent": 0 }
              ]
            }
            """));
        SceneDocument scene = SceneJson.Parse($$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "entities": [
                { "id": 11, "name": "Fade" },
                { "id": 11, "name": "Boss" },
                { "id": 12, "name": "Lamp", "prefab": "lamp" }
              ]
            }
            """);
        scene.Assets.Add(new SceneAsset { Name = "lamp", Kind = SceneAssetKind.Prefab, Path = "prefabs/lamp.prefab", Guid = lamp });

        World world = Ready();
        SceneLoad load = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Equal(
            [
                "'Fade' and 'Boss' are both entity 11, so what names it finds only one of them: write another id for one of them in the file",
                "in 'prefabs/lamp.prefab', 'Bulb' and an entity with no name are both entity 2, so what names it finds only one of them: write another id for one of them in the file",
            ],
            load.Notes);
        Assert.Equal(5, load.Entities.Count);
    }

    /// <summary>
    /// None is written as <c>{"entity": null}</c> where a scene writes every field, and read back as none.
    /// </summary>
    [Fact]
    public void NoneIsWrittenAsNull()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity { Id = 5, Name = "Alone", Components = [Following(0)] });

        string json = SceneJson.ToJson(document);
        Assert.Contains("\"entity\": null", json, StringComparison.Ordinal);
        SceneField read = SceneJson.Parse(json).Entities[0].Components[0].Fields[1];
        Assert.Equal((true, 0UL), (read.Entity, read.Values[0].ToUInt64()));
        Assert.Throws<SceneFormatException>(() => SceneJson.Parse(json.Replace("\"entity\": null", "\"entity\": 1.5", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Each instance of a prefab whose parts name each other names its own: the wheel of each car its
    /// own body, by the prefab's id for it, and each light its own wheel; what the scene says names the
    /// scene's own, the root of an instance by the instance's id; and saved, neither instance says
    /// anything of the prefab's parts.
    /// </summary>
    [Fact]
    public void EachInstanceOfAPrefabNamesItsOwnParts()
    {
        AssetGuid car = CarPrefab();
        World world = Ready();
        SceneLoad load = SceneFile.Apply(
            world,
            Scene(
                car,
                new SceneEntity { Id = 31, Prefab = "car" },
                new SceneEntity { Id = 32, Prefab = "car" },
                new SceneEntity { Id = 33, Name = "Tow", Components = [Following(32)] }),
            world.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        Assert.Empty(load.Notes);
        ulong[] cars = Roots(world, load, "Car");
        Assert.Equal(2, cars.Length);
        foreach (ulong body in cars)
        {
            ulong wheel = Under(world, load, body, "Wheel");
            Assert.Equal(body, Read(world, wheel).Target.Entity);
            ulong light = Under(world, load, wheel, "Light");
            Assert.Equal(wheel, Read(world, light).Target.Entity);
            Assert.Equal(light, Read(world, body).Target.Entity);
        }

        Assert.Equal(cars[1], Read(world, load.Named["Tow"]).Target.Entity);

        string saved = Saved(world, load, out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.DoesNotContain("overrides", saved, StringComparison.Ordinal);
        Assert.Contains("\"entity\": 32", saved, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(saved, "\"entity\""));
    }

    /// <summary>
    /// What an instance's part is changed to name is saved as the instance's override and built so:
    /// the first car's wheel following the scene's tow, the second's still its own body, and its light
    /// changed to follow its body, by the prefab's id for its root.
    /// </summary>
    [Fact]
    public void AnOverrideNamesTheScenesEntityOrTheInstancesOwn()
    {
        AssetGuid car = CarPrefab();
        World world = Ready();
        SceneLoad load = SceneFile.Apply(
            world,
            Scene(
                car,
                new SceneEntity { Id = 31, Prefab = "car" },
                new SceneEntity { Id = 32, Prefab = "car" },
                new SceneEntity { Id = 33, Name = "Tow", Components = [Following(0)] }),
            world.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        ulong[] cars = Roots(world, load, "Car");
        ulong firstWheel = Under(world, load, cars[0], "Wheel");
        ulong secondLight = Under(world, load, Under(world, load, cars[1], "Wheel"), "Light");
        Write(world, firstWheel, new Follower { Speed = 1, Target = new EntityRef(load.Named["Tow"]) });
        Write(world, secondLight, new Follower { Speed = 1, Target = new EntityRef(cars[1]) });

        string saved = Saved(world, load, out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Contains("\"entity\": 33", saved, StringComparison.Ordinal);
        Assert.Contains($"\"entity\": {Car}", saved, StringComparison.Ordinal);

        World again = Ready();
        SceneLoad reload = SceneFile.Apply(again, SceneJson.Parse(saved), again.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Empty(reload.Notes);
        ulong[] built = Roots(again, reload, "Car");
        ulong secondWheel = Under(again, reload, built[1], "Wheel");
        Assert.Equal(reload.Named["Tow"], Read(again, Under(again, reload, built[0], "Wheel")).Target.Entity);
        Assert.Equal(built[1], Read(again, secondWheel).Target.Entity);
        Assert.Equal(built[1], Read(again, Under(again, reload, secondWheel, "Light")).Target.Entity);
        Assert.Equal(saved, Saved(again, reload, out _));
    }

    /// <summary>
    /// A part of an instance named from outside it is saved by its id where nothing else in the
    /// scene has that id, and found again; where a second instance of the prefab has it too, a load
    /// could not tell which, so it is saved as naming none, said so; and an entity outside what is
    /// saved is none, said so.
    /// </summary>
    [Fact]
    public void APartNamedFromOutsideItsInstanceIsSavedWhereALoadFindsIt()
    {
        AssetGuid car = CarPrefab();
        World world = Ready();
        SceneLoad load = SceneFile.Apply(
            world,
            Scene(car, new SceneEntity { Id = 31, Prefab = "car" }, new SceneEntity { Id = 33, Name = "Hook", Components = [Following(0)] }),
            world.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        ulong wheel = Under(world, load, Roots(world, load, "Car")[0], "Wheel");
        Write(world, load.Named["Hook"], new Follower { Target = new EntityRef(wheel) });
        string saved = Saved(world, load, out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Contains($"\"entity\": {Wheel}", saved, StringComparison.Ordinal);

        World again = Ready();
        SceneLoad reload = SceneFile.Apply(again, SceneJson.Parse(saved), again.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Equal(Under(again, reload, Roots(again, reload, "Car")[0], "Wheel"), Read(again, reload.Named["Hook"]).Target.Entity);

        // A second car, which has a wheel of that id too.
        SceneLoad second = SceneFile.Apply(world, Scene(car, new SceneEntity { Id = 32, Prefab = "car" }), load.Scene, AssetDatabase.Empty, _shelf);
        Assert.Empty(second.Notes);
        Saved(world, load, out notes);
        Assert.Contains("'Follower.Target' names a part of a prefab instance from outside it", Assert.Single(notes), StringComparison.Ordinal);

        SceneCapture alone = SceneFile.Capture(world, [load.Named["Hook"]], AssetDatabase.Empty, _shelf);
        Assert.Contains("'Follower.Target' names an entity that is not part of what was saved", Assert.Single(alone.Notes), StringComparison.Ordinal);
        Assert.Contains("\"entity\": null", SceneJson.ToJson(alone.Document), StringComparison.Ordinal);
    }

    /// <summary>
    /// What a game took away comes back at Stop as another entity, and what names it — its child, and
    /// another entity, both kept as bytes — names it as it is now.
    /// </summary>
    [Fact]
    public void StopNamesWhatCameBackAsItIsNow()
    {
        World world = Ready();
        SceneLoad load = Trio(world);
        ulong leader = load.Named["Leader"];
        using WorldSnapshot snapshot = world.Snapshot();

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn([leader, load.Named["Under"]]);
        world.Apply(commands);
        SnapshotRestore restored = snapshot.Restore();

        ulong back = Assert.Single(restored.Respawned, pair => pair.Was == leader).Is;
        ulong under = Assert.Single(restored.Respawned, pair => pair.Was == load.Named["Under"]).Is;
        Assert.NotEqual(leader, back);
        Assert.Equal(back, Read(world, load.Named["Tail"]).Target.Entity);
        Assert.Equal(back, Read(world, under).Target.Entity);
    }

    /// <summary>
    /// What is taken away and put back names, inside what went, what came back; what names it from
    /// outside names it again once told what came back, as an undo of a delete does.
    /// </summary>
    [Fact]
    public void WhatIsPutBackNamesItselfAndIsNamedAgain()
    {
        World world = Ready();
        SceneLoad load = Trio(world);
        ulong leader = load.Named["Leader"];

        world.TakeEntities(leader, 7);
        IReadOnlyList<(ulong Was, ulong Is)> back = world.PutBackEntities(7);
        ulong now = back[0].Is;
        ulong under = Assert.Single(back, pair => pair.Was == load.Named["Under"]).Is;

        Assert.Equal(now, Read(world, under).Target.Entity);
        Assert.Equal(leader, Read(world, load.Named["Tail"]).Target.Entity);
        Assert.Equal(1, world.Repoint(back));
        Assert.Equal(now, Read(world, load.Named["Tail"]).Target.Entity);
        Assert.Equal(0, world.Repoint([]));
    }

    /// <summary>A duplicate's copies name each other where the originals did, and what named an original still does.</summary>
    [Fact]
    public void ADuplicatesCopiesNameEachOther()
    {
        World world = Ready();
        SceneLoad load = Trio(world);
        ulong leader = load.Named["Leader"];

        world.KeepEntities(leader, 8);
        IReadOnlyList<(ulong Was, ulong Is)> copies = world.PutBackEntities(8);
        world.ForgetEntities(8);

        ulong copy = copies[0].Is;
        Assert.Equal(copy, Read(world, Assert.Single(copies, pair => pair.Was == load.Named["Under"]).Is).Target.Entity);
        Assert.Equal(leader, Read(world, load.Named["Under"]).Target.Entity);
        Assert.Equal(leader, Read(world, load.Named["Tail"]).Target.Entity);
    }

    /// <summary>
    /// An instance built again because its prefab changed keeps what its parts named outside it —
    /// the wheel the scene's tow — and what named its parts from outside names them as they are now.
    /// </summary>
    [Fact]
    public void AnInstanceBuiltAgainKeepsWhatItNamesAndIsNamedAgain()
    {
        AssetGuid car = CarPrefab();
        World world = Ready();
        SceneLoad load = SceneFile.Apply(
            world,
            Scene(
                car,
                new SceneEntity { Id = 31, Prefab = "car" },
                new SceneEntity { Id = 33, Name = "Tow", Components = [Following(0)] },
                new SceneEntity { Id = 34, Name = "Hook", Components = [Following(0)] }),
            world.CreateScene(),
            AssetDatabase.Empty,
            _shelf);

        ulong wheel = Under(world, load, Roots(world, load, "Car")[0], "Wheel");
        Write(world, wheel, new Follower { Speed = 1, Target = new EntityRef(load.Named["Tow"]) });
        Write(world, load.Named["Hook"], new Follower { Target = new EntityRef(wheel) });

        var changed = new Shelf();
        changed.Put(car, CarDocument(light: 5));
        PrefabRefreshed refreshed = PrefabRefresh.Refresh(world, load.Scene, [car], _shelf, changed, AssetDatabase.Empty);

        Assert.Empty(refreshed.Notes);
        ulong rebuilt = Assert.Single(refreshed.Remade, pair => pair.Was == wheel).Is;
        Assert.NotEqual(wheel, rebuilt);
        Assert.Equal(load.Named["Tow"], Read(world, rebuilt).Target.Entity);
        Assert.Equal(rebuilt, Read(world, load.Named["Hook"]).Target.Entity);
        Assert.Equal(5f, Read(world, Assert.Single(SceneFile.EntitiesIn(world, load.Scene), entity => world.ParentOf(entity) == rebuilt)).Speed);
    }

    /// <summary>
    /// A lamp the scene put on the second of two cars, an instance of its own, names that car's wheel
    /// by the car's prefab's id for it, looked for in the car it is on after its own.
    /// </summary>
    [Fact]
    public void AnInstanceAddedInsideAnotherNamesThatOnesParts()
    {
        AssetGuid car = CarPrefab();
        var lampFile = new SceneDocument();
        lampFile.Entities.Add(new SceneEntity { Id = 3001, Name = "Lamp", Components = [Following(0)] });
        AssetGuid lamp = _shelf.Add(lampFile);

        SceneDocument scene = Scene(
            car,
            new SceneEntity { Id = 31, Prefab = "car" },
            new SceneEntity
            {
                Id = 32,
                Prefab = "car",
                Overrides = [new SceneOverride { Id = 41, Parent = Car, Prefab = "lamp", Components = [Following(Wheel)] }],
            });
        scene.Assets.Add(new SceneAsset { Name = "lamp", Kind = SceneAssetKind.Prefab, Path = "prefabs/lamp.prefab", Guid = lamp });

        World world = Ready();
        SceneLoad load = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Empty(load.Notes);
        ulong second = Roots(world, load, "Car")[1];
        ulong placed = Under(world, load, second, "Lamp");
        Assert.Equal(Under(world, load, second, "Wheel"), Read(world, placed).Target.Entity);
    }

    /// <summary>
    /// A prefab holding a car twice names the wheel both cars have from its root: the first is named,
    /// and said to be one of two.
    /// </summary>
    [Fact]
    public void APartTwoInstancesInsideAPrefabHaveIsTheFirstSaidSo()
    {
        AssetGuid car = CarPrefab();
        var pairFile = new SceneDocument();
        pairFile.Assets.Add(new SceneAsset { Name = "car", Kind = SceneAssetKind.Prefab, Path = "prefabs/car.prefab", Guid = car });
        pairFile.Entities.Add(new SceneEntity { Id = 5001, Name = "Pair", Components = [Following(Wheel)] });
        pairFile.Entities.Add(new SceneEntity { Id = 5002, Prefab = "car", Parent = 0 });
        pairFile.Entities.Add(new SceneEntity { Id = 5003, Prefab = "car", Parent = 0 });
        AssetGuid pair = _shelf.Add(pairFile);

        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "pair", Kind = SceneAssetKind.Prefab, Path = "prefabs/pair.prefab", Guid = pair });
        scene.Entities.Add(new SceneEntity { Id = 31, Prefab = "pair" });

        World world = Ready();
        SceneLoad load = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);

        Assert.Contains($"'Follower.Target' names entity {Wheel}, which two entities in one place are called", Assert.Single(load.Notes), StringComparison.Ordinal);
        ulong top = Assert.Single(Roots(world, load, "Pair"));
        ulong first = load.Entities.First(entity => world.ParentOf(entity) == top && world.EntityName(entity) == "Car");
        Assert.Equal(Under(world, load, first, "Wheel"), Read(world, load.Named["Pair"]).Target.Entity);
    }

    /// <summary>A scene's image builds what its file builds: each car's parts naming its own, the tow the second car.</summary>
    [Fact]
    public void AnImageNamesWhatItsFileNames()
    {
        AssetGuid car = CarPrefab();
        SceneDocument document = Scene(
            car,
            new SceneEntity { Id = 31, Prefab = "car" },
            new SceneEntity { Id = 32, Prefab = "car" },
            new SceneEntity { Id = 33, Name = "Tow", Components = [Following(32)] },
            new SceneEntity { Id = 34, Name = "Lost", Components = [Following(99)] });

        using var bytes = new MemoryStream();
        SceneImageWritten written = SceneImage.Write(Ready(), document, _shelf, bytes);
        Assert.Contains("names entity 99", Assert.Single(written.Notes), StringComparison.Ordinal);

        World world = Ready();
        SceneLoad load = SceneFile.Apply(world, SceneImage.Read(bytes.ToArray()), world.CreateScene(), AssetDatabase.Empty);
        Assert.Empty(load.Notes);
        ulong[] cars = Roots(world, load, "Car");
        foreach (ulong body in cars)
        {
            ulong wheel = Under(world, load, body, "Wheel");
            Assert.Equal(body, Read(world, wheel).Target.Entity);
            ulong light = Under(world, load, wheel, "Light");
            Assert.Equal(wheel, Read(world, light).Target.Entity);
            Assert.Equal(light, Read(world, body).Target.Entity);
        }

        Assert.Equal(cars[1], Read(world, load.Named["Tow"]).Target.Entity);
        Assert.True(Read(world, load.Named["Lost"]).Target.IsNone);
    }

    /// <summary>
    /// The generator describes an <see cref="EntityRef"/> as one whole number of eight bytes where it
    /// is, and hints it names an entity; the world registers it so.
    /// </summary>
    [Fact]
    public void AnEntityFieldIsOneWholeNumber()
    {
        ComponentFieldSpec target = Assert.Single(Follower.AbyssFields.ToArray(), field => field.Name == "Target");
        Assert.Equal((FieldKind.U64, 1, 8), (target.Kind, target.Count, target.Offset));
        FieldHint hint = Assert.Single(Follower.AbyssHints.ToArray());
        Assert.Equal(("Target", true), (hint.Field, hint.Entity));

        using World world = World.Create();
        ComponentType<Follower> follower = Follower.Register(world);
        ComponentField registered = Assert.Single(world.LayoutOf(follower.Id)!.Fields, field => field.Name == "Target");
        Assert.Equal((FieldKind.U64, 1), (registered.Kind, registered.Count));
        Assert.True(Assert.Single(world.HintsOf(follower.Id)).Entity);
        Assert.True(EntityRef.None.IsNone);
        Assert.False(new EntityRef(5).IsNone);
    }

    /// <summary>A hint naming an entity on a field that is no one whole number of eight bytes is refused as it is registered.</summary>
    [Fact]
    public void AnEntityHintOnAnythingElseIsRefused()
    {
        using World world = World.Create();
        ComponentFieldSpec[] fields = [new("Speed", 0, FieldKind.F32, 1), new("Target", 8, FieldKind.U64, 1)];

        var thrown = Assert.Throws<ArgumentException>(() =>
            world.RegisterComponent<Follower>(fields, [new FieldHint("Speed") { Entity = true }]));
        Assert.Contains("'Speed' says it names an entity", thrown.Message, StringComparison.Ordinal);
    }
}
