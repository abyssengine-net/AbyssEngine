using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// What a joint component says, whichever it is: what a step makes a Box2D joint of. Angles in
/// degrees, as the component holds them; what a joint has no use for is zero.
/// </summary>
internal readonly record struct JointSpec(
    Joint2DKind Kind,
    ulong Connected,
    bool Collide,
    bool AutoAnchor,
    Vector2 Anchor,
    Vector2 ConnectedAnchor,
    float Angle,
    bool AutoDistance,
    float Distance,
    bool MaxOnly,
    bool Motor,
    float Speed,
    float MaxMotor,
    bool Limits,
    float Lower,
    float Upper,
    float Hertz,
    float Damping,
    float BreakForce,
    float BreakTorque)
{
    /// <summary>What setting it changes, not making it again: whether the two meet, its motor, limits, spring and length.</summary>
    public (bool Collide, float Distance, bool MaxOnly, bool Motor, float Speed, float MaxMotor, bool Limits, float Lower, float Upper, float Hertz, float Damping) Tuning =>
        (Collide, Distance, MaxOnly, Motor, Speed, MaxMotor, Limits, Lower, Upper, Hertz, Damping);
}

/// <remarks>
/// <para>
/// <b>Joints</b>: each joint component a Box2D joint between the body it is on — the nearest Rigidbody
/// 2D at or above its entity — and the one its Connected Body is on, or a static body at the world's
/// middle where it names none: a hinge Box2D's revolute joint, a slider its prismatic, a wheel its
/// wheel, a distance and a spring joint its distance joint, rigid, a rope or a spring, and a fixed
/// joint its weld. The other body is Box2D's first and this one its second, but for a wheel, whose
/// first is the car it is on, so its suspension's line turns with the car.
/// </para>
/// <para>
/// <b>Made again</b> only where the bodies or where it holds them change — or which way a slider or a
/// suspension moves — which a joint is made with and keeps: the angle the two were at, and, where it
/// says so, the connected anchor where the anchor was and the distance between them, which the step
/// works out once and the component is given after (<see cref="Configured"/>). Its motor, limits,
/// spring and length are set on it as they change, and the bodies woken.
/// </para>
/// <para>
/// <b>Broken</b> after a step where it held with more force than its Break Force or more torque than
/// its Break Torque: taken out of Box2D, said, and its component taken off its entity
/// (<see cref="Unjoined"/>) by a command, which is done as the fixed systems end, before the next step.
/// </para>
/// </remarks>
internal sealed partial class PhysicsWorld2D
{
    private readonly Dictionary<(ulong Entity, Joint2DKind Kind), Joint> _joints = [];
    private Box2D.BodyId _middle;
    private bool _hasMiddle;

    /// <summary>Each joint found this step, by its entity and which it is.</summary>
    internal Dictionary<(ulong Entity, Joint2DKind Kind), JointSpec> Joints { get; } = [];

    /// <summary>The scale of each entity that is ground this step, which its shapes, and an anchor on it, are in.</summary>
    internal Dictionary<ulong, Vector2> GroundScales { get; } = [];

    /// <summary>
    /// What the joints made in the last step were made with — the connected anchor, in its entity's own
    /// units or the world's, and the distance — for each component that says to work them out to say.
    /// </summary>
    internal Dictionary<(ulong Entity, Joint2DKind Kind), (Vector2 ConnectedAnchor, float Distance)> Configured { get; } = [];

    /// <summary>The joints that broke, whose components are to be taken off their entities.</summary>
    internal HashSet<(ulong Entity, Joint2DKind Kind)> Unjoined { get; } = [];

    /// <summary>The joints found this step holding nothing that were not said to before, and why: what the step says.</summary>
    internal List<((ulong Entity, Joint2DKind Kind) Key, string Why)> Unheld { get; } = [];

    /// <summary>Each joint said to hold nothing, so it is said once until it holds something or is gone.</summary>
    private readonly HashSet<(ulong Entity, Joint2DKind Kind)> _unheldSaid = [];

    /// <summary>How many joints there are in Box2D.</summary>
    internal int JointCount => _joints.Count;

    /// <summary>The Box2D joint of one, for a test to ask of; null for none.</summary>
    internal Box2D.JointId? JointOf(ulong entity, Joint2DKind kind) => _joints.TryGetValue((entity, kind), out Joint? joint) ? joint.Id : null;

    /// <summary>Makes, sets and takes away the joints as the components found this step say, the bodies made first.</summary>
    private void Join()
    {
        // What the last step's components were given, or were to be taken off, is theirs by now.
        Configured.Clear();
        Unjoined.Clear();
        Unheld.Clear();
        _unheldSaid.RemoveWhere(key => !Joints.ContainsKey(key));
        foreach (((ulong Entity, Joint2DKind Kind) key, JointSpec spec) in Joints)
        {
            if (!Ends(key.Entity, spec, out Body? own, out Vector2 here, out Body? other, out Frame2D there, out string? why))
            {
                Unjoin(key);
                if (_unheldSaid.Add(key))
                {
                    Unheld.Add((key, why));
                }

                continue;
            }

            _unheldSaid.Remove(key);

            Box2D.BodyId otherId = other?.Id ?? Middle();
            Vector2 held = other is null ? spec.ConnectedAnchor : there.Apply(spec.ConnectedAnchor);
            var shape = new JointShape(spec.Kind, own.Id, otherId, here, spec.ConnectedAnchor, held, spec.Angle);
            if (_joints.TryGetValue(key, out Joint? joint) && joint.Shape == shape && Box2D.JointIsValid(joint.Id))
            {
                joint.Spec = spec;
                Tune(joint, spec);
                continue;
            }

            Unjoin(key);
            Make(key, spec, own, here, other, there);
        }

        foreach ((ulong Entity, Joint2DKind Kind) gone in _joints.Keys.Where(key => !Joints.ContainsKey(key)).ToList())
        {
            Unjoin(gone);
        }
    }

    /// <summary>
    /// The two bodies a joint holds and where on each, in Box2D's units of each — its own and, where
    /// it names one, the other's; false where it is on no body, the other is on none, or both are one,
    /// with <paramref name="why"/> saying which (<see cref="JointNotes2D"/>).
    /// </summary>
    private bool Ends(
        ulong entity,
        in JointSpec spec,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Body? own,
        out Vector2 here,
        out Body? other,
        out Frame2D there,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? why)
    {
        other = null;
        there = Frame2D.Identity;
        here = default;
        why = null;
        if (!BodyOf(entity, out ulong ownBody, out Frame2D frame) || !_bodies.TryGetValue(ownBody, out own))
        {
            own = null;
            why = JointNotes2D.NoBody;
            return false;
        }

        here = frame.Apply(spec.Anchor);
        if (spec.Connected == 0)
        {
            return true;
        }

        // Its own body, or else ground: an entity with colliders and no Rigidbody 2D at or above it, a body of its own.
        if (!BodyOf(spec.Connected, out ulong otherBody, out there) || !_bodies.TryGetValue(otherBody, out other))
        {
            if (!_bodies.TryGetValue(spec.Connected, out other) || !GroundScales.TryGetValue(spec.Connected, out Vector2 scale))
            {
                other = null;
                why = JointNotes2D.NoConnectedBody;
                return false;
            }

            there = Frame2D.Scaled(scale);
        }

        if (other == own)
        {
            why = JointNotes2D.SameBody;
            return false;
        }

        return true;
    }

    /// <summary>Says in the log, once each, the joints this step found holding nothing.</summary>
    private void SayUnheld(World world)
    {
        foreach (((ulong entity, Joint2DKind kind), string why) in Unheld)
        {
            Log.Warning($"Physics 2D: the {JointNotes2D.Title(kind)} on {world.EntityName(entity) ?? "an entity with no name"} holds nothing: {why}.");
        }
    }

    /// <summary>Makes a joint in Box2D, what it says to work out worked out from where its bodies are now.</summary>
    private void Make((ulong Entity, Joint2DKind Kind) key, JointSpec spec, Body own, Vector2 here, Body? other, Frame2D there)
    {
        Box2D.Pose ownPose = Box2D.GetPose(own.Id);
        Box2D.Pose otherPose = other is null ? new Box2D.Pose(default, Box2D.Rot.Of(0f)) : Box2D.GetPose(other.Id);
        Vector2 at = At(ownPose, here);

        // Where it holds the other: where the anchor is, as the other's own units have it, where it says so.
        Vector2 connected = spec.ConnectedAnchor;
        if (spec.AutoAnchor)
        {
            connected = other is null ? at : there.Unapply(From(otherPose, at));
        }

        Vector2 held = other is null ? connected : there.Apply(connected);
        float distance = spec.AutoDistance ? Vector2.Distance(at, other is null ? held : At(otherPose, held)) : spec.Distance;
        Configured[key] = (connected, distance);

        Box2D.BodyId otherId = other?.Id ?? Middle();
        float turned = ownPose.Rotation.Angle - otherPose.Rotation.Angle;
        Box2D.Vec2 hereVec = new(here.X, here.Y);
        Box2D.Vec2 heldVec = new(held.X, held.Y);
        float angle = spec.Angle * (MathF.PI / 180f);
        Box2D.JointId id = spec.Kind switch
        {
            Joint2DKind.Hinge => Box2D.CreateRevolute(_world, otherId, own.Id, heldVec, hereVec, turned, spec.Collide, key.Entity),
            Joint2DKind.Slider => Box2D.CreatePrismatic(_world, otherId, own.Id, heldVec, hereVec, Along(angle - otherPose.Rotation.Angle), turned, spec.Collide, key.Entity),
            Joint2DKind.Wheel => Box2D.CreateWheel(_world, own.Id, otherId, hereVec, heldVec, Along(angle - ownPose.Rotation.Angle), spec.Collide, key.Entity),
            Joint2DKind.Distance or Joint2DKind.Spring => Box2D.CreateDistance(_world, otherId, own.Id, heldVec, hereVec, spec.Collide, key.Entity),
            _ => Box2D.CreateWeld(_world, otherId, own.Id, heldVec, hereVec, turned, spec.Collide, key.Entity),
        };

        if (!id.Known)
        {
            return;
        }

        var joint = new Joint(id, new JointShape(spec.Kind, own.Id, otherId, here, connected, held, spec.Angle)) { Spec = spec };
        _joints[key] = joint;
        Tune(joint, spec with { Distance = distance });
    }

    /// <summary>Sets a joint's motor, limits, spring and length where they are not what it was last set to, and wakes its bodies.</summary>
    private static void Tune(Joint joint, in JointSpec spec)
    {
        if (joint.Tuned is { } was && was == spec.Tuning)
        {
            return;
        }

        Box2D.JointId id = joint.Id;
        const float Radians = MathF.PI / 180f;
        (float lower, float upper) = Bounds(spec);
        float hertz = MathF.Max(spec.Hertz, 0f);
        float damping = MathF.Max(spec.Damping, 0f);

        // Made meeting or not as it said then; set again only as that changes.
        if (joint.Tuned is { } before && before.Collide != spec.Collide)
        {
            Box2D.SetCollideConnected(id, spec.Collide);
        }

        switch (spec.Kind)
        {
            case Joint2DKind.Hinge:
                Box2D.RevoluteEnableMotor(id, spec.Motor);
                Box2D.RevoluteSetMotorSpeed(id, spec.Speed * Radians);
                Box2D.RevoluteSetMaxMotorTorque(id, MathF.Max(spec.MaxMotor, 0f));
                Box2D.RevoluteEnableLimit(id, spec.Limits);
                Box2D.RevoluteSetLimits(id, lower, upper);
                break;
            case Joint2DKind.Slider:
                Box2D.PrismaticEnableMotor(id, spec.Motor);
                Box2D.PrismaticSetMotorSpeed(id, spec.Speed);
                Box2D.PrismaticSetMaxMotorForce(id, MathF.Max(spec.MaxMotor, 0f));
                Box2D.PrismaticEnableLimit(id, spec.Limits);
                Box2D.PrismaticSetLimits(id, lower, upper);
                break;
            case Joint2DKind.Wheel:
                // No stiffness is no spring: a suspension that moves freely along its line.
                Box2D.WheelEnableSpring(id, hertz > 0f);
                Box2D.WheelSetSpringHertz(id, hertz);
                Box2D.WheelSetSpringDampingRatio(id, damping);
                Box2D.WheelEnableMotor(id, spec.Motor);
                Box2D.WheelSetMotorSpeed(id, spec.Speed * Radians);
                Box2D.WheelSetMaxMotorTorque(id, MathF.Max(spec.MaxMotor, 0f));
                break;
            case Joint2DKind.Distance:
                // A rope: a spring of no stiffness, so slack under its length, and a limit at it.
                Box2D.DistanceSetLength(id, MathF.Max(spec.Distance, 0f));
                Box2D.DistanceEnableSpring(id, spec.MaxOnly);
                Box2D.DistanceSetSpringHertz(id, 0f);
                Box2D.DistanceEnableLimit(id, spec.MaxOnly);
                Box2D.DistanceSetLengthRange(id, 0f, MathF.Max(spec.Distance, 0f));
                break;
            case Joint2DKind.Spring:
                // Of no stiffness, the stiffest there is: a rod, where Box2D's would be no spring at all.
                Box2D.DistanceSetLength(id, MathF.Max(spec.Distance, 0f));
                Box2D.DistanceEnableLimit(id, false);
                Box2D.DistanceEnableSpring(id, hertz > 0f);
                Box2D.DistanceSetSpringHertz(id, hertz);
                Box2D.DistanceSetSpringDampingRatio(id, damping);
                break;
            case Joint2DKind.Fixed:
                Box2D.WeldSetLinearHertz(id, hertz);
                Box2D.WeldSetAngularHertz(id, hertz);
                Box2D.WeldSetLinearDampingRatio(id, damping);
                Box2D.WeldSetAngularDampingRatio(id, damping);
                break;
        }

        Box2D.WakeBodies(id);
        joint.Tuned = spec.Tuning;
        joint.Driven = spec.Kind == Joint2DKind.Hinge ? spec.Speed * Radians : spec.Speed;
    }

    /// <summary>
    /// Each hinge's and slider's motor stopped while it drives into a limit it is at, and set going
    /// again as it drives away: Box2D's limits give a little, and a motor stronger than they hold —
    /// ten thousand newton meters on a door of a kilogram — would push on through one a little every step.
    /// </summary>
    private void Drive()
    {
        const float Radians = MathF.PI / 180f;
        foreach (Joint joint in _joints.Values)
        {
            JointSpec spec = joint.Spec;
            if (!spec.Motor || !spec.Limits || spec.Kind is not (Joint2DKind.Hinge or Joint2DKind.Slider))
            {
                continue;
            }

            bool hinge = spec.Kind == Joint2DKind.Hinge;
            float at = hinge ? Box2D.RevoluteGetAngle(joint.Id) : Box2D.PrismaticGetTranslation(joint.Id);
            float speed = spec.Speed * (hinge ? Radians : 1f);
            (float lower, float upper) = Bounds(spec);
            bool into = (speed > 0f && at >= upper) || (speed < 0f && at <= lower);
            float driven = into ? 0f : speed;
            if (driven == joint.Driven)
            {
                continue;
            }

            if (hinge)
            {
                Box2D.RevoluteSetMotorSpeed(joint.Id, driven);
            }
            else
            {
                Box2D.PrismaticSetMotorSpeed(joint.Id, driven);
            }

            joint.Driven = driven;
        }
    }

    /// <summary>
    /// A hinge's or a slider's limits as Box2D is given them, the lower first: a slider's in meters, a
    /// hinge's in radians within 0.99 of a half turn either way, as Box2D measures its angle and asks.
    /// </summary>
    private static (float Lower, float Upper) Bounds(in JointSpec spec)
    {
        float lower = MathF.Min(spec.Lower, spec.Upper);
        float upper = MathF.Max(spec.Lower, spec.Upper);
        if (spec.Kind != Joint2DKind.Hinge)
        {
            return (lower, upper);
        }

        const float HalfTurn = 0.99f * MathF.PI;
        const float Radians = MathF.PI / 180f;
        return (Math.Clamp(lower * Radians, -HalfTurn, HalfTurn), Math.Clamp(upper * Radians, -HalfTurn, HalfTurn));
    }

    /// <summary>The joints that held harder than they break at in the step just taken: taken out of Box2D, to be taken off their entities.</summary>
    private JointBroken2D[] Broke()
    {
        List<JointBroken2D>? broke = null;
        foreach (((ulong Entity, Joint2DKind Kind) key, Joint joint) in _joints)
        {
            JointSpec spec = joint.Spec;
            if (float.IsPositiveInfinity(spec.BreakForce) && float.IsPositiveInfinity(spec.BreakTorque))
            {
                continue;
            }

            Box2D.Vec2 pulled = Box2D.GetConstraintForce(joint.Id);
            float force = MathF.Sqrt((pulled.X * pulled.X) + (pulled.Y * pulled.Y));
            float torque = MathF.Abs(Box2D.GetConstraintTorque(joint.Id));
            if (force > spec.BreakForce || torque > spec.BreakTorque)
            {
                (broke ??= []).Add(new JointBroken2D(key.Entity, key.Kind, spec.Connected, force, torque));
            }
        }

        if (broke is null)
        {
            return [];
        }

        foreach (JointBroken2D gone in broke)
        {
            (ulong, Joint2DKind) key = (gone.Entity, gone.Joint);
            Unjoin(key);
            Unjoined.Add(key);
        }

        return [.. broke];
    }

    /// <summary>Takes a joint out of Box2D, where it is still there: a body taken away takes its joints with it.</summary>
    private void Unjoin((ulong Entity, Joint2DKind Kind) key)
    {
        if (_joints.Remove(key, out Joint? joint) && Box2D.JointIsValid(joint.Id))
        {
            Box2D.DestroyJoint(joint.Id);
        }
    }

    /// <summary>The static body at the world's middle a joint naming no body holds to, made the first time one asks.</summary>
    private Box2D.BodyId Middle()
    {
        if (!_hasMiddle)
        {
            _middle = Box2D.CreateBody(_world, TypeOf(BodyType2D.Static), 0f, 0f, 0f, 0);
            _hasMiddle = true;
        }

        return _middle;
    }

    /// <summary>Forgets every joint and the world's middle, as the Box2D world they were in goes.</summary>
    private void ForgetJoints()
    {
        _joints.Clear();
        _hasMiddle = false;
        Joints.Clear();
        GroundScales.Clear();
        Configured.Clear();
        Unjoined.Clear();
    }

    /// <summary>Where a point of a body's own is in the world, the body where <paramref name="pose"/> puts it.</summary>
    private static Vector2 At(Box2D.Pose pose, Vector2 local) => new(
        pose.Position.X + (pose.Rotation.Cos * local.X) - (pose.Rotation.Sin * local.Y),
        pose.Position.Y + (pose.Rotation.Sin * local.X) + (pose.Rotation.Cos * local.Y));

    /// <summary>Where a point in the world is in a body's own, the body where <paramref name="pose"/> puts it.</summary>
    private static Vector2 From(Box2D.Pose pose, Vector2 world)
    {
        float x = world.X - pose.Position.X;
        float y = world.Y - pose.Position.Y;
        return new Vector2((pose.Rotation.Cos * x) + (pose.Rotation.Sin * y), (-pose.Rotation.Sin * x) + (pose.Rotation.Cos * y));
    }

    /// <summary>A unit along <paramref name="radians"/>.</summary>
    private static Box2D.Vec2 Along(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));

    /// <summary>
    /// What a joint is made with and keeps: which it is, its bodies, where it holds its own, where it
    /// holds the other as the component says it and as that is on the other's body, and which way it
    /// moves along.
    /// </summary>
    private readonly record struct JointShape(Joint2DKind Kind, Box2D.BodyId Own, Box2D.BodyId Other, Vector2 Here, Vector2 ConnectedAnchor, Vector2 Held, float Angle);

    /// <summary>A joint in Box2D, what it was made of, and what it was last set to.</summary>
    private sealed class Joint(Box2D.JointId id, JointShape shape)
    {
        public Box2D.JointId Id { get; } = id;

        public JointShape Shape { get; } = shape;

        /// <summary>What its component said this step, which says what it breaks at.</summary>
        public JointSpec Spec { get; set; }

        /// <summary>What it was last set to; null before it is set.</summary>
        public (bool Collide, float Distance, bool MaxOnly, bool Motor, float Speed, float MaxMotor, bool Limits, float Lower, float Upper, float Hertz, float Damping)? Tuned { get; set; }

        /// <summary>The speed its motor was last set to, in Box2D's units: its own, or none at a limit it drives into; see <see cref="Drive"/>.</summary>
        public float Driven { get; set; }
    }
}

/// <summary>Why a joint holds nothing, as the log and the Inspector say it.</summary>
internal static class JointNotes2D
{
    /// <summary>Its own entity has no body.</summary>
    internal const string NoBody = "it is on no body, with no Rigidbody 2D on its entity or above it";

    /// <summary>What its Connected Body names has no body and is no ground.</summary>
    internal const string NoConnectedBody = "its Connected Body has no Rigidbody 2D at or above it and no collider";

    /// <summary>Both its ends are one body.</summary>
    internal const string SameBody = "its Connected Body is on its own body";

    /// <summary>A joint as the Inspector heads it: <c>Hinge Joint 2D</c>.</summary>
    internal static string Title(Joint2DKind kind) => $"{kind} Joint 2D";

    /// <summary>What the Inspector says under a joint holding nothing.</summary>
    internal static string Note(string why) => $"It holds nothing: {why}.";
}
