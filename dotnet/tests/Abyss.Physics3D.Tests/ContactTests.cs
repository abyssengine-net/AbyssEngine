using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// What touched and what is in the way: collisions entered, exited and staying, asleep among them;
/// triggers; how fast and how hard a collision hit; pairs that do not meet; rays, swept shapes and
/// overlaps.
/// </summary>
public sealed partial class Physics3DTests
{
    /// <summary>
    /// A crate landing on the ground enters once, where and how fast it hit and how hard, falls asleep
    /// there still touching it, never exiting, and exits once it is lifted away.
    /// </summary>
    [Fact]
    public void ACrateLandingEntersOnceStaysAsleepAndExitsAsItIsLifted()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 2f, 0f));

        Touches touches = Watch(240);
        Collision3D landed = Assert.Single(touches.Entered);
        Assert.Equal(ground, landed.Other(crate));
        Assert.Equal(crate, landed.Other(ground));
        Assert.Equal(ground, landed.OtherCollider(crate));
        Assert.True(landed.NormalToward(crate).Y > 0.99f, $"up, out of the ground: {landed.NormalToward(crate)}");
        Assert.InRange(landed.Point.Y, 0.05f, 0.15f);

        // How fast and how hard, from the crate's side: falling 1.58 meters, 5.57 meters a second, and a
        // crate of a kilogram stopped dead by the ground pushed back by as much.
        bool crateIsB = landed.B == crate;
        Vector3 speed = crateIsB ? landed.RelativeVelocity : -landed.RelativeVelocity;
        Vector3 push = crateIsB ? landed.Impulse : -landed.Impulse;
        Assert.InRange(speed.Y, -5.8f, -5.2f);
        Assert.InRange(push.Y, 4.5f, 6.5f);
        Assert.True(MathF.Abs(push.X) < 0.1f && MathF.Abs(push.Z) < 0.1f, $"straight up: {push}");

        Assert.Empty(touches.Exited);
        Assert.False(_physics.Bodies.IsAwake(crate), "asleep where it rests");
        Collision3D resting = Assert.Single(_physics.CollisionsStaying);
        Assert.Equal(ground, resting.Other(crate));
        Assert.Equal(Vector3.Zero, resting.Impulse);
        Assert.True(_physics.IsTouching(crate, ground));
        Assert.Equal([ground], _physics.TouchingOf(crate));
        Assert.Equal([crate], _physics.TouchingOf(ground));

        // Lifted away by code: woken where it is put, it is touching nothing, and exits.
        Transform lifted = _world.ReadTransform(crate)!.Value;
        lifted.TranslationY = 5f;
        _world.WriteTransform(crate, lifted);
        touches = Watch(10);
        Collision3D parted = Assert.Single(touches.Exited);
        Assert.Equal(ground, parted.Other(crate));
        Assert.Equal(Vector3.Zero, parted.Normal);
        Assert.Empty(touches.Entered);
        Assert.False(_physics.IsTouching(crate, ground));
        Assert.Empty(_physics.CollisionsStaying);
    }

    /// <summary>
    /// How hard a collision hit counts the mass: a crate four times as heavy dropped as far is pushed
    /// back four times as hard, as fast as the light one.
    /// </summary>
    [Fact]
    public void AHeavierCrateHitsHarderAsFast()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong light = Crate(new Vector3(-2f, 2f, 0f));
        ulong heavy = Crate(new Vector3(2f, 2f, 0f), mass: 4f);

        Touches touches = Watch(90);
        Collision3D lightHit = Assert.Single(touches.Entered, hit => hit.Involves(light));
        Collision3D heavyHit = Assert.Single(touches.Entered, hit => hit.Involves(heavy));
        Assert.Equal(lightHit.RelativeVelocity.Length(), heavyHit.RelativeVelocity.Length(), 0.05f);
        Assert.Equal(heavyHit.Impulse.Length() / 4f, lightHit.Impulse.Length(), 0.2f);
    }

    /// <summary>
    /// A body of two colliders landing on both enters once and exits once; and a crate sliding along
    /// the ground is staying, as fast as it slides against it.
    /// </summary>
    [Fact]
    public void ABodyOfTwoCollidersEntersOnceAndASlidingCrateStaysAsFast()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong bar = Spawn(new Vector3(0f, 2f, 0f), (_rigidbody, new Rigidbody3D()));
        Under(bar, new Vector3(-1f, 0f, 0f), (_sphere, new SphereCollider3D { Radius = 0.25f }));
        Under(bar, new Vector3(1f, 0f, 0f), (_sphere, new SphereCollider3D { Radius = 0.25f }));
        ulong slider = Spawn(new Vector3(10f, 0.43f, 0f), (_rigidbody, new Rigidbody3D()), (_box, CrateBox with { Material = default }));
        Touches touches = Watch(120);
        Assert.Single(touches.Entered, hit => hit.Involves(bar));
        Assert.Single(_physics.CollisionsStaying, hit => hit.Involves(bar));

        Rigidbody3D pushed = Body(slider);
        pushed.LinearVelocity = new Vector3(3f, 0f, 0f);
        Write(slider, pushed);
        Run(1);
        Collision3D sliding = Assert.Single(_physics.CollisionsStaying, hit => hit.Involves(slider));
        Vector3 against = sliding.B == slider ? sliding.RelativeVelocity : -sliding.RelativeVelocity;
        Assert.InRange(against.X, 2.5f, 3.1f);
        Assert.Equal(ground, sliding.Other(slider));

        Transform lifted = _world.ReadTransform(bar)!.Value;
        lifted.TranslationY = 5f;
        _world.WriteTransform(bar, lifted);
        touches = Watch(10);
        Assert.Single(touches.Exited, hit => hit.Involves(bar));
    }

    /// <summary>
    /// A crate in a corner of one ground - a floor and a wall under it, two contacts that Jolt keeps
    /// apart as their normals differ - enters once and stays once; and a body of two balls in a
    /// trigger, one by its top and one by its side, goes in once and is inside once.
    /// </summary>
    [Fact]
    public void TwoContactsOfOnePairAreOneTouch()
    {
        ulong ground = Spawn(Vector3.Zero, (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(20f, 0.2f, 20f) }));
        Under(ground, new Vector3(1f, 1f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.2f, 2f, 4f) }));
        ulong crate = Spawn(new Vector3(0.55f, 0.45f, 0f), (_rigidbody, new Rigidbody3D { LinearVelocity = new Vector3(1f, 0f, 0f) }), (_box, CrateBox));
        ulong zone = Spawn(new Vector3(20f, 1f, 0f), (_box, new BoxCollider3D { Size = new Vector3(2f, 2f, 2f), IsTrigger = true }));
        ulong pair = Spawn(new Vector3(20f, 1f, 0f), (_rigidbody, new Rigidbody3D { GravityScale = 0f }));
        Under(pair, new Vector3(0f, 0.85f, 0f), (_sphere, new SphereCollider3D { Radius = 0.1f }));
        Under(pair, new Vector3(0.85f, 0f, 0f), (_sphere, new SphereCollider3D { Radius = 0.1f }));

        Touches touches = Watch(60);
        Assert.InRange(X(crate), 0.57f, 0.59f);
        Assert.Single(touches.Entered, hit => hit.Involves(crate));
        Assert.Single(_physics.CollisionsStaying, hit => hit.Involves(crate));
        Assert.Equal(ground, _physics.CollisionsStaying.Single(hit => hit.Involves(crate)).Other(crate));
        Assert.Single(touches.Into, trigger => trigger.Trigger == zone && trigger.Other == pair);
        Assert.Single(_physics.TriggersStaying, trigger => trigger.Trigger == zone && trigger.Other == pair);
    }

    /// <summary>
    /// Which layers meet changed while a crate rests awake on the ground, before it sleeps: it falls
    /// through at once; and a crate resting awake on a ball under it, on a layer of its own, falls onto
    /// its box as the ball's layer no longer meets the ground.
    /// </summary>
    [Fact]
    public void LayersChangedAsACrateRestsAwakeAreMetAtOnce()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 0.43f, 0f));
        _world.SetLayer(crate, 4);
        ulong perched = Crate(new Vector3(5f, 0.9f, 0f));
        ulong ball = Under(perched, new Vector3(0f, -0.55f, 0f), (_sphere, new SphereCollider3D { Radius = 0.2f }));
        _world.SetLayer(ball, 5);
        Run(20);
        Assert.InRange(Y(perched), 0.84f, 0.86f);
        Assert.True(_physics.Bodies.IsAwake(crate) && _physics.Bodies.IsAwake(perched), "resting, not yet asleep");
        _world.Settings<Physics3DSettings>().Collisions.Set(4, 0, meet: false);
        _world.Settings<Physics3DSettings>().Collisions.Set(5, 0, meet: false);
        Run(30);
        Assert.True(Y(crate) < 0f, $"fell through: {Y(crate)}");
        Assert.True(Y(perched) < 0.6f, $"onto its box: {Y(perched)}");
    }

    /// <summary>
    /// A kinematic body asleep with its own trigger in the ground - still, so nothing of it moves as it
    /// is woken - its trigger asked not to meet the ground: it comes out of it.
    /// </summary>
    [Fact]
    public void ASleepingBodysTriggerAskedNotToMeetTheGroundComesOut()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 0.43f, 0f), type: BodyType3D.Kinematic);
        ulong feeler = Under(crate, new Vector3(0f, -0.3f, 0f), (_sphere, new SphereCollider3D { Radius = 0.15f, IsTrigger = true }));
        Touches touches = Watch(240);
        Assert.Contains(touches.Into, trigger => trigger.Trigger == feeler && trigger.Other == ground);
        Assert.False(_physics.Bodies.IsAwake(crate));

        _physics.IgnoreCollision(feeler, ground);
        touches = Watch(5);
        Assert.Contains(touches.OutOf, trigger => trigger.Trigger == feeler && trigger.Other == ground);
    }

    /// <summary>A game stopped and played again makes its world afresh, a crate resting on the ground entering it again.</summary>
    [Fact]
    public void AWorldMadeAgainIsToldAfresh()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 1f, 0f));
        Assert.Single(Watch(120).Entered);
        _physics.IgnoreCollision(crate, ground);

        _schedule.Stop();
        Assert.False(_physics.GetIgnoreCollision(crate, ground));
        Touches touches = Watch(30);
        Assert.Equal(ground, Assert.Single(touches.Entered).Other(crate));
        Assert.InRange(Y(crate), 0.40f, 0.43f);
    }

    /// <summary>
    /// A body's colliders made again as it rests on the ground neither exit nor enter, the pair of
    /// bodies touching all along, and one made larger still names the collider it is.
    /// </summary>
    [Fact]
    public void ACollidersRemadeAsItTouchesNeitherExitsNorEnters()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 1f, 0f));
        Assert.Single(Watch(240).Entered);

        Put(crate, _box.Id, new BoxCollider3D { Size = new Vector3(0.8f, 0.64f, 0.8f) });
        Touches touches = Watch(60);
        Assert.Empty(touches.Entered);
        Assert.Empty(touches.Exited);
        Assert.Single(_physics.CollisionsStaying);
    }

    /// <summary>
    /// A crate falling through a trigger enters and exits it; a trigger on a falling body finds the
    /// ground it falls to, never its own body; a crate resting in a trigger falls asleep inside it and
    /// stays there; and a trigger of ground inside the ground finds nothing.
    /// </summary>
    [Fact]
    public void TriggersAreEnteredAndExitedByWhatGoesThroughThem()
    {
        ulong ground = Ground(new Vector3(0f, -3f, 0f), new Vector3(60f, 0.2f, 60f));
        ulong zone = Spawn(Vector3.Zero, (_box, new BoxCollider3D { Size = new Vector3(4f, 0.5f, 4f), IsTrigger = true }));
        ulong crate = Crate(new Vector3(0f, 2f, 0f));
        ulong probe = Spawn(new Vector3(8f, 0f, 0f), (_rigidbody, new Rigidbody3D()), (_sphere, new SphereCollider3D { Radius = 0.2f }));
        ulong feeler = Under(probe, new Vector3(0f, -0.4f, 0f), (_sphere, new SphereCollider3D { Radius = 0.3f, IsTrigger = true }));
        ulong rest = Spawn(new Vector3(-8f, -2.5f, 0f), (_box, new BoxCollider3D { Size = new Vector3(2f, 1f, 2f), IsTrigger = true }));
        ulong sleeper = Crate(new Vector3(-8f, -2.4f, 0f));
        ulong buried = Spawn(new Vector3(20f, -3f, 0f), (_box, new BoxCollider3D { Size = new Vector3(1f, 1f, 1f), IsTrigger = true }));
        ulong overlapping = Spawn(new Vector3(1f, 0f, 0f), (_box, new BoxCollider3D { Size = new Vector3(1f, 1f, 1f), IsTrigger = true }));
        ulong apart = Spawn(new Vector3(14f, 0f, 0f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.5f, 4f), IsTrigger = true }));
        _world.SetLayer(apart, 9);
        _world.Settings<Physics3DSettings>().Collisions.Set(9, 0, meet: false);
        Crate(new Vector3(14f, 2f, 0f));

        Touches touches = Watch(240);
        Trigger3D into = Assert.Single(touches.Into, trigger => trigger.Trigger == zone);
        Assert.Equal((crate, crate), (into.Other, into.OtherCollider));
        Assert.Single(touches.OutOf, trigger => trigger.Trigger == zone && trigger.Other == crate);

        Assert.Contains(touches.Into, trigger => trigger.Trigger == feeler && trigger.Other == ground);
        Assert.DoesNotContain(touches.Into, trigger => trigger.Trigger == feeler && trigger.Other == probe);

        Assert.Single(touches.Into, trigger => trigger.Trigger == rest && trigger.Other == sleeper);
        Assert.DoesNotContain(touches.OutOf, trigger => trigger.Trigger == rest);
        Assert.False(_physics.Bodies.IsAwake(sleeper), "asleep in the trigger");
        Assert.Contains(_physics.TriggersStaying, trigger => trigger.Trigger == rest && trigger.Other == sleeper);
        Assert.True(_physics.IsTouching(rest, sleeper));
        Assert.Contains(rest, _physics.TouchingOf(sleeper));
        Assert.Equal([sleeper], _physics.TouchingOf(rest));

        Assert.DoesNotContain(touches.Into, trigger => trigger.Trigger == buried);
        Assert.DoesNotContain(touches.Into, trigger => trigger.Other == overlapping || (trigger.Trigger == overlapping && trigger.Other == zone));
        Assert.DoesNotContain(touches.Into, trigger => trigger.Trigger == apart);
    }

    /// <summary>
    /// A trigger nothing went into for a while finds what comes later, never having slept; and a static
    /// body's trigger, which finds no ground, finds it once the body is made to move.
    /// </summary>
    [Fact]
    public void ATriggerFindsWhatComesLateAndAsItsBodyIsMadeToMove()
    {
        Ground(new Vector3(0f, -3f, 0f), new Vector3(60f, 0.2f, 60f));
        ulong zone = Spawn(Vector3.Zero, (_box, new BoxCollider3D { Size = new Vector3(4f, 0.5f, 4f), IsTrigger = true }));
        ulong shelf = Spawn(new Vector3(10f, -2.85f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(1f, 0.1f, 1f) }));
        ulong edge = Under(shelf, new Vector3(0f, -0.1f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 0.2f, 0.5f), IsTrigger = true }));
        Touches touches = Watch(180);
        Assert.Empty(touches.Into);

        ulong late = Crate(new Vector3(0f, 2f, 0f));
        Rigidbody3D moving = Body(shelf);
        moving.Type = BodyType3D.Dynamic;
        Write(shelf, moving);
        touches = Watch(120);
        Assert.Contains(touches.Into, trigger => trigger.Trigger == zone && trigger.Other == late);
        Assert.Contains(touches.Into, trigger => trigger.Trigger == edge && trigger.Other != shelf);
    }

    /// <summary>A crate asleep on the ground, taken away, exits it, and one asleep in a trigger comes out of it.</summary>
    [Fact]
    public void WhatSleepsTakenAwayExits()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong zone = Spawn(new Vector3(0f, 0.42f, 0f), (_box, new BoxCollider3D { Size = Vector3.One, IsTrigger = true }));
        ulong crate = Crate(new Vector3(0f, 0.43f, 0f));
        Watch(240);
        Assert.False(_physics.Bodies.IsAwake(crate));
        Assert.True(_physics.IsTouching(crate, ground) && _physics.IsTouching(zone, crate));

        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.Despawn(crate);
        _world.Apply(commands);
        Touches touches = Watch(3);
        Assert.Equal(ground, Assert.Single(touches.Exited).Other(crate));
        Assert.Equal((zone, crate), (Assert.Single(touches.OutOf).Trigger, touches.OutOf[0].Other));
        Assert.Empty(_physics.CollisionsStaying);
        Assert.Empty(_physics.TriggersStaying);

        // A trigger taken away, or a body with one under it, lets out what was in it; one grown onto a
        // crate resting by it finds it; and one asked not to meet what sleeps in it lets it out.
        ulong rest = Crate(new Vector3(5f, 0.43f, 0f));
        ulong pen = Spawn(new Vector3(5f, 0.42f, 0f), (_box, new BoxCollider3D { Size = Vector3.One, IsTrigger = true }));
        ulong stand = Spawn(new Vector3(-5f, 0.15f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(1f, 0.1f, 1f) }));
        ulong aura = Under(stand, new Vector3(0f, 0.5f, 0f), (_box, new BoxCollider3D { Size = Vector3.One, IsTrigger = true }));
        ulong perched = Crate(new Vector3(-5f, 0.53f, 0f));
        ulong reach = Spawn(new Vector3(9f, 0.42f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.2f, 0.2f, 0.2f), IsTrigger = true }));
        ulong beside = Crate(new Vector3(10f, 0.43f, 0f));
        ulong cellar = Spawn(new Vector3(-9f, 0.42f, 0f), (_box, new BoxCollider3D { Size = Vector3.One, IsTrigger = true }));
        ulong napper = Crate(new Vector3(-9f, 0.43f, 0f));
        touches = Watch(240);
        Assert.Contains(touches.Into, trigger => trigger.Trigger == pen && trigger.Other == rest);
        Assert.Contains(touches.Into, trigger => trigger.Trigger == aura && trigger.Other == perched);
        Assert.DoesNotContain(touches.Into, trigger => trigger.Trigger == reach);
        Assert.Contains(touches.Into, trigger => trigger.Trigger == cellar && trigger.Other == napper);
        Assert.False(_physics.Bodies.IsAwake(napper));

        commands = _world.CreateCommandBuffer();
        commands.Despawn(pen);
        commands.Despawn(aura);
        _world.Apply(commands);
        Put(reach, _box.Id, new BoxCollider3D { Size = new Vector3(2.4f, 0.5f, 1f), IsTrigger = true });
        _physics.IgnoreCollision(cellar, napper);
        touches = Watch(5);
        Assert.Contains(touches.OutOf, trigger => trigger.Trigger == pen && trigger.Other == rest);
        Assert.Contains(touches.OutOf, trigger => trigger.Trigger == aura && trigger.Other == perched);
        Assert.Contains(touches.Into, trigger => trigger.Trigger == reach && trigger.Other == beside);
        Assert.Contains(touches.OutOf, trigger => trigger.Trigger == cellar && trigger.Other == napper);
    }

    /// <summary>A box ten centimeters across is a box, not a ball: on a slope it holds, where a ball would roll away.</summary>
    [Fact]
    public void ASmallBoxIsABoxNotABall()
    {
        Quaternion tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 15f * (MathF.PI / 180f));
        ulong slope = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        Turn(slope, tilt);
        Vector3 up = Vector3.Transform(Vector3.UnitY, tilt);
        ulong pebble = Spawn(up * 0.151f, (_rigidbody, new Rigidbody3D()), (_box, new BoxCollider3D { Size = new Vector3(0.1f, 0.1f, 0.1f) }));
        Turn(pebble, tilt);
        Run(120);
        Assert.InRange(X(pebble), (up * 0.151f).X - 0.05f, (up * 0.151f).X + 0.05f);
    }

    /// <summary>
    /// A fixed system sees what touched in its own step, each landing once; a system of the frame sees
    /// every step's since the frame before, and nothing in a frame with no step.
    /// </summary>
    [Fact]
    public void AFixedSystemSeesItsStepAndAFrameEveryStepSinceTheFrameBefore()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        var dropped = new List<ulong>();
        for (int at = 0; at < 3; at++)
        {
            dropped.Add(Crate(new Vector3(at * 2f, 0.45f + (at * 0.05f), 0f)));
        }

        var stepped = new List<int>();
        var framed = new List<int>();
        _schedule.Fixed.Add("Watches the step", [_box.Read()], _ => stepped.Add(_physics.CollisionsEntered.Count));
        _schedule.Add("Watches the frame", [_world.Transform().Read()], _ => framed.Add(_physics.CollisionsEntered.Count));

        _schedule.Run(Step);
        for (int at = 0; at < 30; at++)
        {
            _schedule.RunFixed(Step);
            _world.RunBevyFrame();
        }

        Assert.Equal(30, stepped.Count);
        Assert.Equal(3, stepped.Sum());
        Assert.True(stepped.Count(count => count > 0) >= 2, "the crates landing in more than one step");
        Assert.Equal(3, _physics.CollisionsEntered.Count);
        Assert.Equal(dropped.Order(), _physics.CollisionsEntered.Select(touch => touch.Other(ground)).Order());

        _schedule.Run(Step);
        Assert.Equal(3, framed[^1]);
        _schedule.Run(Step);
        Assert.Equal(0, framed[^1]);
        Assert.Empty(_physics.CollisionsEntered);
    }

    /// <summary>
    /// Two entities asked not to meet pass through each other - a crate and the ground, a collider
    /// under a body and the ground, a crate and a trigger - one resting woken to fall through, queries
    /// finding both all the while; asked to meet again, they do.
    /// </summary>
    [Fact]
    public void TwoEntitiesThatDoNotMeetPassThrough()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong ghost = Crate(new Vector3(0f, 2f, 0f));
        ulong cart = Spawn(new Vector3(3f, 2f, 0f), (_rigidbody, new Rigidbody3D()));
        ulong wheel = Under(cart, Vector3.Zero, (_box, CrateBox));
        ulong zone = Spawn(new Vector3(6f, 1f, 0f), (_box, new BoxCollider3D { Size = new Vector3(2f, 0.5f, 2f), IsTrigger = true }));
        ulong unseen = Crate(new Vector3(6f, 2f, 0f));
        ulong sleeper = Crate(new Vector3(9f, 0.43f, 0f));
        _physics.IgnoreCollision(ghost, ground);
        _physics.IgnoreCollision(ground, wheel);
        _physics.IgnoreCollision(unseen, zone);
        Assert.True(_physics.GetIgnoreCollision(ground, ghost));
        Assert.False(_physics.GetIgnoreCollision(ground, unseen));

        Touches touches = Watch(90);
        Assert.True(Y(ghost) < -1f, "through the ground");
        Assert.True(Y(cart) < -1f, "its collider through the ground");
        Assert.DoesNotContain(touches.Into, trigger => trigger.Trigger == zone);
        Assert.DoesNotContain(touches.Entered, hit => hit.Involves(ghost) || hit.Involves(cart));
        Assert.InRange(Y(sleeper), 0.40f, 0.43f);

        // Asleep on the ground, asked not to meet it, the body or its collider: woken, it falls through.
        ulong wagon = Spawn(new Vector3(12f, 0.43f, 0f), (_rigidbody, new Rigidbody3D()));
        ulong runner = Under(wagon, Vector3.Zero, (_box, CrateBox));
        Watch(120);
        Assert.False(_physics.Bodies.IsAwake(sleeper));
        Assert.False(_physics.Bodies.IsAwake(wagon));
        _physics.IgnoreCollision(sleeper, ground);
        _physics.IgnoreCollision(runner, ground);
        Watch(60);
        Assert.True(Y(sleeper) < -1f, $"woken to fall through: {Y(sleeper)}");
        Assert.True(Y(wagon) < -1f, $"its collider woken to fall through: {Y(wagon)}");

        // Meeting again: lifted above the ground and stopped, the ghost lands on it.
        _physics.IgnoreCollision(ghost, ground, ignore: false);
        Assert.False(_physics.GetIgnoreCollision(ghost, ground));
        Transform lifted = _world.ReadTransform(ghost)!.Value;
        lifted.TranslationY = 2f;
        _world.WriteTransform(ghost, lifted);
        Rigidbody3D stopped = Body(ghost);
        stopped.LinearVelocity = Vector3.Zero;
        Write(ghost, stopped);
        Watch(120);
        Assert.InRange(Y(ghost), 0.40f, 0.43f);
        Assert.NotNull(_physics.Raycast(new Vector3(9f, 5f, 0f), -Vector3.UnitY));
    }

    /// <summary>
    /// A ray hits the nearest collider in its way within its distance and on its layers, where and with
    /// the normal of the surface it hit; a trigger as the settings say; every one in its way, the
    /// nearest first, each entity once; and what it starts inside of where the settings say.
    /// </summary>
    [Fact]
    public void ARayHitsWhatIsInItsWayOnItsLayers()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong wall = Ground(new Vector3(3f, 1f, 0f), new Vector3(0.2f, 2f, 2f));
        _world.SetLayer(wall, 8);
        ulong cloud = Spawn(new Vector3(-3f, 1f, 0f), (_box, new BoxCollider3D { Size = new Vector3(1f, 1f, 1f), IsTrigger = true }));
        ulong shelf = Ground(new Vector3(-3f, 3f, 0f), new Vector3(1f, 0.2f, 1f));
        ulong crate = Crate(new Vector3(6f, 0.42f, 0f));
        ulong ramp = Ground(new Vector3(12f, 0f, 10f), new Vector3(4f, 0.2f, 4f));
        Turn(ramp, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 6f));
        ulong post = Spawn(new Vector3(-6f, 2f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(0.2f, 0.2f, 0.2f) }));
        ulong lamp = Under(post, new Vector3(0f, 1f, 0f), (_sphere, new SphereCollider3D { Radius = 0.3f }));
        _world.SetLayer(lamp, 8);
        Assert.Null(_physics.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY));
        Run(1);

        // A body on two layers is asked of collider by collider: its lamp on 8, its post on Default.
        RaycastHit3D lit = _physics.Raycast(new Vector3(-6f, 5f, 0f), -Vector3.UnitY)!.Value;
        Assert.Equal((post, lamp), (lit.Entity, lit.Collider));
        RaycastHit3D below = _physics.Raycast(new Vector3(-6f, 5f, 0f), -Vector3.UnitY, layers: LayerMask.Of(0))!.Value;
        Assert.Equal((post, post), (below.Entity, below.Collider));
        RaycastHit3D[] pierced = _physics.RaycastAll(new Vector3(-6f, 5f, 0f), -Vector3.UnitY);
        Assert.Equal([post, ground], pierced.Select(hit => hit.Entity));
        Assert.Equal(lamp, pierced[0].Collider);

        RaycastHit3D down = _physics.Raycast(new Vector3(0f, 5f, 0f), new Vector3(0f, -3f, 0f))!.Value;
        Assert.Equal((ground, ground), (down.Entity, down.Collider));
        Near(new Vector3(0f, 0.1f, 0f), down.Point);
        Near(Vector3.UnitY, down.Normal);
        Assert.Equal(4.9f, down.Distance, 0.001f);
        Assert.Null(_physics.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY, 4f));

        // A slope's normal is the slope's, not back along the ray.
        RaycastHit3D sloped = _physics.Raycast(new Vector3(12f, 5f, 10f), -Vector3.UnitY)!.Value;
        Assert.Equal(ramp, sloped.Entity);
        Near(new Vector3(-0.5f, MathF.Sqrt(3f) / 2f, 0f), sloped.Normal);

        RaycastHit3D across = _physics.Raycast(new Vector3(0f, 1f, 0f), Vector3.UnitX)!.Value;
        Assert.Equal(wall, across.Entity);
        Near(-Vector3.UnitX, across.Normal);
        Assert.Equal(2.9f, across.Distance, 0.001f);
        Assert.Null(_physics.Raycast(new Vector3(0f, 1f, 0f), Vector3.UnitX, layers: LayerMask.Of(0)));

        Assert.Equal(cloud, _physics.Raycast(new Vector3(-3f, 2.5f, 0f), -Vector3.UnitY)!.Value.Entity);
        Assert.Equal([shelf, cloud, ground], _physics.RaycastAll(new Vector3(-3f, 5f, 0f), -Vector3.UnitY).Select(hit => hit.Entity));

        // From inside the crate: it, at no distance and back along the way; off, what is under it.
        RaycastHit3D inside = _physics.Raycast(new Vector3(6f, 0.42f, 0f), -Vector3.UnitY)!.Value;
        Assert.Equal((crate, 0f), (inside.Entity, inside.Distance));
        Near(Vector3.UnitY, inside.Normal);

        _world.Settings<Physics3DSettings>().QueriesHitTriggers = false;
        _world.Settings<Physics3DSettings>().QueriesStartInColliders = false;
        Run(1);
        Assert.Equal(ground, _physics.Raycast(new Vector3(-3f, 2.5f, 0f), -Vector3.UnitY)!.Value.Entity);
        Assert.Equal([shelf, ground], _physics.RaycastAll(new Vector3(-3f, 5f, 0f), -Vector3.UnitY).Select(hit => hit.Entity));
        RaycastHit3D under = _physics.Raycast(new Vector3(6f, 0.42f, 0f), -Vector3.UnitY)!.Value;
        Assert.Equal(ground, under.Entity);
        Assert.InRange(under.Distance, 0.31f, 0.33f);
    }

    /// <summary>
    /// A ball, a box and a capsule swept down at the ground stop touching it, as far as their shapes
    /// say: a capsule lying lower than one upright; and one that starts inside a crate stops at it at
    /// once, or passes it where the settings say.
    /// </summary>
    [Fact]
    public void SweptShapesStopWhereTheyMeetTheGround()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(6f, 0.42f, 0f));
        Run(1);

        RaycastHit3D ball = _physics.SphereCast(new Vector3(0f, 3f, 0f), 0.5f, -Vector3.UnitY)!.Value;
        Assert.Equal(ground, ball.Entity);
        Assert.Equal(2.4f, ball.Distance, 0.01f);
        Near(Vector3.UnitY, ball.Normal);
        Assert.Equal(0.1f, ball.Point.Y, 0.01f);

        Assert.Equal(2.4f, _physics.BoxCast(new Vector3(0f, 3f, 0f), Vector3.One, Quaternion.Identity, -Vector3.UnitY)!.Value.Distance, 0.01f);
        Quaternion corner = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f);
        Assert.Equal(3f - 0.1f - MathF.Sqrt(0.5f), _physics.BoxCast(new Vector3(0f, 3f, 0f), Vector3.One, corner, -Vector3.UnitY)!.Value.Distance, 0.01f);
        Assert.Equal(2.4f, _physics.CapsuleCast(new Vector3(0f, 3f, 0f), 0.25f, 1f, Quaternion.Identity, -Vector3.UnitY)!.Value.Distance, 0.01f);
        Quaternion lying = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        Assert.Equal(2.65f, _physics.CapsuleCast(new Vector3(0f, 3f, 0f), 0.25f, 1f, lying, -Vector3.UnitY)!.Value.Distance, 0.01f);
        Assert.Null(_physics.SphereCast(new Vector3(0f, 3f, 0f), 0.5f, -Vector3.UnitY, 2f));

        Assert.Equal((crate, 0f), (_physics.SphereCast(new Vector3(6f, 0.42f, 0f), 0.1f, -Vector3.UnitY)!.Value.Entity, 0f));
        _world.Settings<Physics3DSettings>().QueriesStartInColliders = false;
        Run(1);
        Assert.Equal(ground, _physics.SphereCast(new Vector3(6f, 0.42f, 0f), 0.1f, -Vector3.UnitY)!.Value.Entity);
    }

    /// <summary>
    /// An overlap finds each body once however many of its colliders it finds, on its layers, triggers
    /// as the settings say; a point inside a box finds it; and what is beyond it is not found.
    /// </summary>
    [Fact]
    public void OverlapsFindEachEntityOnce()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong cart = Spawn(new Vector3(0f, 1f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(1f, 0.2f, 1f) }));
        Under(cart, new Vector3(0.5f, 0f, 0f), (_sphere, new SphereCollider3D { Radius = 0.2f }));
        ulong cloud = Spawn(new Vector3(0f, 2f, 0f), (_box, new BoxCollider3D { Size = Vector3.One, IsTrigger = true }));
        ulong far = Ground(new Vector3(10f, 1f, 0f), Vector3.One);
        _world.SetLayer(far, 8);
        Run(1);

        Assert.Equal(new[] { ground, cart, cloud }.Order(), _physics.OverlapSphere(new Vector3(0f, 1f, 0f), 1.2f));
        Assert.Equal([cart], _physics.OverlapBox(new Vector3(0.25f, 1f, 0f), new Vector3(1f, 0.1f, 0.1f)));
        Assert.Equal([cart], _physics.OverlapCapsule(new Vector3(0f, 1f, 0f), 0.05f, 0.5f, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f)));
        Assert.Equal([cloud], _physics.OverlapPoint(new Vector3(0f, 2f, 0f)));
        Assert.Equal([far], _physics.OverlapSphere(new Vector3(10f, 1f, 0f), 3f, LayerMask.Of(8)));
        Assert.Empty(_physics.OverlapSphere(new Vector3(10f, 1f, 0f), 0.2f, LayerMask.Of(0)));

        _world.Settings<Physics3DSettings>().QueriesHitTriggers = false;
        Run(1);
        Assert.Empty(_physics.OverlapPoint(new Vector3(0f, 2f, 0f)));
    }

    /// <summary>More than the first room made for hits, overlaps and touches is all found: thirty boxes along a ray, in a sphere, and landing at once.</summary>
    [Fact]
    public void MoreThanIsFirstMadeRoomForIsAllFound()
    {
        Ground(Vector3.Zero, new Vector3(200f, 0.2f, 200f));
        var boxes = new List<ulong>();
        for (int at = 0; at < 30; at++)
        {
            boxes.Add(Ground(new Vector3(at, 5f, 0f), new Vector3(0.2f, 0.2f, 0.2f)));
        }

        var crates = new List<ulong>();
        for (int at = 0; at < 80; at++)
        {
            crates.Add(Crate(new Vector3((at % 10) * 1.5f, 1f, 10f + ((at / 10) * 1.5f))));
        }

        Touches touches = Watch(60);
        Assert.Equal(boxes, _physics.RaycastAll(new Vector3(-1f, 5f, 0f), Vector3.UnitX).Select(hit => hit.Entity));
        Assert.Equal(boxes.Order(), _physics.OverlapSphere(new Vector3(15f, 5f, 0f), 16f, LayerMask.Of(0)).Where(boxes.Contains));
        Assert.Equal(80, touches.Entered.Count);
        Assert.Equal(crates.Order(), touches.Entered.Select(hit => hit.A == hit.ColliderA && crates.Contains(hit.A) ? hit.A : hit.B).Order());
        Assert.Equal(80, _physics.CollisionsStaying.Count);
    }

    private Touches Watch(int steps)
    {
        var touches = new Touches([], [], [], []);
        for (int at = 0; at < steps; at++)
        {
            Run(1);
            touches.Entered.AddRange(_physics.CollisionsEntered);
            touches.Exited.AddRange(_physics.CollisionsExited);
            touches.Into.AddRange(_physics.TriggersEntered);
            touches.OutOf.AddRange(_physics.TriggersExited);
        }

        return touches;
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 0.001f, $"{actual}, not {expected}");

    /// <summary>What touched over some steps.</summary>
    private sealed record Touches(List<Collision3D> Entered, List<Collision3D> Exited, List<Trigger3D> Into, List<Trigger3D> OutOf);
}
