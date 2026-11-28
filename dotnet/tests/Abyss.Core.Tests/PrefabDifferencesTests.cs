using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// What an instance changed of its prefab, entity by entity - never where its top was put, nor what
/// the scene added - read against the prefab as it is built, a variant's included; and one change
/// taken back, the instance built again in its place, and put back as it was.
/// </summary>
public sealed class PrefabDifferencesTests : IDisposable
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
    /// A chest put four up, turned and made wider, with its lid raised and given a follower, and a
    /// coin added: its lid's height is a change, and nothing else is - not the top, which is where it
    /// was put, nor the follower the scene put on the lid, nor the lock, nor the coin, the scene's own,
    /// nor an entity of no instance.
    /// </summary>
    [Fact]
    public void WhatAnInstanceChangedIsItsOwnFieldsAndNoMore()
    {
        World world = Ready();
        (SceneLoad load, AssetGuid chests) = Placed(world);
        ulong top = Find(world, load.Scene, "Chest");

        PrefabDifferences? lid = Differences(world, Find(world, load.Scene, "Lid"));
        Assert.Equal(chests, lid?.Prefab);
        SceneComponent moved = Assert.Single(lid!.Changed);
        Assert.Equal("Transform", moved.Name);
        Assert.Equal(["translation.y"], moved.Fields.Select(field => field.Name));
        Assert.Equal(6, moved.Fields[0].Values[0].Number, 3);

        Assert.Empty(Differences(world, top)!.Changed);
        Assert.Empty(Differences(world, Find(world, load.Scene, "Lock"))!.Changed);
        Assert.Null(Differences(world, Find(world, load.Scene, "Coin")));
        Assert.Null(Differences(world, Find(world, load.Scene, "Rock")));
    }

    /// <summary>
    /// The lid's height taken back: the chest built again with the lid where the prefab has it and
    /// everything else the scene did kept, each entity told as it was and is, and the rock following
    /// the lid it is now; the instance as it was
    /// built again of what was written before, the lid raised again; a field changed in nothing
    /// takes nothing back.
    /// </summary>
    [Fact]
    public void AChangeTakenBackIsThePrefabsAgain_AndPutBack()
    {
        World world = Ready();
        (SceneLoad load, _) = Placed(world);
        ulong lid = Find(world, load.Scene, "Lid");

        Assert.Null(SceneFile.Revert(world, Find(world, load.Scene, "Lock"), "Transform", "translation", AssetDatabase.Empty, _shelf, SceneWriting.Default));
        Assert.Null(SceneFile.Revert(world, Find(world, load.Scene, "Rock"), "Transform", "translation", AssetDatabase.Empty, _shelf, SceneWriting.Default));

        PrefabReverted? reverted = SceneFile.Revert(world, lid, "Transform", "translation", AssetDatabase.Empty, _shelf, SceneWriting.Default);
        Assert.NotNull(reverted);
        Assert.Contains(reverted.Rebuilt.Remade, pair => pair.Was == lid);
        ulong now = Find(world, load.Scene, "Lid");
        Assert.Equal(1f, world.ReadTransform(now)!.Value.TranslationY, 3);
        Assert.Empty(Differences(world, now)!.Changed);
        ulong top = Find(world, load.Scene, "Chest");
        Assert.Equal(4f, world.ReadTransform(top)!.Value.TranslationY, 3);
        Assert.Equal(top, world.ParentOf(Find(world, load.Scene, "Coin")));
        Assert.Equal(now, Followed(world, Find(world, load.Scene, "Rock")));
        Assert.Equal(top, Assert.Single(reverted.Rebuilt.Remade, pair => pair.Was == reverted.Root).Is);

        PrefabRefresh.Rebuild(world, top, reverted.Before, AssetDatabase.Empty, _shelf);
        Assert.Equal(6f, world.ReadTransform(Find(world, load.Scene, "Lid"))!.Value.TranslationY, 3);
        Assert.Equal(3, SceneFile.EntitiesIn(world, load.Scene).Count(entity => world.ParentOf(entity) == Find(world, load.Scene, "Chest")));
    }

    /// <summary>
    /// A variant's lid, raised by the variant, is no change of an instance of the variant, which the
    /// variant gives it; opened on its own, the variant's top an instance of the chest, it is.
    /// </summary>
    [Fact]
    public void AVariantsChangesAreItsInstancesPrefabs_AndItsOwnOpenOnItsOwn()
    {
        World world = Ready();
        AssetGuid chests = _shelf.Add(Chest());
        var red = new SceneDocument();
        red.Assets.Add(PrefabAsset("chest", chests));
        red.Entities.Add(new SceneEntity { Id = 21, Name = "Red Chest", Prefab = "chest", Overrides = [new SceneOverride { Id = 12, Components = [Height(1.5)] }] });
        AssetGuid reds = _shelf.Add(red);
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("red", reds));
        scene.Entities.Add(new SceneEntity { Id = 77, Prefab = "red" });
        SceneLoad load = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);

        PrefabDifferences? placed = Differences(world, Find(world, load.Scene, "Lid"));
        Assert.Equal(reds, placed?.Prefab);
        Assert.Empty(placed!.Changed);

        SceneLoad open = SceneFile.Apply(world, red, world.CreateScene(), AssetDatabase.Empty, _shelf);
        PrefabDifferences? own = Differences(world, Find(world, open.Scene, "Lid"));
        Assert.Equal(chests, own?.Prefab);
        Assert.Equal(1.5, Assert.Single(Assert.Single(own!.Changed).Fields).Values[0].Number, 3);
    }

    /// <summary>The chest: a box, a lid one up and a lock two tenths up.</summary>
    private static SceneDocument Chest()
    {
        var chest = new SceneDocument();
        chest.Entities.Add(new SceneEntity { Id = 11, Name = "Chest", Components = [Height(0)] });
        chest.Entities.Add(new SceneEntity { Id = 12, Name = "Lid", Parent = 0, Components = [Height(1)] });
        chest.Entities.Add(new SceneEntity { Id = 13, Name = "Lock", Parent = 0, Components = [Height(0.2)] });
        return chest;
    }

    /// <summary>A chest put four up, turned and wider, its lid raised to six and following nothing and a coin put on it, and a rock of the scene's own following the lid.</summary>
    private (SceneLoad Load, AssetGuid Chests) Placed(World world)
    {
        AssetGuid chests = _shelf.Add(Chest());
        var scene = new SceneDocument();
        scene.Assets.Add(PrefabAsset("chest", chests));
        scene.Entities.Add(new SceneEntity
        {
            Id = 77,
            Prefab = "chest",
            Components = [new SceneComponent { Name = "Transform", Fields = [new SceneField("translation.y", [4.0]), new SceneField("rotation.y", [0.6]), new SceneField("rotation.w", [0.8]), new SceneField("scale.x", [2.0])] }],
            Overrides =
            [
                new SceneOverride { Id = 12, Components = [Height(6), Following(0)] },
                new SceneOverride { Id = 88, Parent = 11, Name = "Coin", Components = [Height(3)] },
            ],
        });
        scene.Entities.Add(new SceneEntity { Id = 99, Name = "Rock", Components = [Height(0), Following(12)] });
        SceneLoad load = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Empty(load.Notes);
        return (load, chests);
    }

    private PrefabDifferences? Differences(World world, ulong entity) =>
        SceneFile.Differences(world, entity, AssetDatabase.Empty, _shelf, SceneWriting.Default);

    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        Follower.Register(world);
        return world;
    }

    private static SceneComponent Following(ulong target) => new()
    {
        Name = "Follower",
        Fields = [new SceneField("Speed", [1.0]), SceneField.Naming("Target", target)],
    };

    /// <summary>What the follower on <paramref name="entity"/> follows.</summary>
    private static ulong Followed(World world, ulong entity)
    {
        var bytes = new byte[Marshal.SizeOf<Follower>()];
        world.ReadComponent(entity, world.Component<Follower>().Id, bytes);
        return MemoryMarshal.Read<Follower>(bytes).Target.Entity;
    }

    private static SceneComponent Height(double y) =>
        new() { Name = "Transform", Fields = [new SceneField("translation.y", [y])] };

    private static SceneAsset PrefabAsset(string key, AssetGuid prefab) =>
        new() { Name = key, Kind = SceneAssetKind.Prefab, Path = $"prefabs/{key}.prefab", Guid = prefab };

    private static ulong Find(World world, SceneId scene, string name) =>
        SceneFile.EntitiesIn(world, scene).Single(entity => world.EntityName(entity) == name);
}
