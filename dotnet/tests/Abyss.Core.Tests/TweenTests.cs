using System.Numerics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Tweens from C#: a field moved where it is told and left there, a rotation turned whole, a game's component's
/// number; the same tween asked every frame going on, another on the field replacing it; stopped, completed and
/// told how each ended; awaited from a flow; started from a system's commands; and what no tween moves refused.
/// </summary>
/// <remarks>Bevy's clock moves as the real one does here, so a tween is waited for rather than stepped through.</remarks>
public sealed class TweenTests : IDisposable
{
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>A world with assets, as a game's is: one without has no clips and no tweens.</summary>
    private World Create()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>An entity with only a transform, where it starts.</summary>
    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    /// <summary>Runs frames until <paramref name="done"/>, or long enough that it never will.</summary>
    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            world.RunBevyFrame();
            world.StepAsync(1f / 60f);
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never came about");
    }

    private static Transform TransformOf(World world, ulong entity)
    {
        Assert.True(world.TryRead(entity, out Transform transform));
        return transform;
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, $"{actual} is not {expected}");

    /// <summary>
    /// A tween takes its field where it is told, eased on the way, says it is done, and leaves it there frames
    /// later; a rotation is turned whole.
    /// </summary>
    [Fact]
    public void AFieldGoesWhereATweenTakesItAndStays()
    {
        World world = Create();
        ulong ship = Spawned(world);
        Quaternion turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);

        TweenId slide = world.Tween(ship, Fields.Transform.Translation, to: new Vector3(2f, 0f, -1f), seconds: 0.2f, ease: Ease.InOutCubic);
        TweenId turn = world.Tween(ship, Fields.Transform.Rotation, to: turned, seconds: 0.2f);
        Assert.Equal(TweenState.Running, world.StateOf(slide));
        Assert.NotEqual(slide, turn);

        Until(world, () => world.StateOf(slide) == TweenState.Done && world.StateOf(turn) == TweenState.Done);
        for (int frame = 0; frame < 5; frame++)
        {
            world.RunBevyFrame();
        }

        Transform there = TransformOf(world, ship);
        AssertNear(new Vector3(2f, 0f, -1f), there.Translation);
        Assert.True(MathF.Abs(Quaternion.Dot(turned, there.Rotation)) > 0.9999f, $"{there.Rotation} is not {turned}");
        Assert.Equal(Vector3.One, there.Scale);
    }

    /// <summary>
    /// An entity's first tween moves it to another table, so chunks read before it are refused, as after any change
    /// of a table, rather than list another entity in its place; read again, they hold each entity once.
    /// </summary>
    [Fact]
    public void ChunksReadBeforeAnEntitysFirstTweenAreRefused()
    {
        World world = Create();
        ulong ship = Spawned(world);
        ulong buoy = Spawned(world);
        using Query placed = world.CreateQuery([world.Transform().Read()]);
        using (ChunkCollection before = placed.Resolve())
        {
            Assert.Equal(new[] { ship, buoy }, before[0].Entities.ToArray());
            world.Tween(ship, Fields.Transform.Translation, to: new Vector3(5f, 0f, 0f), seconds: 1f);
            InvalidOperationException? stale = null;
            try
            {
                _ = before[0].Entities.Length;
            }
            catch (InvalidOperationException error)
            {
                stale = error;
            }

            Assert.Contains("structural change", stale?.Message, StringComparison.Ordinal);
        }

        using ChunkCollection after = placed.Resolve();
        List<ulong> seen = [];
        foreach (Chunk chunk in after)
        {
            seen.AddRange(chunk.Entities.ToArray());
        }

        Assert.Equal(new[] { ship, buoy }.Order(), seen.Order());
    }

    /// <summary>A sky clouds over: a camera's clouds' coverage, wind and color move as the engine's keys for them name them.</summary>
    [Fact]
    public void ACamerasCloudsAreTweened()
    {
        World world = Create();
        ulong camera = Spawned(world);
        Assert.True(world.AddComponent(camera, world.ComponentByName("Camera3d")!.Value));
        world.SetClouds(camera, CameraClouds.Default);

        TweenId cover = world.Tween(camera, Fields.Clouds.Coverage, to: 0.9f, seconds: 0.1f);
        TweenId blow = world.Tween(camera, Fields.Clouds.Wind, to: new Vector2(20f, -5f), seconds: 0.1f);
        TweenId tint = world.Tween(camera, Fields.Clouds.Color, to: new Color(1f, 0.5f, 0.25f), seconds: 0.1f);
        Until(world, () => world.StateOf(cover) == TweenState.Done && world.StateOf(blow) == TweenState.Done && world.StateOf(tint) == TweenState.Done);

        CameraClouds clouds = world.CloudsOf(camera)!.Value;
        Assert.Equal(0.9f, clouds.Coverage, 1e-5f);
        Assert.Equal(new Vector2(20f, -5f), clouds.Wind);
        AssertNear(new Vector3(1f, 0.5f, 0.25f), new Vector3(clouds.Color.R, clouds.Color.G, clouds.Color.B));
    }

    /// <summary>A game's component's number moves as an engine's does, named as a clip's curves name it.</summary>
    [Fact]
    public void AGamesComponentsNumberIsTweened()
    {
        World world = Create();
        ComponentType<Hinged> hinged = Hinged.Register(world);
        ulong door = Spawned(world);
        Assert.True(world.AddComponent(door, hinged.Id));

        TweenId open = world.Tween(door, Field<float>.Of("Hinged.Open"), to: 1f, seconds: 0.1f, from: 0.25f);
        Until(world, () => world.StateOf(open) == TweenState.Done);
        Assert.True(world.TryRead(door, out Hinged read));
        Assert.Equal(1f, read.Open);
    }

    /// <summary>
    /// The same tween asked every frame is the one already going, which goes on; another on its field replaces
    /// it, and the first is told so.
    /// </summary>
    [Fact]
    public void TheSameTweenAskedAgainGoesOnAndAnotherReplacesIt()
    {
        World world = Create();
        ulong ship = Spawned(world);

        TweenId first = world.Tween(ship, Fields.Transform.Scale, to: new Vector3(2f), seconds: 5f);
        world.RunBevyFrame();
        Assert.Equal(first, world.Tween(ship, Fields.Transform.Scale, to: new Vector3(2f), seconds: 5f));

        TweenId second = world.Tween(ship, Fields.Transform.Scale, to: new Vector3(3f), seconds: 0.05f);
        Assert.NotEqual(first, second);
        Assert.Equal(TweenState.Replaced, world.StateOf(first));
        Until(world, () => world.StateOf(second) == TweenState.Done);
        AssertNear(new Vector3(3f), TransformOf(world, ship).Scale);
    }

    /// <summary>
    /// A tween stopped stays where it got to, one completed goes to its end at once, an entity's are stopped
    /// together, and each says how it ended; one never started is unknown.
    /// </summary>
    [Fact]
    public void ATweenIsStoppedOrCompleted()
    {
        World world = Create();
        ulong ship = Spawned(world);
        ulong buoy = Spawned(world);

        TweenId slide = world.Tween(ship, Fields.Transform.Translation, to: new Vector3(100f, 0f, 0f), seconds: 30f, ease: Ease.Linear);
        TweenId grow = world.Tween(ship, Fields.Transform.Scale, to: new Vector3(4f), seconds: 30f);
        Until(world, () => TransformOf(world, ship).Translation.X > 0f);
        Assert.True(world.StopTween(slide));
        Assert.False(world.StopTween(slide));
        float stopped = TransformOf(world, ship).Translation.X;
        Assert.True(world.CompleteTween(grow));
        Assert.Equal((TweenState.Stopped, TweenState.Done), (world.StateOf(slide), world.StateOf(grow)));

        for (int frame = 0; frame < 5; frame++)
        {
            world.RunBevyFrame();
        }

        Transform there = TransformOf(world, ship);
        Assert.Equal(stopped, there.Translation.X);
        AssertNear(new Vector3(4f), there.Scale);

        TweenId bob = world.Tween(buoy, Fields.Transform.Translation, to: Vector3.UnitY, seconds: 1f, loops: Loops.Forever, pingPong: true);
        TweenId spin = world.Tween(buoy, Fields.Transform.Rotation, to: Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1f), seconds: 1f, delay: 5f);
        Assert.Equal(2, world.StopTweens(buoy));
        Assert.Equal((TweenState.Stopped, TweenState.Stopped), (world.StateOf(bob), world.StateOf(spin)));
        Assert.Equal(TweenState.Unknown, world.StateOf(new TweenId(987_654_321)));
    }

    /// <summary>
    /// A flow waits for a tween: true where it got there, false where another replaced it; tweens awaited in turn
    /// play one after another.
    /// </summary>
    [Fact]
    public void AFlowAwaitsATween()
    {
        World world = Create();
        ulong ship = Spawned(world);
        using var schedule = new Schedule(world);
        var ended = new List<bool>();
        float? leftAt = null;

        schedule.AddFlow("Sail", async flow =>
        {
            ended.Add(await flow.Tween(ship, Fields.Transform.Translation, to: new Vector3(1f, 0f, 0f), seconds: 0.05f));
            leftAt = TransformOf(world, ship).Translation.X;
            ended.Add(await flow.Tween(ship, Fields.Transform.Translation, to: new Vector3(1f, 2f, 0f), seconds: 0.05f));
            TweenId slow = flow.World.Tween(ship, Fields.Transform.Scale, to: new Vector3(5f), seconds: 30f);
            flow.World.Tween(ship, Fields.Transform.Scale, to: new Vector3(2f), seconds: 0.05f);
            ended.Add(await flow.Ended(slow));
        });
        schedule.Started();

        Until(world, () => ended.Count == 3);
        Assert.Equal([true, true, false], ended);
        Assert.Equal(1f, leftAt);
        AssertNear(new Vector3(1f, 2f, 0f), TransformOf(world, ship).Translation);
    }

    /// <summary>
    /// A system starts a tween through its commands once it says it animates, from where it is told, and is
    /// refused where it does not.
    /// </summary>
    [Fact]
    public void ASystemStartsATweenThroughItsCommands()
    {
        World world = Create();
        ulong ship = Spawned(world);
        using var schedule = new Schedule(world);
        bool started = false;
        schedule.Add("Sails", [world.Transform().Read()], context =>
        {
            if (!started)
            {
                context.Commands.Tween(ship, Fields.Transform.Translation, to: new Vector3(0f, 0f, 3f), seconds: 0.1f, from: new Vector3(0f, 0f, 1f));
                started = true;
            }
        }, structural: StructuralAccess.None.AndAnimate);
        schedule.Run(1f / 60f);
        Until(world, () => TransformOf(world, ship).Translation.Z >= 3f);
        AssertNear(new Vector3(0f, 0f, 3f), TransformOf(world, ship).Translation);

        var failures = new List<SystemFailure>();
        using var refused = new Schedule(world);
        refused.SystemFailed = failures.Add;
        refused.Add("Undeclared", [world.Transform().Read()], context => context.Commands.Tween(ship, Fields.Transform.Scale, to: Vector3.One, seconds: 1f));
        refused.Add("Backwards", [world.Transform().Read()], context => context.Commands.Tween(ship, Fields.Transform.Scale, to: Vector3.One, seconds: -1f), structural: StructuralAccess.None.AndAnimate);
        refused.Run(1f / 60f);
        Assert.Equal(2, failures.Count);
        Assert.Contains("starting a tween, which it did not declare", failures.Single(failure => failure.Exception is InvalidOperationException).Exception.Message, StringComparison.Ordinal);
        Assert.Single(failures, failure => failure.Exception is ArgumentOutOfRangeException);
    }

    /// <summary>
    /// A field its entity does not carry, a gone entity, a value no tween moves, and seconds, a delay or loops below
    /// nothing are refused.
    /// </summary>
    [Fact]
    public void WhatNoTweenMovesIsRefused()
    {
        World world = Create();
        ulong ship = Spawned(world);

        Assert.Throws<AbyssException>(() => world.Tween(ship, Fields.PointLight.Intensity, to: 10f, seconds: 1f));
        Assert.Throws<AbyssException>(() => world.Tween(ship, Field<float>.Of("Transform.nothing"), to: 1f, seconds: 1f));
        Assert.Throws<AbyssException>(() => world.Tween(ship + 1_000, Fields.Transform.Translation, to: Vector3.One, seconds: 1f));
        Assert.Throws<NotSupportedException>(() => Field<int>.Of("Hinged.Turns"));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Tween(ship, Fields.Transform.Scale, to: Vector3.One, seconds: -1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Tween(ship, Fields.Transform.Scale, to: Vector3.One, seconds: 1f, delay: float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Tween(ship, Fields.Transform.Scale, to: Vector3.One, seconds: 1f, loops: -1));
        AssertNear(Vector3.Zero, TransformOf(world, ship).Translation);

        using World bare = World.Create();
        ulong lone = Spawned(bare);
        Assert.Equal(AbyssStatus.AssetsNotEnabled, Assert.Throws<AbyssException>(() => bare.Tween(lone, Fields.Transform.Scale, to: Vector3.One, seconds: 1f)).Status);
    }
}
