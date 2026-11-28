using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// The joints of Physics 3D playing: a door on a hinge, its limits and its motor to a speed and to an
/// angle; a slider, its limits and its motor; a ball joint's pendulum; a rod, a rope and a spring; two
/// crates fixed together; a ragdoll joint's cone and twist; breaking; the bodies a joint holds meeting
/// or not; what is worked out written back; ground; a body reshaped; and a character, which none holds.
/// </summary>
public sealed partial class Physics3DTests
{
    /// <summary>A door a meter wide, two high and ten centimeters deep, of ten kilograms, at <paramref name="at"/>.</summary>
    private ulong Door(Vector3 at) =>
        Spawn(
            at,
            (_rigidbody, new Rigidbody3D { Type = BodyType3D.Dynamic, Mass = 10f, GravityScale = 1f }),
            (_box, new BoxCollider3D { Size = new Vector3(1f, 2f, 0.1f), Density = 1f }));

    /// <summary>A door at (0.5, 1, 0) on a hinge along up through its left edge, at the world's origin.</summary>
    private ulong HingedDoor(HingeJoint3D hinge)
    {
        ulong door = Door(new Vector3(0.5f, 1f, 0f));
        Join(door, _world.Component<HingeJoint3D>(), hinge with { Anchor = new Vector3(-0.5f, 0f, 0f) });
        Run(1);
        return door;
    }

    /// <summary>Puts <paramref name="value"/> on <paramref name="entity"/>, added.</summary>
    private void Join<T>(ulong entity, ComponentType<T> type, T value)
        where T : unmanaged
    {
        _world.AddComponent(entity, type.Id);
        Put(entity, type.Id, value);
        _world.RunBevyFrame();
    }

    private T Of<T>(ulong entity, ComponentType<T> type)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
        _world.ReadComponent(entity, type.Id, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }

    /// <summary>Where a point of an entity's own is in the world, as its Transform puts it.</summary>
    private Vector3 PointOf(ulong entity, Vector3 local) => Vector3.Transform(local, Rotation(entity)) + new Vector3(X(entity), Y(entity), Z(entity));

    /// <summary>
    /// A hinge holds a door up against gravity, turning about its line alone: pushed, it swings about
    /// the line through its edge, as far from it as it was, and turns about up and no other way.
    /// </summary>
    [Fact]
    public void AHingeHoldsADoorTurningAboutItsAxis()
    {
        ulong door = HingedDoor(new HingeJoint3D());
        Assert.Equal(1, _physics.Bodies.JointCount);
        Write(door, Body(door) with { LinearVelocity = new Vector3(0f, 0f, -2f) });

        Run(60);

        Assert.InRange(Y(door), 0.97f, 1.03f);
        Assert.InRange(new Vector2(X(door), Z(door)).Length(), 0.48f, 0.52f);
        Assert.True(MathF.Abs(AngleAbout(door, Vector3.UnitY)) > 20f, $"turned {AngleAbout(door, Vector3.UnitY)}");
        Quaternion turned = Rotation(door);
        Assert.True(MathF.Abs(turned.X) < 0.02f && MathF.Abs(turned.Z) < 0.02f, $"{turned}");
        Assert.Equal(AngleAbout(door, Vector3.UnitY), _physics.Bodies.JointPosition(door, Joint3DKind.Hinge)!.Value, 1f);

        // A trapdoor on a hinge along X at its edge falls open about X and no other way.
        ulong trapdoor = Spawn(
            new Vector3(10f, 1f, 0.5f),
            (_rigidbody, new Rigidbody3D { Type = BodyType3D.Dynamic, Mass = 10f, GravityScale = 1f }),
            (_box, new BoxCollider3D { Size = new Vector3(1f, 0.1f, 1f), Density = 1f }));
        Join(trapdoor, _world.Component<HingeJoint3D>(), new HingeJoint3D { Anchor = new Vector3(0f, 0f, -0.5f), Axis = Vector3.UnitX });
        Run(30);
        Assert.True(MathF.Abs(AngleAbout(trapdoor, Vector3.UnitX)) > 30f, $"fell open by {AngleAbout(trapdoor, Vector3.UnitX)}");
        Quaternion opened = Rotation(trapdoor);
        Assert.True(MathF.Abs(opened.Y) < 0.02f && MathF.Abs(opened.Z) < 0.02f, $"{opened}");
        Assert.Equal(new Vector3(10f, 1f, 0f), PointOf(trapdoor, new Vector3(0f, 0f, -0.5f)), new Vector3Within(0.02f));
    }

    /// <summary>A joint's anchor changed as the game plays makes it again, holding where it now says.</summary>
    [Fact]
    public void AnAnchorChangedAsItPlaysMakesTheJointAgain()
    {
        ComponentType<HingeJoint3D> hinge = _world.Component<HingeJoint3D>();
        ulong door = HingedDoor(new HingeJoint3D());
        Run(10);
        int made = _physics.Bodies.JointsMade;

        Put(door, hinge.Id, Of(door, hinge) with { Anchor = new Vector3(0.5f, 0f, 0f) });
        Run(1);
        Assert.Equal(made + 1, _physics.Bodies.JointsMade);
        Write(door, Body(door) with { LinearVelocity = new Vector3(0f, 0f, 2f) });
        Run(60);

        // About the line through its right edge, at x 1, now.
        Assert.InRange(new Vector2(X(door) - 1f, Z(door)).Length(), 0.48f, 0.52f);
        Assert.True(MathF.Abs(AngleAbout(door, Vector3.UnitY)) > 20f, $"turned {AngleAbout(door, Vector3.UnitY)}");
    }

    /// <summary>A body a joint holds taken away takes the joint with it, and what it held is let go.</summary>
    [Fact]
    public void ABodyTakenAwayTakesItsJoint()
    {
        ulong post = Crate(new Vector3(0f, 1f, 0f), type: BodyType3D.Kinematic);
        ulong door = Door(new Vector3(0.82f, 1f, 0f));
        Join(door, _world.Component<HingeJoint3D>(), new HingeJoint3D { ConnectedBody = new EntityRef(post), Anchor = new Vector3(-0.5f, 0f, 0f) });
        Run(30);
        Assert.Equal(1, _physics.Bodies.JointCount);
        Assert.InRange(Y(door), 0.97f, 1.03f);

        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.Despawn(post);
        _world.Apply(commands);
        _world.RunBevyFrame();
        Run(30);

        Assert.Equal(0, _physics.Bodies.JointCount);
        Assert.True(Y(door) < 0.5f, $"fell to {Y(door)}");

        // Its own body taken away, too.
        ulong lamp = Crate(new Vector3(5f, 1f, 0f));
        Join(lamp, _world.Component<BallJoint3D>(), new BallJoint3D { Anchor = new Vector3(0f, 0.5f, 0f) });
        Run(5);
        Assert.Equal(1, _physics.Bodies.JointCount);
        commands = _world.CreateCommandBuffer();
        commands.Despawn(lamp);
        _world.Apply(commands);
        _world.RunBevyFrame();
        Run(5);
        Assert.Equal(0, _physics.Bodies.JointCount);
    }

    /// <summary>
    /// A hinge's limits stop it at its upper angle one way and at its lower the other: slammed into one,
    /// it goes past it by no more than a step's turn before it is pulled back, and stays within them.
    /// </summary>
    [Fact]
    public void AHingesLimitsStopIt()
    {
        ulong door = HingedDoor(new HingeJoint3D { UseLimits = true, LowerAngle = -20f, UpperAngle = 45f });
        Write(door, Body(door) with { LinearVelocity = new Vector3(0f, 0f, -3f) });
        float most = float.NegativeInfinity;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            most = MathF.Max(most, AngleAbout(door, Vector3.UnitY));
        }

        Assert.InRange(most, 40f, 47f);

        Write(door, Body(door) with { LinearVelocity = new Vector3(0f, 0f, 6f), AngularVelocity = Vector3.Zero });
        float least = float.PositiveInfinity;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            float angle = AngleAbout(door, Vector3.UnitY);
            least = MathF.Min(least, angle);
            if (step >= 45)
            {
                Assert.InRange(angle, -21f, 46f);
            }
        }

        Assert.InRange(least, -27f, -18f);
    }

    /// <summary>A hinge's motor turns it at its speed, and to its target angle, holding it there; changed, to the next.</summary>
    [Fact]
    public void AHingesMotorTurnsItToASpeedOrToAnAngle()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ComponentType<HingeJoint3D> hinge = _world.Component<HingeJoint3D>();
        ulong door = HingedDoor(new HingeJoint3D { Motor = JointMotor3D.Speed, MotorSpeed = 90f });

        Run(60);
        Assert.InRange(_physics.Bodies.JointPosition(door, Joint3DKind.Hinge)!.Value, 80f, 95f);

        Put(door, hinge.Id, Of(door, hinge) with { Motor = JointMotor3D.Target, TargetAngle = 30f });
        Run(180);
        Assert.InRange(_physics.Bodies.JointPosition(door, Joint3DKind.Hinge)!.Value, 28f, 32f);
        Assert.InRange(AngleAbout(door, Vector3.UnitY), 28f, 32f);

        Put(door, hinge.Id, Of(door, hinge) with { TargetAngle = -45f });
        Run(180);
        Assert.InRange(AngleAbout(door, Vector3.UnitY), -47f, -43f);
    }

    /// <summary>
    /// A slider keeps a crate on its line and at its turn, however it is pushed; its limits stop it, and
    /// its motor drives it to a speed and to a place.
    /// </summary>
    [Fact]
    public void ASliderKeepsItsLineAndItsMotorDrivesIt()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ComponentType<SliderJoint3D> slider = _world.Component<SliderJoint3D>();
        ulong crate = Crate(new Vector3(0f, 1f, 0f));
        Join(crate, slider, new SliderJoint3D());
        Run(1);
        Write(crate, Body(crate) with { LinearVelocity = new Vector3(1f, 1f, 1f), AngularVelocity = new Vector3(90f, 0f, 45f) });

        Run(60);
        Assert.InRange(X(crate), 0.9f, 1.1f);
        Assert.InRange(Y(crate), 0.99f, 1.01f);
        Assert.InRange(Z(crate), -0.01f, 0.01f);
        Assert.True(MathF.Abs(Rotation(crate).W) > 0.9999f, $"{Rotation(crate)}");

        Put(crate, slider.Id, Of(crate, slider) with { UseLimits = true, LowerTranslation = -0.5f, UpperTranslation = 1.5f });
        Write(crate, Body(crate) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Run(60);
        Assert.InRange(X(crate), 1.4f, 1.55f);

        Put(crate, slider.Id, Of(crate, slider) with { Motor = JointMotor3D.Target, TargetPosition = 0.3f });
        Run(180);
        Assert.InRange(X(crate), 0.28f, 0.32f);
        Assert.InRange(_physics.Bodies.JointPosition(crate, Joint3DKind.Slider)!.Value, 0.28f, 0.32f);

        Put(crate, slider.Id, Of(crate, slider) with { Motor = JointMotor3D.Speed, MotorSpeed = -0.5f, UseLimits = false });
        Run(60);
        Assert.InRange(X(crate), -0.25f, -0.15f);
    }

    /// <summary>A ball joint holds a crate as far from a point as it was, swinging under it and turning any way.</summary>
    [Fact]
    public void ABallJointHoldsAPendulum()
    {
        ulong bob = Crate(new Vector3(1f, 2f, 0f));
        Join(bob, _world.Component<BallJoint3D>(), new BallJoint3D { Anchor = new Vector3(-1f, 0f, 0f) });
        float lowest = 2f;
        for (int step = 0; step < 60; step++)
        {
            Run(1);
            Assert.InRange(Vector3.Distance(PointOf(bob, new Vector3(-1f, 0f, 0f)), new Vector3(0f, 2f, 0f)), 0f, 0.02f);
            lowest = MathF.Min(lowest, Y(bob));
        }

        Assert.True(lowest < 1.3f, $"swung down to {lowest}");
        Assert.True(MathF.Abs(AngleAbout(bob, Vector3.UnitZ)) > 20f, "turned as it swung");
    }

    /// <summary>
    /// A distance joint keeps a crate as far from a point as it was made, two meters, a rod, saying how far that was;
    /// a rope lets it come nearer, and goes no further.
    /// </summary>
    [Fact]
    public void ADistanceJointIsARodOrARope()
    {
        ComponentType<DistanceJoint3D> distance = _world.Component<DistanceJoint3D>();
        var point = new Vector3(0f, 2f, 0f);
        ulong rod = Crate(new Vector3(2f, 2f, 0f));
        Join(rod, distance, new DistanceJoint3D { ConnectedAnchor = point });
        ulong rope = Crate(new Vector3(1f, 2f, 5f));
        Join(rope, distance, new DistanceJoint3D { ConnectedAnchor = point with { Z = 5f }, MaxDistanceOnly = true });
        Run(1);
        Assert.Equal(2f, Of(rod, distance).Distance, 3);
        Write(rope, Body(rope) with { LinearVelocity = new Vector3(-3f, 3f, 0f) });

        float nearest = float.PositiveInfinity;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            Assert.InRange(Vector3.Distance(new Vector3(X(rod), Y(rod), Z(rod)), point), 1.98f, 2.02f);
            float apart = Vector3.Distance(new Vector3(X(rope), Y(rope), Z(rope)), point with { Z = 5f });
            Assert.True(apart < 1.03f, $"the rope let it go {apart} away");
            nearest = MathF.Min(nearest, apart);
        }

        Assert.True(nearest < 0.8f, $"the rope came no nearer than {nearest}");
    }

    /// <summary>A spring lets a crate hanging from it stretch past its length and pulls it back; of no stiffness, it is a rod.</summary>
    [Fact]
    public void ASpringStretchesAndPullsBack()
    {
        ComponentType<SpringJoint3D> spring = _world.Component<SpringJoint3D>();
        var point = new Vector3(0f, 2f, 0f);
        ulong bob = Crate(new Vector3(0f, 1f, 0f));
        Join(bob, spring, new SpringJoint3D { ConnectedAnchor = point, Frequency = 1f, DampingRatio = 0.1f });
        ulong stiff = Crate(new Vector3(5f, 1f, 0f));
        Join(stiff, spring, new SpringJoint3D { ConnectedAnchor = point with { X = 5f }, Frequency = 0f });

        float most = 0f;
        float after = float.PositiveInfinity;
        for (int step = 0; step < 120; step++)
        {
            Run(1);
            float apart = point.Y - Y(bob);
            if (apart >= most)
            {
                most = apart;
                after = apart;
            }
            else
            {
                after = MathF.Min(after, apart);
            }

            Assert.InRange(point.Y - Y(stiff), 0.98f, 1.02f);
        }

        Assert.True(most > 1.2f, $"stretched to {most}");
        Assert.True(after < most - 0.1f, $"pulled back to {after} from {most}");
    }

    /// <summary>A fixed joint holds two crates as they were: one pushed and turned, the other goes with it.</summary>
    [Fact]
    public void AFixedJointHoldsTwoCratesTogether()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong first = Crate(new Vector3(0f, 1f, 0f));
        ulong second = Crate(new Vector3(0.64f, 1f, 0f));
        Join(second, _world.Component<FixedJoint3D>(), new FixedJoint3D { ConnectedBody = new EntityRef(first) });
        Run(1);
        Write(first, Body(first) with { LinearVelocity = new Vector3(0f, 1f, 0.5f), AngularVelocity = new Vector3(0f, 45f, 30f) });

        Run(60);

        Vector3 offset = Vector3.Transform(new Vector3(X(second), Y(second), Z(second)) - new Vector3(X(first), Y(first), Z(first)), Quaternion.Inverse(Rotation(first)));
        Assert.Equal(new Vector3(0.64f, 0f, 0f), offset, new Vector3Within(0.02f));
        Assert.True(MathF.Abs(Quaternion.Dot(Rotation(first), Rotation(second))) > 0.999f);
        Assert.True(Y(first) > 1.3f, "it moved");
    }

    /// <summary>
    /// A ragdoll joint keeps a limb's axis within its cone however hard it is swung, and its twist within
    /// its range: past them by no more than a step's swing before it is pulled back.
    /// </summary>
    [Fact]
    public void ARagdollJointKeepsALimbInItsConeAndItsTwist()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong Limb(float x) => Spawn(
            new Vector3(x, 1.5f, 0f),
            (_rigidbody, new Rigidbody3D { Type = BodyType3D.Dynamic, Mass = 2f, GravityScale = 1f }),
            (_box, new BoxCollider3D { Size = new Vector3(0.2f, 1f, 0.2f), Density = 1f }));
        var held = new RagdollJoint3D
        {
            Anchor = new Vector3(0f, 0.5f, 0f),
            SwingAngle = 30f,
            SwingAngleAcross = 10f,
            LowerTwist = -10f,
            UpperTwist = 10f,
        };

        // One swung toward its Swing Axis, X, as far as 30 degrees; one swung square to it, as far as 10.
        ulong limb = Limb(0f);
        Join(limb, _world.Component<RagdollJoint3D>(), held);
        ulong across = Limb(5f);
        Join(across, _world.Component<RagdollJoint3D>(), held);
        Run(1);
        Write(limb, Body(limb) with { LinearVelocity = new Vector3(6f, 0f, 0f) });
        Write(across, Body(across) with { LinearVelocity = new Vector3(0f, 0f, 6f) });

        float widest = 0f;
        float narrowest = 0f;
        for (int step = 0; step < 90; step++)
        {
            Run(1);
            float swung = MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, Rotation(limb)).Y, -1f, 1f)) * (180f / MathF.PI);
            float square = MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, Rotation(across)).Y, -1f, 1f)) * (180f / MathF.PI);
            widest = MathF.Max(widest, swung);
            narrowest = MathF.Max(narrowest, square);
            Assert.InRange(Vector3.Distance(PointOf(limb, new Vector3(0f, 0.5f, 0f)), new Vector3(0f, 2f, 0f)), 0f, 0.03f);
            if (step >= 45)
            {
                Assert.True(swung <= 31.5f, $"swung {swung} at {step}");
                Assert.True(square <= 11.5f, $"swung across {square} at {step}: {Vector3.Transform(Vector3.UnitY, Rotation(across))}, the other {Vector3.Transform(Vector3.UnitY, Rotation(limb))}");
            }
        }

        Assert.InRange(widest, 25f, 40f);
        Assert.InRange(narrowest, 8f, 22f);

        Write(limb, Body(limb) with { LinearVelocity = Vector3.Zero, AngularVelocity = new Vector3(0f, 720f, 0f) });
        float twisted = 0f;
        for (int step = 0; step < 60; step++)
        {
            Run(1);
            float twist = MathF.Abs(AngleAbout(limb, Vector3.Transform(Vector3.UnitY, Rotation(limb))));
            twisted = MathF.Max(twisted, twist);
            if (step >= 30)
            {
                Assert.True(twist <= 11f, $"twisted {twist} at {step}");
            }
        }

        Assert.InRange(twisted, 8f, 24f);

        // Twisted the other way, the other limb stops at its lower twist.
        Write(across, Body(across) with { LinearVelocity = Vector3.Zero, AngularVelocity = new Vector3(0f, -720f, 0f) });
        float untwisted = 0f;
        for (int step = 0; step < 60; step++)
        {
            Run(1);
            float twist = AngleAbout(across, Vector3.Transform(Vector3.UnitY, Rotation(across)));
            untwisted = MathF.Min(untwisted, twist);
            if (step >= 30)
            {
                Assert.True(twist >= -11f, $"twisted {twist} at {step}");
            }
        }

        Assert.InRange(untwisted, -24f, -8f);
    }

    /// <summary>
    /// A joint holding harder than its Break Force breaks after the step: said, its component taken off
    /// its entity, and what it held let go; one strong enough holds.
    /// </summary>
    [Fact]
    public void AJointBreaksAtItsForce()
    {
        ComponentType<HingeJoint3D> hinge = _world.Component<HingeJoint3D>();
        ulong weak = Door(new Vector3(0.5f, 1f, 0f));
        Join(weak, hinge, new HingeJoint3D { Anchor = new Vector3(-0.5f, 0f, 0f), BreakForce = 50f });
        ulong strong = Door(new Vector3(5.5f, 1f, 0f));
        Join(strong, hinge, new HingeJoint3D { Anchor = new Vector3(-0.5f, 0f, 0f), BreakForce = 500f });

        Run(1);

        JointBroken3D broken = Assert.Single(_physics.JointsBroken);
        Assert.Equal((weak, Joint3DKind.Hinge, 0UL), (broken.Entity, broken.Joint, broken.ConnectedBody));
        Assert.InRange(broken.Force, 90f, 110f);
        Assert.DoesNotContain(hinge.Id, _world.ComponentsOf(weak));
        Assert.Contains(hinge.Id, _world.ComponentsOf(strong));
        Assert.Equal(1, _physics.Bodies.JointCount);

        Run(30);
        Assert.True(Y(weak) < 0.5f, $"fell to {Y(weak)}");
        Assert.InRange(Y(strong), 0.97f, 1.03f);
        Assert.Empty(_physics.JointsBroken);
    }

    /// <summary>
    /// The bodies a joint holds do not meet unless it says they do: a crate on a rope to a slab falls
    /// through it, and with Enable Collision lands on it; the joint gone, they meet again, and a pair code
    /// asked not to meet is left so.
    /// </summary>
    [Fact]
    public void TheBodiesAJointHoldsMeetOnlyWhereItSays()
    {
        ComponentType<DistanceJoint3D> rope = _world.Component<DistanceJoint3D>();
        ulong slab = Spawn(Vector3.Zero, (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(2f, 0.2f, 2f) }));
        ulong through = Crate(new Vector3(0f, 1f, 0f));
        Join(through, rope, new DistanceJoint3D { ConnectedBody = new EntityRef(slab), AutoConfigureDistance = false, Distance = 10f, MaxDistanceOnly = true });

        ulong other = Spawn(new Vector3(5f, 0f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }), (_box, new BoxCollider3D { Size = new Vector3(2f, 0.2f, 2f) }));
        ulong landing = Crate(new Vector3(5f, 1f, 0f));
        Join(landing, rope, new DistanceJoint3D { ConnectedBody = new EntityRef(other), AutoConfigureDistance = false, Distance = 10f, MaxDistanceOnly = true, EnableCollision = true });
        _physics.IgnoreCollision(slab, other);

        Run(90);
        Assert.True(Y(through) < -0.5f, $"fell through to {Y(through)}");
        Assert.InRange(Y(landing), 0.38f, 0.46f);

        // Told as it plays not to have them meet, it falls through too.
        Put(landing, rope.Id, Of(landing, rope) with { EnableCollision = false });
        Run(60);
        Assert.True(Y(landing) < -0.5f, $"fell through to {Y(landing)}");

        // Its rope taken off, put back above the slab, it lands on it.
        _world.RemoveComponent(through, rope.Id);
        _world.RunBevyFrame();
        Transform above = _world.ReadTransform(through)!.Value;
        above.TranslationY = 1f;
        _world.WriteTransform(through, above);
        Write(through, Body(through) with { LinearVelocity = Vector3.Zero });
        Run(90);
        Assert.InRange(Y(through), 0.38f, 0.46f);
        Assert.True(_physics.GetIgnoreCollision(slab, other));
    }

    /// <summary>What a joint says to work out is written back after the step: the connected anchor where the anchor was, in the other's own units, and the distance.</summary>
    [Fact]
    public void WhatAJointWorksOutIsWrittenBack()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ComponentType<HingeJoint3D> hinge = _world.Component<HingeJoint3D>();
        ComponentType<SpringJoint3D> spring = _world.Component<SpringJoint3D>();
        ulong first = Spawn(new Vector3(0f, 1f, 0f), new Vector3(2f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Dynamic, Mass = 1f, GravityScale = 1f }), (_box, CrateBox));
        Turn(first, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f));
        ulong second = Crate(new Vector3(2f, 1f, 0f));
        Join(second, hinge, new HingeJoint3D { ConnectedBody = new EntityRef(first), Anchor = new Vector3(-1f, 0f, 0f) });
        ulong third = Crate(new Vector3(0f, 1f, 3f));
        Join(third, spring, new SpringJoint3D { ConnectedBody = new EntityRef(first), AutoConfigureConnectedAnchor = false, ConnectedAnchor = Vector3.Zero });

        Run(1);

        // The anchor at (1, 1, 0) in the world: from the first, turned a quarter about up and twice as big, it is half a unit along its Z.
        Assert.Equal(new Vector3(0f, 0f, 0.5f), Of(second, hinge).ConnectedAnchor, new Vector3Within(0.001f));
        Assert.Equal(3f, Of(third, spring).Distance, 3);
        Assert.Equal(Vector3.Zero, Of(third, spring).ConnectedAnchor);
    }

    /// <summary>A joint to ground holds to it where the connected anchor is in ground's own units, scaled as ground is.</summary>
    [Fact]
    public void AJointToGroundHoldsInItsUnits()
    {
        ulong ground = Placed(new Vector3(0f, 2f, 0f), new Vector3(2f), _box.Id);
        Put(ground, _box.Id, new BoxCollider3D { Size = new Vector3(0.1f) });
        ulong bob = Crate(new Vector3(1f, 2f, 0f));
        Join(bob, _world.Component<BallJoint3D>(), new BallJoint3D { ConnectedBody = new EntityRef(ground), AutoConfigureConnectedAnchor = false, ConnectedAnchor = new Vector3(0.5f, 0f, 0f) });

        Run(60);

        Assert.Equal(new Vector3(1f, 2f, 0f), new Vector3(X(bob), Y(bob), Z(bob)), new Vector3Within(0.02f));
    }

    /// <summary>A body reshaped under its hinge - another collider put under it, its middle moved - is held where it was.</summary>
    [Fact]
    public void ABodyReshapedIsHeldWhereItWas()
    {
        ulong door = HingedDoor(new HingeJoint3D());
        Under(door, new Vector3(0.5f, 0f, 0f), (_box, new BoxCollider3D { Size = new Vector3(0.5f, 0.5f, 0.5f), Density = 50f }));
        int made = _physics.Bodies.ShapesMade;

        Run(60);

        Assert.True(_physics.Bodies.ShapesMade > made, "the door was made again");
        Assert.Equal(new Vector3(0f, 1f, 0f), PointOf(door, new Vector3(-0.5f, 0f, 0f)), new Vector3Within(0.02f));
        Assert.InRange(Y(door), 0.97f, 1.03f);
    }

    /// <summary>
    /// A joint added in the editor brings a Rigidbody 3D where none is at or above its entity; Edit
    /// Joint puts a point on its anchor, and one on its connected anchor where it is not worked out, in
    /// the entity's own units; a point moved moves its anchor, the connected one in the world's units or
    /// the other body's.
    /// </summary>
    [Fact]
    public void EditJointMovesTheAnchorsByTheirPoints()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Joints3DEditing());
        ComponentType<HingeJoint3D> hinge = _world.Component<HingeJoint3D>();
        ulong lone = Placed(new Vector3(2f, 0f, 0f), new Vector3(2f));
        ulong body = Crate(new Vector3(10f, 0f, 0f));
        ulong child = Under(body, Vector3.Zero, (_box, new BoxCollider3D { Size = Vector3.One }));
        _world.AddComponent(lone, hinge.Id);
        _world.FillAddedInEditor(lone, hinge.Id);
        _world.AddComponent(child, hinge.Id);
        _world.FillAddedInEditor(child, hinge.Id);
        Assert.Contains(_rigidbody.Id, _world.ComponentsOf(lone));
        Assert.DoesNotContain(_rigidbody.Id, _world.ComponentsOf(child));
        Assert.Contains(_world.EditableInScene, editable => editable.Component == hinge.Id && editable.Button == Joints3DEditing.Button);

        // Worked out as it is made: a point on the anchor alone.
        Put(lone, hinge.Id, new HingeJoint3D { Anchor = new Vector3(0.5f, 0f, 0f) });
        var handles = new SceneEditHandles();
        Assert.True(_world.SceneHandles(lone, hinge.Id, _world.SceneEditBytes(lone, hinge.Id)!, handles));
        Assert.Equal([new Vector3(0.5f, 0f, 0f)], handles.Points);

        // Kept where it says: in the world's units, as the entity's are scaled and moved.
        Put(lone, hinge.Id, new HingeJoint3D { Anchor = new Vector3(0.5f, 0f, 0f), AutoConfigureConnectedAnchor = false, ConnectedAnchor = new Vector3(1f, 1f, 1f) });
        byte[] bytes = _world.SceneEditBytes(lone, hinge.Id)!;
        _world.SceneHandles(lone, hinge.Id, bytes, handles);
        Assert.Equal(2, handles.Points.Count);
        Assert.Equal(new Vector3(-0.5f, 0.5f, 0.5f), handles.Points[1], new Vector3Within(1e-4f));

        HingeJoint3D moved = MemoryMarshal.Read<HingeJoint3D>(_world.SceneEdited(lone, hinge.Id, bytes, new SceneEdit(SceneEditKind.PointMoved, 1, default, false, false) { Point = Vector3.Zero })!);
        Assert.Equal(new Vector3(2f, 0f, 0f), moved.ConnectedAnchor, new Vector3Within(1e-4f));
        Assert.Equal(new Vector3(0.5f, 0f, 0f), moved.Anchor);
        moved = MemoryMarshal.Read<HingeJoint3D>(_world.SceneEdited(lone, hinge.Id, bytes, new SceneEdit(SceneEditKind.PointMoved, 0, default, false, false) { Point = Vector3.UnitY })!);
        Assert.Equal((Vector3.UnitY, new Vector3(1f, 1f, 1f)), (moved.Anchor, moved.ConnectedAnchor));

        // A dot's edit, which a joint has none of, changes nothing.
        moved = MemoryMarshal.Read<HingeJoint3D>(_world.SceneEdited(lone, hinge.Id, bytes, new SceneEdit(SceneEditKind.Moved, 0, Vector2.One, false, false))!);
        Assert.Equal(new Vector3(0.5f, 0f, 0f), moved.Anchor);

        // Naming a body: in that body's own units.
        Put(lone, hinge.Id, new HingeJoint3D { AutoConfigureConnectedAnchor = false, ConnectedBody = new EntityRef(body), ConnectedAnchor = new Vector3(-8f, 0f, 0f) });
        bytes = _world.SceneEditBytes(lone, hinge.Id)!;
        _world.SceneHandles(lone, hinge.Id, bytes, handles);
        Assert.Equal(Vector3.Zero, handles.Points[1], new Vector3Within(1e-4f));
        moved = MemoryMarshal.Read<HingeJoint3D>(_world.SceneEdited(lone, hinge.Id, bytes, new SceneEdit(SceneEditKind.PointMoved, 1, default, false, false) { Point = Vector3.UnitX })!);
        Assert.Equal(new Vector3(-6f, 0f, 0f), moved.ConnectedAnchor, new Vector3Within(1e-4f));
    }

    /// <summary>A joint taken off its entity lets go of what it held, which falls.</summary>
    [Fact]
    public void AJointTakenOffLetsGo()
    {
        ComponentType<HingeJoint3D> hinge = _world.Component<HingeJoint3D>();
        ulong door = HingedDoor(new HingeJoint3D());
        Run(30);
        Assert.InRange(Y(door), 0.97f, 1.03f);

        _world.RemoveComponent(door, hinge.Id);
        _world.RunBevyFrame();
        Run(30);
        Assert.Equal(0, _physics.Bodies.JointCount);
        Assert.True(Y(door) < 0.5f, $"fell to {Y(door)}");
    }

    /// <summary>
    /// A crate joined to a character is dragged at the character's speed, which it carries on at once
    /// let go, and never pulls the character back; a character joined to the world, or to another
    /// character, holds nothing, which the log says once and the Inspector says under the joint.
    /// </summary>
    [Fact]
    public void ACharacterDragsWhatIsJoinedToItAtItsSpeed()
    {
        const string Why = "a character is moved by its own moves alone, so a joint holds it only to a Dynamic body, and its other end is not one";
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ComponentType<BallJoint3D> ball = _world.Component<BallJoint3D>();
        ulong person = Spawn(new Vector3(0f, 1f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Kinematic }), (_capsule, Person));
        _world.AddComponent(person, _character.Id);
        Put(person, _character.Id, new CharacterController3D());
        _world.SetEntityName(person, "Hero");
        ulong crate = Crate(new Vector3(-1.5f, 1f, 0f));
        Join(crate, ball, new BallJoint3D { ConnectedBody = new EntityRef(person) });
        Run(5);
        Assert.Equal(1, _physics.Bodies.JointCount);

        Write(person, Body(person) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Run(60);
        Assert.InRange(X(person), 1.95f, 2.05f);
        Assert.InRange(X(person) - X(crate), 1.45f, 1.55f);
        Assert.Equal(new Vector3(2f, 0f, 0f), Body(crate).LinearVelocity, new Vector3Within(0.05f));

        _world.RemoveComponent(crate, ball.Id);
        _world.RunBevyFrame();
        Write(person, Body(person) with { LinearVelocity = Vector3.Zero });
        float was = X(crate);
        Run(10);
        Assert.Equal(2f, Body(crate).LinearVelocity.X, 0.05f);
        Assert.InRange(X(crate) - was, 0.30f, 0.37f);

        LogReader log = LogReader.FromNow();
        ulong other = Spawn(new Vector3(0f, 1f, 5f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Kinematic }), (_capsule, Person));
        _world.AddComponent(other, _character.Id);
        Put(other, _character.Id, new CharacterController3D());
        Join(person, ball, new BallJoint3D());
        Join(other, ball, new BallJoint3D { ConnectedBody = new EntityRef(person) });
        Run(3);
        Assert.Equal(0, _physics.Bodies.JointCount);
        List<LogEntry> entries = [];
        log.Read(entries);
        Assert.Contains(entries, entry => entry.Message == $"Physics 3D: the Ball Joint 3D on Hero holds nothing: {Why}.");
        Assert.Equal(2, entries.Count(entry => entry.Message.StartsWith("Physics 3D: the Ball Joint 3D on ", StringComparison.Ordinal)));

        using var editing = new Schedule(_world);
        editing.AddPlugin(new Joints3DEditing());
        const string Held = $"It holds nothing: {Why}.";
        Assert.Equal(Held, _world.NoteInEditor(person, ball.Id));
        Assert.Equal(Held, _world.NoteInEditor(other, ball.Id));
        Join(crate, ball, new BallJoint3D { ConnectedBody = new EntityRef(person) });
        Assert.Equal("", _world.NoteInEditor(crate, ball.Id));
    }
}
