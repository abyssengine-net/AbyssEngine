using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Putting an entity somewhere else in the hierarchy, as dragging it there does: under another,
/// before a sibling, or among the entities with no parent, where it is in the world kept.
/// </summary>
/// <remarks>
/// A parent's children are in Bevy's own order and the entities with no parent in one the engine
/// keeps; see <c>abyss_core::order</c>.
/// </remarks>
public sealed class PlacementTests
{
    private static ulong Spawned(World world, float x = 0, float scale = 1)
    {
        Transform transform = Transform.Identity;
        transform.TranslationX = x;
        transform.ScaleX = transform.ScaleY = transform.ScaleZ = scale;

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = transform;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    /// <summary>One entity at the origin, in <paramref name="scene"/>, called <paramref name="name"/>.</summary>
    private static ulong InScene(World world, SceneId scene, string name)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1, scene);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        world.SetEntityName(entity, name);
        return entity;
    }

    private static Transform TransformOf(World world, ulong entity)
    {
        var read = new Transform();
        world.ReadComponent(entity, world.Transform().Id, MemoryMarshal.AsBytes(new Span<Transform>(ref read)));
        return read;
    }

    /// <summary>Each entity's place among its siblings, as the rows the hierarchy reads say it.</summary>
    private static uint[] Orders(World world, params ulong[] entities)
    {
        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int written = world.Entities(0, rows, out _);
        return [.. entities.Select(entity => rows[..written].First(row => row.Id == entity).Order)];
    }

    /// <summary>
    /// Put under a parent that is moved and scaled, an entity stays where it was in the world; put
    /// back with its old transform and without keeping it, it is as it was.
    /// </summary>
    [Fact]
    public void AnEntityPutUnderAnotherStaysWhereItIsInTheWorld()
    {
        using World world = World.Create();
        ulong parent = Spawned(world, x: 4, scale: 2);
        ulong entity = Spawned(world, x: 10);
        Transform started = TransformOf(world, entity);

        Placement was = world.Place(entity, parent, 0, keepWorld: true);

        Assert.Equal(new Placement(0, 0), was);
        Assert.Equal(parent, world.ParentOf(entity));
        Transform local = TransformOf(world, entity);
        Assert.Equal(3f, local.TranslationX, 5);
        Assert.Equal(0.5f, local.ScaleX, 5);

        Placement back = world.Place(entity, was.Parent, was.Before, keepWorld: false);
        world.WriteTransform(entity, started);

        Assert.Equal(new Placement(parent, 0), back);
        Assert.Null(world.ParentOf(entity));
        Assert.Equal(started, TransformOf(world, entity));
    }

    /// <summary>
    /// Moved out from under a turned parent and back under it, again and again, a child has the
    /// transform it had to the last digit, and out from under it a scale of 1 is 1: never 0.999999.
    /// </summary>
    [Fact]
    public void AMoveOutAndBackGivesBackTheTransformItHad()
    {
        using World world = World.Create();
        ulong parent = Spawned(world);
        Transform turned = Transform.Identity;
        turned.TranslationX = 3.7f;
        turned.TranslationY = -1.25f;
        turned.TranslationZ = 12.5f;
        Quaternion rotation = Quaternion.CreateFromYawPitchRoll(0.9f, -0.4f, 2.1f);
        turned.Rotation = Vector128.Create(rotation.X, rotation.Y, rotation.Z, rotation.W);
        world.WriteTransform(parent, turned);

        ulong child = Spawned(world);
        world.Place(child, parent, 0, keepWorld: false);
        Transform started = Transform.Identity;
        started.TranslationX = -9f;
        started.TranslationY = -9f;
        started.TranslationZ = -0.233559f;
        rotation = Quaternion.CreateFromYawPitchRoll(-2.158f, -0.535f, 0.291f);
        started.Rotation = Vector128.Create(rotation.X, rotation.Y, rotation.Z, rotation.W);
        world.WriteTransform(child, started);

        for (int trip = 0; trip < 5; trip++)
        {
            world.Place(child, 0, 0, keepWorld: true);
            Transform outside = TransformOf(world, child);
            Assert.Equal((1f, 1f, 1f), (outside.ScaleX, outside.ScaleY, outside.ScaleZ));

            world.Place(child, parent, 0, keepWorld: true);
        }

        Assert.Equal(started, TransformOf(world, child));
    }

    /// <summary>
    /// Siblings are reordered by putting one before another, children and the entities with no
    /// parent alike, and the rows say each one's place.
    /// </summary>
    [Fact]
    public void SiblingsAreReorderedAndTheRowsSaySo()
    {
        using World world = World.Create();
        ulong a = Spawned(world);
        ulong b = Spawned(world);
        ulong c = Spawned(world);
        ulong[] children = [Spawned(world), Spawned(world), Spawned(world)];

        foreach (ulong child in children)
        {
            world.Place(child, a, 0, keepWorld: true);
        }

        Assert.Equal([0u, 1u, 2u], Orders(world, children));
        Assert.Equal(new Placement(a, 0), world.Place(children[2], a, children[0], keepWorld: true));
        Assert.Equal([1u, 2u, 0u], Orders(world, children));

        Assert.Equal(new Placement(0, 0), world.Place(c, 0, a, keepWorld: true));
        Assert.Equal([1u, 2u, 0u], Orders(world, a, b, c));

        ulong[] listed = [children[1], b, a, c, children[2], children[0]];
        world.SortAsHierarchy(listed);
        Assert.Equal([c, a, children[2], children[0], children[1], b], listed);
    }

    /// <summary>
    /// A place an entity cannot go is refused with the engine's code, and nothing moves: under
    /// itself, under what is under it, before itself, or before an entity that is not a sibling there.
    /// </summary>
    [Fact]
    public void APlaceAnEntityCannotGoIsRefused()
    {
        using World world = World.Create();
        ulong parent = Spawned(world);
        ulong child = Spawned(world);
        ulong other = Spawned(world);
        world.Place(child, parent, 0, keepWorld: true);

        Action[] refused =
        [
            () => world.Place(parent, parent, 0, keepWorld: true),
            () => world.Place(parent, child, 0, keepWorld: true),
            () => world.Place(other, 0, other, keepWorld: true),
            () => world.Place(other, 0, child, keepWorld: true),
            () => world.OrderRoots([child]),
        ];

        foreach (Action each in refused)
        {
            AbyssException error = Assert.Throws<AbyssException>(each);
            Assert.Equal(AbyssStatus.InvalidPlacement, error.Status);
        }

        Assert.Equal(parent, world.ParentOf(child));
        Assert.Null(world.ParentOf(parent));
    }

    /// <summary>
    /// A scene keeps the order its hierarchy lists it in, the entities with no parent and each
    /// parent's children, through a save and a load, and written again it agrees with itself.
    /// </summary>
    /// <remarks>
    /// Written in the order of its entities' ids, which runs backwards, a scene saved and opened
    /// would come back with every list turned round.
    /// </remarks>
    [Fact]
    public void ASceneKeepsItsOrderThroughASaveAndALoad()
    {
        string json;
        string[] listed;

        using (World source = World.Create())
        {
            SceneId scene = source.CreateScene();
            ulong[] entities =
                [.. ((string[])["Camera", "Light", "Ring", "First", "Second", "Third"]).Select(name => InScene(source, scene, name))];

            // Ring first, then Camera, then Light; under Ring, Third before First before Second.
            source.Place(entities[2], 0, entities[0], keepWorld: true);
            foreach (int at in (int[])[5, 3, 4])
            {
                source.Place(entities[at], entities[2], 0, keepWorld: true);
            }

            SceneDocument written = SceneFile.Capture(source, SceneFile.EntitiesIn(source, scene)).Document;
            listed = [.. written.Entities.Select(entity => entity.Name!)];
            Assert.Equal(["Ring", "Third", "First", "Second", "Camera", "Light"], listed);

            json = SceneJson.ToJson(written);
            Assert.Equal(json, SceneJson.ToJson(SceneFile.Capture(source, SceneFile.EntitiesIn(source, scene)).Document));
        }

        // Into a world that holds an entity with no parent already, made after entities it has let
        // go of since: the scene's come after it, in the order its file lists them.
        using World target = World.Create();
        ulong[] gone = [.. Enumerable.Range(0, 8).Select(_ => Spawned(target))];
        ulong there = Spawned(target);
        CommandBuffer letting = target.CreateCommandBuffer();
        letting.Despawn([.. gone.Reverse()]);
        target.Apply(letting);

        SceneId opened = target.CreateScene();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json), opened, AssetDatabase.Empty, PrefabSource.None);

        SceneDocument again = SceneFile.Capture(target, SceneFile.EntitiesIn(target, opened)).Document;
        Assert.Equal(listed, again.Entities.Select(entity => entity.Name!));

        ulong[] everything = [.. load.Entities, there];
        target.SortAsHierarchy(everything);
        Assert.Equal(there, everything[0]);
    }

    /// <summary>
    /// What Play and Stop put back includes the arrangement: an entity moved while the game plays
    /// is under its old parent again, and every list in its old order.
    /// </summary>
    [Fact]
    public void StopPutsTheArrangementBack()
    {
        using World world = World.Create();
        ulong a = Spawned(world);
        ulong b = Spawned(world);
        ulong[] children = [Spawned(world), Spawned(world), Spawned(world)];

        foreach (ulong child in children)
        {
            world.Place(child, a, 0, keepWorld: true);
        }

        world.Place(b, 0, a, keepWorld: true);
        uint[] roots = Orders(world, a, b);
        uint[] under = Orders(world, children);

        using (WorldSnapshot snapshot = world.Snapshot())
        {
            world.Place(children[2], a, children[0], keepWorld: true);
            world.Place(children[1], b, 0, keepWorld: true);
            world.Place(a, 0, b, keepWorld: true);
            snapshot.Restore();
        }

        Assert.Equal(a, world.ParentOf(children[1]));
        Assert.Equal(roots, Orders(world, a, b));
        Assert.Equal(under, Orders(world, children));
    }
}
