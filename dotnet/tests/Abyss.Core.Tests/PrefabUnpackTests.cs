using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// An instance of a prefab made the scene's own entities: written down whole after, an instance it
/// held left one of its own unless completely, and packed again as it was.
/// </summary>
public sealed class PrefabUnpackTests : IDisposable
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

    /// <summary>A room holding a lamp: the room's root and table, and the lamp instanced on the table.</summary>
    private AssetGuid Room()
    {
        var lamp = new SceneDocument();
        lamp.Entities.Add(new SceneEntity { Id = 1001, Name = "Lamp", Components = [Placed(1)] });
        lamp.Entities.Add(new SceneEntity { Id = 1002, Name = "Bulb", Parent = 0, Components = [Placed(2)] });
        AssetGuid lamps = _shelf.Add(lamp);

        var room = new SceneDocument();
        room.Assets.Add(PrefabAsset("lamp", lamps));
        room.Entities.Add(new SceneEntity { Id = 2001, Name = "Room", Components = [Placed(0)] });
        room.Entities.Add(new SceneEntity { Id = 2002, Name = "Table", Parent = 0, Components = [Placed(0.5)] });
        room.Entities.Add(new SceneEntity { Id = 2003, Parent = 1, Prefab = "lamp" });
        return _shelf.Add(room);
    }

    private SceneLoad Placed(World world, AssetGuid room, int count = 1)
    {
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("room", room));
        for (int at = 0; at < count; at++)
        {
            scene.Entities.Add(new SceneEntity { Id = (ulong)(77 + at), Prefab = "room" });
        }

        return SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);
    }

    private static ulong Find(World world, SceneId scene, string name, int which = 0) =>
        SceneFile.EntitiesIn(world, scene).Where(entity => world.EntityName(entity) == name).ElementAt(which);

    private static Dictionary<ulong, AssetGuid> Marks(World world, SceneId scene) =>
        SceneFile.Instanced(world, SceneFile.EntitiesIn(world, scene));

    /// <summary>The entity called <paramref name="name"/> directly under <paramref name="parent"/>.</summary>
    private static ulong Under(World world, SceneId scene, ulong parent, string name) =>
        SceneFile.EntitiesIn(world, scene).Single(entity => world.ParentOf(entity) == parent && world.EntityName(entity) == name);

    private SceneDocument Written(World world, SceneId scene) =>
        SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;

    /// <summary>
    /// Unpacked, an instance is the scene's: no mark on its root, written down entity by entity with
    /// nothing named a prefab's - but the lamp it held is still an instance of the lamp, its bulb
    /// under it the lamp's, and the scene's change to the bulb written as the lamp's instance's.
    /// </summary>
    [Fact]
    public void AnUnpackedInstanceIsTheScenesAndWhatItHeldIsStillAnInstance()
    {
        World world = Ready();
        AssetGuid room = Room();
        SceneId scene = Placed(world, room).Scene;
        ulong root = Find(world, scene, "Room");
        ulong lamp = Find(world, scene, "Lamp");
        ulong bulb = Find(world, scene, "Bulb");
        Transform lower = world.ReadTransform(bulb)!.Value;
        lower.TranslationY = 9f;
        world.WriteTransform(bulb, lower);

        Unpacked unpacked = Assert.IsType<Unpacked>(PrefabUnpack.Unpack(world, root, completely: false, _shelf));

        Assert.Equal(room, unpacked.Prefab);
        Dictionary<ulong, AssetGuid> marks = Marks(world, scene);
        Assert.False(marks.ContainsKey(root));
        Assert.DoesNotContain("PrefabInstance", world.ComponentsOf(root).Select(world.NameOf));
        Assert.DoesNotContain("SceneEntityId", world.ComponentsOf(Find(world, scene, "Table")).Select(world.NameOf));
        Assert.True(marks.ContainsKey(lamp));
        Assert.Equal([(lamp, (AssetGuid)marks[lamp])], unpacked.Marked.Select(each => (each.Entity, each.Prefab)));

        SceneDocument written = Written(world, scene);
        Assert.Equal(3, written.Entities.Count);
        Assert.All(written.Entities.Where(entity => entity.Name != "Lamp"), entity => Assert.Null(entity.Prefab));
        SceneEntity held = Assert.Single(written.Entities, entity => entity.Prefab is not null);
        SceneOverride moved = Assert.Single(held.Overrides);
        Assert.Equal(1002ul, moved.Id);

        SceneLoad again = SceneFile.Apply(world, SceneJson.Parse(SceneJson.ToJson(written)), world.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Empty(again.Notes);
        Assert.Equal(9f, world.ReadTransform(Find(world, again.Scene, "Bulb"))!.Value.TranslationY, 3);
    }

    /// <summary>Unpacked completely, nothing under it is an instance, and it is written down as the scene's own throughout.</summary>
    [Fact]
    public void UnpackedCompletelyNothingIsAnInstance()
    {
        World world = Ready();
        SceneId scene = Placed(world, Room()).Scene;

        Unpacked unpacked = PrefabUnpack.Unpack(world, Find(world, scene, "Room"), completely: true, _shelf)!;

        Assert.Empty(Marks(world, scene));
        Assert.Empty(unpacked.Marked);
        Assert.Equal(3, unpacked.Unnamed.Count);
        SceneDocument written = Written(world, scene);
        Assert.Equal(4, written.Entities.Count);
        Assert.All(written.Entities, entity => Assert.Null(entity.Prefab));
    }

    /// <summary>Two instances of one prefab unpacked give each of their entities a name of its own.</summary>
    [Fact]
    public void TwoUnpackedGiveEachEntityANameOfItsOwn()
    {
        World world = Ready();
        SceneId scene = Placed(world, Room(), count: 2).Scene;

        PrefabUnpack.Unpack(world, Find(world, scene, "Room", 0), completely: true, _shelf);
        PrefabUnpack.Unpack(world, Find(world, scene, "Room", 1), completely: true, _shelf);

        SceneDocument written = Written(world, scene);
        Assert.Equal(8, written.Entities.Count);
        Assert.Equal(8, written.Entities.Select(entity => entity.Id).Distinct().Count());
    }

    /// <summary>Packed again, it is the instance it was: its mark, its parts' names, and the lamp the room's again.</summary>
    [Fact]
    public void PackedAgainItIsTheInstanceItWas()
    {
        World world = Ready();
        AssetGuid room = Room();
        SceneId scene = Placed(world, room).Scene;
        ulong root = Find(world, scene, "Room");
        string before = SceneJson.ToJson(Written(world, scene));

        Unpacked unpacked = PrefabUnpack.Unpack(world, root, completely: false, _shelf)!;
        PrefabUnpack.Repack(world, root, unpacked);

        Assert.Equal(room, Assert.Single(Marks(world, scene)).Value);
        Assert.Equal(before, SceneJson.ToJson(Written(world, scene)));
    }

    /// <summary>An entity that is no instance's root is not unpacked.</summary>
    [Fact]
    public void WhatIsNoInstancesRootIsNotUnpacked()
    {
        World world = Ready();
        SceneId scene = Placed(world, Room()).Scene;

        Assert.Null(PrefabUnpack.Unpack(world, Find(world, scene, "Table"), completely: false, _shelf));
        Assert.Single(Marks(world, scene));
    }

    /// <summary>
    /// An instance the scene put inside another stays one when that one is unpacked, all that is in
    /// it its prefab's still; unpacked completely, it is the scene's too. Packed again, both are
    /// as they were, though the scene was written down between.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInstanceTheSceneAddedInsideIsLeftOneUnlessUnpackedCompletely(bool completely)
    {
        World world = Ready();
        AssetGuid room = Room();
        SceneId scene = Placed(world, room, count: 2).Scene;
        ulong outer = Find(world, scene, "Room", 0);
        ulong inner = Find(world, scene, "Room", 1);
        world.Place(inner, Under(world, scene, outer, "Table"), 0, keepWorld: false);
        string before = SceneJson.ToJson(Written(world, scene));
        Dictionary<ulong, AssetGuid> partsBefore = SceneFile.Parts(world, SceneFile.EntitiesIn(world, scene));

        Unpacked unpacked = PrefabUnpack.Unpack(world, outer, completely, _shelf)!;

        Dictionary<ulong, AssetGuid> marks = Marks(world, scene);
        Dictionary<ulong, AssetGuid> parts = SceneFile.Parts(world, SceneFile.EntitiesIn(world, scene));
        Assert.False(marks.ContainsKey(outer));
        Assert.False(parts.ContainsKey(Under(world, scene, outer, "Table")));
        Assert.Equal(!completely, marks.ContainsKey(inner));
        Assert.Equal(!completely, parts.ContainsKey(Under(world, scene, inner, "Table")));
        Assert.Equal(completely ? 0 : 2, marks.Count);
        Assert.Equal(completely ? [(inner, room)] : [], unpacked.Unmarked);

        SceneDocument written = Written(world, scene);
        Assert.Equal(completely ? 0 : 2, written.Entities.Count(entity => entity.Prefab is not null));
        Assert.Equal(written.Entities.Count, written.Entities.Select(entity => entity.Id).Distinct().Count());

        PrefabUnpack.Repack(world, outer, unpacked);
        Assert.Equal(before, SceneJson.ToJson(Written(world, scene)));
        Assert.Equal(partsBefore, SceneFile.Parts(world, SceneFile.EntitiesIn(world, scene)));
    }
}
