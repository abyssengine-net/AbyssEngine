using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// Physics 3D playing: a body falling under gravity onto ground and resting there; layers that do not
/// meet, and a trigger, passed through; a velocity set by code, an impulse to a body of a mass, a
/// teleport and a kinematic move; a bouncy material bouncing; a body taken away; one drawn between
/// steps; bodies made of the colliders under them; axes frozen; and the same steps giving the same
/// bodies twice.
/// </summary>
public sealed partial class Physics3DTests : IDisposable
{
    private const float Step = 1f / 60f;

    /// <summary>A crate 0.64 meters across.</summary>
    private static readonly BoxCollider3D CrateBox = new() { Size = new Vector3(0.64f), Density = 1f };

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-physics3d-{Guid.NewGuid():N}");
    private readonly World _world;
    private readonly Schedule _schedule;
    private readonly Physics3D _physics;
    private readonly ComponentType<Rigidbody3D> _rigidbody;
    private readonly ComponentType<BoxCollider3D> _box;
    private readonly ComponentType<SphereCollider3D> _sphere;
    private readonly ComponentType<CapsuleCollider3D> _capsule;
    private readonly ComponentType<CylinderCollider3D> _cylinder;
    private readonly ComponentType<MeshCollider3D> _meshCollider;
    private readonly ComponentType<TerrainCollider3D> _terrainCollider;
    private readonly ComponentType<CharacterController3D> _character;

    public Physics3DTests()
    {
        _world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        Physics3DSettings.Register(_world);
        PhysicsMaterial3D.Register(_world);
        _rigidbody = Rigidbody3D.Register(_world);
        _box = BoxCollider3D.Register(_world);
        _sphere = SphereCollider3D.Register(_world);
        _capsule = CapsuleCollider3D.Register(_world);
        _cylinder = CylinderCollider3D.Register(_world);
        _meshCollider = MeshCollider3D.Register(_world);
        _terrainCollider = TerrainCollider3D.Register(_world);
        _character = CharacterController3D.Register(_world);
        FixedJoint3D.Register(_world);
        BallJoint3D.Register(_world);
        HingeJoint3D.Register(_world);
        SliderJoint3D.Register(_world);
        DistanceJoint3D.Register(_world);
        SpringJoint3D.Register(_world);
        RagdollJoint3D.Register(_world);
        _schedule = new Schedule(_world);
        _schedule.AddPlugin(new Physics3DPlugin());
        _physics = _world.Services.Get<Physics3D>();
    }

    public void Dispose()
    {
        _schedule.Stop();
        _schedule.Dispose();
        _world.Dispose();
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>Jolt's library is the one built in, and says which version it is.</summary>
    [Fact]
    public void JoltSaysItsVersion() => Assert.Equal("5.6.0", Jolt.GetVersion());

    /// <summary>A crate 0.64 meters across falls under the default gravity onto ground 0.2 deep and rests on it, its middle 0.42 up, and level.</summary>
    [Fact]
    public void ABodyFallsOntoGroundAndRests()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 2f, 0f));

        Run(120);

        Transform at = _world.ReadTransform(crate)!.Value;
        Assert.InRange(at.TranslationY, 0.40f, 0.43f);
        Assert.InRange(Body(crate).LinearVelocity.Y, -0.01f, 0.01f);
        Assert.InRange(at.TranslationX, -0.01f, 0.01f);
        Assert.InRange(at.TranslationZ, -0.01f, 0.01f);
        Assert.InRange(at.RotationW, 0.9999f, 1f);
    }

    /// <summary>A crate on a layer the matrix says does not meet Default falls through the ground; a trigger is fallen through too.</summary>
    [Fact]
    public void LayersThatDoNotMeetAndTriggersArePassedThrough()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong ghost = Crate(new Vector3(-2f, 2f, 0f));
        _world.SetLayer(ghost, 8);
        _world.Settings<Physics3DSettings>().Collisions.Set(8, 0, meet: false);
        ulong solid = Crate(new Vector3(2f, 2f, 0f));

        Spawn(new Vector3(15f, 0f, 0f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.2f, 4f), IsTrigger = true }));
        ulong falling = Crate(new Vector3(15f, 2f, 0f));

        Run(120);

        Assert.True(Y(ghost) < -1f, "on a layer that does not meet the ground");
        Assert.InRange(Y(solid), 0.40f, 0.43f);
        Assert.True(Y(falling) < -1f, "the ground under it a trigger");
    }

    /// <summary>
    /// With no gravity: a velocity code sets moves a body that far in a second; an impulse gives a body
    /// of mass 2 half of it as velocity; a Transform code sets puts it there at once; and a kinematic
    /// body asked to move to a place is there after a step and stops there, and one asked to move and
    /// turn in one step does both.
    /// </summary>
    [Fact]
    public void CodeMovesBodies()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong sliding = Crate(Vector3.Zero);
        Run(1);
        Rigidbody3D body = Body(sliding);
        body.LinearVelocity = new Vector3(1f, 0f, -1f);
        Write(sliding, body);
        Run(60);
        Assert.InRange(X(sliding), 0.98f, 1.02f);
        Assert.InRange(Z(sliding), -1.02f, -0.98f);

        ulong heavy = Crate(new Vector3(0f, 5f, 0f), mass: 2f);
        Run(1);
        _physics.AddImpulse(heavy, new Vector3(0f, 0.5f, 0f));
        Run(1);
        Assert.InRange(Body(heavy).LinearVelocity.Y, 0.249f, 0.251f);

        Transform moved = _world.ReadTransform(heavy)!.Value;
        moved.TranslationX = 9f;
        _world.WriteTransform(heavy, moved);
        Run(1);
        Assert.InRange(X(heavy), 8.99f, 9.01f);

        ulong platform = Crate(new Vector3(0f, -5f, 0f), type: BodyType3D.Kinematic);
        Run(1);
        _physics.MovePosition(platform, new Vector3(3f, -5f, 1f));
        Run(1);
        Assert.InRange(X(platform), 2.99f, 3.01f);
        Assert.InRange(Z(platform), 0.99f, 1.01f);
        Run(5);
        Assert.InRange(X(platform), 2.99f, 3.01f);
        Assert.Equal(Vector3.Zero, Body(platform).LinearVelocity);

        // Moved and turned in one step: both.
        _physics.MovePosition(platform, new Vector3(0f, -5f, 0f));
        _physics.MoveRotation(platform, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 6f));
        Run(1);
        Assert.InRange(X(platform), -0.01f, 0.01f);
        Assert.InRange(AngleAbout(platform, Vector3.UnitY), 29.5f, 30.5f);
        Run(5);
        Assert.InRange(AngleAbout(platform, Vector3.UnitY), 29.5f, 30.5f);
    }

    /// <summary>A ball of a material that bounces all the way rises again near to where it fell from; one of the default does not.</summary>
    [Fact]
    public void ABouncyMaterialBounces()
    {
        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, "bouncy.asset"), """{"abyssAsset": 1, "type": "Abyss.Physics3D.PhysicsMaterial3D", "fields": {"Friction": 0.4, "Bounciness": 1}}""");
        AssetDatabase database = AssetDatabase.Open(assets);
        _world.SceneLoader.Database = database;

        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong bouncy = Spawn(new Vector3(-2f, 3f, 0f), (_rigidbody, new Rigidbody3D()), (_sphere, new SphereCollider3D { Radius = 0.16f, Material = new AssetRef<PhysicsMaterial3D>(database.IdOf("bouncy.asset")) }));
        ulong dull = Spawn(new Vector3(2f, 3f, 0f), (_rigidbody, new Rigidbody3D()), (_sphere, new SphereCollider3D { Radius = 0.16f }));

        float highest = 0f;
        bool landed = false;
        for (int step = 0; step < 150; step++)
        {
            Run(1);
            float y = Y(bouncy);
            landed |= y < 0.4f;
            if (landed)
            {
                highest = MathF.Max(highest, y);
            }
        }

        Assert.True(landed, "it reached the ground");
        Assert.True(highest > 2f, $"it rose to {highest}");
        Assert.InRange(Y(dull), 0.24f, 0.27f);
    }

    /// <summary>A body whose Rigidbody 3D is taken away is ground where it was, a crate dropped on it resting on it, and one despawned is no body at all.</summary>
    [Fact]
    public void ABodyTakenAwayIsLetGoOf()
    {
        ulong crate = Crate(new Vector3(0f, 2f, 0f));
        Run(1);
        float before = Y(crate);
        Assert.True(before < 2f, "falling");

        _world.RemoveComponent(crate, _rigidbody.Id);
        Run(10);
        Assert.Equal(before, Y(crate));
        ulong dropped = Crate(new Vector3(0f, before + 2f, 0f));
        Run(90);
        Assert.InRange(Y(dropped), before + 0.61f, before + 0.65f);

        int bodies = _physics.Bodies.BodyCount;
        float resting = Y(dropped);
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.Despawn(crate);
        _world.Apply(commands);
        Run(10);
        Assert.Equal(bodies - 1, _physics.Bodies.BodyCount);
        Assert.True(Y(dropped) < resting - 0.1f, $"what rested on it falls: {Y(dropped)}, from {resting}");
    }

    /// <summary>A body that asks to be drawn between steps is drawn, after a frame, where the step before the last left it, as no time has passed beyond the last step here.</summary>
    [Fact]
    public void AnInterpolatedBodyIsDrawnBetweenSteps()
    {
        ulong smooth = Crate(new Vector3(0f, 5f, 0f), interpolate: true);
        Run(4);
        float before = Y(smooth);
        Run(1);
        float stepped = Y(smooth);

        _schedule.Run(Step);
        float drawn = Y(smooth);
        Assert.True(drawn > stepped, $"drawn at {drawn}, behind the last step's {stepped}");
        Assert.InRange(drawn, before - 0.0001f, before + 0.0001f);

        ulong plain = Crate(new Vector3(2f, 5f, 0f));
        Run(5);
        float left = Y(plain);
        _schedule.Run(Step);
        Assert.Equal(left, Y(plain));
    }

    /// <summary>
    /// An interpolated body the game's fixed code turns after a step is drawn turned at once and stays turned, its place
    /// still drawn between steps; moved, it is drawn where code put it at once, and the steps after go on from there.
    /// </summary>
    [Fact]
    public void AnInterpolatedBodyMovedByFixedCodeIsWhereCodePutsIt()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong crate = Crate(Vector3.Zero, type: BodyType3D.Kinematic, interpolate: true);
        Write(crate, Body(crate) with { LinearVelocity = new Vector3(1f, 0f, 0f) });
        Run(10);

        Transform turned = _world.ReadTransform(crate)!.Value;
        float stepped = turned.TranslationX;
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f);
        turned.Rotation = turn;
        _world.WriteTransform(crate, turned);
        _schedule.Run(Step);
        Assert.True(MathF.Abs(Quaternion.Dot(turn, Rotation(crate))) > 0.99999f, $"drawn turned: {Rotation(crate)}");
        Assert.True(X(crate) < stepped, $"drawn behind the last step: {X(crate)}, from {stepped}");
        Run(1);
        Assert.True(MathF.Abs(Quaternion.Dot(turn, Rotation(crate))) > 0.99999f, $"turned: {Rotation(crate)}");
        Assert.InRange(X(crate), stepped + Step - 0.0001f, stepped + Step + 0.0001f);

        Transform moved = _world.ReadTransform(crate)!.Value;
        moved.TranslationZ = 3f;
        _world.WriteTransform(crate, moved);
        _schedule.Run(Step);
        Assert.Equal(new Vector3(moved.TranslationX, 0f, 3f), Translation(crate), new Vector3Within(0.0001f));
        Run(60);
        Assert.Equal(new Vector3(moved.TranslationX + 1f, 0f, 3f), Translation(crate), new Vector3Within(0.01f));
    }

    /// <summary>
    /// Gravity changed as the game plays pulls from the next step, what slept woken by it; a body of
    /// gravity scale 0 is not pulled; and one damped slows of itself.
    /// </summary>
    [Fact]
    public void GravityAndDampingAreAsSaid()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong floating = Crate(Vector3.Zero);
        ulong unpulled = Spawn(new Vector3(5f, 0f, 0f), (_rigidbody, new Rigidbody3D { GravityScale = 0f }), (_box, CrateBox));
        ulong damped = Spawn(new Vector3(-5f, 0f, 0f), (_rigidbody, new Rigidbody3D { LinearDamping = 5f, LinearVelocity = new Vector3(1f, 0f, 0f) }), (_box, CrateBox));
        Run(60);
        Assert.InRange(Y(floating), -0.0001f, 0.0001f);

        _world.Settings<Physics3DSettings>().Gravity = new Vector3(0f, -9.81f, 0f);
        Run(30);
        Assert.True(Y(floating) < -1f, "pulled once there is gravity");
        Assert.InRange(Y(unpulled), -0.0001f, 0.0001f);
        Assert.InRange(Body(damped).LinearVelocity.X, 0f, 0.05f);
    }

    /// <summary>A falling body made Kinematic by code stops where it is, as nothing pulls one, and falls again made Dynamic; made Static it is ground, and moves no more.</summary>
    [Fact]
    public void ABodysTypeChangedByCodeMovesAsItNowIs()
    {
        ulong crate = Crate(Vector3.Zero);
        Run(10);
        Rigidbody3D body = Body(crate);
        body.Type = BodyType3D.Kinematic;
        body.LinearVelocity = Vector3.Zero;
        Write(crate, body);
        Run(1);
        float held = Y(crate);
        Run(10);
        Assert.Equal(held, Y(crate));

        body = Body(crate);
        body.Type = BodyType3D.Dynamic;
        Write(crate, body);
        Run(10);
        float falling = Y(crate);
        Assert.True(falling < held - 0.1f, "falling again");

        body = Body(crate);
        body.Type = BodyType3D.Static;
        Write(crate, body);
        Run(10);
        Assert.Equal(falling, Y(crate), 0.05f);
        float still = Y(crate);
        Run(10);
        Assert.Equal(still, Y(crate));
    }

    /// <summary>
    /// A body turning at 90 degrees a second about Y has turned a quarter in a second, and one frozen
    /// not at all; an angular impulse and a torque turn a body as its mass says, half as fast at twice
    /// it; a force pushes it as long as a step; and a push off its middle spins it as well.
    /// </summary>
    [Fact]
    public void BodiesTurnInDegreesAndAsTheirMassSays()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong turning = Spawn(Vector3.Zero, (_rigidbody, new Rigidbody3D { AngularDamping = 0f, AngularVelocity = new Vector3(0f, 90f, 0f) }), (_box, CrateBox));
        ulong frozen = Spawn(new Vector3(2f, 0f, 0f), (_rigidbody, new Rigidbody3D { AngularDamping = 0f, AngularVelocity = new Vector3(0f, 90f, 0f), Freeze = Freeze3D.RotationY }), (_box, CrateBox));
        ulong slowing = Spawn(new Vector3(4f, 0f, 0f), (_rigidbody, new Rigidbody3D { AngularDamping = 5f, AngularVelocity = new Vector3(0f, 90f, 0f) }), (_box, CrateBox));
        Run(60);
        Assert.InRange(AngleAbout(turning, Vector3.UnitY), 89f, 91f);
        Assert.InRange(Body(turning).AngularVelocity.Y, 89.9f, 90.1f);
        Assert.InRange(AngleAbout(frozen, Vector3.UnitY), -0.01f, 0.01f);
        Assert.InRange(Body(slowing).AngularVelocity.Y, 0f, 5f);

        // A cube of mass 1, 0.64 across, turns about its middle as 0.64^2 / 6 says.
        const float Inertia = 0.64f * 0.64f / 6f;
        const float QuarterTurn = MathF.PI / 2f;
        ulong light = Spawn(new Vector3(0f, 5f, 0f), (_rigidbody, new Rigidbody3D { AngularDamping = 0f }), (_box, CrateBox));
        ulong heavy = Spawn(new Vector3(2f, 5f, 0f), (_rigidbody, new Rigidbody3D { AngularDamping = 0f, Mass = 2f }), (_box, CrateBox));
        ulong twisted = Spawn(new Vector3(4f, 5f, 0f), (_rigidbody, new Rigidbody3D { AngularDamping = 0f }), (_box, CrateBox));
        ulong pushed = Spawn(new Vector3(6f, 5f, 0f), (_rigidbody, new Rigidbody3D()), (_box, CrateBox));
        ulong struck = Spawn(new Vector3(8f, 5f, 0f), (_rigidbody, new Rigidbody3D { AngularDamping = 0f }), (_box, CrateBox));
        ulong shoved = Spawn(new Vector3(10f, 5f, 0f), (_rigidbody, new Rigidbody3D { AngularDamping = 0f }), (_box, CrateBox));
        Run(1);
        _physics.AddForceAtPosition(shoved, new Vector3(0f, 0f, 1f / Step), new Vector3(11f, 5f, 0f));
        _physics.AddAngularImpulse(light, new Vector3(0f, 0f, Inertia * QuarterTurn));
        _physics.AddAngularImpulse(heavy, new Vector3(0f, 0f, Inertia * QuarterTurn));
        _physics.AddTorque(twisted, new Vector3(Inertia * QuarterTurn / Step, 0f, 0f));
        _physics.AddForce(pushed, new Vector3(1f / Step, 0f, 0f));
        _physics.AddImpulseAtPosition(struck, new Vector3(0f, 0f, 1f), new Vector3(9f, 5f, 0f));
        Run(1);
        Assert.InRange(Body(light).AngularVelocity.Z, 89f, 91f);
        Assert.InRange(Body(heavy).AngularVelocity.Z, 44.5f, 45.5f);
        Assert.InRange(Body(twisted).AngularVelocity.X, 89f, 91f);
        Assert.InRange(Body(pushed).LinearVelocity.X, 0.99f, 1.01f);
        Assert.InRange(Body(struck).LinearVelocity.Z, 0.99f, 1.01f);
        Assert.True(Body(struck).AngularVelocity.Y < -10f, $"struck off its middle it spins: {Body(struck).AngularVelocity}");
        Assert.InRange(Body(shoved).LinearVelocity.Z, 0.99f, 1.01f);
        Assert.Equal(Body(struck).AngularVelocity.Y, Body(shoved).AngularVelocity.Y, 0.5f);

        // Its turning slowed as it plays: it slows.
        Rigidbody3D slowed = Body(struck);
        slowed.AngularDamping = 20f;
        Write(struck, slowed);
        Run(30);
        Assert.True(MathF.Abs(Body(struck).AngularVelocity.Y) < 10f, $"slowed to {Body(struck).AngularVelocity.Y}");
    }

    /// <summary>A body frozen along Y does not fall, and one frozen about X and Z stays upright knocked off its middle.</summary>
    [Fact]
    public void FrozenAxesStayAsTheyAre()
    {
        ulong hanging = Spawn(new Vector3(0f, 2f, 0f), (_rigidbody, new Rigidbody3D { Freeze = Freeze3D.PositionY }), (_box, CrateBox));
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong upright = Spawn(new Vector3(4f, 0f, 0f), (_rigidbody, new Rigidbody3D { Freeze = Freeze3D.RotationX | Freeze3D.RotationZ }), (_box, CrateBox));
        ulong everyWay = Spawn(new Vector3(8f, 0f, 0f), (_rigidbody, new Rigidbody3D { Freeze = (Freeze3D)0x3F }), (_box, CrateBox));
        Run(1);
        _physics.AddImpulseAtPosition(upright, new Vector3(1f, 0f, 0f), new Vector3(4f, 0.3f, 0.3f));
        _physics.AddImpulse(everyWay, new Vector3(1f, 0f, 0f));
        _world.Settings<Physics3DSettings>().Gravity = new Vector3(0f, -9.81f, 0f);
        Run(30);

        Assert.Equal(2f, Y(hanging));
        Quaternion turned = Rotation(upright);
        Vector3 up = Vector3.Transform(Vector3.UnitY, turned);
        Assert.True(up.Y > 0.9999f, $"still upright: {up}");
        Assert.True(Body(upright).LinearVelocity.X > 0.9f, "pushed along");
        Assert.True(MathF.Abs(Body(upright).AngularVelocity.Y) > 10f, "turned about Y, the one way it may");
        Assert.Equal(0f, Y(everyWay));
        Assert.Equal(8f, X(everyWay));

        // Unfrozen as it plays, it turns about X as it is turned.
        Rigidbody3D loose = Body(upright);
        loose.Freeze = Freeze3D.None;
        loose.AngularDamping = 0f;
        Write(upright, loose);
        Run(1);
        _physics.AddAngularImpulse(upright, new Vector3(0.0683f, 0f, 0f));
        Run(1);
        Assert.InRange(Body(upright).AngularVelocity.X, 50f, 65f);
    }

    /// <summary>
    /// A body is made of the colliders under it: a bar with a ball under each end rests on both balls,
    /// level, its middle as high as their radius; and a ball moved under it moves its shape.
    /// </summary>
    [Fact]
    public void ABodyIsMadeOfTheCollidersUnderIt()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong bar = Spawn(new Vector3(0f, 2f, 0f), (_rigidbody, new Rigidbody3D()));
        ulong left = Under(bar, new Vector3(-1f, 0f, 0f), (_sphere, new SphereCollider3D { Radius = 0.25f }));
        Under(bar, new Vector3(1f, 0f, 0f), (_sphere, new SphereCollider3D { Radius = 0.25f }));

        Run(120);
        Assert.InRange(Y(bar), 0.33f, 0.36f);
        Assert.InRange(AngleAbout(bar, Vector3.UnitZ), -0.5f, 0.5f);
        Assert.Equal(2, _physics.Bodies.BodyCount);

        // The left ball made larger: the bar tips toward the smaller one.
        Put(left, _sphere.Id, new SphereCollider3D { Radius = 0.5f });
        Run(120);
        Assert.True(AngleAbout(bar, Vector3.UnitZ) < -5f, $"tipped: {AngleAbout(bar, Vector3.UnitZ)}");
    }

    /// <summary>
    /// A collider under a body is on its own entity's layer: a crate with a ball hung under it on a
    /// layer that does not meet the ground rests on its box, the ball sunk into the ground; with the
    /// layers meeting again and the crate dropped again, it rests on the ball.
    /// </summary>
    [Fact]
    public void AColliderUnderABodyIsOnItsOwnLayer()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 2f, 0f));
        ulong ball = Under(crate, new Vector3(0f, -0.6f, 0f), (_sphere, new SphereCollider3D { Radius = 0.25f }));
        _world.SetLayer(ball, 5);
        _world.Settings<Physics3DSettings>().Collisions.Set(5, 0, meet: false);

        Run(120);
        Assert.InRange(Y(crate), 0.40f, 0.43f);

        _world.Settings<Physics3DSettings>().Collisions.Set(5, 0, meet: true);
        Transform lifted = _world.ReadTransform(crate)!.Value;
        lifted.TranslationY = 2f;
        _world.WriteTransform(crate, lifted);
        Run(120);
        Assert.InRange(Y(crate), 0.93f, 0.96f);
    }

    /// <summary>
    /// What touches holds as its two colliders' frictions say, each its own: on a slope of 20 degrees,
    /// a crate of friction 0 slides down it, one of the default stays, and a body whose one collider is
    /// of friction 0 slides on that collider.
    /// </summary>
    [Fact]
    public void EachColliderHoldsAsItsMaterialSays()
    {
        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, "ice.asset"), """{"abyssAsset": 1, "type": "Abyss.Physics3D.PhysicsMaterial3D", "fields": {"Friction": 0, "Bounciness": 0}}""");
        AssetDatabase database = AssetDatabase.Open(assets);
        _world.SceneLoader.Database = database;
        var ice = new AssetRef<PhysicsMaterial3D>(database.IdOf("ice.asset"));

        Quaternion tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 20f * (MathF.PI / 180f));
        ulong slope = Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Turn(slope, tilt);
        Vector3 up = Vector3.Transform(Vector3.UnitY, tilt);
        ulong sliding = Spawn(up * 0.45f, (_rigidbody, new Rigidbody3D()), (_box, CrateBox with { Material = ice }));
        ulong staying = Spawn((up * 0.45f) + new Vector3(0f, 0f, 3f), (_rigidbody, new Rigidbody3D()), (_box, CrateBox));
        ulong skate = Spawn((up * 0.8f) + new Vector3(0f, 0f, -3f), (_rigidbody, new Rigidbody3D()));
        Under(skate, new Vector3(0f, -0.35f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.64f, 0.1f, 0.64f), Material = ice }));
        Turn(sliding, tilt);
        Turn(staying, tilt);
        Turn(skate, tilt);

        float start = (up * 0.45f).X;
        Run(60);
        Assert.True(X(sliding) < start - 0.5f, $"slid down to {X(sliding)}");
        Assert.InRange(X(staying), start - 0.02f, start + 0.02f);
        Assert.True(X(skate) < (up * 0.8f).X - 0.5f, $"slid on its icy part to {X(skate)}");
    }

    /// <summary>A small ball fired at a thin wall passes through it where it is Discrete, and stops at it where it is Continuous.</summary>
    [Fact]
    public void AContinuousBodyDoesNotPassThroughWhatIsThin()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        Spawn(new Vector3(5f, 0f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.05f, 4f, 20f) }));
        ulong through = Spawn(new Vector3(0f, 0f, -3f), (_rigidbody, new Rigidbody3D { LinearVelocity = new Vector3(200f, 0f, 0f) }), (_sphere, new SphereCollider3D { Radius = 0.05f }));
        ulong stopped = Spawn(new Vector3(0f, 0f, 3f), (_rigidbody, new Rigidbody3D { LinearVelocity = new Vector3(200f, 0f, 0f), CollisionDetection = CollisionDetection3D.Continuous }), (_sphere, new SphereCollider3D { Radius = 0.05f }));
        ulong changed = Spawn(new Vector3(-20f, 0f, 6f), (_rigidbody, new Rigidbody3D()), (_sphere, new SphereCollider3D { Radius = 0.05f }));
        Run(1);
        Rigidbody3D made = Body(changed);
        made.CollisionDetection = CollisionDetection3D.Continuous;
        made.LinearVelocity = new Vector3(200f, 0f, 0f);
        Write(changed, made);

        Run(10);
        Assert.True(X(through) > 10f, $"passed through to {X(through)}");
        Assert.True(X(stopped) < 5f, $"stopped at {X(stopped)}");
        Assert.True(X(changed) < 5f, $"made Continuous as it plays, stopped at {X(changed)}");
    }

    /// <summary>
    /// What a collider is scaled by: a box by the entity's scale along each axis, a ball by the largest
    /// of them, a capsule lying along X by its radius across it; each resting as high as that says.
    /// </summary>
    [Fact]
    public void CollidersAreScaledAndLieAsTheySay()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong tall = Spawn(new Vector3(-6f, 3f, 0f), new Vector3(1f, 2f, 1f), (_rigidbody, new Rigidbody3D()), (_box, CrateBox));
        ulong ball = Spawn(new Vector3(-2f, 3f, 0f), new Vector3(1f, 3f, 1f), (_rigidbody, new Rigidbody3D()), (_sphere, new SphereCollider3D { Radius = 0.25f }));
        ulong log = Spawn(new Vector3(2f, 3f, 0f), Vector3.One, (_rigidbody, new Rigidbody3D()), (_capsule, new CapsuleCollider3D { Radius = 0.2f, Height = 2f, Direction = CapsuleDirection3D.X }));
        ulong post = Spawn(new Vector3(6f, 3f, 0f), Vector3.One, (_rigidbody, new Rigidbody3D { Freeze = Freeze3D.RotationX | Freeze3D.RotationZ }), (_capsule, new CapsuleCollider3D { Radius = 0.2f, Height = 2f }));
        ulong offset = Spawn(new Vector3(10f, 3f, 0f), Vector3.One, (_rigidbody, new Rigidbody3D()), (_box, CrateBox with { Offset = new Vector3(0f, 0.5f, 0f) }));

        Run(150);
        Assert.InRange(Y(tall), 0.72f, 0.75f);
        Assert.InRange(Y(ball), 0.83f, 0.86f);
        Assert.InRange(Y(log), 0.28f, 0.31f);
        Assert.InRange(X(log), 1.99f, 2.01f);
        Assert.InRange(Y(post), 1.08f, 1.11f);
        Assert.InRange(Y(offset), -0.09f, -0.06f);
    }

    /// <summary>
    /// A collider turned lies as it is turned: a body of a small box and a capsule lying along X under
    /// it, two colliders, rests on the capsule lying; and an upright capsule its entity turns on its
    /// side, scaled twice across its depth, rests on a radius twice its own.
    /// </summary>
    [Fact]
    public void TurnedCollidersLieAsTheyAreTurned()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong cart = Spawn(new Vector3(0f, 2f, 0f), (_rigidbody, new Rigidbody3D { Freeze = Freeze3D.RotationX | Freeze3D.RotationY | Freeze3D.RotationZ }), (_box, new BoxCollider3D { Size = new Vector3(0.2f) }));
        Under(cart, new Vector3(0f, -0.3f, 0f), (_capsule, new CapsuleCollider3D { Radius = 0.1f, Height = 2f, Direction = CapsuleDirection3D.X }));
        ulong post = Spawn(new Vector3(5f, 2f, 0f), new Vector3(1f, 1f, 2f), (_rigidbody, new Rigidbody3D()), (_capsule, new CapsuleCollider3D { Radius = 0.2f, Height = 2f }));
        Turn(post, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f));

        Run(150);
        Assert.InRange(Y(cart), 0.49f, 0.51f);
        Assert.InRange(Y(post), 0.49f, 0.51f);
    }

    /// <summary>A Rigidbody 3D that says Use Auto Mass weighs its colliders' volumes times their densities, and says it in Mass.</summary>
    [Fact]
    public void AutoMassIsTheCollidersVolumesTimesTheirDensities()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong block = Spawn(Vector3.Zero, (_rigidbody, new Rigidbody3D { UseAutoMass = true }), (_box, new BoxCollider3D { Size = new Vector3(2f, 1f, 1f), Density = 3f }));
        Run(1);
        Assert.Equal(6f, Body(block).Mass, 0.001f);

        _physics.AddImpulse(block, new Vector3(6f, 0f, 0f));
        Run(1);
        Assert.InRange(Body(block).LinearVelocity.X, 0.999f, 1.001f);
    }

    /// <summary>
    /// Ground moved by code is where it is now, a crate that rested on it falling after it; ground made
    /// where a crate sleeps lifts it; and what changes nothing about a body's colliders makes nothing again.
    /// </summary>
    [Fact]
    public void GroundMovedIsWhereItIsNowAndWhatSleepsIsWoken()
    {
        ulong ground = Ground(Vector3.Zero, new Vector3(4f, 0.2f, 4f));
        ulong crate = Crate(new Vector3(0f, 1f, 0f));
        Run(240);
        float resting = Y(crate);
        Assert.InRange(resting, 0.40f, 0.43f);
        int made = _physics.Bodies.ShapesMade;
        Run(5);
        Assert.Equal(made, _physics.Bodies.ShapesMade);

        Transform lowered = _world.ReadTransform(ground)!.Value;
        lowered.TranslationY = -1f;
        _world.WriteTransform(ground, lowered);
        _world.RunBevyFrame();
        Run(60);
        Assert.InRange(Y(crate), -0.60f, -0.57f);

        // The matrix changed so the crate's layer meets the ground no more: it falls through.
        _world.SetLayer(crate, 3);
        Run(30);
        float onLayer = Y(crate);
        Assert.InRange(onLayer, -0.60f, -0.57f);
        _world.Settings<Physics3DSettings>().Collisions.Set(3, 0, meet: false);
        Run(30);
        Assert.True(Y(crate) < onLayer - 1f, "fell through ground its layer no longer meets");
    }

    /// <summary>
    /// What sleeps is woken where what holds it changes: a crate on a Static Rigidbody 3D moved down
    /// falls after it, and one on a shelf made Dynamic falls with it; one on ground made smaller under
    /// it falls off; and one where new ground is made, or ground beside it grows into it, is lifted out
    /// of it.
    /// </summary>
    [Fact]
    public void WhatSleepsIsWokenWhereWhatHoldsItChanges()
    {
        ulong shelf = Spawn(new Vector3(0f, 0f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.2f, 4f) }));
        ulong onShelf = Crate(new Vector3(0f, 0.43f, 0f));
        ulong table = Ground(new Vector3(10f, 0f, 0f), new Vector3(4f, 0.2f, 4f));
        ulong onTable = Crate(new Vector3(10f, 0.43f, 0f));
        Ground(new Vector3(20f, 0f, 0f), new Vector3(4f, 0.2f, 4f));
        ulong onFloor = Crate(new Vector3(20f, 0.43f, 0f));
        Ground(new Vector3(30f, 0f, 0f), new Vector3(4f, 0.2f, 4f));
        ulong beside = Ground(new Vector3(33f, 0.3f, 0f), new Vector3(1f, 0.2f, 1f));
        ulong besideIt = Crate(new Vector3(30f, 0.43f, 0f));
        ulong loose = Spawn(new Vector3(40f, 2f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.2f, 4f) }));
        ulong onLoose = Crate(new Vector3(40f, 2.43f, 0f));
        Run(240);
        Assert.InRange(Y(onShelf), 0.40f, 0.43f);
        Assert.InRange(Y(onLoose), 2.40f, 2.43f);

        Rigidbody3D falling = Body(loose);
        falling.Type = BodyType3D.Dynamic;
        Write(loose, falling);
        Put(beside, _box.Id, new BoxCollider3D { Size = new Vector3(8f, 0.2f, 1f) });

        Transform lowered = _world.ReadTransform(shelf)!.Value;
        lowered.TranslationY = -1f;
        _world.WriteTransform(shelf, lowered);
        Put(table, _box.Id, new BoxCollider3D { Size = new Vector3(4f, 0.2f, 4f), Offset = new Vector3(5f, 0f, 0f) });
        Spawn(new Vector3(20f, 0.3f, 0f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.2f, 4f) }));
        Run(60);

        Assert.InRange(Y(onShelf), -0.60f, -0.57f);
        Assert.True(Y(onTable) < -1f, $"fell off the table made smaller: {Y(onTable)}");
        Assert.True(Y(onFloor) > 0.6f, $"lifted out of the ground made under it: {Y(onFloor)}");
        Assert.True(Y(besideIt) > 0.6f, $"lifted out of the ground grown into it: {Y(besideIt)}");
        Assert.True(Y(onLoose) < 1.5f, $"fell with the shelf made Dynamic: {Y(onLoose)}");
    }

    /// <summary>A kinematic body moving pushes a dynamic one in its way, and is not slowed by it.</summary>
    [Fact]
    public void AKinematicBodyPushesWhatIsInItsWay()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong crate = Crate(new Vector3(0f, 0.42f, 0f));
        ulong pusher = Spawn(new Vector3(-2f, 0.6f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Kinematic, LinearVelocity = new Vector3(1f, 0f, 0f) }), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 0.6f, 2f) }));
        Run(180);
        Assert.InRange(X(pusher), 0.99f, 1.01f);
        Assert.True(X(crate) > 1.2f, $"pushed along to {X(crate)}");
    }

    /// <summary>
    /// A tower of ten crates and a pyramid of fifteen stand, still, where they were stacked, each resting
    /// as little into what is under it as the settings allow.
    /// </summary>
    [Theory]
    [InlineData(0.02f)]
    [InlineData(0.01f)]
    [InlineData(0.005f)]
    public void StacksStand(float penetration)
    {
        _world.Settings<Physics3DSettings>().AllowedPenetration = penetration;
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        var tower = new List<ulong>();
        for (int at = 0; at < 10; at++)
        {
            tower.Add(Crate(new Vector3(0f, 0.42f + (at * 0.64f), 0f)));
        }

        var pyramid = new List<ulong>();
        for (int row = 0; row < 5; row++)
        {
            for (int at = 0; at < 5 - row; at++)
            {
                pyramid.Add(Crate(new Vector3(5f + ((at - ((4 - row) / 2f)) * 0.66f), 0.42f + (row * 0.64f), 0f)));
            }
        }

        Run(360);
        for (int at = 0; at < tower.Count; at++)
        {
            Assert.InRange(X(tower[at]), -0.02f, 0.02f);
            Assert.InRange(Z(tower[at]), -0.02f, 0.02f);
            Assert.InRange(Y(tower[at]), 0.42f + (at * 0.64f) - ((at + 1) * (penetration + 0.002f)), 0.42f + (at * 0.64f) + 0.001f);
            Assert.True(Body(tower[at]).LinearVelocity.Length() < 0.01f, $"crate {at} still: {Body(tower[at]).LinearVelocity}");
        }

        ulong top = pyramid[^1];
        Assert.InRange(X(top), 4.98f, 5.02f);
        Assert.True(Y(top) > 0.42f + (4 * 0.64f) - (5 * (penetration + 0.002f)), $"the pyramid's top at {Y(top)}");
    }

    /// <summary>
    /// A picked box is drawn in collider green at its twelve edges, where its entity's place, scale and
    /// offset put them; a picked sphere as three circles round its middle at its radius, scaled by its
    /// entity's largest scale; a capsule as a circle round each end and two outlines along it; and a
    /// collider not picked not at all.
    /// </summary>
    [Fact]
    public void PickedCollidersAreDrawn()
    {
        ulong box = Spawn(new Vector3(10f, 5f, 0f), new Vector3(2f, 1f, 1f), (_box, new BoxCollider3D { Size = new Vector3(2f, 1f, 4f), Offset = new Vector3(0.5f, 0f, 0f) }), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }));
        ulong sphere = Spawn(new Vector3(-30f, 0f, 0f), new Vector3(1f, 3f, 1f), (_sphere, new SphereCollider3D { Radius = 0.5f }), (_capsule, new CapsuleCollider3D { Radius = 0.25f, Height = 0f }));
        Spawn(new Vector3(60f, 0f, 0f), (_sphere, new SphereCollider3D()));
        ulong capsule = Spawn(new Vector3(0f, 40f, 0f), (_capsule, new CapsuleCollider3D { Radius = 1f, Height = 6f, Direction = CapsuleDirection3D.Z }));
        using var editing = new Schedule(_world) { DrawsGizmos = true };
        editing.AddPlugin(new Physics3DGizmos());

        // A box 4 wide (2 scaled by 2), 1 high and 4 deep, its middle 1 along X from the entity's.
        _world.Select([box], new ulong[1]);
        editing.Run(Step);
        List<GizmoSegment> lines = [];
        Assert.Equal(12, editing.Drawn(lines));
        Assert.All(lines, line => Assert.Equal(Physics3DGizmos.Green, line.FromColor));
        Assert.All(lines, line => Assert.True(
            MathF.Abs(line.From.X - 11f) <= 2.001f && MathF.Abs(line.From.Y - 5f) <= 0.501f && MathF.Abs(line.From.Z) <= 2.001f,
            $"a corner of the box: {line.From}"));
        Assert.Contains(lines, line => line.From == new Vector3(9f, 4.5f, -2f) && line.To == new Vector3(13f, 4.5f, -2f));

        // A sphere 1.5 round (0.5 scaled by 3), as three circles of 32 lines; and a capsule no longer
        // than it is wide, a sphere too.
        _world.Select([sphere], new ulong[1]);
        editing.Run(Step);
        lines.Clear();
        Assert.Equal(96 + 96, editing.Drawn(lines));
        Assert.Equal(96, lines.Count(line => MathF.Abs(Vector3.Distance(line.From, new Vector3(-30f, 0f, 0f)) - 1.5f) < 0.001f));

        // A capsule 6 long lying along Z, radius 1: two end circles and two outlines of 26 lines each,
        // every point within a radius of the line between its ends' middles.
        _world.Select([capsule], new ulong[1]);
        editing.Run(Step);
        lines.Clear();
        Assert.Equal(64 + 52, editing.Drawn(lines));
        Assert.All(lines, line =>
        {
            Vector3 point = line.From - new Vector3(0f, 40f, 0f);
            float along = Math.Clamp(point.Z, -2f, 2f);
            Assert.InRange(Vector3.Distance(point, new Vector3(0f, 0f, along)), 0.999f, 1.001f);
        });

        _world.Select([], []);
        editing.Run(Step);
        lines.Clear();
        Assert.Equal(0, editing.Drawn(lines));
    }

    /// <summary>
    /// A collider the editor adds to an entity fits what it draws - a box its size, a sphere round
    /// it, a capsule along its longest side - each offset to its middle; and one added to an entity
    /// that draws nothing keeps its defaults.
    /// </summary>
    [Fact]
    public void CollidersAddedInTheEditorFitWhatTheEntityDraws()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        Physics3DSettings.Register(world);
        PhysicsMaterial3D.Register(world);
        ComponentType<BoxCollider3D> box = BoxCollider3D.Register(world);
        ComponentType<SphereCollider3D> sphere = SphereCollider3D.Register(world);
        ComponentType<CapsuleCollider3D> capsule = CapsuleCollider3D.Register(world);
        CylinderCollider3D.Register(world);
        using var editing = new Schedule(world);
        editing.AddPlugin(new Colliders3DFitting());

        // A block one across, a half high and three deep, from the entity's origin.
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 2);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        batch.GetSpan<Transform>(0)[1] = Transform.Identity;
        (ulong drawn, ulong bare) = (batch.Entities[0], batch.Entities[1]);
        world.Apply(commands);
        MeshId mesh = world.CreateMesh(new MeshData
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 1f, 0.5f, 0f, 0f, 0.5f, 3f],
            Indices = [0, 1, 2, 0, 2, 3],
        });
        commands = world.CreateCommandBuffer();
        commands.SetMesh(drawn, mesh, world.CreateMaterial(MaterialSpec.Default));
        world.Apply(commands);
        world.RunBevyFrame();

        T Added<T>(ulong entity, ComponentType<T> type)
            where T : unmanaged
        {
            world.AddComponent(entity, type.Id);
            world.FillAddedInEditor(entity, type.Id);
            Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
            world.ReadComponent(entity, type.Id, bytes);
            return MemoryMarshal.Read<T>(bytes);
        }

        var middle = new Vector3(0.5f, 0.25f, 1.5f);
        BoxCollider3D fitted = Added(drawn, box);
        Assert.Equal((new Vector3(1f, 0.5f, 3f), middle), (fitted.Size, fitted.Offset));
        SphereCollider3D round = Added(drawn, sphere);
        Assert.Equal((1.5f, middle), (round.Radius, round.Offset));
        CapsuleCollider3D lying = Added(drawn, capsule);
        Assert.Equal((CapsuleDirection3D.Z, 0.5f, 3f, middle), (lying.Direction, lying.Radius, lying.Height, lying.Offset));

        Assert.Equal(new BoxCollider3D().Size, Added(bare, box).Size);
        Assert.Equal(new CapsuleCollider3D().Height, Added(bare, capsule).Height);
    }

    /// <summary>A box with no depth, round a plane, is ground half a centimeter either side of it: a crate rests on it as on any.</summary>
    [Fact]
    public void ABoxWithNoDepthIsGround()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0f, 20f));
        ulong crate = Crate(new Vector3(0f, 1f, 0f));
        Run(120);
        Assert.InRange(Y(crate), 0.318f, 0.326f);
    }

    /// <summary>
    /// A Static Rigidbody 3D made Dynamic falls and lands on the ground, as a dynamic body meets what
    /// does not move; and a gravity scale and a damping changed as it falls are taken up the next step.
    /// </summary>
    [Fact]
    public void ABodysSettingsChangedByCodeAreTakenUp()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 3f, 0f), type: BodyType3D.Static);
        Run(10);
        Assert.Equal(3f, Y(crate));

        Rigidbody3D body = Body(crate);
        body.Type = BodyType3D.Dynamic;
        Write(crate, body);
        Run(10);
        Assert.True(Y(crate) < 3f, "falling");

        body = Body(crate);
        body.GravityScale = 0f;
        Write(crate, body);
        Run(1);
        float speed = Body(crate).LinearVelocity.Y;
        Run(5);
        Assert.Equal(speed, Body(crate).LinearVelocity.Y, 0.0001f);

        body = Body(crate);
        body.LinearDamping = 10f;
        Write(crate, body);
        Run(30);
        Assert.InRange(Body(crate).LinearVelocity.Y, -0.05f, 0f);

        body = Body(crate);
        body.GravityScale = 1f;
        body.LinearDamping = 0f;
        Write(crate, body);
        Run(120);
        Assert.InRange(Y(crate), 0.40f, 0.43f);
    }

    /// <summary>A Rigidbody 3D with no collider is pulled and pushed as one of its mass, and turned as a ball of it a meter across.</summary>
    [Fact]
    public void ABodyWithNoColliderStillMoves()
    {
        ulong bare = Spawn(new Vector3(0f, 5f, 0f), (_rigidbody, new Rigidbody3D { Mass = 2f, AngularDamping = 0f }));
        Run(30);
        Assert.InRange(Body(bare).LinearVelocity.Y, -9.81f * 31f / 60f, -9.81f * 29f / 60f);

        // A ball's inertia, 0.4 m r^2, with r half a meter: a turning impulse of 0.2 turns it a radian a second.
        _physics.AddAngularImpulse(bare, new Vector3(0f, 0.2f, 0f));
        Run(1);
        Assert.InRange(Body(bare).AngularVelocity.Y, 57f, 57.6f);
    }

    /// <summary>
    /// Where a collider under a body lands in the body's units: a child turned a quarter about X,
    /// moved and scaled, its capsule lying along X kept along X, turned with it, scaled by the child.
    /// </summary>
    [Fact]
    public void AColliderUnderATurnedChildIsPlacedByTheTransformsBetween()
    {
        Quaternion quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
        Transform child = Transform.Identity;
        child.TranslationX = 1f;
        child.TranslationY = 2f;
        child.TranslationZ = 0.5f;
        child.Rotation = quarter;
        child.ScaleX = 2f;
        Frame3D frame = Frame3D.Of(child).Then(Frame3D.Scaled(new Vector3(1f, 1f, 3f)));
        (Vector3 scale, Quaternion rotation, Vector3 offset) = frame.Parts();

        // The child's Y lands along the body's Z, scaled by its 3; its X stays X, scaled by 2.
        Assert.Equal(2f, scale.X, 0.0001f);
        Assert.Equal(3f, scale.Y, 0.0001f);
        Assert.Equal(1f, scale.Z, 0.0001f);
        Assert.Equal(new Vector3(1f, 2f, 1.5f), offset);
        Vector3 y = Vector3.Transform(Vector3.UnitY, rotation);
        Assert.Equal(1f, y.Z, 0.0001f);

        // A capsule lying along the child's X: still along X in the body, turned with the child.
        ShapeSpec3D lying = new ShapeSpec3D(ShapeKind3D.Capsule, new Vector3(0.5f, 1f, 0f), new Vector3(0f, 1f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f), false, default)
            .Placed(rotation, offset);
        Vector3 along = Vector3.Transform(Vector3.UnitY, lying.Rotation);
        Assert.Equal(1f, MathF.Abs(along.X), 0.0001f);
        Assert.Equal(new Vector3(1f, 2f, 2.5f), lying.Position, new Vector3Within(0.0001f));
    }

    /// <summary>The same bodies made in the same order and stepped as many times end bit for bit where they ended before.</summary>
    [Fact]
    public void TheSameStepsGiveTheSameBodies()
    {
        float[] first = Pile();
        using var again = new Physics3DTests();
        float[] second = again.Pile();
        Assert.Equal(first, second);
    }

    /// <summary>A pile of crates dropped onto ground, turned and stepped two seconds; where each ended and how it was turned.</summary>
    private float[] Pile()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        var crates = new List<ulong>();
        for (int at = 0; at < 12; at++)
        {
            ulong crate = Crate(new Vector3((at % 3) * 0.3f, 1f + (at * 0.7f), (at % 2) * 0.25f));
            Transform turned = _world.ReadTransform(crate)!.Value;
            Quaternion turn = Quaternion.CreateFromYawPitchRoll(at * 0.3f, at * 0.2f, at * 0.1f);
            turned.Rotation = turn;
            _world.WriteTransform(crate, turned);
            crates.Add(crate);
        }

        _world.RunBevyFrame();
        Run(120);
        var ended = new List<float>();
        foreach (ulong crate in crates)
        {
            Transform at = _world.ReadTransform(crate)!.Value;
            ended.AddRange([at.TranslationX, at.TranslationY, at.TranslationZ, at.RotationX, at.RotationY, at.RotationZ, at.RotationW]);
        }

        return [.. ended];
    }

    private void Run(int steps)
    {
        for (int at = 0; at < steps; at++)
        {
            _schedule.Run(Step);
            _world.RunBevyFrame();
            _schedule.RunFixed(Step);
            _world.RunBevyFrame();
        }
    }

    private float X(ulong entity) => _world.ReadTransform(entity)!.Value.TranslationX;

    private float Y(ulong entity) => _world.ReadTransform(entity)!.Value.TranslationY;

    private float Z(ulong entity) => _world.ReadTransform(entity)!.Value.TranslationZ;

    private Vector3 Translation(ulong entity) => new(X(entity), Y(entity), Z(entity));

    private Quaternion Rotation(ulong entity)
    {
        Transform at = _world.ReadTransform(entity)!.Value;
        return new Quaternion(at.RotationX, at.RotationY, at.RotationZ, at.RotationW);
    }

    /// <summary>How far an entity is turned about <paramref name="axis"/>, in degrees, anticlockwise looking down it.</summary>
    private float AngleAbout(ulong entity, Vector3 axis)
    {
        Quaternion turn = Rotation(entity);
        float along = Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis);
        return 2f * MathF.Atan2(along, turn.W) * (180f / MathF.PI);
    }

    private ulong Ground(Vector3 at, Vector3 size) => Spawn(at, (_box, new BoxCollider3D { Size = size }));

    private void Turn(ulong entity, Quaternion turn)
    {
        Transform turned = _world.ReadTransform(entity)!.Value;
        turned.Rotation = turn;
        _world.WriteTransform(entity, turned);
        _world.RunBevyFrame();
    }

    private ulong Crate(Vector3 at, float mass = 1f, BodyType3D type = BodyType3D.Dynamic, bool interpolate = false) =>
        Spawn(
            at,
            (_rigidbody, new Rigidbody3D { Type = type, Mass = mass, GravityScale = 1f, AngularDamping = 0.05f, Interpolate = interpolate ? Interpolation3D.Interpolate : Interpolation3D.None }),
            (_box, CrateBox));

    private ulong Spawn<TA>(Vector3 at, (ComponentType<TA> Type, TA Value) a)
        where TA : unmanaged
    {
        ulong entity = Placed(at, Vector3.One, a.Type.Id);
        Put(entity, a.Type.Id, a.Value);
        return entity;
    }

    private ulong Spawn<TA, TB>(Vector3 at, (ComponentType<TA> Type, TA Value) a, (ComponentType<TB> Type, TB Value) b)
        where TA : unmanaged
        where TB : unmanaged =>
        Spawn(at, Vector3.One, a, b);

    private ulong Spawn<TA, TB>(Vector3 at, Vector3 scale, (ComponentType<TA> Type, TA Value) a, (ComponentType<TB> Type, TB Value) b)
        where TA : unmanaged
        where TB : unmanaged
    {
        ulong entity = Placed(at, scale, a.Type.Id, b.Type.Id);
        Put(entity, a.Type.Id, a.Value);
        Put(entity, b.Type.Id, b.Value);
        return entity;
    }

    /// <summary>An entity under <paramref name="parent"/>, its Transform putting it <paramref name="at"/> in the parent's units.</summary>
    private ulong Under<TA>(ulong parent, Vector3 at, (ComponentType<TA> Type, TA Value) a)
        where TA : unmanaged
    {
        ulong child = Spawn(at, a);
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.SetParent(child, parent);
        _world.Apply(commands);
        _world.RunBevyFrame();
        return child;
    }

    private ulong Placed(Vector3 at, Vector3 scale, params ComponentId[] components)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, .. components]), 1);
        Transform placed = Transform.Identity;
        placed.TranslationX = at.X;
        placed.TranslationY = at.Y;
        placed.TranslationZ = at.Z;
        placed.ScaleX = scale.X;
        placed.ScaleY = scale.Y;
        placed.ScaleZ = scale.Z;
        batch.GetSpan<Transform>(0)[0] = placed;
        ulong entity = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        return entity;
    }

    private void Put<T>(ulong entity, ComponentId component, T value)
        where T : unmanaged =>
        _world.WriteComponent(entity, component, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));

    private Rigidbody3D Body(ulong entity)
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<Rigidbody3D>()];
        _world.ReadComponent(entity, _rigidbody.Id, bytes);
        return MemoryMarshal.Read<Rigidbody3D>(bytes);
    }

    private void Write(ulong entity, Rigidbody3D body) => Put(entity, _rigidbody.Id, body);

    /// <summary>Two points the same within a distance along each axis.</summary>
    private sealed class Vector3Within(float within) : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Abs(a - b) is var apart && apart.X <= within && apart.Y <= within && apart.Z <= within;

        public int GetHashCode(Vector3 point) => 0;
    }
}
