using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// An entity and what is under it made a prefab: its top at the origin and its place given back; an
/// instance made a prefab of what it is now, what it held still a reference, and the world as it was.
/// </summary>
public sealed class PrefabMakingTests : IDisposable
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

    private readonly Shelf _shelf = new();
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>
    /// The box on a shelf, made a prefab, is the box and the ball under it, the box at the origin
    /// though it was two up, which is its place; its parent the shelf's is not said.
    /// </summary>
    [Fact]
    public void AChildIsMadeAPrefabOfItselfAndWhatIsUnderIt()
    {
        World world = Ready();
        var scene = new SceneDocument();
        scene.Entities.Add(new SceneEntity { Id = 1, Name = "Shelf", Components = [Placed(0)] });
        scene.Entities.Add(new SceneEntity { Id = 2, Name = "Box", Parent = 0, Components = [Placed(2)] });
        scene.Entities.Add(new SceneEntity { Id = 3, Name = "Ball", Parent = 1, Components = [Placed(0.5)] });
        scene.Entities.Add(new SceneEntity { Id = 4, Name = "Cup", Parent = 0, Components = [Placed(1)] });
        SceneId made = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, PrefabSource.None).Scene;
        ulong box = Find(world, made, "Box");

        MadePrefab prefab = PrefabMaking.Capture(world, box, AssetDatabase.Empty, PrefabSource.None, SceneWriting.Default);

        Assert.Equal(["Box", "Ball"], prefab.Document.Entities.Select(entity => entity.Name));
        Assert.Null(prefab.Document.Entities[0].Parent);
        Assert.Equal(0, prefab.Document.Entities[1].Parent);
        Assert.DoesNotContain(Fields(prefab.Document.Entities[0]), field => field.StartsWith("translation.", StringComparison.Ordinal));
        Assert.Contains("translation.y", Fields(prefab.Document.Entities[1]));
        Assert.Equal(2f, prefab.Placed.TranslationY, 3);
        Assert.Empty(prefab.Notes);
    }

    /// <summary>
    /// A room placed in a scene, its bulb lowered, made a prefab, is its room and table as the room's
    /// own and its lamp a reference with the bulb lowered; and the room is still an instance after.
    /// </summary>
    [Fact]
    public void AnInstanceIsMadeAPrefabOfWhatItIsNow_TheLampItHeldStillOne()
    {
        World world = Ready();
        var lamp = new SceneDocument();
        lamp.Entities.Add(new SceneEntity { Id = 1001, Name = "Lamp", Components = [Placed(1)] });
        lamp.Entities.Add(new SceneEntity { Id = 1002, Name = "Bulb", Parent = 0, Components = [Placed(2)] });
        AssetGuid lamps = _shelf.Add(lamp);
        var room = new SceneDocument();
        room.Assets.Add(PrefabAsset("lamp", lamps));
        room.Entities.Add(new SceneEntity { Id = 2001, Name = "Room", Components = [Placed(0)] });
        room.Entities.Add(new SceneEntity { Id = 2002, Name = "Table", Parent = 0, Components = [Placed(0.5)] });
        room.Entities.Add(new SceneEntity { Id = 2003, Parent = 1, Prefab = "lamp" });
        AssetGuid rooms = _shelf.Add(room);
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("room", rooms));
        scene.Entities.Add(new SceneEntity { Id = 77, Prefab = "room", Components = [Placed(4)] });
        SceneId made = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf).Scene;
        ulong top = Find(world, made, "Room");
        ulong bulb = Find(world, made, "Bulb");
        Transform lower = world.ReadTransform(bulb)!.Value;
        lower.TranslationY = 9f;
        world.WriteTransform(bulb, lower);

        MadePrefab prefab = PrefabMaking.Capture(world, top, AssetDatabase.Empty, _shelf, SceneWriting.Default);

        Assert.Equal(3, prefab.Document.Entities.Count);
        Assert.Equal(["Room", "Table"], prefab.Document.Entities.Where(entity => entity.Prefab is null).Select(entity => entity.Name));
        Assert.DoesNotContain(Fields(prefab.Document.Entities[0]), field => field.StartsWith("translation.", StringComparison.Ordinal));
        SceneEntity held = Assert.Single(prefab.Document.Entities, entity => entity.Prefab is not null);
        Assert.Equal(1002ul, Assert.Single(held.Overrides).Id);
        Assert.Equal(4f, prefab.Placed.TranslationY, 3);
        Assert.Empty(prefab.Notes);

        SceneDocument still = SceneFile.Capture(world, SceneFile.EntitiesIn(world, made), AssetDatabase.Empty, _shelf).Document;
        Assert.NotNull(Assert.Single(still.Entities).Prefab);
        Assert.Equal(rooms, Assert.Single(still.Assets).Guid);
    }

    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        return world;
    }

    private static SceneComponent Placed(double y) =>
        new() { Name = "Transform", Fields = [new SceneField("translation.y", [y])] };

    private static SceneAsset PrefabAsset(string key, AssetGuid prefab) =>
        new() { Name = key, Kind = SceneAssetKind.Prefab, Path = $"prefabs/{key}.prefab", Guid = prefab };

    private static ulong Find(World world, SceneId scene, string name) =>
        SceneFile.EntitiesIn(world, scene).Single(entity => world.EntityName(entity) == name);

    private static IEnumerable<string> Fields(SceneEntity entity) =>
        entity.Components.SelectMany(component => component.Fields).Select(field => field.Name);
}
