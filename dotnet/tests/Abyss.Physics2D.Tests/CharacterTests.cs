using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// A Character Controller 2D: a capsule half a meter wide and a meter tall, its middle 0.6 up when it
/// stands on ground whose top is 0.1, moved by its velocity along what it meets.
/// </summary>
public sealed partial class Physics2DTests
{
    /// <summary>Where a character's middle is, standing on ground whose top is at <paramref name="top"/>: half its height up, a slop into it.</summary>
    private static float StandingOn(float top) => top + 0.5f - 0.005f;

    /// <summary>A character falls onto the ground, stands on it - the ground named, level - and stays where it stands.</summary>
    [Fact]
    public void ACharacterFallsOntoTheGroundAndStands()
    {
        ulong ground = Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong hero = Character(new Vector2(0f, 3f));

        Run(120);

        Assert.Equal(StandingOn(0.1f), Y(hero), 0.01f);
        CharacterController2D stood = Controller(hero);
        Assert.True(stood.IsGrounded);
        Assert.Equal(ground, stood.Ground.Entity);
        Near(Vector2.UnitY, stood.GroundNormal);
        Assert.False(stood.OnWall);
        Assert.False(stood.OnCeiling);
        Assert.Equal(0f, Body(hero).LinearVelocity.Y);

        float y = Y(hero);
        Run(60);
        Assert.Equal(y, Y(hero), 0.0005f);
        Assert.Equal(0f, X(hero), 0.0005f);
    }

    /// <summary>
    /// A character code puts in the air off the ground falls from the first step after: what it stands on is found again
    /// where it is put, not kept from where it was.
    /// </summary>
    [Fact]
    public void ACharacterPutInTheAirFallsAtOnce()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        Run(5);
        Assert.True(Controller(hero).IsGrounded);

        Transform put = _world.ReadTransform(hero)!.Value;
        put.TranslationY = 3f;
        _world.WriteTransform(hero, put);
        Run(1);

        Assert.Equal(-9.81f * Step, Body(hero).LinearVelocity.Y, 0.001f);
        Assert.False(Controller(hero).IsGrounded);
    }

    /// <summary>A character walks at the speed it is given and stops at a wall, touching it, its speed into it gone.</summary>
    [Fact]
    public void ACharacterWalksAndStopsAtAWall()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        Ground(new Vector2(3f, 1f), new Vector2(0.2f, 2f));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        Run(5);
        Walk(hero, 2f);

        Run(30);
        Assert.Equal(1f, X(hero), 0.08f);

        Run(90);
        Assert.Equal(2.9f - 0.25f, X(hero), 0.02f);
        CharacterController2D stood = Controller(hero);
        Assert.True(stood.OnWall);
        Assert.True(stood.IsGrounded);
        Assert.Equal(0f, Body(hero).LinearVelocity.X);
    }

    /// <summary>
    /// A character given an upward velocity leaves the ground, rises as high as gravity lets it, is not
    /// grounded until it lands again; and under a ceiling it stops there, touching it.
    /// </summary>
    [Fact]
    public void ACharacterJumpsAndLandsAndMeetsACeiling()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        Run(5);
        Jump(hero, 5f);

        float highest = 0f;
        bool landed = false;
        for (int step = 0; step < 120 && !landed; step++)
        {
            Run(1);
            highest = MathF.Max(highest, Y(hero));
            landed = step > 5 && Controller(hero).IsGrounded;
            if (step == 0)
            {
                Assert.False(Controller(hero).IsGrounded);
            }
        }

        // Five meters a second against 9.81: about 1.27 up; and landed, its speed down gone at once.
        Assert.True(landed);
        Assert.InRange(highest - StandingOn(0.1f), 1.15f, 1.35f);
        Assert.Equal(0f, Body(hero).LinearVelocity.Y);

        // A fall ends where it ends, maybe a hair above the ground: the next step puts it down.
        Run(2);
        Assert.Equal(StandingOn(0.1f), Y(hero), 0.002f);

        Ground(new Vector2(0f, 1.6f), new Vector2(4f, 0.2f));
        Jump(hero, 5f);
        bool met = false;
        for (int step = 0; step < 30 && !met; step++)
        {
            Run(1);
            met = Controller(hero).OnCeiling;
        }

        Assert.True(met);
        Assert.InRange(Y(hero), 1.5f - 0.5f - 0.02f, 1.5f - 0.5f + 0.01f);
        Assert.True(Body(hero).LinearVelocity.Y <= 0.0001f, "its speed up stopped");
    }

    /// <summary>
    /// A character walks up a slope of 30 degrees, on it all the way, its ground's normal the slope's;
    /// and is stopped at the foot of one of 60, steeper than its Slope Limit, which is a wall to it.
    /// </summary>
    [Fact]
    public void ACharacterWalksUpASlopeNoSteeperThanItsLimit()
    {
        Ground(new Vector2(-5f, -0.1f), new Vector2(10f, 0.2f));
        Ramp(Vector2.Zero, 30f, 4f);
        ulong hero = Character(new Vector2(-1f, StandingOn(0f)));
        Run(5);
        Walk(hero, 2f);

        Run(60);
        float onIt = X(hero);
        Assert.True(onIt > 0.2f, $"on the slope: {onIt}");

        // Slower across it than along the level, as only its speed along the slope is left of the
        // move: 2 x cos^2 30 degrees, 1.5 m/s; its velocity what it was given.
        Run(30);
        Assert.Equal(0.75f, X(hero) - onIt, 0.05f);
        Assert.Equal(new Vector2(2f, 0f), Body(hero).LinearVelocity);

        Run(30);
        Assert.True(X(hero) > 1.5f, $"up the slope: {X(hero)}");
        Assert.True(Y(hero) > StandingOn(0f) + 1f, $"and up: {Y(hero)}");
        CharacterController2D stood = Controller(hero);
        Assert.True(stood.IsGrounded);
        Near(new Vector2(-MathF.Sin(MathF.PI / 6f), MathF.Cos(MathF.PI / 6f)), stood.GroundNormal, 0.01f);

        Ground(new Vector2(25f, -0.1f), new Vector2(10f, 0.2f));
        Ramp(new Vector2(30f, 0f), 60f, 4f);
        ulong climber = Character(new Vector2(29f, StandingOn(0f)));
        Run(5);
        Walk(climber, 2f);

        Run(90);
        Assert.InRange(X(climber), 29f, 30.05f);
        Assert.Equal(StandingOn(0f), Y(climber), 0.05f);
        Assert.True(Controller(climber).OnWall);
    }

    /// <summary>
    /// A character jumping as it walks into a wall that leans back a little, or over it, far steeper
    /// than it stands on, goes as high as its jump takes it, no higher and no lower: the wall holds it
    /// out level, as it does one walking into it, and is never a slope it is pressed up or down.
    /// </summary>
    [Theory]
    [InlineData(-5f)]
    [InlineData(5f)]
    public void ACharacterJumpingIntoASteepWallGoesAsHighAsItsJump(float lean)
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong wall = Ground(new Vector2(1.5f, 3f), new Vector2(0.2f, 6f));
        Turn(wall, lean);
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        Run(5);

        Walking(hero, 4f, 30);
        Assert.True(Controller(hero).OnWall);
        Assert.True(Controller(hero).IsGrounded);
        Assert.Equal(0f, Body(hero).LinearVelocity.X);
        float stood = Y(hero);
        Jump(hero, 7f);

        float highest = stood;
        for (int step = 0; step < 120; step++)
        {
            Walk(hero, 4f);
            Run(1);
            highest = MathF.Max(highest, Y(hero));
        }

        // Seven meters a second against 9.81: 2.5 m up, as on open ground, and back down the wall,
        // its speed into it gone again.
        Assert.InRange(highest - stood, 2.3f, 2.6f);
        Assert.True(Controller(hero).IsGrounded, "back on the ground");
        Assert.Equal(stood, Y(hero), 0.002f);
        Assert.Equal(0f, Body(hero).LinearVelocity.X);
    }

    /// <summary>
    /// A character falling onto a slope too steep to stand on slides down it to the level ground at its
    /// foot, and stands only there.
    /// </summary>
    [Fact]
    public void ACharacterSlidesDownASlopeTooSteepToStandOn()
    {
        Ground(new Vector2(25f, -0.1f), new Vector2(10f, 0.2f));
        Ramp(new Vector2(30f, 0f), 60f, 4f);
        ulong hero = Character(new Vector2(31f, 3.5f));

        for (int step = 0; step < 150; step++)
        {
            Run(1);
            CharacterController2D stood = Controller(hero);
            if (stood.IsGrounded)
            {
                Near(Vector2.UnitY, stood.GroundNormal);
            }
        }

        Assert.True(X(hero) < 30.05f, $"down at the slope's foot: {X(hero)}");
        Assert.Equal(StandingOn(0f), Y(hero), 0.05f);
        Assert.True(Controller(hero).IsGrounded);
    }

    /// <summary>A character walks down a slope kept to it at every step, as Snap To Ground keeps it, where it would fall off it otherwise.</summary>
    [Fact]
    public void ACharacterWalkingDownASlopeKeepsToIt()
    {
        Ground(new Vector2(9f, 2.209f), new Vector2(10f, 0.2f));
        Ramp(Vector2.Zero, 30f, 4f);
        Ground(new Vector2(-5f, -0.1f), new Vector2(10f, 0.2f));
        ulong hero = Character(new Vector2(4.5f, StandingOn(2.309f)));
        Run(10);
        Assert.True(Controller(hero).IsGrounded);
        Walk(hero, -2f);

        for (int step = 0; step < 150; step++)
        {
            Run(1);
            Assert.True(Controller(hero).IsGrounded, $"off the ground at step {step}, at ({X(hero)}, {Y(hero)})");
        }

        Assert.True(X(hero) < 0f, $"down the slope: {X(hero)}");
    }

    /// <summary>A character walks up onto a ledge no higher than its Step Offset, and is stopped by one higher.</summary>
    [Fact]
    public void ACharacterStepsUpALedgeNoHigherThanItsStepOffset()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        Ground(new Vector2(6f, 0.175f), new Vector2(8f, 0.15f));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        Run(5);

        // Its speed what it was given the whole way, never sent up by the ledge's edge, and standing
        // the whole way: no hop.
        for (int step = 0; step < 90; step++)
        {
            Walk(hero, 2f);
            Run(1);
            Assert.Equal(new Vector2(2f, 0f), Body(hero).LinearVelocity);
            Assert.True(Controller(hero).IsGrounded, $"off the ground at step {step}, at ({X(hero)}, {Y(hero)})");
            Assert.True(Y(hero) <= StandingOn(0.25f) + 0.005f, $"up over the ledge at step {step}: {Y(hero)}");
        }

        Assert.True(X(hero) > 2.5f, $"onto the ledge: {X(hero)}");
        Assert.Equal(StandingOn(0.25f), Y(hero), 0.02f);
        Assert.True(Controller(hero).IsGrounded);

        Ground(new Vector2(30f, 0f), new Vector2(20f, 0.2f));
        Ground(new Vector2(36f, 0.25f), new Vector2(8f, 0.3f));
        ulong stopped = Character(new Vector2(30f, StandingOn(0.1f)));
        Run(5);

        Walking(stopped, 2f, 90);
        Assert.Equal(32f - 0.25f, X(stopped), 0.02f);
        Assert.Equal(StandingOn(0.1f), Y(stopped), 0.02f);

        // A step lower than its round foot's middle is still a step: a character of a Step Offset of
        // 0.1 is stopped by the 0.15 ledge the other walked onto.
        Ground(new Vector2(60f, 0f), new Vector2(20f, 0.2f));
        Ground(new Vector2(66f, 0.175f), new Vector2(8f, 0.15f));
        ulong careful = Character(new Vector2(60f, StandingOn(0.1f)));
        Put(careful, _character.Id, new CharacterController2D { StepOffset = 0.1f });
        Run(5);

        Walking(careful, 2f, 90);
        Assert.True(X(careful) < 62f - 0.1f, $"stopped at the ledge: {X(careful)}");
        Assert.Equal(StandingOn(0.1f), Y(careful), 0.02f);
    }

    /// <summary>
    /// A character walking into a crate of its own mass pushes it along; into one fifty times as heavy,
    /// it barely moves it, and stays behind it.
    /// </summary>
    [Fact]
    public void ACharacterPushesACrateAsTheirMassesSay()
    {
        Ground(Vector2.Zero, new Vector2(60f, 0.2f));
        ulong light = Crate(new Vector2(1f, 0.42f), mass: 1f);
        ulong heavy = Crate(new Vector2(21f, 0.42f), mass: 50f);
        ulong stacked = Spawn(new Vector2(41f, 0.42f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, AngularDamping = 0.05f }));
        Under(stacked, new Vector2(0f, -0.16f), (_box, new BoxCollider2D { Size = new Vector2(0.64f, 0.32f) }));
        Under(stacked, new Vector2(0f, 0.16f), (_box, new BoxCollider2D { Size = new Vector2(0.64f, 0.32f) }));
        ulong pusher = Character(new Vector2(0f, StandingOn(0.1f)));
        ulong shover = Character(new Vector2(20f, StandingOn(0.1f)));
        ulong stacker = Character(new Vector2(40f, StandingOn(0.1f)));
        Run(10);

        // The first push of each crate of its mass: half the closing speed, as the two masses say, and
        // once for the crate of two boxes, both met - less what friction takes in the step.
        float lightFirst = 0f;
        float stackedFirst = 0f;
        for (int step = 0; step < 120; step++)
        {
            Walk(pusher, 2f);
            Walk(shover, 2f);
            Walk(stacker, 2f);
            Run(1);
            lightFirst = lightFirst == 0f && Body(light).LinearVelocity.X > 0.05f ? Body(light).LinearVelocity.X : lightFirst;
            stackedFirst = stackedFirst == 0f && Body(stacked).LinearVelocity.X > 0.05f ? Body(stacked).LinearVelocity.X : stackedFirst;
        }

        Assert.InRange(lightFirst, 0.75f, 1.15f);
        Assert.InRange(stackedFirst, 0.75f, 1.15f);

        Assert.True(X(light) > 2.5f, $"pushed along: {X(light)}");
        Assert.True(X(heavy) < 21.2f, $"barely moved: {X(heavy)}");
        Assert.True(X(shover) < X(heavy) - 0.32f - 0.25f + 0.02f, "behind it");
        Assert.True(X(pusher) < X(light) - 0.32f - 0.25f + 0.02f, "behind it");

        // A crate of two boxes, both met, is pushed once, as far as one box of its mass.
        Assert.Equal(X(light) - 1f, X(stacked) - 41f, 0.25f * (X(light) - 1f));
    }

    /// <summary>
    /// A character on a platform moving across is carried with it, standing on it; jumping off, it keeps
    /// the platform's speed. On an elevator going up, then down, it stays standing on it.
    /// </summary>
    [Fact]
    public void ACharacterRidesWhatItStandsOn()
    {
        ulong platform = Spawn(
            new Vector2(0f, 1f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Kinematic, LinearVelocity = new Vector2(1f, 0f) }),
            (_box, new BoxCollider2D { Size = new Vector2(3f, 0.2f) }));
        ulong hero = Character(new Vector2(0f, StandingOn(1.1f)));
        Run(10);
        float from = X(hero);

        Run(60);
        Assert.Equal(1f, X(hero) - from, 0.05f);
        Assert.True(Controller(hero).IsGrounded);
        Assert.Equal(platform, Controller(hero).Ground.Entity);
        Assert.Equal(StandingOn(1.1f), Y(hero), 0.02f);

        Jump(hero, 3f);
        Run(10);
        Assert.False(Controller(hero).IsGrounded);
        Assert.Equal(1f, Body(hero).LinearVelocity.X, 0.01f);

        ulong elevator = Spawn(
            new Vector2(20f, 1f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Kinematic, LinearVelocity = new Vector2(0f, 1f) }),
            (_box, new BoxCollider2D { Size = new Vector2(3f, 0.2f) }));
        ulong rider = Character(new Vector2(20f, StandingOn(1.1f)));
        Run(60);
        Assert.True(Controller(rider).IsGrounded);
        Assert.Equal(StandingOn(_world.ReadTransform(elevator)!.Value.TranslationY + 0.1f), Y(rider), 0.03f);

        Rigidbody2D down = Body(elevator);
        down.LinearVelocity = new Vector2(0f, -1f);
        Write(elevator, down);
        for (int step = 0; step < 60; step++)
        {
            Run(1);
            Assert.True(Controller(rider).IsGrounded, $"left the elevator at step {step}");
        }

        Assert.Equal(StandingOn(_world.ReadTransform(elevator)!.Value.TranslationY + 0.1f), Y(rider), 0.03f);
    }

    /// <summary>
    /// What a character stands on bears its weight: a raft of its own mass that nothing else pulls is
    /// pushed down by it as it stands there, about as gravity would pull the two.
    /// </summary>
    [Fact]
    public void WhatACharacterStandsOnBearsItsWeight()
    {
        ulong raft = Spawn(
            new Vector2(0f, 0f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 0f, FreezeRotation = true }),
            (_box, new BoxCollider2D { Size = new Vector2(2f, 0.2f) }));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        Run(5);
        Assert.True(Controller(hero).IsGrounded);
        Assert.Equal(raft, Controller(hero).Ground.Entity);
        float from = _world.ReadTransform(raft)!.Value.TranslationY;

        Run(30);

        // Half a second more of its weight on a raft of its mass, the two going down together at half
        // of 9.81 and already at 0.41 m/s from the five steps before: near 0.82 m.
        float sank = from - _world.ReadTransform(raft)!.Value.TranslationY;
        Assert.InRange(sank, 0.75f, 0.9f);
        Assert.True(Controller(hero).IsGrounded, "riding it down");
    }

    /// <summary>A character whose Rigidbody 2D says Dynamic is moved as a Kinematic one all the same: it stands, and nothing it meets turns or shoves it.</summary>
    [Fact]
    public void ACharacterIsKinematicWhateverItsBodySays()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong hero = Character(new Vector2(0f, 1f));
        Rigidbody2D dynamic = Body(hero);
        dynamic.Type = BodyType2D.Dynamic;
        dynamic.FreezeRotation = false;
        Write(hero, dynamic);
        Crate(new Vector2(0.2f, 3f), mass: 20f);

        Run(120);

        Assert.Equal(StandingOn(0.1f), Y(hero), 0.01f);
        Assert.Equal(0f, X(hero), 0.0005f);
        Assert.Equal(0f, Angle(hero), 0.001f);
        Assert.True(Controller(hero).IsGrounded);
    }

    /// <summary>A character whose capsule is no longer than it is wide, a circle, stands and walks as a capsule does.</summary>
    [Fact]
    public void ARoundCharacterStandsAndWalks()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong ball = Character(new Vector2(0f, 2f));
        Put(ball, _capsule.Id, new CapsuleCollider2D { Size = new Vector2(0.5f, 0.5f) });

        Run(90);
        Assert.Equal(0.1f + 0.25f - 0.005f, Y(ball), 0.01f);
        Assert.True(Controller(ball).IsGrounded);

        Walking(ball, 2f, 30);
        Assert.Equal(1f, X(ball), 0.08f);
    }

    /// <summary>Up is against gravity, whichever way it pulls: pulled to the left, a character stands on a wall there.</summary>
    [Fact]
    public void ACharacterStandsAgainstGravityWhereverItPulls()
    {
        _world.Settings<Physics2DSettings>().Gravity = new Vector2(-9.81f, 0f);
        ulong wall = Ground(new Vector2(-2f, 0f), new Vector2(0.2f, 20f));
        ulong hero = Character(new Vector2(0f, 0f));

        Run(90);

        Assert.Equal(-1.9f + 0.25f - 0.005f, X(hero), 0.01f);
        CharacterController2D stood = Controller(hero);
        Assert.True(stood.IsGrounded);
        Assert.Equal(wall, stood.Ground.Entity);
        Near(Vector2.UnitX, stood.GroundNormal);
    }

    /// <summary>A trigger finds a character walking through it, and a ray finds it, by its own entity.</summary>
    [Fact]
    public void TriggersAndRaysFindACharacter()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong zone = Spawn(new Vector2(2f, 1f), (_box, new BoxCollider2D { Size = new Vector2(0.5f, 2f), IsTrigger = true }));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        Run(5);
        Walk(hero, 2f);

        Touches walked = Watch(90);

        Assert.Contains(new Trigger2D(zone, hero, hero), walked.Into);
        Assert.True(X(hero) > 2.5f, "a trigger stops nothing");
        RaycastHit2D down = _physics.Raycast(new Vector2(X(hero), 5f), -Vector2.UnitY)!.Value;
        Assert.Equal((hero, hero), (down.Entity, down.Collider));
    }

    /// <summary>A crate dropped on a character lands on its head rather than through it, and the character still stands where it was.</summary>
    [Fact]
    public void WhatFallsOnACharacterLandsOnIt()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        ulong crate = Crate(new Vector2(0f, 3f));

        var fell = new Touches([], [], [], []);
        float rising = 0f;
        for (int step = 0; step < 60; step++)
        {
            Touches one = Watch(1);
            fell.Entered.AddRange(one.Entered);
            rising = MathF.Max(rising, Body(crate).LinearVelocity.Y);
        }

        // Stopped by its head as by any Kinematic body's, not knocked back up by its pushing.
        Assert.True(rising < 0.5f, $"knocked up at {rising} m/s");
        Collision2D landed = Assert.Single(fell.Entered, touch => touch.Involves(crate));
        Assert.Equal(hero, landed.Other(crate));
        Assert.Equal(Vector2.UnitY, landed.NormalToward(crate));
        Assert.Equal(StandingOn(0.1f), Y(hero), 0.01f);
        Assert.True(Controller(hero).IsGrounded);
        Assert.True(Controller(hero).OnCeiling, "the crate over it");
    }

    /// <summary>
    /// A crate sliding into a character that stands still stops against it, as against any Kinematic
    /// body: the character pushes only what it goes into, and knocks nothing back.
    /// </summary>
    [Fact]
    public void ACharacterKnocksBackNothingThatComesAtIt()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        ulong crate = Crate(new Vector2(1.2f, 0.42f));
        Run(5);
        Rigidbody2D thrown = Body(crate);
        thrown.LinearVelocity = new Vector2(-3f, 0f);
        Write(crate, thrown);

        float back = 0f;
        for (int step = 0; step < 60; step++)
        {
            Run(1);
            back = MathF.Max(back, Body(crate).LinearVelocity.X);
        }

        Assert.True(back < 0.3f, $"knocked back at {back} m/s");
        Assert.True(X(crate) > 0.25f + 0.32f - 0.02f, "and not through it");

        // Not moved by it but by the slop its body's smaller shape leaves it in the crate.
        Assert.Equal(0f, X(hero), 0.006f);
    }

    /// <summary>
    /// A character standing where level ground meets a slope, on both, stands on the more level: its
    /// ground's normal straight up, whichever of the two was made first.
    /// </summary>
    [Fact]
    public void ACharacterOnTwoGroundsStandsOnTheMoreLevel()
    {
        ulong level = Ground(new Vector2(-5f, -0.1f), new Vector2(10f, 0.2f));
        Ramp(Vector2.Zero, 30f, 4f);
        ulong first = Character(new Vector2(-0.06f, StandingOn(0f)));
        Ramp(new Vector2(20f, 0f), 30f, 4f);
        ulong after = Ground(new Vector2(15f, -0.1f), new Vector2(10f, 0.2f));
        ulong second = Character(new Vector2(19.94f, StandingOn(0f)));

        Run(30);

        foreach ((ulong hero, ulong ground) in new[] { (first, level), (second, after) })
        {
            CharacterController2D stood = Controller(hero);
            Assert.True(stood.IsGrounded);
            Assert.Equal(ground, stood.Ground.Entity);
            Near(Vector2.UnitY, stood.GroundNormal);
        }
    }

    /// <summary>
    /// A character whose game pulls it down itself, its Gravity Scale 0, keeps no speed into the ground
    /// it stands on, however long it is pulled.
    /// </summary>
    [Fact]
    public void ACharacterStandingKeepsNoSpeedIntoTheGround()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong hero = Character(new Vector2(0f, 1f), gravityScale: 0f);
        for (int step = 0; step < 120; step++)
        {
            Rigidbody2D pulled = Body(hero);
            pulled.LinearVelocity -= new Vector2(0f, 9.81f / 60f);
            Write(hero, pulled);
            Run(1);
        }

        Assert.True(Controller(hero).IsGrounded);
        Assert.Equal(StandingOn(0.1f), Y(hero), 0.01f);
        Assert.Equal(0f, Body(hero).LinearVelocity.Y);
    }

    /// <summary>A character walking off a moving platform keeps the platform's speed with its own as it falls.</summary>
    [Fact]
    public void ACharacterWalkingOffAPlatformKeepsItsSpeed()
    {
        Spawn(
            new Vector2(0f, 1f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Kinematic, LinearVelocity = new Vector2(1f, 0f) }),
            (_box, new BoxCollider2D { Size = new Vector2(3f, 0.2f) }));
        ulong hero = Character(new Vector2(0f, StandingOn(1.1f)));
        Run(10);
        Walk(hero, -2f);

        bool off = false;
        for (int step = 0; step < 180 && !off; step++)
        {
            Run(1);
            off = !Controller(hero).IsGrounded;
        }

        Assert.True(off, "it never left the platform");
        Assert.Equal(-1f, Body(hero).LinearVelocity.X, 0.01f);
    }

    /// <summary>A character of no gravity, as a game seen from above has, slides along a wall it is moved into slantwise.</summary>
    [Fact]
    public void ACharacterSeenFromAboveSlidesAlongAWall()
    {
        Ground(new Vector2(2f, 0f), new Vector2(0.2f, 20f));
        ulong hero = Character(new Vector2(0f, 0f), gravityScale: 0f);
        Rigidbody2D slant = Body(hero);
        slant.LinearVelocity = new Vector2(2f, 2f);
        Write(hero, slant);

        Run(60);

        Assert.Equal(1.9f - 0.25f, X(hero), 0.02f);
        Assert.True(Y(hero) > 1.5f, $"along the wall: {Y(hero)}");
        Assert.Equal(new Vector2(0f, 2f), Body(hero).LinearVelocity);
        Assert.False(Controller(hero).IsGrounded);
    }

    /// <summary>A character's own colliders, under it or on it, never stop it: a sword ahead of it goes where it goes.</summary>
    [Fact]
    public void ACharactersOwnCollidersNeverStopIt()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        ulong hero = Character(new Vector2(0f, StandingOn(0.1f)));
        Under(hero, new Vector2(0.6f, 0f), (_box, new BoxCollider2D { Size = new Vector2(0.6f, 0.1f) }));
        Run(5);
        Walk(hero, 2f);

        Run(60);

        Assert.Equal(2f, X(hero), 0.08f);
    }

    /// <summary>A character on a layer that does not meet the ground's falls through it.</summary>
    [Fact]
    public void ACharacterMeetsWhatItsLayerMeets()
    {
        Ground(Vector2.Zero, new Vector2(20f, 0.2f));
        _world.Settings<Physics2DSettings>().Collisions.Set(8, 0, meet: false);
        ulong ghost = Character(new Vector2(0f, 2f));
        _world.SetLayer(ghost, 8);

        Run(90);

        Assert.True(Y(ghost) < -1f, $"through the ground: {Y(ghost)}");
        Assert.False(Controller(ghost).IsGrounded);
    }

    /// <summary>
    /// A Character Controller 2D put on in the editor brings a Kinematic Rigidbody 2D that never turns
    /// and a Capsule Collider 2D fitted to what the entity draws; on an entity with a Rigidbody 2D of its
    /// own, that is kept as it is.
    /// </summary>
    [Fact]
    public void ACharacterAddedInTheEditorBringsItsBodyAndCapsule()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        Physics2DSettings.Register(world);
        PhysicsMaterial2D.Register(world);
        ComponentType<Rigidbody2D> rigidbody = Rigidbody2D.Register(world);
        BoxCollider2D.Register(world);
        CircleCollider2D.Register(world);
        ComponentType<CapsuleCollider2D> capsule = CapsuleCollider2D.Register(world);
        PolygonCollider2D.Register(world);
        EdgeCollider2D.Register(world);
        TilemapCollider2D.Register(world);
        ComponentType<CharacterController2D> character = CharacterController2D.Register(world);
        using var editing = new Schedule(world);
        editing.AddPlugin(new Colliders2DFitting());
        editing.AddPlugin(new Characters2DEditing());

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 2);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        batch.GetSpan<Transform>(0)[1] = Transform.Identity;
        (ulong drawn, ulong bodied) = (batch.Entities[0], batch.Entities[1]);
        world.Apply(commands);
        MeshId mesh = world.CreateMesh(new MeshData
        {
            Positions = [-0.3f, 0f, 0f, 0.3f, 0f, 0f, 0.3f, 1.2f, 0f, -0.3f, 1.2f, 0f],
            Indices = [0, 1, 2, 0, 2, 3],
        });
        commands = world.CreateCommandBuffer();
        commands.SetMesh(drawn, mesh, world.CreateMaterial(MaterialSpec.Default));
        world.Apply(commands);
        world.AddComponent(bodied, rigidbody.Id);
        world.RunBevyFrame();

        world.AddComponent(drawn, character.Id);
        world.FillAddedInEditor(drawn, character.Id);
        world.AddComponent(bodied, character.Id);
        world.FillAddedInEditor(bodied, character.Id);

        Rigidbody2D made = Read<Rigidbody2D>(world, drawn, rigidbody.Id);
        Assert.Equal((BodyType2D.Kinematic, true), (made.Type, made.FreezeRotation));
        CapsuleCollider2D fitted = Read<CapsuleCollider2D>(world, drawn, capsule.Id);
        Near(new Vector2(0.6f, 1.2f), fitted.Size);
        Near(new Vector2(0f, 0.6f), fitted.Offset);
        Assert.Equal(CapsuleDirection2D.Vertical, fitted.Direction);

        Assert.Equal(BodyType2D.Dynamic, Read<Rigidbody2D>(world, bodied, rigidbody.Id).Type);
        Assert.Contains(capsule.Id, world.ComponentsOf(bodied));
    }

    // ---------------------------------------------------------------------------------------------

    private ulong Character(Vector2 at, float gravityScale = 1f, float mass = 1f)
    {
        ulong entity = Placed(at, _rigidbody.Id, _capsule.Id, _character.Id);
        Put(entity, _rigidbody.Id, new Rigidbody2D { Type = BodyType2D.Kinematic, Mass = mass, GravityScale = gravityScale, FreezeRotation = true });
        Put(entity, _capsule.Id, new CapsuleCollider2D());
        Put(entity, _character.Id, new CharacterController2D());
        return entity;
    }

    /// <summary>A slope rising <paramref name="degrees"/> to the right from <paramref name="foot"/>, <paramref name="length"/> across.</summary>
    private ulong Ramp(Vector2 foot, float degrees, float length)
    {
        float height = length * MathF.Tan(degrees * (MathF.PI / 180f));
        return Spawn(foot, (_polygon, new PolygonCollider2D { Points = [Vector2.Zero, new(length, 0f), new(length, height)] }));
    }

    private CharacterController2D Controller(ulong entity) => Read<CharacterController2D>(_world, entity, _character.Id);

    private static T Read<T>(World world, ulong entity, ComponentId component)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, component, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }

    private void Walk(ulong entity, float speed)
    {
        Rigidbody2D body = Body(entity);
        body.LinearVelocity = new Vector2(speed, body.LinearVelocity.Y);
        Write(entity, body);
    }

    /// <summary>Steps of the game with a character walked at <paramref name="speed"/> in each, as a game walks one.</summary>
    private void Walking(ulong entity, float speed, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            Walk(entity, speed);
            Run(1);
        }
    }

    private void Jump(ulong entity, float speed)
    {
        Rigidbody2D body = Body(entity);
        body.LinearVelocity = new Vector2(body.LinearVelocity.X, speed);
        Write(entity, body);
    }

    private float X(ulong entity) => _world.ReadTransform(entity)!.Value.TranslationX;

    private float Y(ulong entity) => _world.ReadTransform(entity)!.Value.TranslationY;
}
