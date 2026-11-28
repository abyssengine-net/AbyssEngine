using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// What a joint component says, whichever it is: what a step makes a Jolt constraint of. Angles in
/// degrees, as the component holds them; what a joint has no use for is left as it starts.
/// </summary>
internal readonly record struct JointSpec3D(Joint3DKind Kind, ulong Connected, bool Collide, bool AutoAnchor, Vector3 Anchor, Vector3 ConnectedAnchor, float BreakForce, float BreakTorque)
{
    /// <summary>A hinge's or a slider's axis, a ragdoll joint's twist axis, in its entity's own units.</summary>
    public Vector3 Axis { get; init; } = Vector3.UnitY;

    /// <summary>A ragdoll joint's swing axis, in its entity's own units; none for any other, which is given one square to its axis.</summary>
    public Vector3 Normal { get; init; }

    public bool AutoDistance { get; init; }

    public float Distance { get; init; }

    public bool MaxOnly { get; init; }

    public JointMotor3D Motor { get; init; }

    public float Speed { get; init; }

    public float Target { get; init; }

    public float MaxMotor { get; init; }

    public float MotorFrequency { get; init; }

    public float MotorDamping { get; init; }

    public bool Limits { get; init; }

    /// <summary>A hinge's lower angle, a slider's lower translation, a ragdoll joint's lower twist.</summary>
    public float Lower { get; init; }

    /// <summary>A hinge's upper angle, a slider's upper translation, a ragdoll joint's upper twist.</summary>
    public float Upper { get; init; }

    public float Swing { get; init; }

    public float SwingAcross { get; init; }

    public float Frequency { get; init; }

    public float Damping { get; init; }

    /// <summary>What setting it changes, not making it again: whether the two meet, its motor, limits, spring, length and swings.</summary>
    public (bool Collide, float Distance, bool MaxOnly, JointMotor3D Motor, float Speed, float Target, float MaxMotor, float MotorFrequency, float MotorDamping, bool Limits, float Lower, float Upper, float Swing, float SwingAcross, float Frequency, float Damping) Tuning =>
        (Collide, Distance, MaxOnly, Motor, Speed, Target, MaxMotor, MotorFrequency, MotorDamping, Limits, Lower, Upper, Swing, SwingAcross, Frequency, Damping);
}

/// <remarks>
/// <para>
/// <b>Joints</b>: each joint component a Jolt constraint between the body it is on - the nearest
/// Rigidbody 3D at or above its entity - and the one its Connected Body is on, or the world where it
/// names none: a fixed joint Jolt's fixed constraint, a ball joint its point constraint, a hinge its
/// hinge, a slider its slider, a distance and a spring joint its distance constraint, rigid, a rope or
/// a spring, and a ragdoll joint its swing-twist constraint, in a cone. The other body is Jolt's first
/// and this one its second. A character is held by its inner body, which it moves through each step, so
/// what is joined to it is dragged or carried and never pulls it back; joined to nothing that moves, it
/// holds nothing.
/// </para>
/// <para>
/// <b>Made again</b> only where the bodies or where it holds them change - or its axis - which a joint
/// is made with and keeps: made in world space where the two are then, so a hinge's angle and a
/// slider's place start at nothing, and, where it says so, with the connected anchor where the anchor
/// was and the distance between them, which the step works out once and the component is given after
/// (<see cref="Configured"/>). Its motor, limits, spring, length and swings are set on it as they
/// change, and the bodies woken; a body taken away takes its joints with it, which are made again if
/// it comes back.
/// </para>
/// <para>
/// <b>Broken</b> after a step where it held with more force than its Break Force or more torque than
/// its Break Torque: taken out of Jolt, said, and its component taken off its entity
/// (<see cref="Unjoined"/>) by a command, which is done as the fixed systems end, before the next step.
/// </para>
/// </remarks>
internal sealed partial class PhysicsWorld3D
{
    private readonly Dictionary<(ulong Entity, Joint3DKind Kind), Joint> _joints = [];

    /// <summary>Each joint found this step, by its entity and which it is.</summary>
    internal Dictionary<(ulong Entity, Joint3DKind Kind), JointSpec3D> Joints { get; } = [];

    /// <summary>The scale of each entity that is ground this step, which its shapes, and an anchor on it, are in.</summary>
    internal Dictionary<ulong, Vector3> GroundScales { get; } = [];

    /// <summary>
    /// What the joints made in the last step were made with - the connected anchor, in its entity's own
    /// units or the world's, and the distance - for each component that says to work them out to say.
    /// </summary>
    internal Dictionary<(ulong Entity, Joint3DKind Kind), (Vector3 ConnectedAnchor, float Distance)> Configured { get; } = [];

    /// <summary>The joints that broke, whose components are to be taken off their entities.</summary>
    internal HashSet<(ulong Entity, Joint3DKind Kind)> Unjoined { get; } = [];

    /// <summary>The joints found this step holding nothing that were not said to before, and why: what the step says.</summary>
    internal List<((ulong Entity, Joint3DKind Kind) Key, string Why)> Unheld { get; } = [];

    /// <summary>Each joint said to hold nothing, so it is said once until it holds something or is gone.</summary>
    private readonly HashSet<(ulong Entity, Joint3DKind Kind)> _unheldSaid = [];

    /// <summary>How many joints there are in Jolt.</summary>
    internal int JointCount => _joints.Count;

    /// <summary>How many joints have been made in Jolt, made again among them: what a change that changes nothing must not add to.</summary>
    internal int JointsMade { get; private set; }

    /// <summary>The joint of one, as the shim holds it, for a test to ask of; zero for none.</summary>
    internal nint JointOf(ulong entity, Joint3DKind kind) => _joints.TryGetValue((entity, kind), out Joint? joint) ? joint.Id : 0;

    /// <summary>A hinge's angle, in degrees, or a slider's place, in meters, from where it was made, as the last step left it; null for no joint.</summary>
    internal unsafe float? JointPosition(ulong entity, Joint3DKind kind)
    {
        if (!_joints.TryGetValue((entity, kind), out Joint? joint))
        {
            return null;
        }

        Jolt.JointState state;
        Jolt.JointRead(_world, joint.Id, 0f, &state);
        return kind == Joint3DKind.Hinge ? state.Position * (180f / MathF.PI) : state.Position;
    }

    /// <summary>Makes, sets and takes away the joints as the components found this step say, the bodies made first.</summary>
    private void Join()
    {
        // What the last step's components were given, or were to be taken off, is theirs by now.
        Configured.Clear();
        Unjoined.Clear();
        Unheld.Clear();
        _unheldSaid.RemoveWhere(key => !Joints.ContainsKey(key));
        foreach (((ulong Entity, Joint3DKind Kind) key, JointSpec3D spec) in Joints)
        {
            if (!Ends(key.Entity, spec, out Body? own, out Frame3D here, out Body? other, out Frame3D there, out string? why))
            {
                Unjoin(key);
                if (_unheldSaid.Add(key))
                {
                    Unheld.Add((key, why));
                }

                continue;
            }

            _unheldSaid.Remove(key);

            JointShape3D shape = ShapeOf(spec, own, here, other, there, spec.ConnectedAnchor);
            if (_joints.TryGetValue(key, out Joint? joint) && joint.Shape == shape && Alive(joint))
            {
                joint.Spec = spec;
                Tune(joint, spec);
                continue;
            }

            Unjoin(key);
            Make(key, spec, own, here, other, there);
        }

        foreach ((ulong Entity, Joint3DKind Kind) gone in _joints.Keys.Where(key => !Joints.ContainsKey(key)).ToList())
        {
            Unjoin(gone);
        }
    }

    /// <summary>
    /// The two bodies a joint holds and where each entity's own units are in its body's - its own and,
    /// where it names one, the other's; false where it is on no body, the other is on none, both are
    /// one, or a character is held to what does not move, with <paramref name="why"/> saying which
    /// (<see cref="JointNotes3D"/>).
    /// </summary>
    private bool Ends(
        ulong entity,
        in JointSpec3D spec,
        [NotNullWhen(true)] out Body? own,
        out Frame3D here,
        out Body? other,
        out Frame3D there,
        [NotNullWhen(false)] out string? why)
    {
        other = null;
        there = Frame3D.Identity;
        why = null;
        if (!BodyOf(entity, out ulong ownBody, out here) || !_bodies.TryGetValue(ownBody, out own))
        {
            own = null;
            why = JointNotes3D.NoBody;
            return false;
        }

        if (spec.Connected != 0)
        {
            // Its own body, or else ground: an entity with colliders and no Rigidbody 3D at or above it, a body of its own.
            if (!BodyOf(spec.Connected, out ulong otherBody, out there) || !_bodies.TryGetValue(otherBody, out other))
            {
                if (!_bodies.TryGetValue(spec.Connected, out other) || !GroundScales.TryGetValue(spec.Connected, out Vector3 scale))
                {
                    other = null;
                    why = JointNotes3D.NoConnectedBody;
                    return false;
                }

                there = Frame3D.Scaled(scale);
            }

            if (other == own)
            {
                why = JointNotes3D.SameBody;
                return false;
            }
        }

        // A character is moved by its own moves alone, so a joint holding one holds it to a Dynamic body or to nothing.
        if ((own.Character != 0 && !Moved(other)) || (other is { Character: not 0 } && !Moved(own)))
        {
            why = JointNotes3D.CharacterHeldStill;
            return false;
        }

        return true;
    }

    /// <summary>Whether a joint moves <paramref name="body"/>: a Dynamic body's, and no character's.</summary>
    private static bool Moved(Body? body) => body is { Character: 0, Type: BodyType3D.Dynamic };

    /// <summary>Says in the log, once each, the joints this step found holding nothing.</summary>
    private void SayUnheld(World world)
    {
        foreach (((ulong entity, Joint3DKind kind), string why) in Unheld)
        {
            Log.Warning($"Physics 3D: the {JointNotes3D.Title(kind)} on {world.EntityName(entity) ?? "an entity with no name"} holds nothing: {why}.");
        }
    }

    /// <summary>What a joint is made of, the connected anchor <paramref name="connected"/>: what makes it again where it changes.</summary>
    private static JointShape3D ShapeOf(in JointSpec3D spec, Body own, in Frame3D here, Body? other, in Frame3D there, Vector3 connected) => new(
        spec.Kind,
        own.Id,
        other?.Id ?? Jolt.NoBody,
        here.Apply(spec.Anchor),
        connected,
        other is null ? connected : there.Apply(connected),
        here.Direction(spec.Axis),
        here.Direction(spec.Normal));

    /// <summary>Makes a joint in Jolt, what it says to work out worked out from where its bodies are now.</summary>
    private unsafe void Make((ulong Entity, Joint3DKind Kind) key, JointSpec3D spec, Body own, Frame3D here, Body? other, Frame3D there)
    {
        Pose3D ownPose = own.Current;
        Pose3D otherPose = other?.Current ?? new Pose3D(Vector3.Zero, Quaternion.Identity);
        Vector3 at = At(ownPose, here.Apply(spec.Anchor));

        // Where it holds the other: where the anchor is, as the other's own units have it, where it says so.
        Vector3 connected = spec.ConnectedAnchor;
        if (spec.AutoAnchor)
        {
            connected = other is null ? at : there.Unapply(From(otherPose, at));
        }

        Vector3 held = other is null ? connected : At(otherPose, there.Apply(connected));
        float distance = spec.AutoDistance ? Vector3.Distance(at, held) : spec.Distance;
        Configured[key] = (connected, distance);

        var def = new Jolt.JointDef(
            spec.Kind,
            spec.Collide ? 1 : 0,
            held,
            at,
            Vector3.Transform(here.Direction(spec.Axis), ownPose.Rotation),
            Vector3.Transform(here.Direction(spec.Normal), ownPose.Rotation));
        nint id = Jolt.CreateJoint(_world, &def, other?.Id ?? Jolt.NoBody, own.Id);
        if (id == 0)
        {
            return;
        }

        var joint = new Joint(id, ShapeOf(spec, own, here, other, there, connected)) { Spec = spec, Collide = spec.Collide };
        _joints[key] = joint;
        JointsMade++;
        Tune(joint, spec with { Distance = distance });
    }

    /// <summary>Sets a joint's motor, limits, spring, length and swings where they are not what it was last set to; the shim wakes its bodies.</summary>
    private unsafe void Tune(Joint joint, in JointSpec3D spec)
    {
        if (joint.Tuned is { } was && was == spec.Tuning)
        {
            return;
        }

        // Made meeting or not as it said then; set again only as that changes.
        if (joint.Collide != spec.Collide)
        {
            Jolt.JointCollide(_world, joint.Id, spec.Collide ? 1 : 0);
            joint.Collide = spec.Collide;
        }

        const float Radians = MathF.PI / 180f;
        float unit = spec.Kind is Joint3DKind.Hinge or Joint3DKind.Ragdoll ? Radians : 1f;
        var tuning = new Jolt.JointTuning(
            spec.Motor,
            spec.Speed * unit,
            spec.Target * unit,
            spec.MaxMotor,
            spec.MotorFrequency,
            spec.MotorDamping,
            spec.Limits ? 1 : 0,
            spec.Lower * unit,
            spec.Upper * unit,
            spec.Swing * Radians,
            spec.SwingAcross * Radians,
            spec.Distance,
            spec.MaxOnly ? 1 : 0,
            spec.Frequency,
            spec.Damping);
        Jolt.TuneJoint(_world, joint.Id, &tuning);
        joint.Tuned = spec.Tuning;
    }

    /// <summary>Whether a joint still holds its bodies: none once a body of it was taken away.</summary>
    private unsafe bool Alive(Joint joint)
    {
        Jolt.JointState state;
        Jolt.JointRead(_world, joint.Id, 0f, &state);
        return state.Alive != 0;
    }

    /// <summary>The joints that held harder than they break at in the step of <paramref name="step"/> seconds just taken: taken out of Jolt, to be taken off their entities.</summary>
    private unsafe JointBroken3D[] Broke(float step)
    {
        List<JointBroken3D>? broke = null;
        foreach (((ulong Entity, Joint3DKind Kind) key, Joint joint) in _joints)
        {
            JointSpec3D spec = joint.Spec;
            if (float.IsPositiveInfinity(spec.BreakForce) && float.IsPositiveInfinity(spec.BreakTorque))
            {
                continue;
            }

            Jolt.JointState state;
            Jolt.JointRead(_world, joint.Id, step, &state);
            if (state.Alive != 0 && (state.Force > spec.BreakForce || state.Torque > spec.BreakTorque))
            {
                (broke ??= []).Add(new JointBroken3D(key.Entity, key.Kind, spec.Connected, state.Force, state.Torque));
            }
        }

        if (broke is null)
        {
            return [];
        }

        foreach (JointBroken3D gone in broke)
        {
            (ulong, Joint3DKind) key = (gone.Entity, gone.Joint);
            Unjoin(key);
            Unjoined.Add(key);
        }

        return [.. broke];
    }

    /// <summary>Takes a joint out of Jolt, and lets go of it.</summary>
    private void Unjoin((ulong Entity, Joint3DKind Kind) key)
    {
        if (_joints.Remove(key, out Joint? joint))
        {
            Jolt.DestroyJoint(_world, joint.Id);
        }
    }

    /// <summary>Forgets every joint, as the Jolt world, which let go of them, goes.</summary>
    private void ForgetJoints()
    {
        _joints.Clear();
        Joints.Clear();
        GroundScales.Clear();
        Configured.Clear();
        Unjoined.Clear();
    }

    /// <summary>Where a point of a body's own is in the world, the body where <paramref name="pose"/> puts it.</summary>
    private static Vector3 At(Pose3D pose, Vector3 local) => Vector3.Transform(local, pose.Rotation) + pose.Position;

    /// <summary>Where a point in the world is in a body's own, the body where <paramref name="pose"/> puts it.</summary>
    private static Vector3 From(Pose3D pose, Vector3 world) => Vector3.Transform(world - pose.Position, Quaternion.Inverse(pose.Rotation));

    /// <summary>
    /// What a joint is made with and keeps: which it is, its bodies, where it holds its own, where it
    /// holds the other as the component says it and as that is in the other's body, and its axes.
    /// </summary>
    private readonly record struct JointShape3D(Joint3DKind Kind, uint Own, uint Other, Vector3 Here, Vector3 ConnectedAnchor, Vector3 Held, Vector3 Axis, Vector3 Normal);

    /// <summary>A joint in Jolt, what it was made of, and what it was last set to.</summary>
    private sealed class Joint(nint id, JointShape3D shape)
    {
        public nint Id { get; } = id;

        public JointShape3D Shape { get; } = shape;

        /// <summary>What its component said this step, which says what it breaks at.</summary>
        public JointSpec3D Spec { get; set; }

        /// <summary>Whether its bodies meet, as Jolt was last told.</summary>
        public bool Collide { get; set; }

        /// <summary>What it was last set to; null before it is set.</summary>
        public (bool Collide, float Distance, bool MaxOnly, JointMotor3D Motor, float Speed, float Target, float MaxMotor, float MotorFrequency, float MotorDamping, bool Limits, float Lower, float Upper, float Swing, float SwingAcross, float Frequency, float Damping)? Tuned { get; set; }
    }
}

/// <summary>Why a joint holds nothing, as the log and the Inspector say it.</summary>
internal static class JointNotes3D
{
    /// <summary>Its own entity has no body.</summary>
    internal const string NoBody = "it is on no body, with no Rigidbody 3D on its entity or above it";

    /// <summary>What its Connected Body names has no body and is no ground.</summary>
    internal const string NoConnectedBody = "its Connected Body has no Rigidbody 3D at or above it and no collider";

    /// <summary>Both its ends are one body.</summary>
    internal const string SameBody = "its Connected Body is on its own body";

    /// <summary>A character at one end, and nothing a joint moves at the other.</summary>
    internal const string CharacterHeldStill = "a character is moved by its own moves alone, so a joint holds it only to a Dynamic body, and its other end is not one";

    /// <summary>A joint as the Inspector heads it: <c>Hinge Joint 3D</c>.</summary>
    internal static string Title(Joint3DKind kind) => $"{kind} Joint 3D";

    /// <summary>What the Inspector says under a joint holding nothing.</summary>
    internal static string Note(string why) => $"It holds nothing: {why}.";
}
