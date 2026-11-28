using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// Joints: a hinge, a slider, a wheel, a distance joint as a rod and a rope, a spring and a fixed
/// joint, between a crate - a meter square, a kilogram - and the world or another body; motors and
/// limits; anchors worked out as a joint is made; a joint made again only as its bodies or anchors
/// change; and one breaking.
/// </summary>
public sealed partial class Physics2DTests
{
    /// <summary>
    /// A crate hinged at its left edge to the point in the world there swings down under gravity, its
    /// middle always a meter from the hinge; the joint says where it made the connected anchor.
    /// </summary>
    [Fact]
    public void AHingeSwingsABodyAboutAPointInTheWorld()
    {
        ulong crate = Crate(new Vector2(1f, 3f));
        Join(crate, _hinge, new HingeJoint2D { Anchor = new Vector2(-0.5f, 0f) });

        Run(1);
        Near(new Vector2(0.5f, 3f), Joint(crate, _hinge).ConnectedAnchor);

        float lowest = 3f;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            Vector2 middle = new(X(crate), Y(crate));
            Assert.InRange(Vector2.Distance(middle, new Vector2(0.5f, 3f)), 0.49f, 0.51f);
            lowest = MathF.Min(lowest, middle.Y);
        }

        Assert.True(lowest < 2.6f, $"it swung down: {lowest}");
        Assert.Equal(1, _physics.Bodies.JointCount);
    }

    /// <summary>
    /// A hinge's motor turns its body at the speed it says, a quarter turn in a second; its limits stop
    /// it at the upper angle; and its speed changed, the joint is the same one, set again.
    /// </summary>
    [Fact]
    public void AHingesMotorTurnsItAndItsLimitsStopIt()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong wheel = Crate(new Vector2(0f, 0f));
        Join(wheel, _hinge, new HingeJoint2D { UseMotor = true, MotorSpeed = 90f });

        Run(61);
        Assert.Equal(90f, Angle(wheel), 2f);

        Box2D.JointId made = _physics.Bodies.JointOf(wheel, Joint2DKind.Hinge)!.Value;
        Join(wheel, _hinge, Joint(wheel, _hinge) with { MotorSpeed = -90f });
        Run(30);
        Assert.Equal(45f, Angle(wheel), 2f);
        Assert.Equal(made, _physics.Bodies.JointOf(wheel, Joint2DKind.Hinge));

        ulong door = Crate(new Vector2(5f, 0f));
        Join(door, _hinge, new HingeJoint2D { UseMotor = true, MotorSpeed = 90f, UseLimits = true, LowerAngle = 0f, UpperAngle = 30f });

        // Driven the other way into its lower limit; turned before it is made, its limits from there;
        // and asked to turn further than a half turn, stopped at as far as Box2D measures.
        ulong back = Crate(new Vector2(10f, 0f));
        Join(back, _hinge, new HingeJoint2D { UseMotor = true, MotorSpeed = -90f, UseLimits = true, LowerAngle = -30f, UpperAngle = 30f });
        ulong turned = Crate(new Vector2(15f, 0f));
        Turn(turned, 20f);
        Join(turned, _hinge, new HingeJoint2D { UseMotor = true, MotorSpeed = 90f, UseLimits = true, LowerAngle = 0f, UpperAngle = 30f });
        ulong far = Crate(new Vector2(20f, 0f));
        Join(far, _hinge, new HingeJoint2D { UseMotor = true, MotorSpeed = 360f, UseLimits = true, LowerAngle = 0f, UpperAngle = 359f });

        Run(60);
        Assert.Equal(30f, Angle(door), 1f);
        Assert.Equal(-30f, Angle(back), 1f);
        Assert.Equal(50f, Angle(turned), 1f);
        Assert.Equal(0.99f * 180f, Angle(far), 2f);
    }

    /// <summary>
    /// Two bodies a joint holds meet each other as Enable Collision says: a crate on a long rope to the
    /// ground under it falls through it, one that says to meet lands on it, and one that says so a step
    /// after the joint is made lands too.
    /// </summary>
    [Fact]
    public void TwoBodiesHeldMeetAsTheJointSays()
    {
        ulong ground = Ground(new Vector2(0f, 0f), new Vector2(40f, 0.2f));
        DistanceJoint2D rope = new() { ConnectedBody = new EntityRef(ground), AutoConfigureDistance = false, Distance = 20f, MaxDistanceOnly = true };
        ulong through = Crate(new Vector2(-5f, 1f));
        Join(through, _distance, rope);
        ulong landing = Crate(new Vector2(0f, 1f));
        Join(landing, _distance, rope with { EnableCollision = true });
        ulong later = Crate(new Vector2(5f, 1f));
        Join(later, _distance, rope);

        Run(1);
        Join(later, _distance, rope with { EnableCollision = true });
        Run(60);
        Assert.True(Y(through) < -0.5f, $"it fell through: {Y(through)}");
        Assert.InRange(Y(landing), 0.4f, 0.45f);
        Assert.InRange(Y(later), 0.4f, 0.45f);
    }

    /// <summary>
    /// A body hinged to another hangs from it, the two held at the anchor: a crate under a static body,
    /// and one under ground - an entity with a collider and no Rigidbody 2D - scaled, its connected
    /// anchor in the ground's own units.
    /// </summary>
    [Fact]
    public void AHingeHoldsTwoBodiesTogether()
    {
        ulong beam = Crate(new Vector2(0f, 3f), type: BodyType2D.Static);
        ulong crate = Crate(new Vector2(1f, 3f));
        Join(crate, _hinge, new HingeJoint2D { ConnectedBody = new EntityRef(beam), Anchor = new Vector2(-0.5f, 0f) });

        ulong ground = Ground(new Vector2(10f, 3f), new Vector2(1f, 1f));
        Scale(ground, 2f, 2f);
        ulong hung = Crate(new Vector2(11f, 3f));
        Join(hung, _hinge, new HingeJoint2D { ConnectedBody = new EntityRef(ground), Anchor = new Vector2(-0.5f, 0f) });

        Run(1);
        Near(new Vector2(0.5f, 0f), Joint(crate, _hinge).ConnectedAnchor);
        Near(new Vector2(0.25f, 0f), Joint(hung, _hinge).ConnectedAnchor);

        Run(90);
        Assert.InRange(Vector2.Distance(new Vector2(X(crate), Y(crate)), new Vector2(0.5f, 3f)), 0.49f, 0.51f);
        Assert.InRange(Vector2.Distance(new Vector2(X(hung), Y(hung)), new Vector2(10.5f, 3f)), 0.49f, 0.51f);
        Assert.True(Y(crate) < 2.7f && Y(hung) < 2.7f, "both swung down");
        Assert.Equal(2, _physics.Bodies.JointCount);
    }

    /// <summary>
    /// A crate on a level slider does not fall: it slides only along its line, which its motor drives
    /// it along at its speed, and its limits stop it; one on an upright slider falls straight down.
    /// </summary>
    [Fact]
    public void ASliderMovesABodyAlongItsLineAlone()
    {
        ulong drawer = Crate(new Vector2(0f, 3f));
        Join(drawer, _slider, new SliderJoint2D { UseMotor = true, MotorSpeed = 1f });
        Run(61);
        Assert.Equal(3f, Y(drawer), 0.01f);
        Assert.Equal(1f, X(drawer), 0.05f);
        Assert.Equal(0f, Angle(drawer), 0.5f);

        ulong stopped = Crate(new Vector2(5f, 3f));
        Join(stopped, _slider, new SliderJoint2D { UseMotor = true, MotorSpeed = 1f, MaxMotorForce = 20f, UseLimits = true, LowerTranslation = 0f, UpperTranslation = 0.25f });
        Run(60);
        Assert.Equal(5.25f, X(stopped), 0.02f);

        ulong lift = Crate(new Vector2(10f, 3f));
        Join(lift, _slider, new SliderJoint2D { Angle = 90f });

        // On a line at 45 degrees, down it to the left; turned before it is made, kept at that turn.
        ulong chute = Crate(new Vector2(20f, 3f));
        Turn(chute, 30f);
        Join(chute, _slider, new SliderJoint2D { Angle = 45f });
        Run(30);
        Assert.Equal(10f, X(lift), 0.01f);
        Assert.True(Y(lift) < 2.5f, $"it fell along its line: {Y(lift)}");
        Assert.True(Y(chute) < 2.7f, $"it slid down its line: {Y(chute)}");
        Assert.Equal(X(chute) - 20f, Y(chute) - 3f, 0.01f);
        Assert.Equal(30f, Angle(chute), 0.5f);
    }

    /// <summary>
    /// A car - a box on two wheels, each held by a Wheel Joint 2D on the box - rests on its suspension
    /// on the ground, and its motors turning the wheels clockwise drive it right.
    /// </summary>
    [Fact]
    public void AWheelJointDrivesACarAlong()
    {
        Ground(new Vector2(0f, -0.1f), new Vector2(60f, 0.2f));
        ulong car = Crate(new Vector2(0f, 1f));
        ulong back = Spawn(new Vector2(-0.6f, 0.4f), (_rigidbody, new Rigidbody2D { Mass = 0.2f, GravityScale = 1f }), (_circle, new CircleCollider2D { Radius = 0.3f }));
        ulong front = Spawn(new Vector2(0.6f, 0.4f), (_rigidbody, new Rigidbody2D { Mass = 0.2f, GravityScale = 1f }), (_circle, new CircleCollider2D { Radius = 0.3f }));

        // One joint of a kind an entity: the front wheel's on an entity under the car, its anchor that entity's own middle.
        Join(car, _wheel, new WheelJoint2D { ConnectedBody = new EntityRef(back), Anchor = new Vector2(-0.6f, -0.6f), SuspensionFrequency = 4f });
        ulong axle = Parented(Placed(new Vector2(0.6f, -0.6f)), car);
        Join(axle, _wheel, new WheelJoint2D { ConnectedBody = new EntityRef(front), SuspensionFrequency = 4f });

        Run(60);
        Assert.Equal(0f, X(car), 0.05f);
        Assert.InRange(Y(car), 0.6f, 1.1f);
        Assert.Equal(2, _physics.Bodies.JointCount);

        Join(car, _wheel, Joint(car, _wheel) with { UseMotor = true, MotorSpeed = -720f, MaxMotorTorque = 50f });
        Put(axle, _wheel.Id, Joint(axle, _wheel) with { UseMotor = true, MotorSpeed = -720f, MaxMotorTorque = 50f });
        Run(90);
        Assert.True(X(car) > 2f, $"it drove right: {X(car)}");
        Assert.InRange(Angle(car), -20f, 20f);
    }

    /// <summary>
    /// A crate on a distance joint is kept as far from the point it hangs from as it was made, the
    /// distance it says it worked out; on a rope it falls freely until the rope is taut, and then no
    /// further.
    /// </summary>
    [Fact]
    public void ADistanceJointIsARodOrARope()
    {
        ulong rod = Crate(new Vector2(2f, 3f));
        Join(rod, _distance, new DistanceJoint2D { ConnectedAnchor = new Vector2(0f, 3f) });
        Run(1);
        Assert.Equal(2f, Joint(rod, _distance).Distance, 0.001f);
        Run(60);
        Assert.InRange(Vector2.Distance(new Vector2(X(rod), Y(rod)), new Vector2(0f, 3f)), 1.98f, 2.02f);
        Assert.True(Y(rod) < 2f, $"it swung down: {Y(rod)}");

        ulong roped = Crate(new Vector2(10f, 2f));
        Join(roped, _distance, new DistanceJoint2D { ConnectedAnchor = new Vector2(10f, 3f), AutoConfigureDistance = false, Distance = 2f, MaxDistanceOnly = true });
        Run(20);
        Assert.True(Y(roped) < 1.6f && Y(roped) > 1f, $"it fell freely: {Y(roped)}");
        Run(60);
        Assert.InRange(Vector2.Distance(new Vector2(X(roped), Y(roped)), new Vector2(10f, 3f)), 1.95f, 2.03f);
    }

    /// <summary>
    /// A crate on a spring stretches it as it falls and bounces, past where it hangs at rest, and
    /// settles below where it hung as its damping slows it; one of no stiffness is a rod.
    /// </summary>
    [Fact]
    public void ASpringStretchesAndSettles()
    {
        ulong bouncing = Crate(new Vector2(0f, 2f));
        Join(bouncing, _spring, new SpringJoint2D { ConnectedAnchor = new Vector2(0f, 3f), Frequency = 2f, DampingRatio = 0.3f });
        float lowest = 2f;
        for (int step = 0; step < 60; step++)
        {
            Run(1);
            lowest = MathF.Min(lowest, Y(bouncing));
        }

        // At rest, mg / k below: 9.81 / (2 pi * 2)^2 ~0.062; it falls past that and comes back.
        Assert.True(lowest < 2f - 0.08f, $"stretched past where it rests: {lowest}");
        Run(240);
        Assert.Equal(2f - 0.062f, Y(bouncing), 0.02f);

        ulong rigid = Crate(new Vector2(5f, 2f));
        Join(rigid, _spring, new SpringJoint2D { ConnectedAnchor = new Vector2(5f, 3f), Frequency = 0f });
        Run(60);
        Assert.Equal(2f, Y(rigid), 0.01f);
    }

    /// <summary>
    /// A crate fixed to a static one beside it is held there as it was, not falling and not turning;
    /// and with no other body, to the world.
    /// </summary>
    [Fact]
    public void AFixedJointHoldsBodiesAsTheyWere()
    {
        // Held at its near edge, so its weight turns it about the joint as well as pulling it down.
        ulong wall = Crate(new Vector2(0f, 3f), type: BodyType2D.Static);
        ulong shelf = Crate(new Vector2(1.5f, 3f));
        Join(shelf, _fixed, new FixedJoint2D { ConnectedBody = new EntityRef(wall), Anchor = new Vector2(-0.75f, 0f) });

        ulong hanging = Crate(new Vector2(10f, 3f));
        Turn(hanging, 30f);
        Join(hanging, _fixed, new FixedJoint2D());

        // One that gives, at two times a second, sags and droops.
        ulong giving = Crate(new Vector2(20f, 3f));
        Join(giving, _fixed, new FixedJoint2D { Anchor = new Vector2(-0.75f, 0f), Frequency = 2f, DampingRatio = 1f });

        Run(120);
        Assert.Equal(3f, Y(shelf), 0.005f);
        Assert.Equal(1.5f, X(shelf), 0.005f);
        Assert.Equal(0f, Angle(shelf), 0.2f);
        Assert.Equal(3f, Y(hanging), 0.005f);
        Assert.Equal(30f, Angle(hanging), 0.2f);
        Assert.True(Y(giving) < 2.98f, $"it sagged: {Y(giving)}");
        Assert.True(Angle(giving) < -1f, $"and drooped: {Angle(giving)}");
    }

    /// <summary>
    /// A hinge holding more than it breaks at breaks: said once in what the frame saw, taken off its
    /// entity, and the crate it held falls; and one that never breaks holds on.
    /// </summary>
    [Fact]
    public void AJointHeldHarderThanItBreaksAtBreaks()
    {
        ulong weak = Crate(new Vector2(0f, 3f), mass: 2f);
        Join(weak, _hinge, new HingeJoint2D { BreakForce = 5f });
        ulong strong = Crate(new Vector2(5f, 3f), mass: 2f);
        Join(strong, _hinge, new HingeJoint2D());

        // Held at its edge, a crate's weight turns the joint: one breaks by torque, one holds within both.
        ulong turning = Crate(new Vector2(10f, 3f), mass: 2f);
        Join(turning, _fixed, new FixedJoint2D { Anchor = new Vector2(-0.5f, 0f), BreakTorque = 1f });
        ulong held = Crate(new Vector2(15f, 3f), mass: 2f);
        Join(held, _fixed, new FixedJoint2D { Anchor = new Vector2(-0.5f, 0f), BreakForce = 1000f, BreakTorque = 1000f });

        var broken = new List<JointBroken2D>();
        for (int step = 0; step < 10; step++)
        {
            Run(1);
            broken.AddRange(_physics.JointsBroken);
        }

        Assert.Equal(2, broken.Count);
        JointBroken2D broke = Assert.Single(broken, joint => joint.Entity == weak);
        Assert.Equal((Joint2DKind.Hinge, 0ul), (broke.Joint, broke.ConnectedBody));
        Assert.True(broke.Force > 5f, $"held harder than it breaks at: {broke.Force}");
        JointBroken2D twisted = Assert.Single(broken, joint => joint.Entity == turning);
        Assert.True(twisted.Torque > 1f, $"turned harder than it breaks at: {twisted.Torque}");
        Assert.DoesNotContain(_hinge.Id, _world.ComponentsOf(weak));
        Assert.Contains(_hinge.Id, _world.ComponentsOf(strong));
        Assert.Contains(_fixed.Id, _world.ComponentsOf(held));

        Run(20);
        Assert.True(Y(weak) < 2.5f, $"it fell: {Y(weak)}");
        Assert.Equal(3f, Y(strong), 0.01f);
        Assert.Equal(3f, Y(held), 0.01f);
        Assert.Equal(2, _physics.Bodies.JointCount);
    }

    /// <summary>
    /// A joint is made again where where it holds changes - its anchor moved - the connected anchor
    /// worked out again; where it is told to keep its connected anchor, it is where it says; and it
    /// goes with its body, or with the body it holds, and is not made while there is none.
    /// </summary>
    [Fact]
    public void AJointIsMadeAgainAsWhereItHoldsChangesAndGoesWithItsBodies()
    {
        _world.Settings<Physics2DSettings>().Gravity = Vector2.Zero;
        ulong post = Crate(new Vector2(0f, 0f), type: BodyType2D.Static);
        ulong crate = Crate(new Vector2(2f, 0f));
        Join(crate, _hinge, new HingeJoint2D { ConnectedBody = new EntityRef(post) });
        Run(1);
        Box2D.JointId first = _physics.Bodies.JointOf(crate, Joint2DKind.Hinge)!.Value;
        Near(new Vector2(2f, 0f), Joint(crate, _hinge).ConnectedAnchor);
        Run(5);
        Assert.Equal(first, _physics.Bodies.JointOf(crate, Joint2DKind.Hinge));

        Join(crate, _hinge, Joint(crate, _hinge) with { Anchor = new Vector2(0.5f, 0f) });
        Run(1);
        Assert.NotEqual(first, _physics.Bodies.JointOf(crate, Joint2DKind.Hinge));
        Near(new Vector2(2.5f, 0f), Joint(crate, _hinge).ConnectedAnchor);

        Join(crate, _hinge, Joint(crate, _hinge) with { AutoConfigureConnectedAnchor = false, ConnectedAnchor = new Vector2(1f, 0f) });
        Run(1);
        Near(new Vector2(1f, 0f), Joint(crate, _hinge).ConnectedAnchor);

        // Holding its own body, it holds nothing; taken off, it is gone.
        ulong lone = Crate(new Vector2(6f, 0f));
        Join(lone, _hinge, new HingeJoint2D { ConnectedBody = new EntityRef(lone) });
        ulong dropped = Crate(new Vector2(9f, 0f));
        Join(dropped, _hinge, new HingeJoint2D());
        Run(1);
        Assert.Null(_physics.Bodies.JointOf(lone, Joint2DKind.Hinge));
        Assert.Equal(2, _physics.Bodies.JointCount);
        _world.RemoveComponent(dropped, _hinge.Id);
        Run(1);
        Assert.Equal(1, _physics.Bodies.JointCount);

        _world.RemoveComponent(post, _rigidbody.Id);
        _world.RemoveComponent(post, _box.Id);
        Run(1);
        Assert.Equal(0, _physics.Bodies.JointCount);

        _world.RemoveComponent(crate, _rigidbody.Id);
        Run(1);
        Assert.Equal(0, _physics.Bodies.JointCount);
    }

    /// <summary>
    /// A joint put on in the editor brings a Rigidbody 2D where there is none on its entity or above
    /// it; Edit Joint's dots are on its anchor and, where it is not worked out, its connected anchor, in
    /// the entity's own units, where its GlobalTransform puts them, the connected one in the world's or
    /// the other body's; and dragged, each moves the anchor it is on.
    /// </summary>
    [Fact]
    public void AJointBringsABodyAndItsAnchorsAreDraggedInTheScene()
    {
        using World world = World.Create();
        ComponentType<Rigidbody2D> rigidbody = Rigidbody2D.Register(world);
        BoxCollider2D.Register(world);
        CircleCollider2D.Register(world);
        CapsuleCollider2D.Register(world);
        PolygonCollider2D.Register(world);
        EdgeCollider2D.Register(world);
        TilemapCollider2D.Register(world);
        ComponentType<HingeJoint2D> hinge = HingeJoint2D.Register(world);
        SliderJoint2D.Register(world);
        WheelJoint2D.Register(world);
        DistanceJoint2D.Register(world);
        SpringJoint2D.Register(world);
        FixedJoint2D.Register(world);
        using var editing = new Schedule(world);
        editing.AddPlugin(new Joints2DEditing());

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 3);
        Transform placed = Transform.Identity;
        placed.TranslationX = 2f;
        placed.ScaleX = 2f;
        placed.ScaleY = 2f;
        batch.GetSpan<Transform>(0)[0] = placed;
        batch.GetSpan<Transform>(0)[1] = Transform.Identity with { TranslationX = 10f };
        batch.GetSpan<Transform>(0)[2] = Transform.Identity;
        (ulong lone, ulong body, ulong child) = (batch.Entities[0], batch.Entities[1], batch.Entities[2]);
        world.Apply(commands);
        commands = world.CreateCommandBuffer();
        commands.SetParent(child, body);
        world.Apply(commands);
        world.AddComponent(body, rigidbody.Id);
        world.RunBevyFrame();

        world.AddComponent(lone, hinge.Id);
        world.FillAddedInEditor(lone, hinge.Id);
        world.AddComponent(child, hinge.Id);
        world.FillAddedInEditor(child, hinge.Id);
        Assert.Contains(rigidbody.Id, world.ComponentsOf(lone));
        Assert.DoesNotContain(rigidbody.Id, world.ComponentsOf(child));
        Assert.Contains(world.EditableInScene, editable => editable.Component == hinge.Id && editable.Button == Joints2DEditing.Button);

        // Worked out as it is made: a dot on the anchor alone.
        Put(world, lone, hinge.Id, new HingeJoint2D { Anchor = new Vector2(0.5f, 0f) });
        var handles = new SceneEditHandles();
        Assert.True(world.SceneHandles(lone, hinge.Id, world.SceneEditBytes(lone, hinge.Id)!, handles));
        Assert.Equal([new Vector2(0.5f, 0f)], handles.Dots);

        // Kept where it says: in the world's units, as the entity's are scaled and moved.
        Put(world, lone, hinge.Id, new HingeJoint2D { Anchor = new Vector2(0.5f, 0f), AutoConfigureConnectedAnchor = false, ConnectedAnchor = new Vector2(1f, 1f) });
        byte[] bytes = world.SceneEditBytes(lone, hinge.Id)!;
        world.SceneHandles(lone, hinge.Id, bytes, handles);
        Assert.Equal(2, handles.Dots.Count);
        Near(new Vector2(-0.5f, 0.5f), handles.Dots[1]);

        HingeJoint2D moved = MemoryMarshal.Read<HingeJoint2D>(world.SceneEdited(lone, hinge.Id, bytes, new SceneEdit(SceneEditKind.Moved, 1, Vector2.Zero, false, false))!);
        Near(new Vector2(2f, 0f), moved.ConnectedAnchor);
        Assert.Equal(new Vector2(0.5f, 0f), moved.Anchor);
        moved = MemoryMarshal.Read<HingeJoint2D>(world.SceneEdited(lone, hinge.Id, bytes, new SceneEdit(SceneEditKind.Moved, 0, new Vector2(0f, 1f), false, false))!);
        Assert.Equal(new Vector2(0f, 1f), moved.Anchor);
        Near(new Vector2(1f, 1f), moved.ConnectedAnchor);

        // Naming a body: in that body's own units.
        Put(world, lone, hinge.Id, new HingeJoint2D { AutoConfigureConnectedAnchor = false, ConnectedBody = new EntityRef(body), ConnectedAnchor = new Vector2(-8f, 0f) });
        bytes = world.SceneEditBytes(lone, hinge.Id)!;
        world.SceneHandles(lone, hinge.Id, bytes, handles);
        Near(Vector2.Zero, handles.Dots[1]);
        moved = MemoryMarshal.Read<HingeJoint2D>(world.SceneEdited(lone, hinge.Id, bytes, new SceneEdit(SceneEditKind.Moved, 1, new Vector2(1f, 0f), false, false))!);
        Near(new Vector2(-6f, 0f), moved.ConnectedAnchor);
    }

    private static void Put<T>(World world, ulong entity, ComponentId component, T value)
        where T : unmanaged =>
        world.WriteComponent(entity, component, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));

    /// <summary>
    /// A joint holding nothing - naming an entity with no body above it and no collider, or its own
    /// body - is said in the log once, by its entity's name, and said again only after it held; the
    /// Inspector says why under it, and that it is on no body where it is.
    /// </summary>
    [Fact]
    public void AJointHoldingNothingIsSaidOnceAndNotedInTheInspector()
    {
        ulong crate = Crate(new Vector2(0f, 3f));
        _world.SetEntityName(crate, "Crate");
        ulong bare = Placed(new Vector2(2f, 3f));
        LogReader log = LogReader.FromNow();

        Join(crate, _hinge, new HingeJoint2D { ConnectedBody = new EntityRef(bare) });
        Run(3);
        Assert.Equal(0, _physics.Bodies.JointCount);
        Assert.Equal(["Physics 2D: the Hinge Joint 2D on Crate holds nothing: its Connected Body has no Rigidbody 2D at or above it and no collider."], Said(log));

        // Given a collider it is ground, which the joint holds; named to its own body, it holds nothing again, said again.
        _world.AddComponent(bare, _box.Id);
        Put(bare, _box.Id, new BoxCollider2D { Size = Vector2.One });
        Run(2);
        Assert.Equal(1, _physics.Bodies.JointCount);
        Join(crate, _hinge, Joint(crate, _hinge) with { ConnectedBody = new EntityRef(crate) });
        Run(2);
        Assert.Equal(0, _physics.Bodies.JointCount);
        Assert.Equal(["Physics 2D: the Hinge Joint 2D on Crate holds nothing: its Connected Body is on its own body."], Said(log));

        using var editing = new Schedule(_world);
        editing.AddPlugin(new Joints2DEditing());
        Assert.Equal("It holds nothing: its Connected Body is on its own body.", _world.NoteInEditor(crate, _hinge.Id));
        Join(crate, _hinge, Joint(crate, _hinge) with { ConnectedBody = new EntityRef(bare) });
        Assert.Equal("", _world.NoteInEditor(crate, _hinge.Id));
        Join(crate, _hinge, Joint(crate, _hinge) with { ConnectedBody = new EntityRef(Placed(Vector2.Zero)) });
        Assert.Equal("It holds nothing: its Connected Body has no Rigidbody 2D at or above it and no collider.", _world.NoteInEditor(crate, _hinge.Id));

        ulong loose = Placed(Vector2.Zero);
        Join(loose, _spring, new SpringJoint2D());
        Assert.Equal("It holds nothing: it is on no body, with no Rigidbody 2D on its entity or above it.", _world.NoteInEditor(loose, _spring.Id));
    }

    /// <summary>What the joints said in the log since <paramref name="log"/> last read it.</summary>
    private static List<string> Said(LogReader log)
    {
        List<LogEntry> entries = [];
        log.Read(entries);
        return [.. entries.Select(entry => entry.Message).Where(message => message.StartsWith("Physics 2D: the ", StringComparison.Ordinal))];
    }

    /// <summary>A joint put on <paramref name="entity"/>, or changed there.</summary>
    private void Join<T>(ulong entity, ComponentType<T> joint, T value)
        where T : unmanaged
    {
        if (!_world.ComponentsOf(entity).Contains(joint.Id))
        {
            _world.AddComponent(entity, joint.Id);
        }

        Put(entity, joint.Id, value);
    }

    /// <summary>What a joint on <paramref name="entity"/> holds now.</summary>
    private T Joint<T>(ulong entity, ComponentType<T> joint)
        where T : unmanaged
    {
        var bytes = new byte[Marshal.SizeOf<T>()];
        _world.ReadComponent(entity, joint.Id, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
