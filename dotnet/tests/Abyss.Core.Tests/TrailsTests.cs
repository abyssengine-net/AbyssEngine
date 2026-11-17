using System.Numerics;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Trails from C#: a Trail a scene holds leaves points as its entity moves, read through
/// <c>world.Trails</c>; turned off, it leaves none; points added and cleared from code; what cannot be
/// asked refused.
/// </summary>
public sealed class TrailsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-trails-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public TrailsTests() => Directory.CreateDirectory(_root);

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
    /// A comet a scene holds leaves a point where it starts and another where it is moved, the oldest
    /// first, into a span too short as many as it holds, all counted; turned off, it leaves none as it
    /// moves on. A point code adds is its newest, and clearing lets go of them all. An entity with no
    /// Trail is not emitting, and turning it on does nothing.
    /// </summary>
    [Fact]
    public void ATrailLeavesPointsAsItsEntityMovesAndCodeDrivesIt()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 9,
              "assets": [],
              "entities": [
                { "name": "Comet", "components": { "Transform": {}, "Trail": { "minimum_vertex_distance": 0.5, "time": 30.0 } } },
                { "name": "Rock", "components": { "Transform": {} } }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        (ulong comet, ulong rock) = (loaded.Entities[0], loaded.Entities[1]);
        Frames(world, 1);
        Assert.Equal([Vector3.Zero], world.Trails.Points(comet));
        Assert.True(world.Trails.IsEmitting(comet));

        Move(world, comet, new Vector3(2f, 0f, 0f));
        Assert.Equal([Vector3.Zero, new Vector3(2f, 0f, 0f)], world.Trails.Points(comet));
        Span<Vector3> one = [new Vector3(7f)];
        Assert.Equal(2, world.Trails.Points(comet, one));
        Assert.Equal(Vector3.Zero, one[0]);

        world.Trails.SetEmitting(comet, false);
        Assert.False(world.Trails.IsEmitting(comet));
        Move(world, comet, new Vector3(4f, 0f, 0f));
        Assert.Equal(2, world.Trails.Points(comet).Length);

        world.Trails.AddPoint(comet, new Vector3(9f, 1f, 0f));
        Assert.Equal(new Vector3(9f, 1f, 0f), world.Trails.Points(comet)[^1]);
        world.Trails.Clear(comet);
        Assert.Empty(world.Trails.Points(comet));

        Assert.False(world.Trails.IsEmitting(rock));
        world.Trails.SetEmitting(rock, true);
        Assert.False(world.Trails.IsEmitting(rock));
        Assert.Empty(world.Trails.Points(rock));
    }

    /// <summary>An id that packs no entity is refused.</summary>
    [Fact]
    public void WhatCannotBeAskedIsRefused()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);

        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Trails.Clear(0UL)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Trails.AddPoint(0UL, Vector3.One)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Trails.Points(0UL)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Trails.SetEmitting(0UL, true)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Trails.IsEmitting(0UL)).Status);
    }

    /// <summary>Moves <paramref name="entity"/> to <paramref name="to"/> and runs a frame.</summary>
    private static void Move(World world, ulong entity, Vector3 to)
    {
        world.SetTransforms([new Placed(entity, to, Quaternion.Identity, Vector3.One)]);
        Frames(world, 1);
    }

    private static void Frames(World world, int count)
    {
        for (int frame = 0; frame < count; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(20);
        }
    }
}
