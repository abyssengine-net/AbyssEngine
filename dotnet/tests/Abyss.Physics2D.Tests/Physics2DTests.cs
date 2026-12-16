using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// Physics 2D playing: a body falling under gravity onto ground and resting there; layers that do not
/// meet, and a trigger, passed through; a velocity set by code, an impulse to a body of a mass, a
/// teleport and a kinematic move; a bouncy material bouncing; a body taken away; and one drawn between
/// steps.
/// </summary>
public sealed partial class Physics2DTests : IDisposable
{
    private const float Step = 1f / 60f;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-physics2d-{Guid.NewGuid():N}");
    private readonly World _world;
    private readonly Schedule _schedule;
    private readonly Physics2D _physics;
    private readonly ComponentType<Rigidbody2D> _rigidbody;
    private readonly ComponentType<BoxCollider2D> _box;
    private readonly ComponentType<CircleCollider2D> _circle;
    private readonly ComponentType<CapsuleCollider2D> _capsule;
    private readonly ComponentType<PolygonCollider2D> _polygon;
    private readonly ComponentType<EdgeCollider2D> _edge;
    private readonly ComponentType<CharacterController2D> _character;
    private readonly ComponentType<HingeJoint2D> _hinge;
    private readonly ComponentType<SliderJoint2D> _slider;
    private readonly ComponentType<WheelJoint2D> _wheel;
    private readonly ComponentType<DistanceJoint2D> _distance;
    private readonly ComponentType<SpringJoint2D> _spring;
    private readonly ComponentType<FixedJoint2D> _fixed;
    private readonly ComponentType<PlatformEffector2D> _platform;

    public Physics2DTests()
    {
        _world = World.Create();
        Physics2DSettings.Register(_world);
        PhysicsMaterial2D.Register(_world);
        _rigidbody = Rigidbody2D.Register(_world);
        _box = BoxCollider2D.Register(_world);
        _circle = CircleCollider2D.Register(_world);
        _capsule = CapsuleCollider2D.Register(_world);
        _polygon = PolygonCollider2D.Register(_world);
        _edge = EdgeCollider2D.Register(_world);
        TilemapCollider2D.Register(_world);
        _character = CharacterController2D.Register(_world);
        _hinge = HingeJoint2D.Register(_world);
        _slider = SliderJoint2D.Register(_world);
        _wheel = WheelJoint2D.Register(_world);
        _distance = DistanceJoint2D.Register(_world);
        _spring = SpringJoint2D.Register(_world);
        _fixed = FixedJoint2D.Register(_world);
        _platform = PlatformEffector2D.Register(_world);
        _schedule = new Schedule(_world);
        _schedule.AddPlugin(new Physics2DPlugin());
        _physics = _world.Services.Get<Physics2D>();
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

    /// <summary>A crate 0.64 meters across falls under the default gravity onto ground 0.2 deep and rests on it, its middle 0.42 up.</summary>
    [Fact]
    public void ABodyFallsOntoGroundAndRests()
    {
        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong crate = Crate(new Vector2(0f, 2f));

        Run(120);

        Transform at = _world.ReadTransform(crate)!.Value;
        Assert.InRange(at.TranslationY, 0.41f, 0.43f);
        Assert.InRange(Body(crate).LinearVelocity.Y, -0.01f, 0.01f);
        Assert.InRange(at.TranslationX, -0.01f, 0.01f);
    }

    /// <summary>
    /// A pyramid of crates a ball is thrown into ends in the same bits on every processor: where any one rounding
    /// differs, such as a multiply and an add fused into one, the tumble that follows ends elsewhere. What Box2D gives
    /// back is compared, its positions and velocities; a turn reaches the Transform through the platform's own
    /// trigonometry. A Box2D update that changes its solver changes the value, to be taken again once two platforms agree.
    /// </summary>
    [Fact]
    public void AWorldStepsToTheSameBitsOnEveryProcessor()
    {
        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        List<ulong> bodies = [];
        for (int row = 0; row < 6; row++)
        {
            for (int column = 0; column < 6 - row; column++)
            {
                bodies.Add(Crate(new Vector2(-1.75f + (row * 0.35f) + (column * 0.7f), 0.42f + (row * 0.66f))));
            }
        }

        bodies.Add(Spawn(
            new Vector2(-6f, 1.5f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 3f, GravityScale = 1f, LinearVelocity = new Vector2(9f, 2f) }),
            (_circle, new CircleCollider2D { Radius = 0.3f })));

        Run(300);

        ulong hash = 14695981039346656037;
        foreach (ulong body in bodies)
        {
            Transform at = _world.ReadTransform(body)!.Value;
            Rigidbody2D moving = Body(body);
            foreach (float value in (ReadOnlySpan<float>)[at.TranslationX, at.TranslationY, moving.LinearVelocity.X, moving.LinearVelocity.Y, moving.AngularVelocity])
            {
                hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(value)) * 1099511628211;
            }
        }

        Assert.Equal("9e1464cfc488ce1a", hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>A crate on a layer the matrix says does not meet Default falls through the ground; a trigger is fallen through too.</summary>
    [Fact]
    public void LayersThatDoNotMeetAndTriggersArePassedThrough()
    {
        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong ghost = Crate(new Vector2(-2f, 2f));
        _world.SetLayer(ghost, 8);
        _world.Settings<Physics2DSettings>().Collisions.Set(8, 0, meet: false);
        ulong solid = Crate(new Vector2(2f, 2f));

        ulong trigger = Spawn(new Vector2(15f, 0f), (_box, new BoxCollider2D { Size = new Vector2(4f, 0.2f), IsTrigger = true }));
        ulong falling = Crate(new Vector2(15f, 2f));

        Run(120);

        Assert.True(_world.ReadTransform(ghost)!.Value.TranslationY < -1f, "on a layer that does not meet the ground");
        Assert.InRange(_world.ReadTransform(solid)!.Value.TranslationY, 0.41f, 0.43f);
        Assert.True(_world.ReadTransform(falling)!.Value.TranslationY < -1f, "the ground under it a trigger");
        Assert.NotEqual(0ul, trigger);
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
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong sliding = Crate(new Vector2(0f, 0f));
        Run(1);
        Rigidbody2D body = Body(sliding);
        body.LinearVelocity = new Vector2(1f, 0f);
        Write(sliding, body);
        Run(60);
        Assert.InRange(_world.ReadTransform(sliding)!.Value.TranslationX, 0.98f, 1.02f);

        ulong heavy = Crate(new Vector2(0f, 5f), mass: 2f);
        Run(1);
        _physics.AddImpulse(heavy, new Vector2(0f, 0.5f));
        Run(1);
        Assert.InRange(Body(heavy).LinearVelocity.Y, 0.249f, 0.251f);

        Transform moved = _world.ReadTransform(heavy)!.Value;
        moved.TranslationX = 9f;
        _world.WriteTransform(heavy, moved);
        Run(1);
        Assert.InRange(_world.ReadTransform(heavy)!.Value.TranslationX, 8.99f, 9.01f);

        ulong platform = Crate(new Vector2(0f, -5f), type: BodyType2D.Kinematic);
        Run(1);
        _physics.MovePosition(platform, new Vector2(3f, -5f));
        Run(1);
        Assert.InRange(_world.ReadTransform(platform)!.Value.TranslationX, 2.99f, 3.01f);
        Run(5);
        Assert.InRange(_world.ReadTransform(platform)!.Value.TranslationX, 2.99f, 3.01f);
        Assert.Equal(Vector2.Zero, Body(platform).LinearVelocity);

        // Moved and turned in one step: both.
        _physics.MovePosition(platform, new Vector2(0f, -5f));
        _physics.MoveRotation(platform, 30f);
        Run(1);
        Assert.InRange(_world.ReadTransform(platform)!.Value.TranslationX, -0.01f, 0.01f);
        Assert.InRange(Angle(platform), 29.5f, 30.5f);
        Run(5);
        Assert.InRange(Angle(platform), 29.5f, 30.5f);
    }

    /// <summary>A ball of a material that bounces all the way rises again near to where it fell from; one of the default does not.</summary>
    [Fact]
    public void ABouncyMaterialBounces()
    {
        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, "bouncy.asset"), """{"abyssAsset": 1, "type": "Abyss.Physics2D.PhysicsMaterial2D", "fields": {"Friction": 0.4, "Bounciness": 1}}""");
        AssetDatabase database = AssetDatabase.Open(assets);
        _world.SceneLoader.Database = database;

        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong bouncy = Spawn(new Vector2(-2f, 3f), (_rigidbody, new Rigidbody2D()), (_circle, new CircleCollider2D { Radius = 0.16f, Material = new AssetRef<PhysicsMaterial2D>(database.IdOf("bouncy.asset")) }));
        ulong dull = Spawn(new Vector2(2f, 3f), (_rigidbody, new Rigidbody2D()), (_circle, new CircleCollider2D { Radius = 0.16f }));

        float highest = 0f;
        bool landed = false;
        for (int step = 0; step < 150; step++)
        {
            Run(1);
            float y = _world.ReadTransform(bouncy)!.Value.TranslationY;
            landed |= y < 0.4f;
            if (landed)
            {
                highest = MathF.Max(highest, y);
            }
        }

        Assert.True(landed, "it reached the ground");
        Assert.True(highest > 2f, $"it rose to {highest}");
        Assert.InRange(_world.ReadTransform(dull)!.Value.TranslationY, 0.25f, 0.27f);
    }

    /// <summary>A body whose Rigidbody 2D is taken away is ground where it was, a crate dropped on it resting on it, and one despawned is no body at all.</summary>
    [Fact]
    public void ABodyTakenAwayIsLetGoOf()
    {
        ulong crate = Crate(new Vector2(0f, 2f));
        Run(1);
        float before = _world.ReadTransform(crate)!.Value.TranslationY;
        Assert.True(before < 2f, "falling");

        _world.RemoveComponent(crate, _rigidbody.Id);
        Run(10);
        Assert.Equal(_world.ReadTransform(crate)!.Value.TranslationY, before);
        ulong dropped = Crate(new Vector2(0f, before + 2f));
        Run(90);
        Assert.InRange(_world.ReadTransform(dropped)!.Value.TranslationY, before + 0.63f, before + 0.65f);

        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.Despawn(crate);
        _world.Apply(commands);
        Run(2);
    }

    /// <summary>A body that asks to be drawn between steps is drawn, after a frame, where the step before the last left it, as no time has passed beyond the last step here.</summary>
    [Fact]
    public void AnInterpolatedBodyIsDrawnBetweenSteps()
    {
        ulong smooth = Crate(new Vector2(0f, 5f), interpolate: true);
        Run(4);
        float before = _world.ReadTransform(smooth)!.Value.TranslationY;
        Run(1);
        float stepped = _world.ReadTransform(smooth)!.Value.TranslationY;

        _schedule.Run(Step);
        float drawn = _world.ReadTransform(smooth)!.Value.TranslationY;
        Assert.True(drawn > stepped, $"drawn at {drawn}, behind the last step's {stepped}");
        Assert.InRange(drawn, before - 0.0001f, before + 0.0001f);

        ulong plain = Crate(new Vector2(2f, 5f));
        Run(5);
        float left = _world.ReadTransform(plain)!.Value.TranslationY;
        _schedule.Run(Step);
        Assert.Equal(left, _world.ReadTransform(plain)!.Value.TranslationY);
    }

    /// <summary>
    /// An interpolated body the game's fixed code turns after a step is drawn turned at once and stays turned, its place
    /// still drawn between steps; moved, it is drawn where code put it at once, and the steps after go on from there.
    /// </summary>
    [Fact]
    public void AnInterpolatedBodyMovedByFixedCodeIsWhereCodePutsIt()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong crate = Crate(Vector2.Zero, type: BodyType2D.Kinematic, interpolate: true);
        Write(crate, Body(crate) with { LinearVelocity = new Vector2(1f, 0f) });
        Run(10);

        float stepped = _world.ReadTransform(crate)!.Value.TranslationX;
        Transform turned = _world.ReadTransform(crate)!.Value;
        turned.Rotation = new System.Numerics.Quaternion(0f, 0f, MathF.Sin(0.25f), MathF.Cos(0.25f));
        _world.WriteTransform(crate, turned);
        _schedule.Run(Step);
        Assert.InRange(Angle(crate), 28.64f, 28.66f);
        Assert.True(_world.ReadTransform(crate)!.Value.TranslationX < stepped, "drawn behind the last step");
        Run(1);
        Assert.InRange(Angle(crate), 28.64f, 28.66f);
        Assert.InRange(_world.ReadTransform(crate)!.Value.TranslationX, stepped + Step - 0.0001f, stepped + Step + 0.0001f);

        Transform moved = _world.ReadTransform(crate)!.Value;
        moved.TranslationY = 3f;
        _world.WriteTransform(crate, moved);
        _schedule.Run(Step);
        Assert.InRange(_world.ReadTransform(crate)!.Value.TranslationY, 2.9999f, 3.0001f);
        Assert.InRange(_world.ReadTransform(crate)!.Value.TranslationX, moved.TranslationX - 0.0001f, moved.TranslationX + 0.0001f);
        Run(60);
        Assert.InRange(_world.ReadTransform(crate)!.Value.TranslationX, moved.TranslationX + 0.99f, moved.TranslationX + 1.01f);
        Assert.InRange(_world.ReadTransform(crate)!.Value.TranslationY, 2.99f, 3.01f);
    }

    /// <summary>
    /// Gravity changed as the game plays pulls from the next step; a body of gravity scale 0 is not
    /// pulled; and one damped slows of itself.
    /// </summary>
    [Fact]
    public void GravityAndDampingAreAsSaid()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong floating = Crate(new Vector2(0f, 0f));
        ulong unpulled = Spawn(new Vector2(5f, 0f), (_rigidbody, new Rigidbody2D { GravityScale = 0f }), (_box, CrateBox));
        ulong damped = Spawn(new Vector2(-5f, 0f), (_rigidbody, new Rigidbody2D { LinearDamping = 5f, LinearVelocity = new Vector2(1f, 0f) }), (_box, CrateBox));
        Run(30);
        Assert.InRange(_world.ReadTransform(floating)!.Value.TranslationY, -0.0001f, 0.0001f);

        _world.Settings<Physics2DSettings>().Gravity = new Vector2(0f, -9.81f);
        Run(30);
        Assert.True(_world.ReadTransform(floating)!.Value.TranslationY < -1f, "pulled once there is gravity");
        Assert.InRange(_world.ReadTransform(unpulled)!.Value.TranslationY, -0.0001f, 0.0001f);
        Assert.InRange(Body(damped).LinearVelocity.X, 0f, 0.05f);
    }

    /// <summary>A falling body made Kinematic by code stops where it is, as nothing pulls one, and falls again made Dynamic.</summary>
    [Fact]
    public void ABodysTypeChangedByCodeMovesAsItNowIs()
    {
        ulong crate = Crate(new Vector2(0f, 0f));
        Run(10);
        Rigidbody2D body = Body(crate);
        body.Type = BodyType2D.Kinematic;
        body.LinearVelocity = Vector2.Zero;
        Write(crate, body);
        Run(1);
        float held = _world.ReadTransform(crate)!.Value.TranslationY;
        Run(10);
        Assert.Equal(held, _world.ReadTransform(crate)!.Value.TranslationY);

        body = Body(crate);
        body.Type = BodyType2D.Dynamic;
        Write(crate, body);
        Run(10);
        Assert.True(_world.ReadTransform(crate)!.Value.TranslationY < held - 0.1f, "falling again");
    }

    /// <summary>
    /// A body turning at 90 degrees a second has turned a quarter in a second, and one frozen not at
    /// all; an angular impulse and a torque turn a body as its mass says, half as fast at twice it; a
    /// force pushes it as long as a step; and a kinematic body asked to turn has turned after a step.
    /// </summary>
    [Fact]
    public void BodiesTurnInDegreesAndAsTheirMassSays()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong turning = Spawn(new Vector2(0f, 0f), (_rigidbody, new Rigidbody2D { AngularDamping = 0f, AngularVelocity = 90f }), (_box, CrateBox));
        ulong frozen = Spawn(new Vector2(2f, 0f), (_rigidbody, new Rigidbody2D { AngularDamping = 0f, AngularVelocity = 90f, FreezeRotation = true }), (_box, CrateBox));
        ulong slowing = Spawn(new Vector2(4f, 0f), (_rigidbody, new Rigidbody2D { AngularDamping = 5f, AngularVelocity = 90f }), (_box, CrateBox));
        Run(60);
        Assert.InRange(Angle(turning), 89f, 91f);
        Assert.InRange(Body(turning).AngularVelocity, 89.9f, 90.1f);
        Assert.InRange(Angle(frozen), -0.01f, 0.01f);
        Assert.InRange(Body(slowing).AngularVelocity, 0f, 5f);

        // A crate of mass 1, 0.64 across, turns about its middle as (0.64^2 + 0.64^2) / 12 says.
        const float Inertia = 0.64f * 0.64f * 2f / 12f;
        const float QuarterTurn = MathF.PI / 2f;
        ulong light = Spawn(new Vector2(0f, 5f), (_rigidbody, new Rigidbody2D { AngularDamping = 0f }), (_box, CrateBox));
        ulong heavy = Spawn(new Vector2(2f, 5f), (_rigidbody, new Rigidbody2D { AngularDamping = 0f, Mass = 2f }), (_box, CrateBox));
        ulong twisted = Spawn(new Vector2(4f, 5f), (_rigidbody, new Rigidbody2D { AngularDamping = 0f }), (_box, CrateBox));
        ulong pushed = Spawn(new Vector2(6f, 5f), (_rigidbody, new Rigidbody2D()), (_box, CrateBox));
        Run(1);
        _physics.AddAngularImpulse(light, Inertia * QuarterTurn);
        _physics.AddAngularImpulse(heavy, Inertia * QuarterTurn);
        _physics.AddTorque(twisted, Inertia * QuarterTurn / Step);
        _physics.AddForce(pushed, new Vector2(1f / Step, 0f));
        Run(1);
        Assert.InRange(Body(light).AngularVelocity, 89f, 91f);
        Assert.InRange(Body(heavy).AngularVelocity, 44.5f, 45.5f);
        Assert.InRange(Body(twisted).AngularVelocity, 89f, 91f);
        Assert.InRange(Body(pushed).LinearVelocity.X, 0.99f, 1.01f);

        ulong door = Crate(new Vector2(0f, -5f), type: BodyType2D.Kinematic);
        Run(1);
        _physics.MoveRotation(door, 30f);
        Run(1);
        Assert.InRange(Angle(door), 29.5f, 30.5f);
    }

    /// <summary>Ground moved by code is where it is now, a body on it falling after it; and ground despawned is fallen through.</summary>
    [Fact]
    public void GroundMovedOrTakenAwayIsWhereItIsNow()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong crate = Crate(new Vector2(0f, 1f));
        Run(60);
        Assert.InRange(_world.ReadTransform(crate)!.Value.TranslationY, 0.41f, 0.43f);

        Transform lowered = _world.ReadTransform(ground)!.Value;
        lowered.TranslationY = -2f;
        _world.WriteTransform(ground, lowered);
        Run(90);
        Assert.InRange(_world.ReadTransform(crate)!.Value.TranslationY, -1.59f, -1.57f);

        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.Despawn(ground);
        _world.Apply(commands);
        Run(30);
        Assert.True(_world.ReadTransform(crate)!.Value.TranslationY < -2.5f, "nothing under it");
    }

    /// <summary>
    /// Two layers that do not meet pass through each other while both meet the ground; and one the
    /// matrix stops meeting the ground as the game plays falls through it.
    /// </summary>
    [Fact]
    public void LayersMeetAsTheMatrixSaysAsItChanges()
    {
        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong lower = Crate(new Vector2(0f, 1f));
        ulong upper = Crate(new Vector2(0f, 3f));
        _world.SetLayer(lower, 8);
        _world.SetLayer(upper, 9);
        _world.Settings<Physics2DSettings>().Collisions.Set(8, 9, meet: false);
        Run(90);
        Assert.InRange(_world.ReadTransform(lower)!.Value.TranslationY, 0.41f, 0.43f);
        Assert.InRange(_world.ReadTransform(upper)!.Value.TranslationY, 0.41f, 0.43f);

        _world.Settings<Physics2DSettings>().Collisions.Set(8, 0, meet: false);
        Run(60);
        Assert.True(_world.ReadTransform(lower)!.Value.TranslationY < -1f, "its layer no longer meets the ground's");
        Assert.InRange(_world.ReadTransform(upper)!.Value.TranslationY, 0.41f, 0.43f);
    }

    /// <summary>
    /// Two bodies asleep over each other, on layers that do not meet and touching nothing else, are
    /// pushed apart once the matrix says the layers meet.
    /// </summary>
    [Fact]
    public void BodiesMadeToMeetAsTheySleepArePushedApart()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong left = Crate(new Vector2(0f, 0f));
        ulong right = Crate(new Vector2(0.3f, 0f));
        _world.SetLayer(left, 10);
        _world.SetLayer(right, 11);
        _world.Settings<Physics2DSettings>().Collisions.Set(10, 11, meet: false);
        Run(60);
        Assert.Equal(0.3f, _world.ReadTransform(right)!.Value.TranslationX - _world.ReadTransform(left)!.Value.TranslationX, 0.0001f);

        _world.Settings<Physics2DSettings>().Collisions.Set(10, 11, meet: true);
        Run(60);
        Assert.True(_world.ReadTransform(right)!.Value.TranslationX - _world.ReadTransform(left)!.Value.TranslationX > 0.6f, "pushed apart");
    }

    /// <summary>A crate sent sliding over the ground stops of the default friction, and slides on where the settings' default material is ice.</summary>
    [Fact]
    public void ACrateSlidesAsTheDefaultMaterialSays()
    {
        Ground(new Vector2(0f, 0f), new Vector2(40f, 0.2f));
        ulong rough = Crate(new Vector2(0f, 0.42f));
        Run(10);
        Rigidbody2D body = Body(rough);
        body.LinearVelocity = new Vector2(2f, 0f);
        Write(rough, body);
        Run(60);
        Assert.InRange(Body(rough).LinearVelocity.X, -0.01f, 0.01f);
        Assert.InRange(_world.ReadTransform(rough)!.Value.TranslationX, 0.1f, 1f);

        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, "ice.asset"), """{"abyssAsset": 1, "type": "Abyss.Physics2D.PhysicsMaterial2D", "fields": {"Friction": 0, "Bounciness": 0}}""");
        AssetDatabase database = AssetDatabase.Open(assets);
        _world.SceneLoader.Database = database;
        _world.Settings<Physics2DSettings>().DefaultMaterial = new AssetRef<PhysicsMaterial2D>(database.IdOf("ice.asset"));
        body = Body(rough);
        body.LinearVelocity = new Vector2(2f, 0f);
        Write(rough, body);
        Run(60);
        Assert.InRange(Body(rough).LinearVelocity.X, 1.99f, 2.01f);
    }

    /// <summary>
    /// Ground scaled is as big as it is drawn, and turned is turned; a capsule rests on its round end
    /// upright and on its side lying, and one no longer than it is wide as a ball; a polygon on its flat
    /// side; boxes and polygons lower by their offsets and higher by their edge radii; and a crate on an
    /// edge.
    /// </summary>
    [Fact]
    public void EveryColliderRestsAsItIsShaped()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(1f, 0.1f));
        Scale(ground, 20f, 2f);
        ulong upright = Spawn(new Vector2(-6f, 2f), (_rigidbody, new Rigidbody2D { FreezeRotation = true }), (_capsule, new CapsuleCollider2D { Size = new Vector2(0.32f, 0.96f) }));
        ulong lying = Spawn(new Vector2(-3f, 2f), (_rigidbody, new Rigidbody2D { FreezeRotation = true }), (_capsule, new CapsuleCollider2D { Size = new Vector2(0.96f, 0.32f), Direction = CapsuleDirection2D.Horizontal }));
        ulong ball = Spawn(new Vector2(-1f, 2f), (_rigidbody, new Rigidbody2D()), (_capsule, new CapsuleCollider2D { Size = new Vector2(0.4f, 0.3f), Offset = new Vector2(0f, 0.1f) }));
        var triangle = new PolygonCollider2D { Points = [new(-0.32f, -0.32f), new(0.32f, -0.32f), new(0f, 0.32f)], Offset = new Vector2(0f, 0.1f), EdgeRadius = 0.04f };
        ulong wedge = Spawn(new Vector2(3f, 2f), (_rigidbody, new Rigidbody2D()), (_polygon, triangle));
        Spawn(new Vector2(15f, 0f), (_edge, new EdgeCollider2D { Points = [new(-2f, 0f), new(2f, 0f)] }));
        ulong onEdge = Crate(new Vector2(15f, 2f));
        ulong rounded = Spawn(new Vector2(6f, 2f), (_rigidbody, new Rigidbody2D()), (_box, new BoxCollider2D { Size = new Vector2(0.64f, 0.64f), EdgeRadius = 0.04f }));
        ulong offset = Spawn(new Vector2(8f, 2f), (_rigidbody, new Rigidbody2D()), (_box, new BoxCollider2D { Size = new Vector2(0.64f, 0.64f), Offset = new Vector2(0f, 0.2f) }));

        // A post 4 high, turned a quarter: a floor 4 wide.
        ulong post = Ground(new Vector2(-15f, 0f), new Vector2(0.2f, 4f));
        Turn(post, 90f);
        ulong onPost = Crate(new Vector2(-15f, 3f));

        Run(120);

        Assert.InRange(_world.ReadTransform(upright)!.Value.TranslationY, 0.57f, 0.59f);
        Assert.InRange(_world.ReadTransform(lying)!.Value.TranslationY, 0.25f, 0.27f);
        Assert.InRange(_world.ReadTransform(ball)!.Value.TranslationY, 0.19f, 0.21f);
        Assert.InRange(_world.ReadTransform(wedge)!.Value.TranslationY, 0.35f, 0.37f);
        Assert.InRange(Angle(wedge), -1f, 1f);
        Assert.InRange(_world.ReadTransform(onEdge)!.Value.TranslationY, 0.31f, 0.33f);
        Assert.InRange(_world.ReadTransform(rounded)!.Value.TranslationY, 0.45f, 0.47f);
        Assert.InRange(_world.ReadTransform(offset)!.Value.TranslationY, 0.21f, 0.23f);
        Assert.InRange(_world.ReadTransform(onPost)!.Value.TranslationY, 0.41f, 0.43f);
    }

    /// <summary>
    /// What code changes wakes what rests, though Box2D lets it sleep: a body whose gravity scale is
    /// turned about rises; one taken from under another lets it fall; and ground put where a body
    /// sleeps pushes it out.
    /// </summary>
    [Fact]
    public void WhatCodeChangesWakesWhatRests()
    {
        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong floating = Crate(new Vector2(6f, 0.42f));
        ulong under = Crate(new Vector2(0f, 0.42f));
        ulong over = Crate(new Vector2(0f, 1.06f));
        ulong pushed = Crate(new Vector2(-6f, 0.42f));
        ulong step = Ground(new Vector2(50f, 0f), new Vector2(2f, 0.2f));
        Run(90);
        Assert.InRange(_world.ReadTransform(over)!.Value.TranslationY, 1.05f, 1.07f);

        Rigidbody2D body = Body(floating);
        body.GravityScale = -1f;
        Write(floating, body);

        Transform away = _world.ReadTransform(under)!.Value;
        away.TranslationX = 30f;
        _world.WriteTransform(under, away);

        Transform raised = _world.ReadTransform(step)!.Value;
        raised.TranslationX = -6f;
        raised.TranslationY = 0.15f;
        _world.WriteTransform(step, raised);

        Run(60);
        Assert.True(_world.ReadTransform(floating)!.Value.TranslationY > 1f, "pulled upwards");
        Assert.InRange(_world.ReadTransform(over)!.Value.TranslationY, 0.41f, 0.43f);
        Assert.InRange(_world.ReadTransform(pushed)!.Value.TranslationY, 0.56f, 0.58f);
    }

    /// <summary>
    /// A picked box is outlined in collider green at its corners, where its entity's place and offset
    /// put them; a picked circle around its middle at its radius, scaled as its entity is; a polygon
    /// round its points, an edge along them and a capsule round its two ends; and a collider not picked
    /// not at all.
    /// </summary>
    [Fact]
    public void PickedCollidersAreOutlined()
    {
        ulong box = Spawn(new Vector2(100f, 50f), (_box, new BoxCollider2D { Size = new Vector2(20f, 10f), Offset = new Vector2(5f, 0f) }));
        ulong circle = Spawn(new Vector2(-300f, 0f), (_circle, new CircleCollider2D { Radius = 8f }));
        Scale(circle, 2f, 2f);
        Spawn(new Vector2(600f, 0f), (_circle, new CircleCollider2D { Radius = 8f }));
        ulong polygon = Spawn(new Vector2(0f, 300f), (_polygon, new PolygonCollider2D { Points = [new(-10f, 0f), new(10f, 0f), new(0f, 10f)], Offset = new Vector2(0f, 5f) }));
        ulong edge = Spawn(new Vector2(0f, -300f), (_edge, new EdgeCollider2D { Points = [new(-50f, 0f), new(50f, 0f), new(50f, 20f)] }));
        ulong capsule = Spawn(new Vector2(400f, 0f), (_capsule, new CapsuleCollider2D { Size = new Vector2(20f, 60f) }));
        using var editing = new Schedule(_world) { DrawsGizmos = true };
        editing.AddPlugin(new Physics2DGizmos());

        _world.Select([box], new ulong[1]);
        editing.Run(Step);
        List<GizmoSegment> lines = [];
        Assert.Equal(4, editing.Drawn(lines));
        Assert.All(lines, line => Assert.Equal(Physics2DGizmos.Green, line.FromColor));
        Assert.Equal(
            [new Vector3(95f, 45f, 0f), new Vector3(115f, 45f, 0f), new Vector3(115f, 55f, 0f), new Vector3(95f, 55f, 0f)],
            lines.Select(line => line.From));

        _world.Select([circle], new ulong[1]);
        editing.Run(Step);
        lines.Clear();
        Assert.True(editing.Drawn(lines) > 8, "a circle is many lines");
        Assert.All(lines, line => Assert.InRange(Vector3.Distance(line.From, new Vector3(-300f, 0f, 0f)), 15.99f, 16.01f));

        _world.Select([polygon], new ulong[1]);
        editing.Run(Step);
        lines.Clear();
        Assert.Equal(3, editing.Drawn(lines));
        Assert.Equal([new Vector3(-10f, 305f, 0f), new Vector3(10f, 305f, 0f), new Vector3(0f, 315f, 0f)], lines.Select(line => line.From));

        _world.Select([edge], new ulong[1]);
        editing.Run(Step);
        lines.Clear();
        Assert.Equal(2, editing.Drawn(lines));
        Assert.Equal([new Vector3(-50f, -300f, 0f), new Vector3(50f, -300f, 0f)], lines.Select(line => line.From));
        Assert.Equal(new Vector3(50f, -280f, 0f), lines[1].To);

        _world.Select([capsule], new ulong[1]);
        editing.Run(Step);
        lines.Clear();
        Assert.Equal(26, editing.Drawn(lines));
        Assert.All(lines, line => Assert.InRange(
            MathF.Min(Vector3.Distance(line.From, new Vector3(400f, 20f, 0f)), Vector3.Distance(line.From, new Vector3(400f, -20f, 0f))), 9.99f, 10.01f));
        Assert.Equal(410f, lines[0].From.X, 0.001f);
        Assert.Equal(20f, lines[0].From.Y, 0.001f);
    }

    /// <summary>
    /// A collider the editor adds to an entity fits what it draws - a box its size, a circle round
    /// it, a capsule along its longer side, a polygon at its corners, each offset to its middle - and
    /// one added to an entity that draws nothing keeps its defaults; each stretched as its sprite is; a
    /// fill that throws keeps them too, and the schedule let go of fills and stretches nothing.
    /// </summary>
    [Fact]
    public void CollidersAddedInTheEditorFitWhatTheEntityDraws()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        Physics2DSettings.Register(world);
        PhysicsMaterial2D.Register(world);
        ComponentType<BoxCollider2D> box = BoxCollider2D.Register(world);
        ComponentType<CircleCollider2D> circle = CircleCollider2D.Register(world);
        ComponentType<CapsuleCollider2D> capsule = CapsuleCollider2D.Register(world);
        ComponentType<PolygonCollider2D> polygon = PolygonCollider2D.Register(world);
        EdgeCollider2D.Register(world);
        TilemapCollider2D.Register(world);
        var editing = new Schedule(world);
        editing.AddPlugin(new Colliders2DFitting());

        // A rectangle two across and one up, from the entity's origin.
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 2);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        batch.GetSpan<Transform>(0)[1] = Transform.Identity;
        (ulong drawn, ulong bare) = (batch.Entities[0], batch.Entities[1]);
        world.Apply(commands);
        MeshId mesh = world.CreateMesh(new MeshData
        {
            Positions = [0f, 0f, 0f, 2f, 0f, 0f, 2f, 1f, 0f, 0f, 1f, 0f],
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

        var middle = new Vector2(1f, 0.5f);
        BoxCollider2D fitted = Added(drawn, box);
        Assert.Equal((new Vector2(2f, 1f), middle), (fitted.Size, fitted.Offset));
        CircleCollider2D round = Added(drawn, circle);
        Assert.Equal((1f, middle), (round.Radius, round.Offset));
        CapsuleCollider2D lying = Added(drawn, capsule);
        Assert.Equal((new Vector2(2f, 1f), CapsuleDirection2D.Horizontal, middle), (lying.Size, lying.Direction, lying.Offset));
        PolygonCollider2D cornered = Added(drawn, polygon);
        Assert.Equal([new(-1f, -0.5f), new(1f, -0.5f), new(1f, 0.5f), new(-1f, 0.5f)], cornered.Points.AsReadOnlySpan().ToArray());
        Assert.Equal(middle, cornered.Offset);

        Assert.Equal(new BoxCollider2D().Size, Added(bare, box).Size);

        // Its sprite stretched twice as wide and three times as high in the editor: every collider on
        // it with it, a circle by its larger side.
        ComponentType<EdgeCollider2D> edge = world.Component<EdgeCollider2D>();
        world.AddComponent(drawn, edge.Id);
        world.FollowSpriteResize(drawn, new Vector2(2f, 1f), new Vector2(4f, 3f));
        T Read<T>(ComponentType<T> type)
            where T : unmanaged
        {
            Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
            world.ReadComponent(drawn, type.Id, bytes);
            return MemoryMarshal.Read<T>(bytes);
        }

        var wider = new Vector2(2f, 1.5f);
        Assert.Equal((new Vector2(4f, 3f), wider), (Read(box).Size, Read(box).Offset));
        Assert.Equal((2f, wider), (Read(circle).Radius, Read(circle).Offset));
        Assert.Equal((new Vector2(4f, 3f), wider), (Read(capsule).Size, Read(capsule).Offset));
        Assert.Equal([new(-2f, -1.5f), new(2f, -1.5f), new(2f, 1.5f), new(-2f, 1.5f)], Read(polygon).Points.AsReadOnlySpan().ToArray());
        Assert.Equal(wider, Read(polygon).Offset);
        Assert.Equal([new(-1f, 0f), new(1f, 0f)], Read(edge).Points.AsReadOnlySpan().ToArray());

        // A fill that throws leaves what it started as, and is said rather than thrown.
        world.RemoveComponent(drawn, circle.Id);
        editing.WhenAddedInEditor(static (World _, ulong _, ref CircleCollider2D _) => throw new InvalidOperationException("no"));
        Assert.Equal(1f, Added(drawn, circle).Radius);

        // Let go of with its schedule.
        editing.Dispose();
        world.RemoveComponent(drawn, box.Id);
        Assert.Equal(new BoxCollider2D().Size, Added(drawn, box).Size);
        world.FollowSpriteResize(drawn, new Vector2(2f, 1f), new Vector2(4f, 1f));
        Assert.Equal(new BoxCollider2D().Size, Read(box).Size);
    }

    /// <summary>
    /// A crate landing on the ground enters it once, where it landed and with the ground's normal up,
    /// and a crate of two colliders lands once too; they touch as they rest, and a crate lifted by code
    /// exits, with no point, and touches no longer.
    /// </summary>
    [Fact]
    public void ACrateLandingEntersOnceAndExitsAsItIsLifted()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong crate = Crate(new Vector2(0f, 1f));
        ulong doubled = Placed(new Vector2(4f, 1f), _rigidbody.Id, _box.Id, _circle.Id);
        Put(doubled, _rigidbody.Id, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, FreezeRotation = true });
        Put(doubled, _box.Id, CrateBox);
        Put(doubled, _circle.Id, new CircleCollider2D { Radius = 0.32f });

        Touches landed = Watch(90);

        Assert.Equal(2, landed.Entered.Count);
        Collision2D landing = Assert.Single(landed.Entered, touch => touch.Involves(crate));
        Assert.Equal(ground, landing.Other(crate));
        Assert.Equal(crate, landing.Other(ground));
        // Where it was as the step found them touching: as far into the ground as a step had taken it.
        Assert.InRange(landing.Point.X, -0.01f, 0.01f);
        Assert.InRange(landing.Point.Y, 0.05f, 0.15f);
        Near(Vector2.UnitY, landing.NormalToward(crate));
        Near(-Vector2.UnitY, landing.NormalToward(ground));
        Assert.Equal(ground, Assert.Single(landed.Entered, touch => touch.Involves(doubled)).Other(doubled));
        Assert.Empty(landed.Exited);
        Assert.True(_physics.IsTouching(crate, ground));
        Assert.True(_physics.IsTouching(ground, doubled));
        Assert.False(_physics.IsTouching(crate, doubled));

        Transform lifted = _world.ReadTransform(crate)!.Value;
        lifted.TranslationY = 5f;
        _world.WriteTransform(crate, lifted);
        _world.RunBevyFrame();
        Touches parted = Watch(1);

        Collision2D exit = Assert.Single(parted.Exited);
        Assert.Equal(ground, exit.Other(crate));
        Assert.Equal((Vector2.Zero, Vector2.Zero), (exit.Point, exit.Normal));
        Assert.Empty(parted.Entered);
        Assert.False(_physics.IsTouching(crate, ground));
    }

    /// <summary>
    /// A resting crate whose collider is made wider, or moved to a layer that still meets the ground,
    /// has its shapes made again and neither exits nor enters; moved to a layer that does not meet the
    /// ground, it exits as it falls through.
    /// </summary>
    [Fact]
    public void ACollidersRemadeAsItTouchesNeitherExitsNorEnters()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong crate = Crate(new Vector2(0f, 0.6f));
        Assert.Single(Watch(60).Entered);

        Put(crate, _box.Id, new BoxCollider2D { Size = new Vector2(0.9f, 0.64f) });
        _world.SetLayer(crate, 4);
        Touches remade = Watch(30);
        Assert.Empty(remade.Entered);
        Assert.Empty(remade.Exited);
        Assert.True(_physics.IsTouching(crate, ground));

        _world.Settings<Physics2DSettings>().Collisions.Set(4, 0, meet: false);
        Touches fell = Watch(2);
        Assert.Equal(ground, Assert.Single(fell.Exited).Other(crate));
        Assert.False(_physics.IsTouching(crate, ground));

        // The shapes made again and those taken away let go of: the ground's and the crate's alone.
        Assert.Equal(2, _physics.Bodies.ShapeCount);
    }

    /// <summary>
    /// A crate of two colliders falling through a trigger goes in and comes out once, touching nothing; a crate whose
    /// collider is a trigger goes into the ground's trigger and finds the ground too; a trigger over
    /// ground with no Rigidbody 2D finds nothing in it; a crate resting in a trigger is in it, and taken
    /// away it comes out of the trigger and stops touching the ground.
    /// </summary>
    [Fact]
    public void TriggersAreEnteredAndExitedByWhatGoesThroughThem()
    {
        var zone = new BoxCollider2D { Size = new Vector2(4f, 0.2f), IsTrigger = true };
        ulong trigger = Spawn(new Vector2(0f, 2f), (_box, zone));
        ulong falling = Placed(new Vector2(0f, 4f), _rigidbody.Id, _box.Id, _circle.Id);
        Put(falling, _rigidbody.Id, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, FreezeRotation = true });
        Put(falling, _box.Id, CrateBox);
        Put(falling, _circle.Id, new CircleCollider2D { Radius = 0.32f, Offset = new Vector2(0f, 0.2f) });

        ulong ground = Ground(new Vector2(10f, 0f), new Vector2(8f, 0.2f));
        ulong onGround = Spawn(new Vector2(10f, 0f), (_box, zone));
        ulong ghost = Spawn(
            new Vector2(8f, 2f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f }),
            (_box, CrateBox with { IsTrigger = true }));

        ulong floor = Ground(new Vector2(20f, 0f), new Vector2(8f, 0.2f));
        ulong around = Spawn(new Vector2(20f, 0.5f), (_box, new BoxCollider2D { Size = new Vector2(2f, 1f), IsTrigger = true }));
        ulong resting = Crate(new Vector2(20f, 0.6f));

        Touches passed = Watch(120);

        // Two triggers find each other, each in the other.
        Trigger2D[] through = [new(trigger, falling, falling), new(onGround, ghost, ghost), new(ghost, onGround, onGround), new(ghost, ground, ground)];
        Assert.Equal([.. through, new(around, resting, resting)], Sorted(passed.Into));
        Assert.Equal(through, Sorted(passed.OutOf));
        Assert.Equal(floor, Assert.Single(passed.Entered).Other(resting));
        Assert.True(_physics.IsTouching(around, resting));
        Assert.True(_physics.IsTouching(resting, around));
        Assert.False(_physics.IsTouching(onGround, ground));

        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.Despawn(resting);
        _world.Apply(commands);
        Touches taken = Watch(1);
        Assert.Equal(new Trigger2D(around, resting, resting), Assert.Single(taken.OutOf));
        Assert.Equal(floor, Assert.Single(taken.Exited).Other(resting));
        Assert.False(_physics.IsTouching(around, resting));

        // Ground in ground was nothing, so taking it away is nothing either; what is let go of is.
        commands = _world.CreateCommandBuffer();
        commands.Despawn(ground);
        _world.Apply(commands);
        Assert.Empty(Watch(1).OutOf);
        Assert.Equal(7, _physics.Bodies.ShapeCount);

        Trigger2D[] Sorted(List<Trigger2D> touches)
        {
            ulong[] order = [trigger, falling, onGround, ghost, ground, around, resting];
            return [.. touches.OrderBy(touch => Array.IndexOf(order, touch.Trigger)).ThenBy(touch => Array.IndexOf(order, touch.Other))];
        }
    }

    /// <summary>
    /// A fixed system added after Physics 2D runs after its step, though it touches nothing the step
    /// does, and sees what touched in that step; and a frame's systems what touched in every step since
    /// the frame before: those of three steps at once, and none in a frame with no step.
    /// </summary>
    [Fact]
    public void AFixedSystemSeesItsStepAndAFrameEveryStepSinceTheFrameBefore()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        var dropped = new List<ulong>();
        for (int at = 0; at < 3; at++)
        {
            dropped.Add(Crate(new Vector2(at * 2f, 0.43f + (at * 0.03f))));
        }

        var stepped = new List<int>();
        var framed = new List<int>();
        _schedule.Fixed.Add("Watches the step", [_box.Read()], _ => stepped.Add(_physics.CollisionsEntered.Count));
        _schedule.Add("Watches the frame", [_world.Transform().Read()], _ => framed.Add(_physics.CollisionsEntered.Count));

        // Every fixed system one after another - the package's, which share what they write, the
        // step, and the one that shares nothing with them after it - but the two after the step: what
        // the characters stood on, written, and the watcher, which share nothing and run side by side.
        _schedule.Fixed.Build();
        Assert.Equal(_schedule.Fixed.Count - 1, _schedule.Fixed.CriticalPathLength);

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
    /// A ray hits the nearest collider in its way within its distance and on its layers, where and with
    /// the normal of the surface it hit; a trigger as the settings say; and every one in its way, the
    /// nearest first, each entity once.
    /// </summary>
    [Fact]
    public void ARayHitsWhatIsInItsWayOnItsLayers()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong wall = Ground(new Vector2(3f, 1f), new Vector2(0.2f, 2f));
        _world.SetLayer(wall, 8);
        ulong cloud = Spawn(new Vector2(-3f, 1f), (_box, new BoxCollider2D { Size = new Vector2(1f, 1f), IsTrigger = true }));
        ulong shelf = Placed(new Vector2(-3f, 3f), _box.Id, _circle.Id);
        Put(shelf, _box.Id, new BoxCollider2D { Size = new Vector2(1f, 0.2f) });
        Put(shelf, _circle.Id, new CircleCollider2D { Radius = 0.3f });
        Assert.Null(_physics.Raycast(new Vector2(0f, 5f), -Vector2.UnitY));
        Run(1);

        RaycastHit2D down = _physics.Raycast(new Vector2(0f, 5f), new Vector2(0f, -3f))!.Value;
        Assert.Equal(ground, down.Entity);
        Near(new Vector2(0f, 0.1f), down.Point);
        Near(Vector2.UnitY, down.Normal);
        Assert.InRange(down.Distance, 4.899f, 4.901f);
        Assert.Null(_physics.Raycast(new Vector2(0f, 5f), -Vector2.UnitY, 4.8f));
        Assert.Null(_physics.Raycast(new Vector2(0f, 5f), Vector2.UnitY));
        Assert.Null(_physics.Raycast(new Vector2(0f, 5f), Vector2.Zero));
        Assert.Null(_physics.Raycast(new Vector2(0f, 5f), -Vector2.UnitY, 0f));
        Assert.Null(_physics.Raycast(new Vector2(0f, 5f), Vector2.UnitY, -10f));

        RaycastHit2D across = _physics.Raycast(new Vector2(0f, 1f), Vector2.UnitX)!.Value;
        Assert.Equal((wall, 2.9f), (across.Entity, MathF.Round(across.Distance, 3)));
        Near(-Vector2.UnitX, across.Normal);
        Assert.Null(_physics.Raycast(new Vector2(0f, 1f), Vector2.UnitX, layers: LayerMask.Of(0)));
        Assert.Equal(wall, _physics.Raycast(new Vector2(0f, 1f), Vector2.UnitX, layers: LayerMask.Of(8))?.Entity);

        Assert.Equal(cloud, _physics.Raycast(new Vector2(0f, 1f), -Vector2.UnitX)?.Entity);
        Assert.Equal(cloud, _physics.CircleCast(new Vector2(0f, 1f), 0.1f, -Vector2.UnitX)?.Entity);
        Assert.Equal([cloud], _physics.OverlapPoint(new Vector2(-3f, 1f)));
        RaycastHit2D nearest = _physics.Raycast(new Vector2(-3f, 5f), -Vector2.UnitY)!.Value;
        Assert.Equal((shelf, 1.7f), (nearest.Entity, MathF.Round(nearest.Distance, 3)));
        RaycastHit2D[] all = _physics.RaycastAll(new Vector2(-3f, 5f), -Vector2.UnitY);
        Assert.Equal([shelf, cloud, ground], all.Select(hit => hit.Entity));
        Assert.Equal([1.7f, 3.5f, 4.9f], all.Select(hit => MathF.Round(hit.Distance, 3)));
        Assert.Equal([shelf], _physics.RaycastAll(new Vector2(-3f, 5f), -Vector2.UnitY, 3f).Select(hit => hit.Entity));

        // Box2D asks of ground's shapes before a body's, each nearest first: a body over the ground
        // still comes first.
        ulong lift = Crate(new Vector2(6f, 1f), type: BodyType2D.Kinematic);
        Run(1);
        Assert.Equal([lift, ground], _physics.RaycastAll(new Vector2(6f, 5f), -Vector2.UnitY).Select(hit => hit.Entity));
        Assert.Empty(_physics.RaycastAll(new Vector2(-3f, 5f), Vector2.UnitY));

        _world.Settings<Physics2DSettings>().QueriesHitTriggers = false;
        Run(1);
        Assert.Null(_physics.Raycast(new Vector2(0f, 1f), -Vector2.UnitX));
        Assert.Null(_physics.CircleCast(new Vector2(0f, 1f), 0.1f, -Vector2.UnitX));
        Assert.Empty(_physics.OverlapPoint(new Vector2(-3f, 1f)));
        Assert.Equal([shelf, ground], _physics.RaycastAll(new Vector2(-3f, 5f), -Vector2.UnitY).Select(hit => hit.Entity));

        // From inside the ground: it, where the ray starts, back along the ray; and with Queries Start
        // In Colliders off, passed over to what is beyond.
        RaycastHit2D inside = _physics.Raycast(new Vector2(0f, 0f), Vector2.UnitY, 5f)!.Value;
        Assert.Equal((ground, Vector2.Zero, -Vector2.UnitY, 0f), (inside.Entity, inside.Point, inside.Normal, inside.Distance));
        Assert.Equal(shelf, _physics.Raycast(new Vector2(-3f, 3f), -Vector2.UnitY)?.Entity);

        _world.Settings<Physics2DSettings>().QueriesStartInColliders = false;
        Run(1);
        Assert.Null(_physics.Raycast(new Vector2(0f, 0f), Vector2.UnitY, 5f));
        RaycastHit2D under = _physics.Raycast(new Vector2(-3f, 3f), -Vector2.UnitY)!.Value;
        Assert.Equal((ground, 2.9f), (under.Entity, MathF.Round(under.Distance, 3)));
        Assert.Equal([ground], _physics.RaycastAll(new Vector2(-3f, 3f), -Vector2.UnitY).Select(hit => hit.Entity));
        Assert.Null(_physics.CircleCast(Vector2.Zero, 0.5f, Vector2.UnitX, 2f));
    }

    /// <summary>
    /// A circle, a box and a capsule swept down onto the ground stop touching it, within half a
    /// centimeter, as far as their shapes reach below their middles, turned or not; on a layer they
    /// cannot meet, they meet nothing; and one that starts in the ground meets it where it starts.
    /// </summary>
    [Fact]
    public void SweptShapesStopWhereTheyMeetTheGround()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        Run(1);
        var from = new Vector2(0f, 5f);
        Vector2 down = -Vector2.UnitY;

        RaycastHit2D circle = _physics.CircleCast(from, 0.5f, down)!.Value;
        Assert.Equal(ground, circle.Entity);
        Within(4.4f, circle.Distance);
        Near(new Vector2(0f, 0.1f), circle.Point, 0.01f);
        Near(Vector2.UnitY, circle.Normal);
        Within(4.4f, _physics.BoxCast(from, new Vector2(1f, 1f), 0f, down)!.Value.Distance);
        Within(4.9f - MathF.Sqrt(0.5f), _physics.BoxCast(from, new Vector2(1f, 1f), 45f, down)!.Value.Distance);
        Within(3.9f, _physics.CapsuleCast(from, new Vector2(1f, 2f), CapsuleDirection2D.Vertical, 0f, down)!.Value.Distance);
        Within(4.4f, _physics.CapsuleCast(from, new Vector2(2f, 1f), CapsuleDirection2D.Horizontal, 0f, down)!.Value.Distance);
        Within(4.4f, _physics.CapsuleCast(from, new Vector2(1f, 2f), CapsuleDirection2D.Vertical, 90f, down)!.Value.Distance);
        Assert.Null(_physics.CircleCast(from, 0.5f, down, 4f));
        Assert.Null(_physics.CircleCast(from, 0.5f, down, layers: LayerMask.Of(3)));

        RaycastHit2D stuck = _physics.CircleCast(Vector2.Zero, 0.5f, Vector2.UnitX, 2f)!.Value;
        Assert.Equal((ground, -Vector2.UnitX, 0f), (stuck.Entity, stuck.Normal, stuck.Distance));

        static void Within(float expected, float actual) => Assert.InRange(actual, expected - 0.0051f, expected + 0.0051f);
    }

    /// <summary>
    /// What is at a point, or in or touching a circle, a box or a capsule, is each entity once however
    /// many colliders of its are, on the layers asked about.
    /// </summary>
    [Fact]
    public void OverlapsFindEachEntityOnce()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong block = Ground(new Vector2(0f, 1f), new Vector2(1f, 1f));
        ulong doubled = Placed(new Vector2(2f, 1f), _box.Id, _circle.Id);
        Put(doubled, _box.Id, new BoxCollider2D { Size = new Vector2(0.5f, 0.5f) });
        Put(doubled, _circle.Id, new CircleCollider2D { Radius = 0.4f });
        _world.SetLayer(doubled, 5);
        Run(1);

        Assert.Equal([block], _physics.OverlapPoint(new Vector2(0.2f, 1.2f)));
        Assert.Empty(_physics.OverlapPoint(new Vector2(0f, 3f)));
        Assert.Equal([ground, block, doubled], _physics.OverlapCircle(new Vector2(1f, 1f), 1.2f).OrderBy(entity => entity == ground ? 0 : entity == block ? 1 : 2));
        Assert.Equal([doubled], _physics.OverlapCircle(new Vector2(1f, 1f), 1.2f, LayerMask.Of(5)));
        Assert.Equal([block], _physics.OverlapBox(new Vector2(0f, 1f), new Vector2(0.5f, 0.5f)));
        Assert.Equal([ground, block], _physics.OverlapBox(new Vector2(0.9f, 0.6f), new Vector2(1f, 1f), 45f).OrderBy(entity => entity == ground ? 0 : 1));
        Assert.Equal([block, doubled], _physics.OverlapBox(new Vector2(1f, 1f), new Vector2(1.3f, 0.2f)).OrderBy(entity => entity == block ? 0 : 1));
        Assert.Equal([ground, block], _physics.OverlapCapsule(new Vector2(0f, 1f), new Vector2(0.5f, 3f), CapsuleDirection2D.Vertical).OrderBy(entity => entity == ground ? 0 : 1));
        Assert.Equal([block], _physics.OverlapCapsule(new Vector2(0f, 1f), new Vector2(0.5f, 3f), CapsuleDirection2D.Vertical, 90f));
    }

    /// <summary>
    /// More than is first made room for is found all the same: twenty boxes a ray passes through and
    /// a box overlaps, and seventy crates landing in one step.
    /// </summary>
    [Fact]
    public void MoreThanIsFirstMadeRoomForIsAllFound()
    {
        ulong floor = Ground(new Vector2(0f, 0f), new Vector2(200f, 0.2f));
        var stacked = new List<ulong>();
        for (int at = 0; at < 20; at++)
        {
            stacked.Add(Ground(new Vector2(-50f, 2f + at), new Vector2(0.5f, 0.5f)));
        }

        var crates = new List<ulong>();
        for (int at = 0; at < 70; at++)
        {
            crates.Add(Crate(new Vector2(at * 1.2f, 0.43f)));
        }

        Run(1);
        Assert.Equal(crates.Order(), _physics.CollisionsEntered.Select(touch => touch.Other(floor)).Order());

        Assert.Equal(stacked.AsEnumerable().Reverse(), _physics.RaycastAll(new Vector2(-50f, 30f), -Vector2.UnitY, 28.5f).Select(hit => hit.Entity));
        Assert.Equal(stacked, _physics.RaycastAll(new Vector2(-50f, 1f), Vector2.UnitY, 28.5f).Select(hit => hit.Entity));
        Assert.Equal(stacked.Order(), _physics.OverlapBox(new Vector2(-50f, 11.5f), new Vector2(1f, 20f)).Order());
    }

    /// <summary>
    /// Every 2D collider is edited in the Scene view by its dots, with Edit Collider: a box's side
    /// dragged moves that side, the far one staying, with Alt both, with Shift the other way grown as
    /// much, and dragged past the far side flips round it; a capsule's the same; a circle's four set
    /// its radius; and a polygon's and an edge's points are dragged, added on a line and deleted,
    /// three to eight for a polygon and two to 32 for an edge.
    /// </summary>
    [Fact]
    public void CollidersAreEditedInTheSceneByTheirDots()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders2DEditing());
        // The plugin's five, beside the engine's own Line's points.
        Assert.Equal(5, _world.EditableInScene.Count(editable => editable.Button == "Edit Collider"));

        ulong boxed = Spawn(Vector2.Zero, (_box, new BoxCollider2D { Size = new Vector2(2f, 1f) }));
        Assert.Equal([new(1f, 0f), new(0f, 0.5f), new(-1f, 0f), new(0f, -0.5f)], Handles(boxed, _box.Id).Dots);
        Assert.Equal(Physics2DGizmos.Green, Handles(boxed, _box.Id).Color);
        Assert.Empty(Handles(boxed, _box.Id).Lines);
        Assert.False(Handles(boxed, _box.Id).Deletable);

        BoxCollider2D Box(SceneEdit edit) => Edited<BoxCollider2D>(boxed, _box.Id, edit);
        Assert.Equal((new Vector2(4f, 1f), new Vector2(1f, 0f)), Sized(Box(Moved(0, new Vector2(3f, 0.2f)))));
        Assert.Equal((new Vector2(6f, 1f), Vector2.Zero), Sized(Box(Moved(0, new Vector2(3f, 0f), alt: true))));
        Assert.Equal((new Vector2(4f, 2f), new Vector2(1f, 0f)), Sized(Box(Moved(0, new Vector2(3f, 0f), shift: true))));
        Assert.Equal((new Vector2(2f, 2.5f), new Vector2(0f, 0.75f)), Sized(Box(Moved(1, new Vector2(0f, 2f)))));
        Assert.Equal((new Vector2(1f, 1f), new Vector2(1.5f, 0f)), Sized(Box(Moved(2, new Vector2(2f, 0f)))));
        Assert.Equal((new Vector2(0.001f, 1f), new Vector2(-1f, 0f)), Sized(Box(Moved(0, new Vector2(-1f, 0f)))));
        Assert.Equal((new Vector2(2f, 1f), Vector2.Zero), Sized(Box(new SceneEdit(SceneEditKind.Deleted, 0, Vector2.Zero, false, false))));
        static (Vector2, Vector2) Sized(BoxCollider2D box) => (box.Size, box.Offset);

        ulong pill = Spawn(Vector2.Zero, (_capsule, new CapsuleCollider2D { Size = new Vector2(1f, 2f), Offset = new Vector2(0f, 1f) }));
        CapsuleCollider2D capsule = Edited<CapsuleCollider2D>(pill, _capsule.Id, Moved(3, new Vector2(0f, -2f)));
        Assert.Equal((new Vector2(1f, 4f), new Vector2(0f, 0f), CapsuleDirection2D.Vertical), (capsule.Size, capsule.Offset, capsule.Direction));

        ulong round = Spawn(Vector2.Zero, (_circle, new CircleCollider2D { Radius = 0.5f, Offset = new Vector2(1f, 0f) }));
        Assert.Equal([new(1.5f, 0f), new(1f, 0.5f), new(0.5f, 0f), new(1f, -0.5f)], Handles(round, _circle.Id).Dots);
        Assert.Equal(2f, Edited<CircleCollider2D>(round, _circle.Id, Moved(1, new Vector2(1.3f, 2f))).Radius);
        Assert.Equal(3f, Edited<CircleCollider2D>(round, _circle.Id, Moved(2, new Vector2(-2f, 0.4f))).Radius);

        // A polygon: a dot at each point past its offset, a line round from each to the next.
        var offset = new Vector2(1f, 1f);
        ulong cornered = Spawn(Vector2.Zero, (_polygon, new PolygonCollider2D { Offset = offset }));
        SceneEditHandles square = Handles(cornered, _polygon.Id);
        Assert.Equal([new(0.5f, 0.5f), new(1.5f, 0.5f), new(1.5f, 1.5f), new(0.5f, 1.5f)], square.Dots);
        Assert.Equal((new Vector2(0.5f, 1.5f), new Vector2(0.5f, 0.5f)), square.Lines[3]);
        Assert.Equal(4, square.Lines.Count);
        Assert.True(square.Deletable);

        PolygonCollider2D added = Edited<PolygonCollider2D>(cornered, _polygon.Id, new SceneEdit(SceneEditKind.Added, 1, new Vector2(1.75f, 1f), false, false));
        Assert.Equal([new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.75f, 0f), new(0.5f, 0.5f), new(-0.5f, 0.5f)], added.Points.AsReadOnlySpan().ToArray());
        PolygonCollider2D closing = Edited<PolygonCollider2D>(cornered, _polygon.Id, new SceneEdit(SceneEditKind.Added, 3, new Vector2(0.25f, 1f), false, false));
        Assert.Equal(new Vector2(-0.75f, 0f), closing.Points[4]);
        PolygonCollider2D moved = Edited<PolygonCollider2D>(cornered, _polygon.Id, Moved(2, new Vector2(2f, 2f)));
        Assert.Equal(new Vector2(1f, 1f), moved.Points[2]);
        PolygonCollider2D cut = Edited<PolygonCollider2D>(cornered, _polygon.Id, new SceneEdit(SceneEditKind.Deleted, 0, Vector2.Zero, false, false));
        Assert.Equal([new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f)], cut.Points.AsReadOnlySpan().ToArray());

        // Eight are no more than a polygon takes: a ninth can be added on a line.
        Put(cornered, _polygon.Id, new PolygonCollider2D { Points = [new(0f, 0f), new(1f, 0f), new(2f, 1f), new(2f, 2f), new(1f, 3f), new(0f, 3f), new(-1f, 2f), new(-1f, 1f)] });
        Assert.Equal(8, Handles(cornered, _polygon.Id).Lines.Count);
        Assert.Equal(9, Edited<PolygonCollider2D>(cornered, _polygon.Id, new SceneEdit(SceneEditKind.Added, 0, new Vector2(0.5f, 0f), false, false)).Points.Count);

        // Three are as few as a polygon has, and 64 as many: none deleted below, none added above.
        Put(cornered, _polygon.Id, cut);
        Assert.False(Handles(cornered, _polygon.Id).Deletable);
        Assert.Equal(3, Edited<PolygonCollider2D>(cornered, _polygon.Id, new SceneEdit(SceneEditKind.Deleted, 0, Vector2.Zero, false, false)).Points.Count);
        Put(cornered, _polygon.Id, new PolygonCollider2D { Points = FixedList64.Create<Vector2>([.. Enumerable.Range(0, 64).Select(at => new Vector2(MathF.Cos(at * MathF.Tau / 64f), MathF.Sin(at * MathF.Tau / 64f)))]) });
        Assert.Empty(Handles(cornered, _polygon.Id).Lines);
        Assert.Equal(64, Edited<PolygonCollider2D>(cornered, _polygon.Id, new SceneEdit(SceneEditKind.Added, 0, new Vector2(0.5f, 0f), false, false)).Points.Count);

        // An edge: lines between its points, not round; two as few as it has.
        ulong lined = Spawn(Vector2.Zero, (_edge, new EdgeCollider2D()));
        SceneEditHandles two = Handles(lined, _edge.Id);
        Assert.Equal([(new Vector2(-0.5f, 0f), new Vector2(0.5f, 0f))], two.Lines);
        Assert.False(two.Deletable);
        Assert.Equal(2, Edited<EdgeCollider2D>(lined, _edge.Id, new SceneEdit(SceneEditKind.Deleted, 0, Vector2.Zero, false, false)).Points.Count);
        EdgeCollider2D bent = Edited<EdgeCollider2D>(lined, _edge.Id, new SceneEdit(SceneEditKind.Added, 0, new Vector2(0f, 0.3f), false, false));
        Assert.Equal([new(-0.5f, 0f), new(0f, 0.3f), new(0.5f, 0f)], bent.Points.AsReadOnlySpan().ToArray());
        Put(lined, _edge.Id, bent);
        Assert.True(Handles(lined, _edge.Id).Deletable);
        Assert.Equal(2, Handles(lined, _edge.Id).Lines.Count);
        Assert.Equal([new(-0.5f, 0f), new(0.5f, 0f)], Edited<EdgeCollider2D>(lined, _edge.Id, new SceneEdit(SceneEditKind.Deleted, 1, Vector2.Zero, false, false)).Points.AsReadOnlySpan().ToArray());

        // Let go of with its schedule, the Line's points staying.
        editing.Dispose();
        Assert.DoesNotContain(_world.EditableInScene, editable => editable.Button == "Edit Collider");

        static SceneEdit Moved(int dot, Vector2 to, bool shift = false, bool alt = false) => new(SceneEditKind.Moved, dot, to, shift, alt);
    }

    /// <summary>
    /// A concave polygon is met as its outline is, its hollow left out: a crate dropped into the notch
    /// in ground's top rests on the notch's floor, a meter under the top, and a ray down the notch
    /// beside it finds the floor; and a cross of twelve corners, more than a Box2D polygon has, falls and rests
    /// on its lowest arm.
    /// </summary>
    [Fact]
    public void AConcavePolygonIsMetAsItsOutlineIs()
    {
        ulong notched = Spawn(Vector2.Zero, (_polygon, new PolygonCollider2D
        {
            Points = [new(-3f, 0f), new(3f, 0f), new(3f, 2f), new(1f, 2f), new(1f, 1f), new(-1f, 1f), new(-1f, 2f), new(-3f, 2f)],
        }));
        ulong crate = Crate(new Vector2(0f, 3f));

        ulong floor = Ground(new Vector2(10f, 0f), new Vector2(8f, 0.2f));
        ulong cross = Spawn(
            new Vector2(10f, 3f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, FreezeRotation = true }),
            (_polygon, new PolygonCollider2D
            {
                Points =
                [
                    new(-0.5f, -1.5f), new(0.5f, -1.5f), new(0.5f, -0.5f), new(1.5f, -0.5f), new(1.5f, 0.5f), new(0.5f, 0.5f),
                    new(0.5f, 1.5f), new(-0.5f, 1.5f), new(-0.5f, 0.5f), new(-1.5f, 0.5f), new(-1.5f, -0.5f), new(-0.5f, -0.5f),
                ],
            }));

        Run(120);

        Assert.InRange(_world.ReadTransform(crate)!.Value.TranslationY, 1.31f, 1.33f);
        Assert.True(_physics.IsTouching(crate, notched));
        Assert.InRange(_physics.Raycast(new Vector2(0.8f, 5f), -Vector2.UnitY)!.Value.Point.Y, 0.99f, 1.01f);
        Assert.InRange(_world.ReadTransform(cross)!.Value.TranslationY, 1.59f, 1.61f);
        Assert.True(_physics.IsTouching(cross, floor));
    }

    /// <summary>
    /// A body turning, and one moving, is made of the same shapes the whole time: its shapes are made
    /// once, as however it is turned they are what its colliders say.
    /// </summary>
    [Fact]
    public void ATurningBodysShapesAreMadeOnce()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong spinning = Crate(new Vector2(0f, 0f));
        ulong sliding = Crate(new Vector2(5f, 0f));
        Run(1);
        int made = _physics.Bodies.ShapesMade;
        Rigidbody2D spun = Body(spinning);
        spun.AngularVelocity = 97f;
        Write(spinning, spun);
        Rigidbody2D slid = Body(sliding);
        slid.LinearVelocity = new Vector2(0.37f, 0.11f);
        Write(sliding, slid);

        Run(120);

        Assert.True(MathF.Abs(Angle(spinning)) > 1f, "turned");
        Assert.Equal(made, _physics.Bodies.ShapesMade);
    }

    /// <summary>
    /// A Rigidbody 2D with no collider of its own, over two children with a box each, is one body of
    /// both boxes: it falls onto the ground and rests on them, level, and touching names the body and
    /// the box that touched.
    /// </summary>
    [Fact]
    public void ABodyIsMadeOfTheCollidersUnderIt()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong body = Spawn(new Vector2(0f, 3f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f }));
        ulong left = Under(body, new Vector2(-1f, 0f), (_box, CrateBox));
        ulong right = Under(body, new Vector2(1f, 0f), (_box, CrateBox));

        Touches landed = Watch(120);

        Assert.InRange(_world.ReadTransform(body)!.Value.TranslationY, 0.41f, 0.43f);
        Assert.InRange(MathF.Abs(Angle(body)), 0f, 0.1f);
        Assert.Equal(2, _physics.Bodies.BodyCount);
        Collision2D landing = Assert.Single(landed.Entered);
        Assert.Equal(ground, landing.Other(body));
        Assert.Equal(body, landing.Other(ground));
        Assert.Equal(ground, landing.OtherCollider(body));
        Assert.Contains(landing.OtherCollider(ground), new[] { left, right });
        Assert.Equal(ground, landing.Other(landing.OtherCollider(ground)));
        Assert.Equal(Vector2.UnitY, landing.NormalToward(landing.OtherCollider(ground)));
        Assert.True(landing.Involves(landing.OtherCollider(ground)));
        Assert.True(_physics.IsTouching(body, ground));

        Transform lifted = _world.ReadTransform(body)!.Value;
        lifted.TranslationY = 5f;
        _world.WriteTransform(body, lifted);
        Collision2D parted = Assert.Single(Watch(2).Exited);
        Assert.Equal((ground, ground), (parted.Other(body), parted.OtherCollider(body)));
        Assert.Contains(parted.OtherCollider(ground), new[] { left, right });
    }

    /// <summary>A Rigidbody 2D with no collider at all falls as its mass says, a second at 9.81 taking it nearly five meters.</summary>
    [Fact]
    public void ABodyWithNoColliderFallsAsItsMassSays()
    {
        ulong body = Spawn(new Vector2(0f, 3f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, AngularDamping = 0f }));

        Run(60);

        Assert.InRange(_world.ReadTransform(body)!.Value.TranslationY, -2.2f, -1.6f);
    }

    /// <summary>A collider taken out from under its body is ground of its own from the next step, where its own Transform puts it.</summary>
    [Fact]
    public void AColliderTakenFromUnderItsBodyIsGroundOfItsOwn()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong body = Spawn(new Vector2(0f, 3f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f }));
        ulong box = Under(body, new Vector2(1f, 0f), (_box, CrateBox));
        Run(1);
        Assert.Equal(1, _physics.Bodies.BodyCount);

        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.ClearParent(box);
        _world.Apply(commands);
        _world.RunBevyFrame();
        Run(1);

        Assert.Equal(2, _physics.Bodies.BodyCount);
        Assert.Equal((box, box), _physics.Raycast(new Vector2(1f, 5f), -Vector2.UnitY) is { } hit ? (hit.Entity, hit.Collider) : default);
    }

    /// <summary>
    /// A box under a body scaled twice as tall, turned a quarter turn and halfway up it, stands on
    /// the ground as tall as the Transforms between make it: a ray across meets it as wide, and names
    /// the body and the box.
    /// </summary>
    [Fact]
    public void AColliderUnderABodyIsTurnedAndScaledAsTheTransformsBetweenSay()
    {
        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong body = Spawn(new Vector2(0f, 4f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, FreezeRotation = true }));
        Scale(body, 1f, 2f);
        ulong post = Under(body, new Vector2(0f, 0.5f), (_box, new BoxCollider2D { Size = new Vector2(1f, 0.25f) }));
        Turn(post, 90f);

        Run(120);

        // A quarter of a meter wide and two tall, its foot where the body is.
        float y = _world.ReadTransform(body)!.Value.TranslationY;
        Assert.InRange(y, 0.09f, 0.11f);
        RaycastHit2D across = _physics.Raycast(new Vector2(-5f, y + 1.9f), Vector2.UnitX)!.Value;
        Near(new Vector2(-0.125f, y + 1.9f), across.Point, 0.005f);
        Assert.Equal((body, post), (across.Entity, across.Collider));
        Assert.Null(_physics.Raycast(new Vector2(-5f, y + 2.1f), Vector2.UnitX));
    }

    /// <summary>
    /// A child with a Rigidbody 2D of its own is a body of its own: it falls onto the ground from under
    /// a kinematic body that stays where it is, its box with it, and neither box is the other's.
    /// </summary>
    [Fact]
    public void AChildWithARigidbodyIsABodyOfItsOwn()
    {
        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong holder = Spawn(
            new Vector2(0f, 0f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Kinematic }),
            (_box, new BoxCollider2D { Size = new Vector2(1f, 1f), Offset = new Vector2(-3f, 2f) }));
        ulong dropped = Under(
            holder,
            new Vector2(3f, 3f),
            (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f }),
            (_box, CrateBox));

        Run(120);

        Assert.InRange(_world.ReadTransform(dropped)!.Value.TranslationY, 0.41f, 0.43f);
        Assert.Equal(3, _physics.Bodies.BodyCount);
        RaycastHit2D held = _physics.Raycast(new Vector2(-3f, 5f), -Vector2.UnitY)!.Value;
        Assert.Equal((holder, holder), (held.Entity, held.Collider));
        Assert.InRange(held.Point.Y, 2.49f, 2.51f);
        RaycastHit2D fallen = _physics.Raycast(new Vector2(3f, 5f), -Vector2.UnitY)!.Value;
        Assert.Equal((dropped, dropped), (fallen.Entity, fallen.Collider));
    }

    /// <summary>
    /// A body falls through a trigger and onto the ground with a box under it and a trigger above that:
    /// the trigger it falls through is gone into as its box goes in and come out of as its own trigger
    /// comes out; its own trigger goes into that one, named by its own entity; and it never finds the
    /// box of its own body.
    /// </summary>
    [Fact]
    public void ATriggerUnderABodyIsNamedByItsOwnEntity()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        ulong zone = Spawn(new Vector2(0f, 3f), (_box, new BoxCollider2D { Size = new Vector2(4f, 0.2f), IsTrigger = true }));
        ulong body = Spawn(new Vector2(0f, 6f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, FreezeRotation = true }));
        ulong solid = Under(body, Vector2.Zero, (_box, CrateBox));
        ulong sensor = Under(body, new Vector2(0f, 0.5f), (_box, new BoxCollider2D { Size = new Vector2(0.2f, 0.2f), IsTrigger = true }));

        Touches fell = Watch(150);

        Assert.InRange(_world.ReadTransform(body)!.Value.TranslationY, 0.41f, 0.43f);
        Assert.Equal([new Trigger2D(zone, body, solid), new Trigger2D(sensor, zone, zone)], Sorted(fell.Into));
        Assert.Equal([new Trigger2D(zone, body, sensor), new Trigger2D(sensor, zone, zone)], Sorted(fell.OutOf));
        Collision2D landing = Assert.Single(fell.Entered);
        Assert.Equal((ground, solid), (landing.Other(body), landing.OtherCollider(ground)));
        Assert.True(_physics.IsTouching(body, ground));
        Assert.False(_physics.IsTouching(zone, body));

        Trigger2D[] Sorted(List<Trigger2D> touches) => [.. touches.OrderBy(touch => touch.Trigger == zone ? 0 : 1)];
    }

    /// <summary>
    /// Each collider under a body is on its own entity's layer: a body whose lower box is on a layer
    /// that does not meet the ground's rests on its upper one, and a ray on that layer finds the lower.
    /// </summary>
    [Fact]
    public void EachColliderUnderABodyIsOnItsOwnLayer()
    {
        Ground(new Vector2(0f, 0f), new Vector2(20f, 0.2f));
        _world.Settings<Physics2DSettings>().Collisions.Set(8, 0, meet: false);
        ulong body = Spawn(new Vector2(0f, 3f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, GravityScale = 1f, FreezeRotation = true }));
        ulong lower = Under(body, Vector2.Zero, (_box, CrateBox));
        ulong upper = Under(body, new Vector2(0f, 1f), (_box, CrateBox));
        _world.SetLayer(lower, 8);

        Run(150);

        Assert.InRange(_world.ReadTransform(body)!.Value.TranslationY, -0.59f, -0.57f);
        Assert.Equal(lower, _physics.Raycast(new Vector2(0f, 5f), -Vector2.UnitY, layers: LayerMask.Of(8))?.Collider);
        Assert.Equal(upper, _physics.Raycast(new Vector2(0f, 5f), -Vector2.UnitY, layers: LayerMask.Of(0))?.Collider);
        Assert.Equal((body, upper), _physics.RaycastAll(new Vector2(0f, 5f), -Vector2.UnitY).Select(hit => (hit.Entity, hit.Collider)).First());
    }

    /// <summary>
    /// A collider flipped by a scale below zero is mirrored, its offset with it, on ground and on a
    /// body alike, rather than turned half round.
    /// </summary>
    [Fact]
    public void AFlippedColliderIsMirrored()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        var offBox = new BoxCollider2D { Size = new Vector2(1f, 1f), Offset = new Vector2(2f, 1f) };
        ulong ground = Spawn(Vector2.Zero, (_box, offBox));
        Scale(ground, -1f, 1f);
        ulong body = Spawn(new Vector2(10f, 0f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Kinematic }), (_box, offBox));
        Scale(body, -1f, 1f);

        Run(2);

        Assert.InRange(_physics.Raycast(new Vector2(-2f, 5f), -Vector2.UnitY)!.Value.Point.Y, 1.49f, 1.51f);
        Assert.Null(_physics.Raycast(new Vector2(2f, 5f), -Vector2.UnitY));
        Assert.Equal(body, _physics.Raycast(new Vector2(8f, 5f), -Vector2.UnitY)?.Entity);
        Assert.InRange(_physics.Raycast(new Vector2(8f, 5f), -Vector2.UnitY)!.Value.Point.Y, 1.49f, 1.51f);
        Assert.Null(_physics.Raycast(new Vector2(12f, 5f), -Vector2.UnitY));
        Assert.Equal(ground, _physics.Raycast(new Vector2(-2f, 5f), -Vector2.UnitY)?.Entity);
    }

    /// <summary>A body turning with turned and scaled colliders under it is made of the same shapes the whole time.</summary>
    [Fact]
    public void ATurningBodysCollidersUnderItAreMadeOnce()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong body = Spawn(new Vector2(0f, 0f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic, Mass = 1f, AngularVelocity = 97f, LinearVelocity = new Vector2(0.37f, 0.11f) }));
        Scale(body, 1.5f, 0.75f);
        ulong arm = Under(body, new Vector2(1f, 0.5f), (_box, CrateBox));
        Turn(arm, 30f);
        Scale(arm, 2f, 1f);
        Under(arm, new Vector2(0.5f, 0f), (_circle, new CircleCollider2D { Radius = 0.2f }));
        Run(1);
        int made = _physics.Bodies.ShapesMade;

        Run(120);

        Assert.True(MathF.Abs(Angle(body)) > 1f, "turned");
        Assert.Equal(made, _physics.Bodies.ShapesMade);
        Assert.Equal(2, _physics.Bodies.ShapeCount);
    }

    /// <summary>The handles of an entity's component, as its plugin says them now.</summary>
    private SceneEditHandles Handles(ulong entity, ComponentId component)
    {
        var handles = new SceneEditHandles();
        Assert.True(_world.SceneHandles(entity, component, _world.SceneEditBytes(entity, component)!, handles));
        return handles;
    }

    /// <summary>An entity's component as an edit makes it of what it is now, nothing written.</summary>
    private T Edited<T>(ulong entity, ComponentId component, SceneEdit edit)
        where T : unmanaged =>
        MemoryMarshal.Read<T>(_world.SceneEdited(entity, component, _world.SceneEditBytes(entity, component)!, edit));

    // ---------------------------------------------------------------------------------------------

    private static BoxCollider2D CrateBox => new() { Size = new Vector2(0.64f, 0.64f) };

    /// <summary>Within <paramref name="within"/> of where it was expected.</summary>
    private static void Near(Vector2 expected, Vector2 actual, float within = 0.001f) =>
        Assert.True(Vector2.Distance(expected, actual) <= within, $"{actual} is not within {within} of {expected}");

    /// <summary>Frames of the game, as <see cref="Run"/> runs them, what touched gathered after each as a frame's systems see it.</summary>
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

    /// <summary>How far an entity is turned about Z, in degrees anticlockwise.</summary>
    private float Angle(ulong entity)
    {
        Transform at = _world.ReadTransform(entity)!.Value;
        return 2f * MathF.Atan2(at.RotationZ, at.RotationW) * (180f / MathF.PI);
    }

    /// <summary>An entity turned about Z, in degrees anticlockwise, and its GlobalTransform worked out.</summary>
    private void Turn(ulong entity, float degrees)
    {
        Transform turned = _world.ReadTransform(entity)!.Value;
        float half = degrees * (MathF.PI / 360f);
        turned.Rotation = new System.Numerics.Quaternion(0f, 0f, MathF.Sin(half), MathF.Cos(half));
        _world.WriteTransform(entity, turned);
        _world.RunBevyFrame();
    }

    /// <summary>An entity scaled across X and Y, and its GlobalTransform worked out.</summary>
    private void Scale(ulong entity, float x, float y)
    {
        Transform scaled = _world.ReadTransform(entity)!.Value;
        scaled.ScaleX = x;
        scaled.ScaleY = y;
        _world.WriteTransform(entity, scaled);
        _world.RunBevyFrame();
    }

    /// <summary>Frames of the game: each its frame's systems, Bevy's propagation, and one fixed step.</summary>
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

    private ulong Ground(Vector2 at, Vector2 size) => Spawn(at, (_box, new BoxCollider2D { Size = size }));

    private ulong Crate(Vector2 at, float mass = 1f, BodyType2D type = BodyType2D.Dynamic, bool interpolate = false) =>
        Spawn(
            at,
            (_rigidbody, new Rigidbody2D { Type = type, Mass = mass, GravityScale = 1f, AngularDamping = 0.05f, Interpolate = interpolate ? Interpolation2D.Interpolate : Interpolation2D.None }),
            (_box, CrateBox));

    private ulong Spawn<TA>(Vector2 at, (ComponentType<TA> Type, TA Value) a)
        where TA : unmanaged
    {
        ulong entity = Placed(at, a.Type.Id);
        Put(entity, a.Type.Id, a.Value);
        return entity;
    }

    private ulong Spawn<TA, TB>(Vector2 at, (ComponentType<TA> Type, TA Value) a, (ComponentType<TB> Type, TB Value) b)
        where TA : unmanaged
        where TB : unmanaged
    {
        ulong entity = Placed(at, a.Type.Id, b.Type.Id);
        Put(entity, a.Type.Id, a.Value);
        Put(entity, b.Type.Id, b.Value);
        return entity;
    }

    /// <summary>An entity under <paramref name="parent"/>, its Transform putting it <paramref name="at"/> in the parent's units.</summary>
    private ulong Under<TA>(ulong parent, Vector2 at, (ComponentType<TA> Type, TA Value) a)
        where TA : unmanaged =>
        Parented(Spawn(at, a), parent);

    /// <inheritdoc cref="Under{TA}"/>
    private ulong Under<TA, TB>(ulong parent, Vector2 at, (ComponentType<TA> Type, TA Value) a, (ComponentType<TB> Type, TB Value) b)
        where TA : unmanaged
        where TB : unmanaged =>
        Parented(Spawn(at, a, b), parent);

    private ulong Parented(ulong child, ulong parent)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.SetParent(child, parent);
        _world.Apply(commands);
        _world.RunBevyFrame();
        return child;
    }

    private ulong Placed(Vector2 at, params ComponentId[] components)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, .. components]), 1);
        Transform placed = Transform.Identity;
        placed.TranslationX = at.X;
        placed.TranslationY = at.Y;
        batch.GetSpan<Transform>(0)[0] = placed;
        ulong entity = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        return entity;
    }

    private void Put<T>(ulong entity, ComponentId component, T value)
        where T : unmanaged =>
        _world.WriteComponent(entity, component, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));

    private Rigidbody2D Body(ulong entity)
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<Rigidbody2D>()];
        _world.ReadComponent(entity, _rigidbody.Id, bytes);
        return MemoryMarshal.Read<Rigidbody2D>(bytes);
    }

    private void Write(ulong entity, Rigidbody2D body) => Put(entity, _rigidbody.Id, body);

    /// <summary>What touched over some frames.</summary>
    private sealed record Touches(List<Collision2D> Entered, List<Collision2D> Exited, List<Trigger2D> Into, List<Trigger2D> OutOf);
}
