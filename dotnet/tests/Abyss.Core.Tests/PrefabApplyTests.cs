using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// What an instance did of its prefab, listed entity by entity, taken back a piece at a time or all of
/// it, and applied to its prefab — or, for a variant's instance, to its base — as the prefab's file
/// would say it, the names the prefab gave its entities kept.
/// </summary>
public sealed class PrefabApplyTests : IDisposable
{
    private const string Chests = "11111111111111111111111111111111";
    private const string Reds = "22222222222222222222222222222222";
    private const string Lamps = "33333333333333333333333333333333";
    private const string Posts = "44444444444444444444444444444444";
    private const string Streets = "55555555555555555555555555555555";
    private const string Lanes = "66666666666666666666666666666666";
    private const string Towns = "77777777777777777777777777777777";
    private const string Bells = "88888888888888888888888888888888";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-prefab-apply-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public PrefabApplyTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prefabs"));
        Write("chest.prefab", Chests, """
            {
              "abyssScene": 10,
              "assets": [],
              "entities": [
                { "id": 11, "name": "Chest", "components": { "Transform": {} } },
                { "id": 12, "name": "Lid", "parent": 0, "components": { "Transform": { "translation.y": 1 } } },
                { "id": 13, "name": "Lock", "parent": 0, "components": { "Transform": { "translation.y": 0.2 } } }
              ]
            }
            """);
        Write("red.prefab", Reds, $$"""
            {
              "abyssScene": 10,
              "assets": [ { "name": "chest", "kind": "prefab", "path": "prefabs/chest.prefab", "guid": "{{Chests}}" } ],
              "entities": [
                {
                  "id": 21, "name": "Red Chest", "prefab": "chest",
                  "overrides": [
                    { "id": 12, "components": { "Transform": { "translation.y": 1.5 } } },
                    { "id": 22, "parent": 11, "name": "Gem", "components": { "Transform": { "translation.y": 2 } } }
                  ]
                }
              ]
            }
            """);
        Write("lamp.prefab", Lamps, """
            {
              "abyssScene": 10,
              "assets": [],
              "entities": [
                { "id": 41, "name": "Lamp", "components": { "Transform": {} } },
                { "id": 42, "name": "Bulb", "parent": 0, "components": { "Transform": { "translation.y": 1 } } }
              ]
            }
            """);
        Write("post.prefab", Posts, $$"""
            {
              "abyssScene": 10,
              "assets": [ { "name": "lamp", "kind": "prefab", "path": "prefabs/lamp.prefab", "guid": "{{Lamps}}" } ],
              "entities": [
                { "id": 51, "name": "Post", "components": { "Transform": {} } },
                { "id": 52, "name": "Lamp", "parent": 0, "prefab": "lamp" }
              ]
            }
            """);
        Write("street.prefab", Streets, $$"""
            {
              "abyssScene": 10,
              "assets": [ { "name": "lamp", "kind": "prefab", "path": "prefabs/lamp.prefab", "guid": "{{Lamps}}" } ],
              "entities": [
                { "id": 61, "name": "Street", "components": { "Transform": {} } },
                { "id": 62, "name": "Lamp A", "parent": 0, "prefab": "lamp" },
                {
                  "id": 63, "name": "Lamp B", "parent": 0, "prefab": "lamp", "components": { "Transform": { "translation.x": 5 } },
                  "overrides": [ { "id": 42, "components": { "Transform": { "translation.y": 2 } } } ]
                }
              ]
            }
            """);
        Write("lane.prefab", Lanes, $$"""
            {
              "abyssScene": 10,
              "assets": [ { "name": "street", "kind": "prefab", "path": "prefabs/street.prefab", "guid": "{{Streets}}" } ],
              "entities": [ { "id": 71, "name": "Lane", "prefab": "street" } ]
            }
            """);
        Write("bell.prefab", Bells, """
            {
              "abyssScene": 9,
              "assets": [ { "name": "Cube", "kind": "mesh" }, { "name": "red", "kind": "material", "color": [1, 0, 0, 1] } ],
              "entities": [
                { "id": 81, "name": "Bell", "components": { "Transform": {}, "Follower": { "Speed": 1 } } },
                { "id": 82, "name": "Clapper", "parent": 0, "mesh": "Cube", "material": "red", "components": { "Transform": { "translation.y": -1 }, "Follower": { "Speed": 2 } } }
              ]
            }
            """);
        Write("town.prefab", Towns, $$"""
            {
              "abyssScene": 11,
              "assets": [
                { "name": "street", "kind": "prefab", "path": "prefabs/street.prefab", "guid": "{{Streets}}" },
                { "name": "lamp", "kind": "prefab", "path": "prefabs/lamp.prefab", "guid": "{{Lamps}}" }
              ],
              "entities": [
                { "id": 91, "name": "Town", "components": { "Transform": {} } },
                { "id": 92, "name": "Street 1", "parent": 0, "prefab": "street" },
                {
                  "id": 93, "name": "Street 2", "parent": 0, "prefab": "street",
                  "components": { "Transform": { "translation.z": 10 } },
                  "overrides": [
                    { "id": 94, "parent": {{PrefabExpansion.Through(63, 42)}}, "name": "Moth", "components": { "Transform": { "translation.y": 0.5 } } },
                    { "id": 96, "parent": 61, "name": "Spare", "prefab": "lamp" }
                  ]
                }
              ]
            }
            """);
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

    /// <summary>
    /// A chest put four up, its lid raised and given a follower, and a coin put on it: listed as the
    /// lid's Transform changed, its follower added and the coin added, the top's place no change.
    /// Each taken back alone, and then all of it but where the chest was put.
    /// </summary>
    [Fact]
    public void WhatAnInstanceDidIsListed_AndTakenBackAPieceOrAllAtATime()
    {
        (World world, SceneLoad load, AssetDatabase database) = Placed("chest", Chests, """
            "components": { "Transform": { "translation.y": 4 } },
            "overrides": [
              { "id": 12, "components": { "Transform": { "translation.y": 6 }, "Follower": { "Speed": 2 } } },
              { "id": 88, "parent": 11, "name": "Coin", "components": { "Transform": { "translation.y": 3 } } },
              { "id": 89, "parent": 88, "name": "Shine", "components": { "Transform": {} } }
            ]
            """);
        var prefabs = new PrefabFolder(database);
        ulong Top() => Find(world, load.Scene, "Chest");
        IReadOnlyList<PrefabOverride> Listed() => SceneFile.OverridesOf(world, Top(), database, prefabs, SceneWriting.Default)!;

        Assert.Equal(
            [(OverrideKind.Changed, "Lid", "Transform"), (OverrideKind.AddedComponent, "Lid", "Follower"), (OverrideKind.AddedEntity, "Coin", (string?)null)],
            Listed().Select(over => (over.Kind, over.Name, over.Component)));
        Assert.Null(SceneFile.OverridesOf(world, Find(world, load.Scene, "Lid"), database, prefabs, SceneWriting.Default));

        Assert.NotNull(SceneFile.Revert(world, Top(), Listed()[1], database, prefabs, SceneWriting.Default));
        Assert.DoesNotContain(world.Component<Follower>().Id, world.ComponentsOf(Find(world, load.Scene, "Lid")));
        Assert.Equal(6f, world.ReadTransform(Find(world, load.Scene, "Lid"))!.Value.TranslationY, 3);

        Assert.NotNull(SceneFile.Revert(world, Top(), Listed().Single(over => over.Kind == OverrideKind.AddedEntity), database, prefabs, SceneWriting.Default));
        Assert.DoesNotContain(SceneFile.EntitiesIn(world, load.Scene), entity => world.EntityName(entity) is "Coin" or "Shine");

        Assert.NotNull(SceneFile.Revert(world, Top(), null, database, prefabs, SceneWriting.Default));
        Assert.Empty(Listed());
        Assert.Equal(1f, world.ReadTransform(Find(world, load.Scene, "Lid"))!.Value.TranslationY, 3);
        Assert.Equal(4f, world.ReadTransform(Top())!.Value.TranslationY, 3);
        Assert.Null(SceneFile.Revert(world, Top(), null, database, prefabs, SceneWriting.Default));
    }

    /// <summary>
    /// The lid's height applied to the chest: the chest's file with the lid six up, every entity under
    /// the name the chest gave it, nothing of where the instance was put; the coin applied, the chest
    /// with a coin of the instance's name under its top; all of it at once, both. What the file held is
    /// given back, as is the instance as it was.
    /// </summary>
    [Fact]
    public void AChangeAnAdditionOrAllOfItIsAppliedToThePrefab()
    {
        (World world, SceneLoad load, AssetDatabase database) = Placed("chest", Chests, """
            "components": { "Transform": { "translation.y": 4 } },
            "overrides": [
              { "id": 12, "components": { "Transform": { "translation.y": 6 } } },
              { "id": 88, "parent": 11, "name": "Coin", "components": { "Transform": { "translation.y": 3 } } }
            ]
            """);
        var prefabs = new PrefabFolder(database);
        ulong top = Find(world, load.Scene, "Chest");
        var chests = new AssetGuid(Guid.Parse(Chests));
        Assert.Equal([chests], SceneFile.ApplicableTo(world, top, database, prefabs));

        PrefabApplied? lid = SceneFile.ApplyTo(world, top, new PrefabOverride(OverrideKind.Changed, Find(world, load.Scene, "Lid"), "Lid", "Transform", "translation"), chests, database, prefabs, SceneWriting.Default);
        Assert.NotNull(lid);
        Assert.Equal(File.ReadAllText(Path.Combine(_root, "prefabs", "chest.prefab")), lid.Before);
        SceneDocument raised = SceneJson.Parse(lid.After);
        Assert.Equal([11ul, 12ul, 13ul], raised.Entities.Select(entity => entity.Id ?? 0));
        Assert.Equal(6, Y(raised, 12), 3);
        Assert.False(Says(raised, 11));
        Assert.DoesNotContain(raised.Entities, entity => entity.Name == "Coin");
        Assert.Equal(2, Assert.Single(lid.Instance.Entities).Overrides.Count);

        PrefabApplied? coin = SceneFile.ApplyTo(world, top, SceneFile.OverridesOf(world, top, database, prefabs, SceneWriting.Default)!.Single(over => over.Kind == OverrideKind.AddedEntity), chests, database, prefabs, SceneWriting.Default);
        SceneDocument withCoin = SceneJson.Parse(Applied(coin).After);
        SceneEntity added = withCoin.Entities.Single(entity => entity.Name == "Coin");
        Assert.Equal((88ul, 0), (added.Id!.Value, added.Parent!.Value));
        Assert.Equal(1, Y(withCoin, 12), 3);

        SceneDocument all = SceneJson.Parse(Applied(SceneFile.ApplyTo(world, top, null, chests, database, prefabs, SceneWriting.Default)).After);
        Assert.Equal([11ul, 12ul, 13ul, 88ul], all.Entities.Select(entity => entity.Id ?? 0).Order());
        Assert.Equal(6, Y(all, 12), 3);
        Assert.False(Says(all, 11));
    }

    /// <summary>
    /// A red chest's lock moved: applicable to the red chest, then the chest. Applied to the red chest,
    /// still a variant of the chest, its own lid and gem kept and the lock moved; applied to the chest,
    /// the chest's own file with the lock moved. The gem's height, the red chest's own entity, applies
    /// to the red chest and not to the chest, which has no gem.
    /// </summary>
    [Fact]
    public void AVariantsInstanceAppliesToTheVariantOrItsBase()
    {
        (World world, SceneLoad load, AssetDatabase database) = Placed("red", Reds, """
            "overrides": [
              { "id": 13, "components": { "Transform": { "translation.y": 0.9 } } },
              { "id": 22, "components": { "Transform": { "translation.y": 5 } } }
            ]
            """);
        var prefabs = new PrefabFolder(database);
        ulong top = Find(world, load.Scene, "Red Chest");
        (var reds, var chests) = (new AssetGuid(Guid.Parse(Reds)), new AssetGuid(Guid.Parse(Chests)));
        Assert.Equal([reds, chests], SceneFile.ApplicableTo(world, top, database, prefabs));
        var lockMoved = new PrefabOverride(OverrideKind.Changed, Find(world, load.Scene, "Lock"), "Lock", "Transform");

        SceneDocument variant = SceneJson.Parse(Applied(SceneFile.ApplyTo(world, top, lockMoved, reds, database, prefabs, SceneWriting.Default)).After);
        Assert.Equal(chests, PrefabMaking.BaseOf(variant));
        SceneEntity root = Assert.Single(variant.Entities);
        Assert.Equal(21ul, root.Id);
        Assert.Equal([12ul, 13ul, 22ul], root.Overrides.Select(over => over.Id).Order());
        Assert.Equal(0.9, root.Overrides.Single(over => over.Id == 13).Components[0].Fields[0].Values[0].Number, 3);

        SceneDocument chest = SceneJson.Parse(Applied(SceneFile.ApplyTo(world, top, lockMoved, chests, database, prefabs, SceneWriting.Default)).After);
        Assert.Null(PrefabMaking.BaseOf(chest));
        Assert.Equal([11ul, 12ul, 13ul], chest.Entities.Select(entity => entity.Id ?? 0));
        Assert.Equal(0.9, Y(chest, 13), 3);
        Assert.Equal(1, Y(chest, 12), 3);

        var gem = new PrefabOverride(OverrideKind.Changed, Find(world, load.Scene, "Gem"), "Gem", "Transform");
        Applied(SceneFile.ApplyTo(world, top, gem, reds, database, prefabs, SceneWriting.Default));
        Assert.Null(SceneFile.ApplyTo(world, top, gem, chests, database, prefabs, SceneWriting.Default));
    }

    /// <summary>
    /// The bulb of the lamp a post holds raised in a post's instance, applied to the post: the post's
    /// lamp, an instance in its file still, says the bulb is raised.
    /// </summary>
    [Fact]
    public void AChangeInsideAnInstanceThePrefabHoldsIsSaidThere()
    {
        (World world, SceneLoad load, AssetDatabase database) = Placed("post", Posts, """
            "overrides": [ { "id": 42, "components": { "Transform": { "translation.y": 3 } } } ]
            """);
        var prefabs = new PrefabFolder(database);
        ulong top = Find(world, load.Scene, "Post");

        SceneDocument post = SceneJson.Parse(Applied(SceneFile.ApplyTo(world, top, null, new AssetGuid(Guid.Parse(Posts)), database, prefabs, SceneWriting.Default)).After);
        SceneEntity lamp = post.Entities.Single(entity => entity.Id == 52);
        Assert.NotNull(lamp.Prefab);
        Assert.Equal(42ul, Assert.Single(lamp.Overrides).Id);
        Assert.Equal(3, Assert.Single(lamp.Overrides).Components[0].Fields[0].Values[0].Number, 3);
    }

    /// <summary>
    /// A street of two lamps, the second's bulb held higher by the street: nothing changed. That bulb
    /// raised: written as the second lamp's bulb, named through that lamp at version 11, and opened
    /// again on the second lamp, the first's bulb as it was; listed once, of the second's bulb, the
    /// first's no change; taken back, where the street has it. Unpacked, the second lamp an instance
    /// of its own, said as the lamp names its bulb.
    /// </summary>
    [Fact]
    public void TwoInstancesOfOnePrefabInAnotherAreToldApart()
    {
        (World world, SceneLoad load, AssetDatabase database) = Placed("street", Streets, """
            "name": "Street"
            """);
        var prefabs = new PrefabFolder(database);
        ulong top = Find(world, load.Scene, "Street");
        ulong BulbOf(SceneId scene, string lamp) =>
            SceneFile.EntitiesIn(world, scene).Single(entity => world.EntityName(entity) == "Bulb" && world.ParentOf(entity) == Find(world, scene, lamp));
        Assert.Equal(2f, world.ReadTransform(BulbOf(load.Scene, "Lamp B"))!.Value.TranslationY, 3);
        Assert.Empty(SceneFile.OverridesOf(world, top, database, prefabs, SceneWriting.Default)!);
        Assert.Empty(SceneFile.Differences(world, BulbOf(load.Scene, "Lamp B"), database, prefabs, SceneWriting.Default)!.Changed);
        Transform raised = world.ReadTransform(BulbOf(load.Scene, "Lamp B"))!.Value;
        raised.TranslationY = 9f;
        world.WriteTransform(BulbOf(load.Scene, "Lamp B"), raised);

        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document;
        Assert.Equal(PrefabExpansion.Through(63, 42), Assert.Single(Assert.Single(written.Entities).Overrides).Id);
        Assert.Contains("\"abyssScene\": 11", SceneJson.ToJson(written), StringComparison.Ordinal);
        SceneLoad again = SceneFile.Apply(world, SceneJson.Parse(SceneJson.ToJson(written)), world.CreateScene(), database, prefabs);
        Assert.Empty(again.Notes);
        Assert.Equal(9f, world.ReadTransform(BulbOf(again.Scene, "Lamp B"))!.Value.TranslationY, 3);
        Assert.Equal(1f, world.ReadTransform(BulbOf(again.Scene, "Lamp A"))!.Value.TranslationY, 3);

        PrefabOverride listed = Assert.Single(SceneFile.OverridesOf(world, top, database, prefabs, SceneWriting.Default)!);
        Assert.Equal((OverrideKind.Changed, BulbOf(load.Scene, "Lamp B"), "Transform"), (listed.Kind, listed.Entity, listed.Component));
        Assert.Empty(SceneFile.Differences(world, BulbOf(load.Scene, "Lamp A"), database, prefabs, SceneWriting.Default)!.Changed);
        Assert.Equal("Transform", Assert.Single(SceneFile.Differences(world, BulbOf(load.Scene, "Lamp B"), database, prefabs, SceneWriting.Default)!.Changed).Name);

        Assert.NotNull(PrefabUnpack.Unpack(world, top, completely: false, prefabs));
        SceneDocument unpacked = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document;
        Assert.Equal(42ul, Assert.Single(unpacked.Entities.Single(entity => entity.Name == "Lamp B").Overrides).Id);
        Assert.Empty(unpacked.Entities.Single(entity => entity.Name == "Lamp A").Overrides);
        Assert.DoesNotContain("\"abyssScene\": 11", SceneJson.ToJson(unpacked), StringComparison.Ordinal);

        // Taken back, in a street placed afresh.
        (world, load, database) = Placed("street", Streets, """
            "name": "Street"
            """);
        prefabs = new PrefabFolder(database);
        top = Find(world, load.Scene, "Street");
        raised = world.ReadTransform(BulbOf(load.Scene, "Lamp B"))!.Value;
        raised.TranslationY = 9f;
        world.WriteTransform(BulbOf(load.Scene, "Lamp B"), raised);
        Assert.NotNull(SceneFile.Revert(world, Find(world, load.Scene, "Street"), Assert.Single(SceneFile.OverridesOf(world, top, database, prefabs, SceneWriting.Default)!), database, prefabs, SceneWriting.Default));
        Assert.Empty(SceneFile.OverridesOf(world, Find(world, load.Scene, "Street"), database, prefabs, SceneWriting.Default)!);
        Assert.Equal(2f, world.ReadTransform(BulbOf(load.Scene, "Lamp B"))!.Value.TranslationY, 3);
    }

    /// <summary>
    /// A file from before parts were named through their instance, naming the bulb by the lamp's own id
    /// in a street of two lamps: the first lamp's bulb is changed, as it always was, and that is said;
    /// and an entity it hangs from the bulb so hangs from the first lamp's.
    /// </summary>
    [Fact]
    public void AFileNamingATwinsPartByItsOwnIdChangesTheFirst()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 10,
              "assets": [ { "name": "street", "kind": "prefab", "path": "prefabs/street.prefab", "guid": "{{Streets}}" } ],
              "entities": [
                {
                  "id": 77, "prefab": "street",
                  "overrides": [
                    { "id": 42, "transform": { "translation.y": 9 } },
                    { "id": 90, "parent": 42, "name": "Moth", "transform": {} }
                  ]
                }
              ]
            }
            """), world.CreateScene(), database, new PrefabFolder(database));

        Assert.Contains(load.Notes, note => note.Contains("holds two entities called that", StringComparison.Ordinal));
        float Height(string lamp) => world.ReadTransform(SceneFile.EntitiesIn(world, load.Scene)
            .Single(entity => world.EntityName(entity) == "Bulb" && world.ParentOf(entity) == Find(world, load.Scene, lamp)))!.Value.TranslationY;
        Assert.Equal(9f, Height("Lamp A"), 3);
        Assert.Equal(2f, Height("Lamp B"), 3);
        ulong moth = Find(world, load.Scene, "Moth");
        Assert.Equal("Lamp A", world.EntityName(world.ParentOf(world.ParentOf(moth)!.Value)!.Value));
    }

    /// <summary>
    /// A town of two streets of two lamps, its file hanging a moth from the second street's second
    /// lamp's bulb, named through that lamp, and adding a spare lamp to that street: the moth hangs
    /// there. A firefly put under the first street's second lamp's bulb, and nothing else: hung from
    /// that bulb through its street and lamp, at version 11. That bulb raised, the moth moved and the
    /// spare's bulb raised: the bulb written through the second street and its second lamp, the moth
    /// by the town's own id for it, the spare's bulb through the spare; opened again, each where it was.
    /// </summary>
    [Fact]
    public void TwoStreetsOfTwoLampsAreToldApartAllTheWayDown()
    {
        (World world, SceneLoad load, AssetDatabase database) = Placed("town", Towns, """
            "name": "Town"
            """);
        var prefabs = new PrefabFolder(database);
        ulong At(SceneId scene, params string[] path)
        {
            ulong? at = null;
            foreach (string name in path)
            {
                at = SceneFile.EntitiesIn(world, scene).Single(entity => world.EntityName(entity) == name && world.ParentOf(entity) == at);
            }

            return at!.Value;
        }

        void Raise(ulong entity, float y)
        {
            Transform moved = world.ReadTransform(entity)!.Value;
            moved.TranslationY = y;
            world.WriteTransform(entity, moved);
        }

        ulong firefly = Spawned(world, load.Scene, At(load.Scene, "Town", "Street 1", "Lamp B", "Bulb"), "Firefly");
        Raise(firefly, 3f);
        SceneDocument hung = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document;
        Assert.Equal(PrefabExpansion.Through(PrefabExpansion.Through(92, 63), 42), Assert.Single(Assert.Single(hung.Entities).Overrides).Parent);
        Assert.Contains("\"abyssScene\": 11", SceneJson.ToJson(hung), StringComparison.Ordinal);

        Raise(At(load.Scene, "Town", "Street 2", "Lamp B", "Bulb"), 9f);
        Raise(At(load.Scene, "Town", "Street 2", "Lamp B", "Bulb", "Moth"), 2f);
        Raise(At(load.Scene, "Town", "Street 2", "Spare", "Bulb"), 4f);

        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document;
        List<SceneOverride> said = Assert.Single(written.Entities).Overrides;
        Assert.Contains(said, over => over.Id == PrefabExpansion.Through(PrefabExpansion.Through(93, 63), 42) && over.Parent is null);
        Assert.Contains(said, over => over.Id == 94 && over.Parent is null);
        Assert.Contains(said, over => over.Id == PrefabExpansion.Through(96, 42) && over.Parent is null);
        Assert.Equal(PrefabExpansion.Through(PrefabExpansion.Through(92, 63), 42), said.Single(over => over.Name == "Firefly").Parent);

        SceneLoad again = SceneFile.Apply(world, SceneJson.Parse(SceneJson.ToJson(written)), world.CreateScene(), database, prefabs);
        Assert.Empty(again.Notes);
        float Height(params string[] path) => world.ReadTransform(At(again.Scene, path))!.Value.TranslationY;
        Assert.Equal(9f, Height("Town", "Street 2", "Lamp B", "Bulb"), 3);
        Assert.Equal(2f, Height("Town", "Street 1", "Lamp B", "Bulb"), 3);
        Assert.Equal(1f, Height("Town", "Street 2", "Lamp A", "Bulb"), 3);
        Assert.Equal(2f, Height("Town", "Street 2", "Lamp B", "Bulb", "Moth"), 3);
        Assert.Equal(4f, Height("Town", "Street 2", "Spare", "Bulb"), 3);
        Assert.Equal(3f, Height("Town", "Street 1", "Lamp B", "Bulb", "Firefly"), 3);
    }

    /// <summary>
    /// A lantern, an instance a scene put under the first street's second lamp's bulb in a town: hung
    /// there, and written hanging from it through that street and lamp, at version 11, as the only
    /// thing the scene says of the town.
    /// </summary>
    [Fact]
    public void AnInstancePutUnderATwinsPartHangsFromItThroughItsInstance()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        AssetDatabase database = AssetDatabase.Open(_root);
        var prefabs = new PrefabFolder(database);
        ulong bulb = PrefabExpansion.Through(PrefabExpansion.Through(92, 63), 42);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 11,
              "assets": [
                { "name": "town", "kind": "prefab", "path": "prefabs/town.prefab", "guid": "{{Towns}}" },
                { "name": "lamp", "kind": "prefab", "path": "prefabs/lamp.prefab", "guid": "{{Lamps}}" }
              ],
              "entities": [ { "id": 77, "name": "Town", "prefab": "town", "overrides": [ { "id": 97, "parent": {{bulb}}, "name": "Lantern", "prefab": "lamp" } ] } ]
            }
            """), world.CreateScene(), database, prefabs);
        Assert.Empty(load.Notes);
        ulong lantern = Find(world, load.Scene, "Lantern");
        ulong under = world.ParentOf(lantern)!.Value;
        Assert.Equal(("Bulb", "Lamp B", "Street 1"), (world.EntityName(under), world.EntityName(world.ParentOf(under)!.Value), world.EntityName(world.ParentOf(world.ParentOf(under)!.Value)!.Value)));

        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document;
        SceneOverride hung = Assert.Single(Assert.Single(written.Entities).Overrides);
        Assert.Equal((97ul, (ulong?)bulb, "lamp"), (hung.Id, hung.Parent, written.Assets.Single(asset => asset.Name == hung.Prefab).Name));
        Assert.Contains("\"abyssScene\": 11", SceneJson.ToJson(written), StringComparison.Ordinal);
    }

    /// <summary>
    /// A lane, a variant of the street, its second lamp's bulb raised: applied to the lane, said through
    /// the second lamp, at version 11; applied to the street, said in the second lamp's own overrides
    /// as the lamp names it, the first lamp's saying nothing.
    /// </summary>
    [Fact]
    public void TheSecondOfTwoIsAppliedToAVariantOrItsBase()
    {
        (World world, SceneLoad load, AssetDatabase database) = Placed("lane", Lanes, $$"""
            "overrides": [ { "id": {{PrefabExpansion.Through(63, 42)}}, "components": { "Transform": { "translation.y": 9 } } } ]
            """);
        var prefabs = new PrefabFolder(database);
        ulong top = Find(world, load.Scene, "Lane");
        ulong bulb = SceneFile.EntitiesIn(world, load.Scene).Single(entity => world.EntityName(entity) == "Bulb" && world.ParentOf(entity) == Find(world, load.Scene, "Lamp B"));
        var item = new PrefabOverride(OverrideKind.Changed, bulb, "Bulb", "Transform");

        PrefabApplied lane = Applied(SceneFile.ApplyTo(world, top, item, new AssetGuid(Guid.Parse(Lanes)), database, prefabs, SceneWriting.Default));
        Assert.Contains("\"abyssScene\": 11", lane.After, StringComparison.Ordinal);
        Assert.Equal(PrefabExpansion.Through(63, 42), Assert.Single(Assert.Single(SceneJson.Parse(lane.After).Entities).Overrides).Id);

        SceneDocument street = SceneJson.Parse(Applied(SceneFile.ApplyTo(world, top, item, new AssetGuid(Guid.Parse(Streets)), database, prefabs, SceneWriting.Default)).After);
        Assert.Equal(42ul, Assert.Single(street.Entities.Single(entity => entity.Id == 63).Overrides).Id);
        Assert.Empty(street.Entities.Single(entity => entity.Id == 62).Overrides);
    }

    /// <summary>
    /// A chest whose file has put its lid under its lock since the instance was built, the instance's
    /// lid raised where it was: still the chest's lid, so written as a change of it and not as an
    /// entity the scene added, which would build a second lid.
    /// </summary>
    [Fact]
    public void APartThePrefabMovedSinceIsStillItsPart()
    {
        (World world, SceneLoad load, AssetDatabase database) = Placed("chest", Chests, """
            "name": "Chest"
            """);
        Write("chest.prefab", Chests, """
            {
              "abyssScene": 10,
              "assets": [],
              "entities": [
                { "id": 11, "name": "Chest", "components": { "Transform": {} } },
                { "id": 13, "name": "Lock", "parent": 0, "components": { "Transform": { "translation.y": 0.2 } } },
                { "id": 12, "name": "Lid", "parent": 1, "components": { "Transform": { "translation.y": 1 } } }
              ]
            }
            """);
        ulong lid = Find(world, load.Scene, "Lid");
        Transform raised = world.ReadTransform(lid)!.Value;
        raised.TranslationY = 6f;
        world.WriteTransform(lid, raised);

        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, new PrefabFolder(database)).Document;
        SceneOverride said = Assert.Single(Assert.Single(written.Entities).Overrides);
        Assert.Equal((12ul, (ulong?)null), (said.Id, said.Parent));
    }

    /// <summary>
    /// A stray a scene put at a street's top under the id the street's two bulbs have — as a file
    /// written by hand may: the scene's own, written as an entity it added, not as either bulb.
    /// </summary>
    [Fact]
    public void AnEntityAddedWithTheIdOfTwoPartsIsTheScenes()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        AssetDatabase database = AssetDatabase.Open(_root);
        var prefabs = new PrefabFolder(database);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 10,
              "assets": [ { "name": "street", "kind": "prefab", "path": "prefabs/street.prefab", "guid": "{{Streets}}" } ],
              "entities": [ { "id": 77, "prefab": "street", "overrides": [ { "id": 42, "parent": 61, "name": "Stray", "transform": { "translation.y": 7 } } ] } ]
            }
            """), world.CreateScene(), database, prefabs);
        Assert.Equal("Street", world.EntityName(world.ParentOf(Find(world, load.Scene, "Stray"))!.Value));

        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document;
        SceneOverride said = Assert.Single(Assert.Single(written.Entities).Overrides);
        Assert.Equal((42ul, (ulong?)61ul, "Stray"), (said.Id, said.Parent, said.Name));
    }

    /// <summary>
    /// A bell's clapper with its follower and its material taken off: written as the clapper having
    /// taken both off, at version 12, and opened again without them, its mesh and the bell's own
    /// follower kept; listed and said of the clapper. The follower applied to the bell: its file's
    /// clapper follows nothing, and its top and the clapper's material are as they were. Put back with
    /// the material, as one section's, both are on again and nothing is listed. The bell's own follower
    /// taken off: said of its top, and put back by Revert All.
    /// </summary>
    [Fact]
    public void AComponentTakenOffIsSaid_KeptOff_PutBackAndApplied()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        Follower.Register(world);
        ComponentId follower = world.Component<Follower>().Id;
        AssetDatabase database = AssetDatabase.Open(_root);
        var prefabs = new PrefabFolder(database);
        var bells = new AssetGuid(Guid.Parse(Bells));
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 9,
              "assets": [ { "name": "bell", "kind": "prefab", "path": "prefabs/bell.prefab", "guid": "{{Bells}}" } ],
              "entities": [ { "id": 77, "name": "Bell", "prefab": "bell" } ]
            }
            """), world.CreateScene(), database, prefabs);
        Assert.Empty(load.Notes);
        ulong Top() => Find(world, load.Scene, "Bell");
        ulong Clapper() => Find(world, load.Scene, "Clapper");
        bool Shaded(ulong entity) => Array.Exists(world.ComponentsOf(entity), id => world.NameOf(id).StartsWith("MeshMaterial3d", StringComparison.Ordinal));
        IReadOnlyList<PrefabOverride> Listed() => SceneFile.OverridesOf(world, Top(), database, prefabs, SceneWriting.Default)!;
        Assert.Empty(Listed());

        Assert.True(world.RemoveComponent(Clapper(), follower));
        Assert.True(world.RemoveComponent(Clapper(), world.ComponentsOf(Clapper()).First(id => world.NameOf(id).StartsWith("MeshMaterial3d", StringComparison.Ordinal))));
        SceneDocument written = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document;
        SceneOverride said = Assert.Single(Assert.Single(written.Entities).Overrides);
        Assert.Equal(82ul, said.Id);
        Assert.Equal(["Follower", "MeshMaterial3d"], said.Removed);
        Assert.Contains("\"abyssScene\": 12", SceneJson.ToJson(written), StringComparison.Ordinal);

        SceneLoad again = SceneFile.Apply(world, SceneJson.Parse(SceneJson.ToJson(written)), world.CreateScene(), database, prefabs);
        Assert.Empty(again.Notes);
        ulong reopened = Find(world, again.Scene, "Clapper");
        Assert.DoesNotContain(follower, world.ComponentsOf(reopened));
        Assert.False(Shaded(reopened));
        Assert.Contains(world.ComponentsOf(reopened), id => world.NameOf(id).StartsWith("Mesh3d", StringComparison.Ordinal));
        Assert.Contains(follower, world.ComponentsOf(Find(world, again.Scene, "Bell")));

        Assert.Equal(
            [(OverrideKind.RemovedComponent, "Clapper", "Follower"), (OverrideKind.RemovedComponent, "Clapper", "MeshMaterial3d")],
            Listed().Select(over => (over.Kind, over.Name, over.Component)));
        Assert.Equal(["Follower", "MeshMaterial3d"], SceneFile.Differences(world, Clapper(), database, prefabs, SceneWriting.Default)!.Removed);

        var item = new PrefabOverride(OverrideKind.RemovedComponent, Clapper(), "Clapper", "Follower");
        SceneDocument bell = SceneJson.Parse(Applied(SceneFile.ApplyTo(world, Top(), item, bells, database, prefabs, SceneWriting.Default)).After);
        Assert.DoesNotContain(bell.Entities.Single(entity => entity.Id == 82).Components, component => component.Name == "Follower");
        Assert.NotNull(bell.Entities.Single(entity => entity.Id == 82).Material);
        Assert.Contains(bell.Entities.Single(entity => entity.Id == 81).Components, component => component.Name == "Follower");

        Assert.NotNull(SceneFile.Revert(world, Top(), item with { With = ["MeshMaterial3d"] }, database, prefabs, SceneWriting.Default));
        Assert.Contains(follower, world.ComponentsOf(Clapper()));
        Assert.True(Shaded(Clapper()));
        Assert.Empty(Listed());

        Assert.True(world.RemoveComponent(Top(), follower));
        SceneDocument topless = SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document;
        Assert.Equal(["Follower"], Assert.Single(topless.Entities).Removed);
        Assert.Empty(topless.Entities[0].Overrides);
        Assert.Contains("\"abyssScene\": 12", SceneJson.ToJson(topless), StringComparison.Ordinal);
        Assert.Equal((OverrideKind.RemovedComponent, "Bell", "Follower"), Assert.Single(Listed()) is var top ? (top.Kind, top.Name, top.Component) : default);
        Assert.NotNull(SceneFile.Revert(world, Top(), null, database, prefabs, SceneWriting.Default));
        Assert.Contains(follower, world.ComponentsOf(Top()));
    }

    /// <summary>
    /// A file saying an instance took off its prefab's mesh, its material and a component: built
    /// without them, and the prefab's file no mesh, no material, no follower of its own the less.
    /// </summary>
    [Fact]
    public void WhatAFileSaysWasTakenOffIsBuiltWithout()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneDocument built = PrefabExpansion.Expand(SceneJson.Parse($$"""
            {
              "abyssScene": 12,
              "assets": [ { "name": "bell", "kind": "prefab", "path": "prefabs/bell.prefab", "guid": "{{Bells}}" } ],
              "entities": [ { "id": 77, "prefab": "bell", "removed": [ "Follower" ], "overrides": [ { "id": 82, "removed": [ "Mesh3d", "MeshMaterial3d" ] } ] } ]
            }
            """), new PrefabFolder(database)).Document;
        SceneEntity top = built.Entities.Single(entity => entity.Name == "Bell");
        SceneEntity clapper = built.Entities.Single(entity => entity.Name == "Clapper");
        Assert.DoesNotContain(top.Components, component => component.Name == "Follower");
        Assert.Contains(top.Components, component => component.Name == "Transform");
        Assert.Null(clapper.Mesh);
        Assert.Null(clapper.Material);
        Assert.Contains(clapper.Components, component => component.Name == "Follower");
    }

    /// <summary>
    /// What was taken off, wherever a file says it: a gong's own mesh, and its material; a variant of
    /// the bell taking its follower off; a bell put inside an instance taking its follower off; and a
    /// belfry whose file holds a bell that took its follower off — each built without it.
    /// </summary>
    [Fact]
    public void WhatWasTakenOffIsBuiltWithoutWhereverItIsSaid()
    {
        Write("gong.prefab", "99999999999999999999999999999999", """
            {
              "abyssScene": 9,
              "assets": [ { "name": "Cube", "kind": "mesh" }, { "name": "red", "kind": "material", "color": [1, 0, 0, 1] } ],
              "entities": [ { "id": 91, "name": "Gong", "mesh": "Cube", "material": "red", "components": { "Transform": {} } } ]
            }
            """);
        Write("tenor.prefab", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", $$"""
            {
              "abyssScene": 12,
              "assets": [ { "name": "bell", "kind": "prefab", "path": "prefabs/bell.prefab", "guid": "{{Bells}}" } ],
              "entities": [ { "id": 101, "name": "Tenor", "prefab": "bell", "removed": [ "Follower" ] } ]
            }
            """);
        Write("belfry.prefab", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", $$"""
            {
              "abyssScene": 12,
              "assets": [ { "name": "bell", "kind": "prefab", "path": "prefabs/bell.prefab", "guid": "{{Bells}}" } ],
              "entities": [
                { "id": 111, "name": "Belfry", "components": { "Transform": {} } },
                { "id": 112, "name": "Hung", "parent": 0, "prefab": "bell", "removed": [ "Follower" ] }
              ]
            }
            """);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneDocument Built(string key, string guid, string said = "") => PrefabExpansion.Expand(SceneJson.Parse($$"""
            {
              "abyssScene": 12,
              "assets": [
                { "name": "{{key}}", "kind": "prefab", "path": "prefabs/{{key}}.prefab", "guid": "{{guid}}" },
                { "name": "bell", "kind": "prefab", "path": "prefabs/bell.prefab", "guid": "{{Bells}}" }
              ],
              "entities": [ { "id": 77, "prefab": "{{key}}"{{said}} } ]
            }
            """), new PrefabFolder(database)).Document;
        bool Follows(SceneDocument built, string name) => built.Entities.Single(entity => entity.Name == name).Components.Exists(component => component.Name == "Follower");

        SceneEntity gong = Assert.Single(Built("gong", "99999999999999999999999999999999", """, "removed": [ "Mesh3d" ]""").Entities);
        Assert.Equal((null, "red"), (gong.Mesh, gong.Material));
        gong = Assert.Single(Built("gong", "99999999999999999999999999999999", """, "removed": [ "MeshMaterial3d" ]""").Entities);
        Assert.Equal(("Cube", null), (gong.Mesh, gong.Material));

        SceneDocument tenor = Built("tenor", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
        Assert.False(Follows(tenor, "Tenor"));
        Assert.True(Follows(tenor, "Clapper"));
        Assert.Contains(tenor.Entities.Single(entity => entity.Name == "Tenor").Components, component => component.Name == "Transform");
        tenor = Built("tenor", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", """, "removed": [ "Transform" ]""");
        Assert.DoesNotContain(tenor.Entities.Single(entity => entity.Name == "Tenor").Components, component => component.Name == "Transform");

        SceneDocument small = Built("bell", Bells, """, "overrides": [ { "id": 92, "parent": 81, "name": "Small", "prefab": "bell", "removed": [ "Follower" ] } ]""");
        Assert.True(Follows(small, "Bell"));
        Assert.False(Follows(small, "Small"));

        SceneDocument belfry = Built("belfry", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
        Assert.False(Follows(belfry, "Hung"));
    }

    /// <summary>
    /// A torch's flame, drawn with a material file the project has: its material taken off is said;
    /// with the file gone, the flame keeps its mesh, drawn magenta by the material standing for the
    /// missing file, and has taken nothing off.
    /// </summary>
    [Fact]
    public void AMaterialFileTakenOffIsSaid_AndOneThatIsGoneIsNot()
    {
        string plain = Path.Combine(_root, "materials", "plain.mat");
        Directory.CreateDirectory(Path.GetDirectoryName(plain)!);
        File.WriteAllText(plain, """{ "abyssMaterial": 2 }""");
        File.WriteAllText(plain + ".abyss", """{ "version": 3, "guid": "cccccccccccccccccccccccccccccccc" }""");
        Write("torch.prefab", "dddddddddddddddddddddddddddddddd", """
            {
              "abyssScene": 9,
              "assets": [
                { "name": "Cube", "kind": "mesh" },
                { "name": "plain", "kind": "material", "path": "materials/plain.mat", "guid": "cccccccccccccccccccccccccccccccc" }
              ],
              "entities": [
                { "id": 121, "name": "Torch", "components": { "Transform": {} } },
                { "id": 122, "name": "Flame", "parent": 0, "mesh": "Cube", "material": "plain", "components": { "Transform": {} } }
              ]
            }
            """);

        (World world, SceneLoad load, AssetDatabase database, PrefabFolder prefabs) Torch()
        {
            World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
            _worlds.Add(world);
            world.Transform();
            world.GlobalTransform();
            AssetDatabase database = AssetDatabase.Open(_root);
            var prefabs = new PrefabFolder(database);
            SceneLoad load = SceneFile.Apply(world, SceneJson.Parse("""
                {
                  "abyssScene": 9,
                  "assets": [ { "name": "torch", "kind": "prefab", "path": "prefabs/torch.prefab", "guid": "dddddddddddddddddddddddddddddddd" } ],
                  "entities": [ { "id": 77, "name": "Torch", "prefab": "torch" } ]
                }
                """), world.CreateScene(), database, prefabs);
            return (world, load, database, prefabs);
        }

        (World world, SceneLoad load, AssetDatabase database, PrefabFolder prefabs) = Torch();
        ulong flame = Find(world, load.Scene, "Flame");
        ComponentId surface = Assert.Single(world.ComponentsOf(flame), id => world.NameOf(id).StartsWith("MeshMaterial3d", StringComparison.Ordinal));
        Assert.True(world.RemoveComponent(flame, surface));
        Assert.Equal(["MeshMaterial3d"], Assert.Single(Assert.Single(SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document.Entities).Overrides).Removed);

        File.Delete(plain);
        File.Delete(plain + ".abyss");
        (world, load, database, prefabs) = Torch();
        MaterialId missing = Assert.NotNull(world.MeshOf(Find(world, load.Scene, "Flame"))).Material;
        Assert.Equal((AssetState.Missing, "materials/plain.mat"), (world.StateOf(missing), world.PathOf(missing)));
        Assert.Empty(Assert.Single(SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document.Entities).Overrides);
    }

    /// <summary>
    /// A clapper's mesh taken off, and its material with it, as a load puts no material on without a
    /// mesh: said as its mesh taken off alone.
    /// </summary>
    [Fact]
    public void AMeshTakenOffSaysItsMaterialWentWithIt()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        Follower.Register(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        var prefabs = new PrefabFolder(database);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 9,
              "assets": [ { "name": "bell", "kind": "prefab", "path": "prefabs/bell.prefab", "guid": "{{Bells}}" } ],
              "entities": [ { "id": 77, "name": "Bell", "prefab": "bell" } ]
            }
            """), world.CreateScene(), database, prefabs);
        ulong clapper = Find(world, load.Scene, "Clapper");
        foreach (ComponentId drawn in world.ComponentsOf(clapper).Where(id => world.NameOf(id).StartsWith("Mesh", StringComparison.Ordinal)).ToList())
        {
            Assert.True(world.RemoveComponent(clapper, drawn));
        }

        SceneOverride said = Assert.Single(Assert.Single(SceneFile.Capture(world, SceneFile.EntitiesIn(world, load.Scene), database, prefabs).Document.Entities).Overrides);
        Assert.Equal(["Mesh3d"], said.Removed);
    }

    /// <summary>An entity spawned into <paramref name="scene"/> under <paramref name="parent"/>, with a transform, called <paramref name="name"/>.</summary>
    private static ulong Spawned(World world, SceneId scene, ulong parent, string name)
    {
        CommandBuffer spawning = world.CreateCommandBuffer();
        SpawnBatch batch = spawning.Spawn(world.CreateArchetype(world.Transform().Id), 1, scene);
        ulong entity = batch.Entities[0];
        batch.GetSpan<Transform>(0)[0] = new Transform { Rotation = System.Runtime.Intrinsics.Vector128.Create(0f, 0f, 0f, 1f), ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f };
        world.Apply(spawning);

        CommandBuffer parenting = world.CreateCommandBuffer();
        parenting.SetParent(entity, parent);
        world.Apply(parenting);
        world.SetEntityName(entity, name);
        return entity;
    }

    /// <summary>A scene of one instance of the prefab <paramref name="key"/>, its own part of the entity as <paramref name="said"/> says.</summary>
    private (World World, SceneLoad Load, AssetDatabase Database) Placed(string key, string guid, string said)
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        Follower.Register(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 10,
              "assets": [ { "name": "{{key}}", "kind": "prefab", "path": "prefabs/{{key}}.prefab", "guid": "{{guid}}" } ],
              "entities": [ { "id": 77, "prefab": "{{key}}", {{said}} } ]
            }
            """), world.CreateScene(), database, new PrefabFolder(database));
        Assert.Empty(load.Notes);
        return (world, load, database);
    }

    private void Write(string name, string guid, string text)
    {
        File.WriteAllText(Path.Combine(_root, "prefabs", name), text);
        File.WriteAllText(Path.Combine(_root, "prefabs", name + ".abyss"), $$"""{ "version": 3, "guid": "{{guid}}" }""");
    }

    private static ulong Find(World world, SceneId scene, string name) =>
        SceneFile.EntitiesIn(world, scene).Single(entity => world.EntityName(entity) == name);

    /// <summary>The height a prefab's file gives its entity <paramref name="id"/>.</summary>
    private static double Y(SceneDocument document, ulong id) => Height(document, id)!.Values[0].Number;

    /// <summary>Whether a prefab's file says its entity <paramref name="id"/>'s height at all.</summary>
    private static bool Says(SceneDocument document, ulong id) => Height(document, id) is not null;

    private static SceneField? Height(SceneDocument document, ulong id) =>
        document.Entities.Single(entity => entity.Id == id).Components
            .FirstOrDefault(component => component.Name == "Transform")?.Fields
            .FirstOrDefault(each => each.Name == "translation.y");

    /// <summary>What was applied, which there was.</summary>
    private static PrefabApplied Applied(PrefabApplied? applied)
    {
        Assert.NotNull(applied);
        return applied;
    }
}
