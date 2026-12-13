using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// What 2D games lean on: one-way platforms, for bodies and characters; pairs that do not meet; how
/// hard a collision hit; what is touching now; and a body's mass worked out from its colliders.
/// </summary>
public sealed partial class Physics2DTests
{
    /// <summary>A platform four meters wide and a fifth of one high, one-way as <paramref name="effector"/> says.</summary>
    private ulong Platform(Vector2 at, PlatformEffector2D effector)
    {
        ulong platform = Ground(at, new Vector2(4f, 0.2f));
        _world.AddComponent(platform, _platform.Id);
        Put(platform, _platform.Id, effector);
        return platform;
    }

    /// <summary>
    /// A crate falling onto a one-way platform lands on it; one thrown up through it from below passes
    /// through and lands on it from above; and one going in at its side passes through.
    /// </summary>
    [Fact]
    public void AOneWayPlatformIsMetFromAboveAlone()
    {
        Platform(new Vector2(0f, 2f), new PlatformEffector2D());
        Platform(new Vector2(10f, 2f), new PlatformEffector2D());
        ulong falling = Crate(new Vector2(-1f, 4f));
        ulong thrown = Crate(new Vector2(1f, 0.5f));
        Write(thrown, Body(thrown) with { LinearVelocity = new Vector2(0f, 9f) });
        ulong sideways = Crate(new Vector2(6f, 2f));
        Write(sideways, Body(sideways) with { GravityScale = 0f, LinearVelocity = new Vector2(4f, 0f) });

        float highest = 0f;
        for (int step = 0; step < 120; step++)
        {
            Run(1);
            highest = MathF.Max(highest, Y(thrown));
        }

        float onTop = 2.1f + 0.32f;
        Assert.Equal(onTop, Y(falling), 0.02f);
        Assert.True(highest > onTop + 0.5f, $"it went up through: {highest}");
        Assert.Equal(onTop, Y(thrown), 0.02f);
        Assert.True(X(sideways) > 12.5f, $"it went through the side: {X(sideways)}");
    }

    /// <summary>
    /// A crate thrown up into a one-way platform, its jump ending inside it, falls back down through it
    /// rather than being pushed up onto it; and a capsule platform, which Box2D's contacts put second,
    /// is met from above alone as well.
    /// </summary>
    [Fact]
    public void WhatEndsInsideAPlatformFallsBackAndACapsuleIsAPlatformToo()
    {
        Platform(new Vector2(0f, 2f), new PlatformEffector2D());
        ulong falling = Crate(new Vector2(0f, 0.5f));
        Write(falling, Body(falling) with { LinearVelocity = new Vector2(0f, MathF.Sqrt(2f * 9.81f * 1.6f)) });

        ulong rounded = Spawn(new Vector2(10f, 2f), (_capsule, new CapsuleCollider2D { Size = new Vector2(4f, 0.2f), Direction = CapsuleDirection2D.Horizontal }));
        _world.AddComponent(rounded, _platform.Id);
        Put(rounded, _platform.Id, new PlatformEffector2D());
        ulong onto = Crate(new Vector2(10f, 4f));
        ulong through = Crate(new Vector2(11f, 0.5f));
        Write(through, Body(through) with { LinearVelocity = new Vector2(0f, 9f) });

        Run(120);
        Assert.True(Y(falling) < 0f, $"it fell back down through: {Y(falling)}");
        Assert.Equal(2.1f + 0.32f, Y(onto), 0.02f);
        Assert.Equal(2.1f + 0.32f, Y(through), 0.02f);
    }

    /// <summary>
    /// A platform turned upside down by its Rotational Offset is met from below alone; one not one-way
    /// is met from both; and its effector taken off, it is met from both too.
    /// </summary>
    [Fact]
    public void APlatformsWayIsTurnedOrTakenAway()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        Platform(new Vector2(0f, 2f), new PlatformEffector2D { RotationalOffset = 180f });
        Platform(new Vector2(10f, 2f), new PlatformEffector2D { UseOneWay = false });
        ulong taken = Platform(new Vector2(20f, 2f), new PlatformEffector2D());

        ulong underTurned = Crate(new Vector2(0f, 0.5f));
        ulong overTurned = Crate(new Vector2(1f, 3.5f));
        ulong underTwoWay = Crate(new Vector2(10f, 0.5f));
        ulong underTaken = Crate(new Vector2(20f, 0.5f));
        Run(1);
        _world.RemoveComponent(taken, _platform.Id);
        foreach (ulong up in new[] { underTurned, underTwoWay, underTaken })
        {
            Write(up, Body(up) with { LinearVelocity = new Vector2(0f, 3f) });
        }

        Write(overTurned, Body(overTurned) with { LinearVelocity = new Vector2(0f, -3f) });

        // How high each going up got, stopped under its platform or not; with nothing pulling them,
        // what stopped drifts off after.
        var highest = new Dictionary<ulong, float>();
        for (int step = 0; step < 60; step++)
        {
            Run(1);
            foreach (ulong up in new[] { underTurned, underTwoWay, underTaken })
            {
                highest[up] = MathF.Max(highest.GetValueOrDefault(up), Y(up));
            }
        }

        float under = 1.9f - 0.32f;
        Assert.Equal(under, highest[underTurned], 0.02f);
        Assert.True(Y(overTurned) < 1f, $"it went down through: {Y(overTurned)}");
        Assert.Equal(under, highest[underTwoWay], 0.02f);
        Assert.Equal(under, highest[underTaken], 0.02f);
    }

    /// <summary>
    /// A platform's up turned a quarter turn anticlockwise - by its offset, or by its entity's turn - is
    /// met from its left alone: a crate going right into it stops, one going left passes through.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlatformTurnedAQuarterIsMetFromItsLeft(bool byItsEntity)
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong wall = Platform(new Vector2(0f, 0f), new PlatformEffector2D { RotationalOffset = byItsEntity ? 0f : 90f });
        if (byItsEntity)
        {
            Turn(wall, 90f);
        }

        // A quarter turn round, the platform four meters high and a fifth of one across.
        Scale(wall, byItsEntity ? 1f : 0.05f, byItsEntity ? 1f : 20f);
        ulong fromLeft = Crate(new Vector2(-2f, 0f));
        ulong fromRight = Crate(new Vector2(2f, 0.8f));
        Write(fromLeft, Body(fromLeft) with { LinearVelocity = new Vector2(3f, 0f) });
        Write(fromRight, Body(fromRight) with { LinearVelocity = new Vector2(-3f, 0f) });

        float rightmost = -2f;
        for (int step = 0; step < 60; step++)
        {
            Run(1);
            rightmost = MathF.Max(rightmost, X(fromLeft));
        }

        Assert.Equal(-0.1f - 0.32f, rightmost, 0.02f);
        Assert.Equal(2f - 3f, X(fromRight), 0.02f);
    }

    /// <summary>
    /// A ball spinning as it lands is going across the ground where it touches, which its collision's
    /// relative velocity says, B's against A's.
    /// </summary>
    [Fact]
    public void ASpinningBallsCollisionSaysItsSpin()
    {
        ulong ground = Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong ball = Spawn(new Vector2(0f, 0.65f), (_rigidbody, new Rigidbody2D { GravityScale = 1f, AngularVelocity = 360f }), (_circle, new CircleCollider2D { Radius = 0.5f }));

        Collision2D? hit = null;
        for (int step = 0; step < 30 && hit is null; step++)
        {
            Run(1);
            foreach (Collision2D touch in _physics.CollisionsEntered)
            {
                hit = touch.Involves(ball) ? touch : hit;
            }
        }

        // Turning anticlockwise at a turn a second, its bottom goes right at 2 pi x 0.5: 3.14 m/s.
        Collision2D landing = Assert.NotNull(hit);
        float across = MathF.PI * 2f * 0.5f * MathF.Exp(-0.05f * 0.1f);
        Assert.Equal(landing.B == ball ? across : -across, landing.RelativeVelocity.X, 0.1f);
        Assert.True(landing.Involves(ground));
    }

    /// <summary>
    /// A character jumps up through a one-way platform and lands on it, walks off its side without
    /// catching, and drops down through it while the two do not meet.
    /// </summary>
    [Fact]
    public void ACharacterJumpsUpThroughAPlatformAndDropsDownThroughIt()
    {
        Ground(Vector2.Zero, new Vector2(40f, 0.2f));
        ulong platform = Platform(new Vector2(0f, 1.5f), new PlatformEffector2D());
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        ulong open = Character(new Vector2(10f, StandingOn(0.1f)));
        Run(5);

        // Through it as high as in the open: never held up at its bottom for a step.
        Jump(hero, 7f);
        Jump(open, 7f);
        float highest = 0f;
        float openHighest = 0f;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            highest = MathF.Max(highest, Y(hero));
            openHighest = MathF.Max(openHighest, Y(open));
        }

        // No lower, as nothing held it back; a hair higher at most, the platform's top met as its feet leave it.
        Assert.InRange(highest, openHighest - 0.01f, openHighest + 0.03f);
        Assert.Equal(StandingOn(1.6f), Y(hero), 0.02f);
        Assert.True(Controller(hero).IsGrounded);
        Assert.Equal(platform, Controller(hero).Ground.Entity);

        _physics.IgnoreCollision(hero, platform);
        Assert.True(_physics.GetIgnoreCollision(platform, hero));
        Run(60);
        Assert.Equal(StandingOn(0.1f), Y(hero), 0.02f);

        _physics.IgnoreCollision(hero, platform, false);
        Assert.False(_physics.GetIgnoreCollision(hero, platform));
        Jump(hero, 7f);
        Run(90);
        Assert.Equal(StandingOn(1.6f), Y(hero), 0.02f);
    }

    /// <summary>
    /// A character standing with a one-way platform a few millimeters over its head jumps up through it
    /// as high as one in the open: its first slide is not stopped there, which would end its step's move.
    /// </summary>
    [Fact]
    public void ACharacterJumpsThroughAPlatformJustOverItsHead()
    {
        Ground(Vector2.Zero, new Vector2(40f, 0.2f));
        float head = StandingOn(0.1f) + 0.5f;
        Platform(new Vector2(0f, head + 0.005f + 0.1f), new PlatformEffector2D());
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        ulong open = Character(new Vector2(10f, StandingOn(0.1f)));
        Run(5);

        Jump(hero, 7f);
        Jump(open, 7f);
        float highest = 0f;
        float openHighest = 0f;
        for (int step = 0; step < 30; step++)
        {
            Run(1);
            highest = MathF.Max(highest, Y(hero));
            openHighest = MathF.Max(openHighest, Y(open));
        }

        // No lower, as nothing held it back; a hair higher at most, the platform's top met as its feet leave it.
        Assert.InRange(highest, openHighest - 0.01f, openHighest + 0.03f);
    }

    /// <summary>
    /// A character walking into a low one-way platform's side passes through it, neither stopped nor
    /// stepped up onto it, and stays on the ground.
    /// </summary>
    [Fact]
    public void ACharacterWalksThroughAPlatformsSide()
    {
        Ground(Vector2.Zero, new Vector2(30f, 0.2f));
        Platform(new Vector2(0f, 0.6f), new PlatformEffector2D());
        ulong hero = Character(new Vector2(-4f, StandingOn(0.1f)));
        Run(5);

        Walking(hero, 4f, 120);
        Assert.True(X(hero) > 3f, $"it walked through: {X(hero)}");
        Assert.Equal(StandingOn(0.1f), Y(hero), 0.02f);
        Assert.True(Controller(hero).IsGrounded);
    }

    /// <summary>
    /// Two bodies that do not meet pass through each other, a body and a collider of the other's alike,
    /// told of no touch and going into no trigger; met again, they touch.
    /// </summary>
    [Fact]
    public void TwoEntitiesThatDoNotMeetPassThrough()
    {
        ulong ground = Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong ghost = Crate(new Vector2(-2f, 1f));
        ulong held = Crate(new Vector2(2f, 1f));
        ulong trigger = Spawn(new Vector2(-2f, -1.5f), (_box, new BoxCollider2D { Size = new Vector2(1f, 1f), IsTrigger = true }));
        _physics.IgnoreCollision(ghost, ground);
        _physics.IgnoreCollision(trigger, ghost);

        Touches touches = Watch(60);
        Assert.True(Y(ghost) < -2.5f, $"it fell through: {Y(ghost)}");
        Assert.InRange(Y(held), 0.41f, 0.43f);
        Assert.DoesNotContain(touches.Entered, touch => touch.Involves(ghost));
        Assert.DoesNotContain(touches.Into, into => into.Involves(ghost));
        Assert.Contains(touches.Entered, touch => touch.Involves(held));
    }

    /// <summary>
    /// A crate kept from meeting three grounds falls through each of them, made last so that its
    /// number is the lower in each pair; and one whose box is on a child of it, kept from a collider
    /// under a static body - a capsule, which Box2D's contacts put second - falls through it, where one
    /// that is not lands.
    /// </summary>
    [Fact]
    public void ManyPairsAndACollidersPairDoNotMeet()
    {
        ulong[] grounds = [Ground(new Vector2(0f, 3f), new Vector2(4f, 0.2f)), Ground(new Vector2(0f, 1.5f), new Vector2(4f, 0.2f)), Ground(new Vector2(0f, 0f), new Vector2(4f, 0.2f))];
        ulong ghost = Crate(new Vector2(0f, 5f));
        foreach (ulong ground in grounds)
        {
            _physics.IgnoreCollision(ghost, ground);
        }

        ulong shelf = Spawn(new Vector2(10f, 2f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Static }));
        ulong board = Under(shelf, Vector2.Zero, (_capsule, new CapsuleCollider2D { Size = new Vector2(4f, 0.2f), Direction = CapsuleDirection2D.Horizontal }));
        // A crate whose box is on a child of its own: the pair is its body and the board alone.
        ulong passing = Spawn(new Vector2(9.5f, 4f), (_rigidbody, new Rigidbody2D { GravityScale = 1f }));
        Under(passing, Vector2.Zero, (_box, CrateBox));
        ulong landing = Crate(new Vector2(10.5f, 4f));
        _physics.IgnoreCollision(passing, board);

        Run(120);
        Assert.True(Y(ghost) < -2f, $"it fell through all three: {Y(ghost)}");
        Assert.True(Y(passing) < 1f, $"it fell through the board: {Y(passing)}");
        Assert.Equal(2.1f + 0.32f, Y(landing), 0.02f);
    }

    /// <summary>
    /// A crate dropped a meter and a quarter hits the ground at the speed gravity gave it, which its
    /// collision says; a crate resting on the ground is in the list of what is touching every step, and
    /// one in a trigger in that of what is inside; and each is among what the other touches.
    /// </summary>
    [Fact]
    public void ACollisionSaysHowHardItHitAndWhatTouchesIsListed()
    {
        ulong ground = Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong dropped = Crate(new Vector2(0f, 0.1f + 0.32f + 1.25f));
        ulong trigger = Spawn(new Vector2(5f, 0.6f), (_box, new BoxCollider2D { Size = new Vector2(2f, 1f), IsTrigger = true }));
        ulong resting = Crate(new Vector2(5f, 0.42f));

        Collision2D? hit = null;
        for (int step = 0; step < 60 && hit is null; step++)
        {
            Run(1);
            foreach (Collision2D touch in _physics.CollisionsEntered)
            {
                hit = touch.Involves(dropped) ? touch : hit;
            }
        }

        // From 1.25 m under 9.81: 4.95 m/s; the dropped crate against the ground, or the ground against it.
        Collision2D landing = Assert.NotNull(hit);
        Assert.Equal(4.95f, landing.RelativeVelocity.Length(), 0.2f);
        Assert.Equal(landing.A == ground ? -1f : 1f, MathF.Sign(landing.RelativeVelocity.Y));

        Run(30);
        Collision2D stays = Assert.Single(_physics.CollisionsStaying, touch => touch.Involves(dropped));
        Assert.True(stays.Involves(ground));
        Near(Vector2.UnitY, stays.NormalToward(dropped));
        Assert.True(stays.RelativeVelocity.Length() < 0.01f, $"it rests: {stays.RelativeVelocity}");
        Assert.Contains(_physics.CollisionsStaying, touch => touch.Involves(resting));
        Trigger2D inside = Assert.Single(_physics.TriggersStaying);
        Assert.Equal((trigger, resting, resting), (inside.Trigger, inside.Other, inside.OtherCollider));
        Assert.Contains(dropped, _physics.TouchingOf(ground));
        Assert.Contains(ground, _physics.TouchingOf(dropped));
        Assert.Contains(resting, _physics.TouchingOf(trigger));
        Assert.Contains(trigger, _physics.TouchingOf(resting));
        Assert.Same(_physics.CollisionsStaying, _physics.CollisionsStaying);

        // A crate on the resting one, made last: each pair once, though each crate has its own.
        ulong stacked = Crate(new Vector2(5f, 1.1f));
        Run(30);
        IReadOnlyList<Collision2D> staying = _physics.CollisionsStaying;
        Assert.Equal(staying.Count, staying.Select(touch => (Math.Min(touch.A, touch.B), Math.Max(touch.A, touch.B))).Distinct().Count());
        Assert.Contains(staying, touch => touch.Involves(stacked) && touch.Involves(resting));

        // Taken away, it is in the list no more; and a crate the trigger is kept from meeting is not inside it.
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.Despawn(dropped);
        _world.Apply(commands);
        _physics.IgnoreCollision(trigger, stacked);
        Run(1);
        Assert.DoesNotContain(_physics.CollisionsStaying, touch => touch.Involves(dropped));
        Assert.DoesNotContain(_physics.TriggersStaying, inside => inside.Involves(stacked));
    }

    /// <summary>
    /// A body that uses auto mass weighs what its colliders' areas times their densities make it, which
    /// its Rigidbody 2D says; one that does not weighs its Mass, whatever its colliders' densities.
    /// </summary>
    [Fact]
    public void AutoMassIsTheCollidersAreasTimesTheirDensities()
    {
        ulong auto = Spawn(new Vector2(0f, 3f), (_rigidbody, new Rigidbody2D { UseAutoMass = true, GravityScale = 1f }), (_box, CrateBox with { Density = 2f }));
        ulong set = Spawn(new Vector2(5f, 3f), (_rigidbody, new Rigidbody2D { Mass = 3f, GravityScale = 1f }), (_box, CrateBox with { Density = 2f }));
        Run(2);

        Assert.Equal(0.64f * 0.64f * 2f, Body(auto).Mass, 0.001f);
        Assert.Equal(0.64f * 0.64f * 2f, Box2D.GetMass(_physics.Bodies.BodyIdOf(auto)!.Value), 0.001f);
        Assert.Equal(3f, Body(set).Mass);
        Assert.Equal(3f, Box2D.GetMass(_physics.Bodies.BodyIdOf(set)!.Value), 0.001f);

        Put(auto, _box.Id, CrateBox with { Density = 4f });
        Run(1);
        Assert.Equal(0.64f * 0.64f * 4f, Body(auto).Mass, 0.001f);

        // Its Mass set, then its colliders asked: what they make it, not what it was set.
        Write(set, Body(set) with { UseAutoMass = true });
        Run(1);
        Assert.Equal(0.64f * 0.64f * 2f, Body(set).Mass, 0.001f);
    }
}
