using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// Character Controller 3D: a character falling onto the ground and standing on it; walking as its
/// velocity says; stopped by a wall and saying so; standing on a slope it may climb and sliding down
/// one it may not; up a step no higher than it steps and not up one higher; jumping and landing, and
/// falling back from a ledge it does not clear; carried by a platform; pushing a crate as hard as it may; found by rays and triggers as a body;
/// put where code puts it; and brought in the editor with its body and its capsule.
/// </summary>
public sealed partial class Physics3DTests
{
    /// <summary>A capsule a person's size: 0.4 round, 1.8 end to end, its middle 0.9 over its feet.</summary>
    private static readonly CapsuleCollider3D Person = new() { Radius = 0.4f, Height = 1.8f };

    /// <summary>How high a person's middle stands over ground whose top is at nothing: half its height, and Jolt's two centimeters of padding.</summary>
    private const float Standing = 0.92f;

    /// <summary>A character falls onto the ground and stands on it, its middle half its height over it, grounded on it, the ground's normal up.</summary>
    [Fact]
    public void ACharacterFallsOntoTheGroundAndStandsOnIt()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong person = Character(new Vector3(0f, 3f, 0f));

        Run(120);

        Assert.InRange(Y(person), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
        CharacterController3D stood = Controller(person);
        Assert.True(stood.IsGrounded);
        Assert.Equal(ground, stood.Ground.Entity);
        Assert.True(stood.GroundNormal.Y > 0.99f, $"{stood.GroundNormal}");
        Assert.False(stood.OnWall || stood.OnCeiling);
        Assert.InRange(Body(person).LinearVelocity.Length(), 0f, 0.01f);
    }

    /// <summary>
    /// A character standing on the ground put in the air, by its Transform or by Physics 3D, falls from the
    /// step it is put there in: it stands on what is there, not on what it stood on before.
    /// </summary>
    [Fact]
    public void ACharacterPutInTheAirFallsAtOnce()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(5);
        Assert.True(Controller(person).IsGrounded);

        Transform put = _world.ReadTransform(person)!.Value;
        put.TranslationY = 3f;
        _world.WriteTransform(person, put);
        Run(1);
        Assert.Equal(-9.81f * Step, Body(person).LinearVelocity.Y, 0.001f);
        Assert.False(Controller(person).IsGrounded);

        Run(120);
        Assert.True(Controller(person).IsGrounded);
        _physics.MovePosition(person, new Vector3(0f, 3f, 0f));
        Run(1);
        Assert.Equal(-9.81f * Step, Body(person).LinearVelocity.Y, 0.001f);
        Assert.False(Controller(person).IsGrounded);
    }

    /// <summary>
    /// A character moved again, as a player's game runs its steps again, pushes nothing and weighs on nothing, as the
    /// world met it as each step was first taken: a light crate it walks into stays where it is, and so does one it
    /// stands on.
    /// </summary>
    [Fact]
    public void ACharacterMovedAgainPushesNothingAndWeighsOnNothing()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong pushed = Crate(new Vector3(1.5f, 0.42f, 0f));
        ulong under = Crate(new Vector3(0f, 0.42f, 5f));
        ulong walker = Character(new Vector3(0f, 0.1f + Standing, 0f));
        ulong heavy = Character(new Vector3(0f, 0.74f + Standing, 5f));
        Run(60);
        Assert.Equal(under, Controller(heavy).Ground.Entity);
        float underY = Y(under);

        // Two meters into the crate, as a second of steps run again; then still.
        for (int step = 0; step < 60; step++)
        {
            Again(walker, new Vector3(2f, 0f, 0f));
            Again(heavy, Vector3.Zero);
        }

        Assert.True(X(walker) > 0.7f, $"walked up to the crate: {X(walker)}");
        Write(walker, Body(walker) with { LinearVelocity = Vector3.Zero });
        Run(30);
        Assert.InRange(X(pushed), 1.499f, 1.501f);
        Assert.InRange(Y(under), underY - 0.005f, underY + 0.005f);
        Assert.Equal(under, Controller(heavy).Ground.Entity);
    }

    /// <summary>A character walks as its velocity says, which it keeps; a wall stops it, its speed into it taken, and says it is on a wall.</summary>
    [Fact]
    public void ACharacterWalksAsItsVelocitySaysAndAWallStopsIt()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(4f, 2f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 4f, 10f) }));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(1f, 0f, 0f) });

        Run(60);
        Assert.InRange(X(person), 0.95f, 1.05f);
        Assert.Equal(new Vector3(1f, 0f, 0f), Body(person).LinearVelocity, new Vector3Within(0.001f));

        Write(person, Body(person) with { LinearVelocity = new Vector3(3f, 0f, 0f) });
        Run(120);
        Assert.InRange(X(person), 3.75f - 0.4f - 0.05f, 3.75f - 0.4f);
        Assert.True(Controller(person).OnWall);
        Assert.True(Controller(person).IsGrounded);
        Assert.InRange(Body(person).LinearVelocity.X, -0.01f, 0.01f);

        // Jumping against it, it stands on nothing: the wall holds it up not.
        Write(person, Body(person) with { LinearVelocity = new Vector3(3f, 5f, 0f) });
        Run(10);
        Assert.Equal((false, 0UL), (Controller(person).IsGrounded, Controller(person).Ground.Entity));

        // Pressed into it as it falls, as code walking it on does each step: down to the ground, not
        // held over it by the ground a little under its feet.
        for (int step = 0; step < 90; step++)
        {
            Write(person, Body(person) with { LinearVelocity = Body(person).LinearVelocity with { X = 3f } });
            Run(1);
        }

        Assert.True(Controller(person).IsGrounded);
        Assert.InRange(Y(person), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
    }

    /// <summary>
    /// Root motion taken for a character - its animators', which a Character Controller 3D takes -
    /// moves it through its character over the step as a velocity would: across the ground, and into a
    /// wall no further than the wall, which it then says it is on; the travel no speed it keeps. Its
    /// turning turns it about the up axis.
    /// </summary>
    [Fact]
    public void ACharacterMovesByTheRootMotionTakenForIt()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(4f, 2f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 4f, 10f) }));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        float x = X(person);

        _physics.Bodies.Rooted(person, new RootMotionStep(new Vector3(0.25f, 0f, 0f), 0f));
        _physics.Bodies.Rooted(person, new RootMotionStep(new Vector3(0.25f, 0f, 0f), 0f));
        Run(1);
        Assert.InRange(X(person) - x, 0.45f, 0.55f);
        Assert.InRange(Body(person).LinearVelocity.X, -0.01f, 0.01f);
        Run(10);
        Assert.InRange(X(person) - x, 0.45f, 0.55f);

        for (int step = 0; step < 30; step++)
        {
            _physics.Bodies.Rooted(person, new RootMotionStep(new Vector3(0.5f, 0f, 0f), 0f));
            Run(1);
        }

        Assert.InRange(X(person), 3.75f - 0.4f - 0.05f, 3.75f - 0.4f);
        Assert.True(Controller(person).OnWall);
        Assert.True(Controller(person).IsGrounded);

        _physics.Bodies.Rooted(person, new RootMotionStep(Vector3.Zero, MathF.PI / 2f));
        Run(1);
        Quaternion quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        Assert.True(MathF.Abs(Quaternion.Dot(Rotation(person), quarter)) > 0.999f, $"{Rotation(person)}");
        Assert.Equal(RootMotionStep.None, _world.TakeRootMotion(person));
    }

    /// <summary>A character stands still on a slope no steeper than its Slope Limit, and slides down one steeper, which it does not stand on.</summary>
    [Fact]
    public void ACharacterStandsOnASlopeItMayClimbAndSlidesDownOneSteeper()
    {
        ulong gentle = Ground(new Vector3(-20f, 0f, 0f), new Vector3(10f, 0.2f, 10f));
        Turn(gentle, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 20f * MathF.PI / 180f));
        ulong steep = Ground(new Vector3(20f, 0f, 0f), new Vector3(10f, 0.2f, 10f));
        Turn(steep, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 60f * MathF.PI / 180f));
        ulong standing = Character(new Vector3(-20f, 2.5f, 0f));
        ulong sliding = Character(new Vector3(20f, 4f, 0f));

        Run(60);
        float stood = X(standing);
        float slid = Y(sliding);
        Run(60);

        Assert.True(Controller(standing).IsGrounded);
        Assert.InRange(X(standing) - stood, -0.01f, 0.01f);
        Assert.False(Controller(sliding).IsGrounded);
        Assert.True(Y(sliding) < slid - 0.5f, $"down the steep slope: from {slid} to {Y(sliding)}");
    }

    /// <summary>A character walks up a step no higher than its Step Offset and stands on it; one higher stops it.</summary>
    [Fact]
    public void ACharacterWalksUpAStepNoHigherThanItsStepOffset()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(3f, 0.1f + 0.125f, 0f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.25f, 4f) }));
        Spawn(new Vector3(3f, 0.1f + 0.3f, 10f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.6f, 4f) }));
        ulong low = Character(new Vector3(0f, 0.1f + Standing, 0f));
        ulong high = Character(new Vector3(0f, 0.1f + Standing, 10f));
        Run(10);
        Write(low, Body(low) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Write(high, Body(high) with { LinearVelocity = new Vector3(2f, 0f, 0f) });

        bool walled = false;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            walled |= Controller(low).OnWall;
        }

        Assert.False(walled, "a step's edge it steps onto is no wall");
        Assert.InRange(Y(low), 0.35f + Standing - 0.04f, 0.35f + Standing + 0.04f);
        Assert.True(Controller(low).IsGrounded);
        Assert.True(X(high) < 1f - 0.4f + 0.01f, $"stopped by the high step: {X(high)}");
        Assert.InRange(Y(high), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
    }

    /// <summary>A character jumps off the ground, rises as high as its speed up says, and lands again.</summary>
    [Fact]
    public void ACharacterJumpsAndLands()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(0f, 5f, 0f) });

        float highest = 0f;
        for (int step = 0; step < 40; step++)
        {
            Run(1);
            highest = MathF.Max(highest, Y(person));
        }

        // 5 meters a second up rises 1.27 meters.
        Assert.InRange(highest - (0.1f + Standing), 1.15f, 1.35f);
        Run(80);
        Assert.True(Controller(person).IsGrounded);
        Assert.InRange(Y(person), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
    }

    /// <summary>
    /// A character jumping at a ledge it does not clear, its top within the character's Step Offset over
    /// the top of the jump, rises no higher than it jumps and falls back in front of it: it walks up a
    /// step only from the ground, and in the air the ledge's edge is a wall, which neither lifts it onto
    /// the ledge in a step nor turns its speed into the edge into speed up.
    /// </summary>
    [Fact]
    public void ACharacterJumpingAtALedgeItDoesNotClearFallsBack()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));

        // 1.45 high, 0.18 over the top of a jump at 5 meters a second; its face 2 meters ahead, which a
        // character going 4 meters a second meets still rising, its feet some 0.23 under the top.
        Spawn(new Vector3(3f, 0.1f + 0.725f, 0f), (_box, new BoxCollider3D { Size = new Vector3(2f, 1.45f, 4f) }));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(4f, 5f, 0f) });

        float highest = 0f;
        for (int step = 0; step < 90; step++)
        {
            Rigidbody3D body = Body(person);
            Write(person, body with { LinearVelocity = body.LinearVelocity with { X = 4f } });
            Run(1);
            highest = MathF.Max(highest, Y(person));
        }

        Assert.InRange(highest - (0.1f + Standing), 1.15f, 1.35f);
        Assert.True(Controller(person).IsGrounded);
        Assert.InRange(Y(person), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
        Assert.True(X(person) < 2f - 0.4f + 0.01f, $"stopped by the ledge's face: {X(person)}");
    }

    /// <summary>A character on a platform that moves is carried with it, its own velocity none.</summary>
    [Fact]
    public void ACharacterIsCarriedByAPlatform()
    {
        ulong platform = Spawn(Vector3.Zero, (_box, new BoxCollider3D { Size = new Vector3(6f, 0.2f, 6f) }), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Kinematic }));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(platform, Body(platform) with { LinearVelocity = new Vector3(1f, 0f, 0f) });

        Run(60);

        Assert.InRange(X(person), 0.9f, 1.1f);
        Assert.Equal(platform, Controller(person).Ground.Entity);
        Assert.InRange(Body(person).LinearVelocity.Length(), 0f, 0.05f);
    }

    /// <summary>A character pushes a crate in its way as hard as its Max Strength lets it; one of no strength pushes nothing.</summary>
    [Fact]
    public void ACharacterPushesACrateAsHardAsItMay()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong pushed = Crate(new Vector3(1.5f, 0.42f, 0f), mass: 10f);
        ulong held = Crate(new Vector3(1.5f, 0.42f, 10f), mass: 10f);
        ulong strong = Character(new Vector3(0f, 0.1f + Standing, 0f));
        ulong weak = Character(new Vector3(0f, 0.1f + Standing, 10f), new CharacterController3D { MaxStrength = 0f });
        Run(10);
        Write(strong, Body(strong) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Write(weak, Body(weak) with { LinearVelocity = new Vector3(2f, 0f, 0f) });

        Run(120);

        Assert.True(X(pushed) > 2.5f, $"pushed along: {X(pushed)}, the character at {X(strong)}");
        Assert.InRange(X(held), 1.45f, 1.55f);

        // Its strength raised as it plays, it pushes.
        Put(weak, _character.Id, Controller(weak) with { MaxStrength = 100f });
        Write(weak, Body(weak) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Run(120);
        Assert.True(X(held) > 2f, $"pushed once strong: {X(held)}");
    }

    /// <summary>
    /// An interpolated character the game's fixed code turns after each step, as a player turns it with the mouse, is
    /// drawn turned at once and keeps each turn, and walks as its velocity says, drawn between steps all the while.
    /// </summary>
    [Fact]
    public void AnInterpolatedCharacterTurnedByFixedCodeKeepsItsTurnAndItsPace()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Write(person, Body(person) with { Interpolate = Interpolation3D.Interpolate });
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(1f, 0f, 0f) });
        Run(1);
        float from = X(person);

        for (int step = 1; step <= 60; step++)
        {
            Transform turned = _world.ReadTransform(person)!.Value;
            Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, step * 0.02f);
            turned.Rotation = turn;
            _world.WriteTransform(person, turned);
            float stepped = X(person);

            _schedule.Run(Step);
            Assert.True(MathF.Abs(Quaternion.Dot(turn, Rotation(person))) > 0.99999f, $"turned {Rotation(person)}, not {turn}");
            Assert.True(X(person) < stepped, $"drawn behind the last step: {X(person)}, from {stepped}");

            _world.RunBevyFrame();
            _schedule.RunFixed(Step);
            _world.RunBevyFrame();
            Assert.True(MathF.Abs(Quaternion.Dot(turn, Rotation(person))) > 0.99999f, $"turned {Rotation(person)}, not {turn}");
        }

        Assert.InRange(X(person) - from, 0.95f, 1.05f);
    }

    /// <summary>A ray finds a character, its entity and its capsule's; a trigger it stands in finds it; and code putting it somewhere puts it there.</summary>
    [Fact]
    public void ACharacterIsFoundAsABodyAndPutWhereCodePutsIt()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong zone = Spawn(new Vector3(5f, 1f, 0f), (_box, new BoxCollider3D { Size = new Vector3(3f, 2f, 3f), IsTrigger = true }));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(30);

        RaycastHit3D hit = _physics.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY)!.Value;
        Assert.Equal((person, person), (hit.Entity, hit.Collider));
        Assert.InRange(hit.Point.Y, 0.1f + Standing + 0.9f - 0.05f, 0.1f + Standing + 0.9f + 0.05f);

        Transform put = _world.ReadTransform(person)!.Value;
        put.TranslationX = 5f;
        _world.WriteTransform(person, put);
        Run(30);
        Assert.InRange(X(person), 4.99f, 5.01f);
        Assert.Contains(_physics.TriggersStaying, trigger => trigger.Trigger == zone && trigger.Other == person);
    }

    /// <summary>
    /// A Character Controller 3D added in the editor brings a Kinematic Rigidbody 3D and a Capsule
    /// Collider 3D; the Inspector says it stands up a capsule lying down, and moves as no character
    /// with none.
    /// </summary>
    [Fact]
    public void ACharacterAddedInTheEditorBringsItsBodyAndItsCapsule()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DFitting());
        editing.AddPlugin(new Characters3DEditing());
        ulong person = Placed(Vector3.Zero, Vector3.One);
        _world.AddComponent(person, _character.Id);
        _world.FillAddedInEditor(person, _character.Id);

        Assert.Equal(BodyType3D.Kinematic, Body(person).Type);
        Assert.Contains(_capsule.Id, _world.ComponentsOf(person));
        Assert.Equal("", _world.NoteInEditor(person, _character.Id));

        Put(person, _capsule.Id, new CapsuleCollider3D { Direction = CapsuleDirection3D.X });
        Assert.Contains("stands up", _world.NoteInEditor(person, _character.Id));
        _world.RemoveComponent(person, _capsule.Id);
        Assert.Contains("no Capsule, Cylinder or Box Collider 3D", _world.NoteInEditor(person, _character.Id));

        // A box is a shape it moves as too.
        _world.AddComponent(person, _box.Id);
        Assert.Equal("", _world.NoteInEditor(person, _character.Id));
    }

    /// <summary>Two characters walking into each other stop against each other, as against a body each.</summary>
    [Fact]
    public void TwoCharactersStopAgainstEachOther()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong left = Character(new Vector3(-2f, 0.1f + Standing, 0f));
        ulong right = Character(new Vector3(2f, 0.1f + Standing, 0f));
        Run(10);
        Write(left, Body(left) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Write(right, Body(right) with { LinearVelocity = new Vector3(-2f, 0f, 0f) });

        Run(120);

        float apart = X(right) - X(left);
        Assert.InRange(apart, 0.8f, 0.9f);
        Assert.InRange(Y(left), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
    }

    /// <summary>A character whose Character Controller 3D is taken off is a body as any other: a ray still finds it, and nothing moves it.</summary>
    [Fact]
    public void ACharacterNoMoreIsABody()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        _world.RemoveComponent(person, _character.Id);
        Write(person, Body(person) with { LinearVelocity = Vector3.Zero });
        Run(10);

        Assert.Equal(person, _physics.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY)!.Value.Entity);
        Assert.InRange(Y(person), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
    }

    /// <summary>
    /// A walking character whose Rigidbody 3D is taken off is ground, as any collider with none: it walks no further,
    /// and a ray finds it where its Transform puts it.
    /// </summary>
    [Fact]
    public void ACharacterWithNoRigidbodyIsGround()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Run(10);
        _world.RemoveComponent(person, _rigidbody.Id);
        Transform put = _world.ReadTransform(person)!.Value;
        put.TranslationX = 5f;
        _world.WriteTransform(person, put);
        Run(30);

        Assert.Equal(5f, X(person));
        Assert.Equal(person, _physics.Raycast(new Vector3(5f, 5f, 0f), -Vector3.UnitY)?.Entity);
        Assert.NotEqual(person, _physics.Raycast(new Vector3(1f, 5f, 0f), -Vector3.UnitY)?.Entity);
    }

    /// <summary>A character walking off a step no deeper than its Snap To Ground stays on the ground, at every step of the way; one deeper it falls from.</summary>
    [Fact]
    public void ACharacterWalkingDownAStepKeepsToTheGround()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(-2f, 0.1f + 0.1f, 0f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.2f, 4f) }));
        ulong person = Character(new Vector3(-2f, 0.3f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(2f, 0f, 0f) });

        bool always = true;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            always &= Controller(person).IsGrounded;
        }

        Assert.True(always, "on the ground at every step down");
        Assert.InRange(Y(person), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
    }

    /// <summary>A wall on a layer the character's does not meet, and one asked not to meet it, are walked through.</summary>
    [Fact]
    public void ACharacterWalksThroughWhatItDoesNotMeet()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong apart = Spawn(new Vector3(3f, 2f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 4f, 4f) }));
        _world.SetLayer(apart, 9);
        _world.Settings<Physics3DSettings>().Collisions.Set(9, 0, meet: false);
        ulong ignored = Spawn(new Vector3(3f, 2f, 10f), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 4f, 4f) }));
        ulong owner = Spawn(new Vector3(3f, 2f, 20f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }));
        Under(owner, Vector3.Zero, (_box, new BoxCollider3D { Size = new Vector3(0.5f, 4f, 4f) }));
        ulong mixed = Spawn(new Vector3(3f, 2f, -10f), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 0.5f, 0.5f), Offset = new Vector3(20f, 0f, 0f) }), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }));
        ulong mixedWall = Under(mixed, Vector3.Zero, (_box, new BoxCollider3D { Size = new Vector3(0.5f, 4f, 4f) }));
        _world.SetLayer(mixedWall, 9);
        ulong through = Character(new Vector3(0f, 0.1f + Standing, 0f));
        ulong past = Character(new Vector3(0f, 0.1f + Standing, 10f));
        ulong pastOwner = Character(new Vector3(0f, 0.1f + Standing, 20f));
        ulong pastMixed = Character(new Vector3(0f, 0.1f + Standing, -10f));
        _physics.IgnoreCollision(past, ignored);
        _physics.IgnoreCollision(pastOwner, owner);
        Run(10);
        foreach (ulong walking in new[] { through, past, pastOwner, pastMixed })
        {
            Write(walking, Body(walking) with { LinearVelocity = new Vector3(3f, 0f, 0f) });
        }

        Run(90);

        Assert.True(X(through) > 4f, $"through the wall it does not meet: {X(through)}");
        Assert.True(X(past) > 4f, $"through the wall asked not to meet it: {X(past)}");
        Assert.True(X(pastOwner) > 4f, $"through a wall under a body asked not to meet it: {X(pastOwner)}");
        Assert.True(X(pastMixed) > 4f, $"through a wall on a layer it does not meet, under a body on two: {X(pastMixed)}");
    }

    /// <summary>A character jumping into a low ceiling says it is under one, and falls back.</summary>
    [Fact]
    public void ACharacterJumpingIntoACeilingSaysSo()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        Spawn(new Vector3(0f, 2.6f, 0f), (_box, new BoxCollider3D { Size = new Vector3(6f, 0.2f, 6f) }));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(0f, 6f, 0f) });

        bool under = false;
        for (int step = 0; step < 30; step++)
        {
            Run(1);
            under |= Controller(person).OnCeiling;
        }

        Assert.True(under, "under the ceiling");
        Assert.False(Controller(person).OnWall);
        Run(60);
        Assert.True(Controller(person).IsGrounded);
    }

    /// <summary>A character jumping off a platform that moves keeps the platform's speed as its own.</summary>
    [Fact]
    public void ACharacterJumpingOffAPlatformKeepsItsSpeed()
    {
        ulong platform = Spawn(Vector3.Zero, (_box, new BoxCollider3D { Size = new Vector3(6f, 0.2f, 6f) }), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Kinematic }));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(platform, Body(platform) with { LinearVelocity = new Vector3(1f, 0f, 0f) });
        Run(30);
        Write(person, Body(person) with { LinearVelocity = new Vector3(0f, 4f, 0f) });
        Run(5);

        Assert.False(Controller(person).IsGrounded);
        Assert.InRange(Body(person).LinearVelocity.X, 0.95f, 1.05f);
    }

    /// <summary>An impulse code gives a character changes its velocity as its mass says.</summary>
    [Fact]
    public void AnImpulseChangesACharactersVelocityAsItsMassSays()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong person = Character(new Vector3(0f, 5f, 0f));
        Run(2);
        _physics.AddImpulse(person, new Vector3(140f, 0f, 0f));
        Run(1);
        Assert.InRange(Body(person).LinearVelocity.X, 1.99f, 2.01f);
    }

    /// <summary>A character's Step Offset raised as the game plays lets it up a step it could not climb before.</summary>
    [Fact]
    public void ACharactersSettingsChangedAsItPlaysAreTakenUp()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(3f, 0.1f + 0.225f, 0f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.45f, 4f) }));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f), new CharacterController3D { StepOffset = 0.1f });
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Run(60);
        Assert.True(X(person) < 1f - 0.4f + 0.01f, $"stopped by the step: {X(person)}");

        Put(person, _character.Id, Controller(person) with { StepOffset = 0.5f });
        Write(person, Body(person) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Run(60);
        Assert.InRange(Y(person), 0.55f + Standing - 0.04f, 0.55f + Standing + 0.04f);
    }

    /// <summary>A character walking into a slope steeper than its Slope Limit goes no higher up it.</summary>
    [Fact]
    public void ACharacterGoesNoHigherUpASlopeTooSteep()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong steep = Ground(new Vector3(4.5f, 2.7f, 0f), new Vector3(6f, 0.2f, 6f));
        Turn(steep, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 60f * MathF.PI / 180f));
        ulong plank = Ground(new Vector3(4.5f, 2.7f, 10f), new Vector3(6f, 0.02f, 6f));
        Turn(plank, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 60f * MathF.PI / 180f));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        ulong thin = Character(new Vector3(0f, 0.1f + Standing, 10f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Write(thin, Body(thin) with { LinearVelocity = new Vector3(2f, 0f, 0f) });

        float highest = 0f;
        float thinnest = 0f;
        for (int step = 0; step < 120; step++)
        {
            Run(1);
            highest = MathF.Max(highest, Y(person));
            thinnest = MathF.Max(thinnest, Y(thin));
        }

        Assert.True(highest < 0.1f + Standing + 0.03f, $"up the steep slope: {highest}");
        Assert.True(thinnest < 0.1f + Standing + 0.03f, $"up the steep plank: {thinnest}");
    }

    /// <summary>A character walking into a wall leaning back is held on the ground: the wall is a level one, which sends it no higher.</summary>
    [Fact]
    public void AWallLeaningBackSendsACharacterNoHigher()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong leaning = Spawn(new Vector3(4f, 2f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 4f, 6f) }));
        Turn(leaning, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -15f * MathF.PI / 180f));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(3f, 0f, 0f) });

        bool always = true;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            always &= Controller(person).IsGrounded;
        }

        Assert.True(always, "on the ground against the leaning wall");
        Assert.InRange(Y(person), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
    }

    /// <summary>A character jumping straight up into a ceiling that slants is sent no way across: the ceiling is a level one.</summary>
    [Fact]
    public void ASlantedCeilingSendsACharacterNoWayAcross()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong ceiling = Spawn(new Vector3(0f, 2.6f, 0f), (_box, new BoxCollider3D { Size = new Vector3(6f, 0.2f, 6f) }));
        Turn(ceiling, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 30f * MathF.PI / 180f));
        ulong person = Character(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(0f, 6f, 0f) });

        Run(60);

        Assert.InRange(X(person), -0.3f, 0.3f);
        Assert.InRange(Body(person).LinearVelocity.X, -0.01f, 0.01f);
    }

    /// <summary>A character turned has its capsule's offset turned with it: its capsule is where its entity's turn puts it.</summary>
    [Fact]
    public void ACharactersCapsuleIsOffsetAsItsEntityIsTurned()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong person = Placed(new Vector3(0f, 2f, 0f), Vector3.One, _rigidbody.Id, _capsule.Id, _character.Id);
        Put(person, _rigidbody.Id, new Rigidbody3D { Type = BodyType3D.Kinematic, Mass = 70f });
        Put(person, _capsule.Id, Person with { Offset = new Vector3(1.5f, 0f, 0f) });
        Put(person, _character.Id, new CharacterController3D());
        Turn(person, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f));
        Run(2);

        Assert.Equal(person, _physics.Raycast(new Vector3(0f, 10f, -1.5f), -Vector3.UnitY)?.Entity);
        Assert.Null(_physics.Raycast(new Vector3(1.5f, 10f, 0f), -Vector3.UnitY));
    }

    /// <summary>
    /// A box character stands on a block's edge with five centimeters of it over the block - still,
    /// grounded, at its height - where a capsule as far over rolls off and falls: what a block game
    /// wants of its player.
    /// </summary>
    [Fact]
    public void ABoxCharacterStandsOnAnEdgeWhereACapsuleRollsOff()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(0f, 0.6f, 0f), (_box, new BoxCollider3D { Size = Vector3.One }));
        Spawn(new Vector3(0f, 0.6f, 10f), (_box, new BoxCollider3D { Size = Vector3.One }));
        ulong boxed = BoxCharacter(new Vector3(0.5f + 0.25f, 1.1f + Standing, 0f));
        ulong round = Character(new Vector3(0.5f + 0.35f, 1.1f + Standing, 10f));

        Run(30);
        float stood = X(boxed);
        Run(90);

        Assert.True(Controller(boxed).IsGrounded);
        Assert.InRange(X(boxed) - stood, -0.01f, 0.01f);
        Assert.InRange(Y(boxed), 1.1f + Standing - 0.03f, 1.1f + Standing + 0.03f);
        Assert.True(Y(round) < 1.1f, $"the capsule rolled off its edge: {Y(round)}");
    }

    /// <summary>
    /// A box character walks up a step no higher than its Step Offset as a capsule does, and with a
    /// Step Offset of nothing a step stops it, a wall: a block game's player jumps a block rather than
    /// stepping onto it.
    /// </summary>
    [Fact]
    public void ABoxCharacterStepsAsItsStepOffsetSays()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(3f, 0.1f + 0.125f, 0f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.25f, 4f) }));
        Spawn(new Vector3(3f, 0.1f + 0.125f, 10f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.25f, 4f) }));
        ulong stepping = BoxCharacter(new Vector3(0f, 0.1f + Standing, 0f));
        ulong stopped = BoxCharacter(new Vector3(0f, 0.1f + Standing, 10f), new CharacterController3D { StepOffset = 0f });
        Run(10);
        Write(stepping, Body(stepping) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Write(stopped, Body(stopped) with { LinearVelocity = new Vector3(2f, 0f, 0f) });

        Run(90);

        Assert.InRange(Y(stepping), 0.35f + Standing - 0.03f, 0.35f + Standing + 0.03f);
        Assert.True(X(stepping) > 2f, $"up the step and on: {X(stepping)}");
        Assert.InRange(X(stopped), 1f - 0.3f - 0.05f, 1f - 0.3f);
        Assert.True(Controller(stopped).OnWall);
        Assert.InRange(Y(stopped), 0.1f + Standing - 0.03f, 0.1f + Standing + 0.03f);
    }

    /// <summary>A box character a person's size, 0.6 by 1.8 by 0.6, its middle at its place, as <see cref="Person"/>'s is.</summary>
    private ulong BoxCharacter(Vector3 at, CharacterController3D? controller = null)
    {
        ulong person = Placed(at, Vector3.One, _rigidbody.Id, _box.Id, _character.Id);
        Put(person, _rigidbody.Id, new Rigidbody3D { Type = BodyType3D.Kinematic, Mass = 70f });
        Put(person, _box.Id, new BoxCollider3D { Size = new Vector3(0.6f, 1.8f, 0.6f) });
        Put(person, _character.Id, controller ?? new CharacterController3D());
        return person;
    }

    private ulong Character(Vector3 at, CharacterController3D? controller = null)
    {
        ulong person = Placed(at, Vector3.One, _rigidbody.Id, _capsule.Id, _character.Id);
        Put(person, _rigidbody.Id, new Rigidbody3D { Type = BodyType3D.Kinematic, Mass = 70f });
        Put(person, _capsule.Id, Person);
        Put(person, _character.Id, controller ?? new CharacterController3D());
        return person;
    }

    /// <summary><paramref name="character"/> moved again at <paramref name="velocity"/>, as a step run again moves it, and what that wrote put back on it.</summary>
    private void Again(ulong character, Vector3 velocity)
    {
        Transform transform = _world.ReadTransform(character)!.Value;
        Rigidbody3D body = Body(character) with { LinearVelocity = velocity };
        CharacterController3D controller = Controller(character);
        _physics.Bodies.Replayed(character, ref transform, ref body, ref controller, _world.Settings<Physics3DSettings>(), Step, 0);
        _world.WriteTransform(character, transform);
        Write(character, body);
        Put(character, _character.Id, controller);
    }

    private CharacterController3D Controller(ulong entity)
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<CharacterController3D>()];
        _world.ReadComponent(entity, _character.Id, bytes);
        return MemoryMarshal.Read<CharacterController3D>(bytes);
    }
}
