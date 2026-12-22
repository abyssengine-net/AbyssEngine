using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Joints3DEditing>]

namespace Abyss.Physics3D;

/// <summary>
/// Joints in the editor: adding a joint adds a Rigidbody 3D when the entity and its ancestors have
/// none; Edit Joint moves its anchors in the Scene view with Move tool handles; and the selection's
/// joints are drawn there: where each holds both bodies, the line between, a hinge's axis and range, a
/// slider's line and range, and a ragdoll joint's cone and twist.
/// </summary>
/// <remarks>
/// <para>
/// Edit Joint puts a point on <c>Anchor</c>, where the joint holds its own body, and one on
/// <c>Connected Anchor</c> when that is not computed at creation, where it holds the other body (in that
/// body's local units, or world units without one). Each moves freely with the arrows and squares of a
/// Move handle, oriented by the Scene row's Local or Global setting and snapped like the Move tool.
/// </para>
/// <para>
/// Hinge and slider limits and ragdoll cones are drawn from the bodies' current placement, which is
/// where they are when the game starts and the joint is made; a hinge's angles are measured from the
/// direction from its axis to its entity's middle, like a door's swing.
/// </para>
/// </remarks>
[EditorOnly]
public sealed class Joints3DEditing : IPlugin
{
    /// <summary>What the Inspector's button reads.</summary>
    public const string Button = "Edit Joint";

    /// <summary>What joints are drawn in: a light blue, #6FB8FF, apart from the colliders' green.</summary>
    public static readonly Vector4 Blue = new(111f / 255f, 184f / 255f, 1f, 1f);

    /// <summary>How big the ball drawn at an anchor is, in meters.</summary>
    private const float Ball = 0.05f;

    /// <summary>How far an axis, a hinge's limits and a ragdoll joint's cone are drawn from the anchor, in meters.</summary>
    private const float Reach = 0.4f;

    /// <summary>How many lines a hinge's arc and a ragdoll joint's cone are drawn with.</summary>
    private const int Steps = 32;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref FixedJoint3D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref BallJoint3D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref HingeJoint3D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref SliderJoint3D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref DistanceJoint3D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref SpringJoint3D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref RagdollJoint3D _) => Bodied(world, entity));

        schedule.NoteInEditor(static (World world, ulong entity, in FixedJoint3D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in BallJoint3D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in HingeJoint3D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in SliderJoint3D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in DistanceJoint3D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in SpringJoint3D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in RagdollJoint3D j) => Unheld(world, entity, j.ConnectedBody.Entity));

        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in FixedJoint3D j, SceneEditHandles handles) => Points(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref FixedJoint3D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in BallJoint3D j, SceneEditHandles handles) => Points(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref BallJoint3D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in HingeJoint3D j, SceneEditHandles handles) => Points(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref HingeJoint3D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in SliderJoint3D j, SceneEditHandles handles) => Points(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref SliderJoint3D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in DistanceJoint3D j, SceneEditHandles handles) => Points(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref DistanceJoint3D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in SpringJoint3D j, SceneEditHandles handles) => Points(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref SpringJoint3D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in RagdollJoint3D j, SceneEditHandles handles) => Points(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref RagdollJoint3D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));

        ComponentType<GlobalTransform> global = world.GlobalTransform();
        Drawn(schedule, world, global, world.Component<FixedJoint3D>(), static (in FixedJoint3D j) => new Drawing(Joint3DKind.Fixed, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity));
        Drawn(schedule, world, global, world.Component<BallJoint3D>(), static (in BallJoint3D j) => new Drawing(Joint3DKind.Ball, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity));
        Drawn(schedule, world, global, world.Component<HingeJoint3D>(), static (in HingeJoint3D j) =>
            new Drawing(Joint3DKind.Hinge, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity)
            {
                Axis = j.Axis,
                Limits = j.UseLimits,
                Lower = j.LowerAngle,
                Upper = j.UpperAngle,
            });
        Drawn(schedule, world, global, world.Component<SliderJoint3D>(), static (in SliderJoint3D j) =>
            new Drawing(Joint3DKind.Slider, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity)
            {
                Axis = j.Axis,
                Limits = j.UseLimits,
                Lower = j.LowerTranslation,
                Upper = j.UpperTranslation,
            });
        Drawn(schedule, world, global, world.Component<DistanceJoint3D>(), static (in DistanceJoint3D j) => new Drawing(Joint3DKind.Distance, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity));
        Drawn(schedule, world, global, world.Component<SpringJoint3D>(), static (in SpringJoint3D j) => new Drawing(Joint3DKind.Spring, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity));
        Drawn(schedule, world, global, world.Component<RagdollJoint3D>(), static (in RagdollJoint3D j) =>
            new Drawing(Joint3DKind.Ragdoll, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity)
            {
                Axis = j.Axis,
                SwingAxis = j.SwingAxis,
                Lower = j.LowerTwist,
                Upper = j.UpperTwist,
                Swing = j.SwingAngle,
                SwingAcross = j.SwingAngleAcross,
            });
    }

    /// <summary>
    /// What the Inspector says under a joint that holds nothing, as the step finds it: one on no body,
    /// one whose Connected Body names an entity with no body above it and no collider, one whose ends are
    /// one body, and one holding a character to anything but a Dynamic body; null for one that holds, and
    /// for one naming an entity that is gone, which its slot says.
    /// </summary>
    internal static string? Unheld(World world, ulong entity, ulong connected)
    {
        try
        {
            ulong? own = BodyAt(world, entity);
            if (own is not { } ownBody)
            {
                return JointNotes3D.Note(JointNotes3D.NoBody);
            }

            ulong? other = null;
            if (connected != 0)
            {
                other = BodyAt(world, connected) ?? (Collides(world, connected) ? connected : null);
                if (other is null)
                {
                    return JointNotes3D.Note(JointNotes3D.NoConnectedBody);
                }

                if (other == own)
                {
                    return JointNotes3D.Note(JointNotes3D.SameBody);
                }
            }

            ComponentId character = world.Component<CharacterController3D>().Id;
            bool ownCharacter = world.ComponentsOf(ownBody).Contains(character);
            bool otherCharacter = other is { } otherBody && world.ComponentsOf(otherBody).Contains(character);
            return (ownCharacter && !Moved(world, other)) || (otherCharacter && !Moved(world, own))
                ? JointNotes3D.Note(JointNotes3D.CharacterHeldStill)
                : null;
        }
        catch (Native.AbyssException)
        {
            return null;
        }
    }

    /// <summary>The nearest entity with a Rigidbody 3D at or above <paramref name="entity"/>; null for none.</summary>
    private static ulong? BodyAt(World world, ulong entity)
    {
        ComponentId rigidbody = world.Component<Rigidbody3D>().Id;
        ulong? at = entity;
        for (int up = 0; up < 256 && at is ulong walk; up++, at = world.ParentOf(walk))
        {
            if (world.ComponentsOf(walk).Contains(rigidbody))
            {
                return walk;
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="entity"/> carries a collider of its own, which makes it ground where no body is above it.</summary>
    private static bool Collides(World world, ulong entity)
    {
        ComponentId[] carried = world.ComponentsOf(entity);
        return carried.Contains(world.Component<BoxCollider3D>().Id)
            || carried.Contains(world.Component<SphereCollider3D>().Id)
            || carried.Contains(world.Component<CapsuleCollider3D>().Id)
            || carried.Contains(world.Component<CylinderCollider3D>().Id)
            || carried.Contains(world.Component<MeshCollider3D>().Id)
            || carried.Contains(world.Component<TerrainCollider3D>().Id);
    }

    /// <summary>Whether a joint moves the body of <paramref name="body"/>: a Dynamic one that is no character; none for the world, which nothing moves.</summary>
    private static bool Moved(World world, ulong? body)
    {
        if (body is not { } at || world.ComponentsOf(at).Contains(world.Component<CharacterController3D>().Id))
        {
            return false;
        }

        ComponentId rigidbody = world.Component<Rigidbody3D>().Id;
        if (!world.ComponentsOf(at).Contains(rigidbody))
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<Rigidbody3D>()];
        world.ReadComponent(at, rigidbody, bytes);
        return MemoryMarshal.Read<Rigidbody3D>(bytes).Type == BodyType3D.Dynamic;
    }

    /// <summary>A Rigidbody 3D on <paramref name="entity"/>, filled as the editor fills one, where neither it nor anything above it has one.</summary>
    private static void Bodied(World world, ulong entity)
    {
        ComponentId rigidbody = world.Component<Rigidbody3D>().Id;
        ulong? at = entity;
        for (int up = 0; up < 256 && at is ulong walk; up++, at = world.ParentOf(walk))
        {
            if (world.ComponentsOf(walk).Contains(rigidbody))
            {
                return;
            }
        }

        if (world.AddComponent(entity, rigidbody))
        {
            world.FillAddedInEditor(entity, rigidbody);
        }
    }

    /// <summary>A point on the anchor, and one on the connected anchor where it is not worked out: in the entity's own units.</summary>
    private static void Points(World world, ulong entity, Vector3 anchor, Vector3 connected, bool worked, ulong body, SceneEditHandles handles)
    {
        handles.Color = Blue;
        handles.Point(anchor);
        if (!worked)
        {
            handles.Point(FrameOf(world, entity).Unapply(Placed(world, body, connected)));
        }
    }

    /// <summary>The anchor moved where point 0 is moved, or the connected anchor where point 1 is, in the other body's own units or the world's.</summary>
    private static void Moved(World world, ulong entity, ref Vector3 anchor, ref Vector3 connected, ulong body, in SceneEdit edit)
    {
        if (edit.Kind != SceneEditKind.PointMoved)
        {
            return;
        }

        if (edit.Index == 0)
        {
            anchor = edit.Point;
            return;
        }

        Vector3 there = FrameOf(world, entity).Apply(edit.Point);
        connected = body == 0 ? there : FrameOf(world, body).Unapply(there);
    }

    /// <summary>A system drawing the joints of <typeparamref name="T"/> on each picked entity.</summary>
    private static void Drawn<T>(Schedule schedule, World world, ComponentType<GlobalTransform> global, ComponentType<T> joint, Viewer<T> view)
        where T : unmanaged
    {
        schedule.Add($"Physics 3D joints {typeof(T).Name}", [global.Read(), joint.Read()], context =>
        {
            if (context.Selection.IsEmpty)
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<T> joints = chunk.GetReadOnlySpan<T>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    if (context.Selection.IsSelected(entities[row]))
                    {
                        Draw(context.Gizmos, world, Frame3D.Of(globals[row]), view(joints[row]));
                    }
                }
            }
        });
    }

    /// <summary>One joint: a ball at its anchor, one at its connected anchor and the line between, and what its kind has.</summary>
    private static void Draw(Gizmos gizmos, World world, Frame3D own, in Drawing joint)
    {
        Vector3 anchor = own.Apply(joint.Anchor);
        Vector3 connected = joint.Worked ? anchor : Placed(world, joint.Body, joint.ConnectedAnchor);
        gizmos.Sphere(anchor, Quaternion.Identity, Ball, Blue);
        if (Vector3.Distance(anchor, connected) > 0.0001f)
        {
            gizmos.Sphere(connected, Quaternion.Identity, Ball * 0.75f, Blue);
            gizmos.Line(anchor, connected, Blue);
        }

        Vector3 axis = Unit(own.Direction(joint.Axis), Vector3.UnitY);
        switch (joint.Kind)
        {
            case Joint3DKind.Hinge:
                gizmos.Line(anchor - (axis * Reach), anchor + (axis * Reach), Blue);
                if (joint.Limits)
                {
                    // From the way to the entity's middle, square to the axis: where a door is.
                    Vector3 from = Square(own.Origin - anchor, axis);
                    Arc(gizmos, anchor, axis, from, joint.Lower, joint.Upper);
                }

                break;
            case Joint3DKind.Slider:
                (float lower, float upper) = joint.Limits ? (MathF.Min(joint.Lower, 0f), MathF.Max(joint.Upper, 0f)) : (-Reach, Reach);
                gizmos.Line(anchor + (axis * lower), anchor + (axis * upper), Blue);
                if (joint.Limits)
                {
                    Vector3 across = Square(Vector3.UnitY, axis) * (Ball * 1.5f);
                    gizmos.Line(anchor + (axis * lower) - across, anchor + (axis * lower) + across, Blue);
                    gizmos.Line(anchor + (axis * upper) - across, anchor + (axis * upper) + across, Blue);
                }

                break;
            case Joint3DKind.Ragdoll:
                gizmos.Line(anchor, anchor + (axis * Reach), Blue);
                Cone(gizmos, anchor, axis, Square(own.Direction(joint.SwingAxis), axis), joint.Swing, joint.SwingAcross);
                Arc(gizmos, anchor + (axis * Reach * 0.5f), axis, Square(own.Direction(joint.SwingAxis), axis), joint.Lower, joint.Upper, Reach * 0.25f);
                break;
        }
    }

    /// <summary>An arc about <paramref name="axis"/> at <paramref name="middle"/> from <paramref name="lower"/> to <paramref name="upper"/> degrees from <paramref name="from"/>, anticlockwise looking down the axis, and its two ends' spokes.</summary>
    private static void Arc(Gizmos gizmos, Vector3 middle, Vector3 axis, Vector3 from, float lower, float upper, float radius = Reach)
    {
        float least = MathF.Min(lower, upper) * (MathF.PI / 180f);
        float most = MathF.Max(lower, upper) * (MathF.PI / 180f);
        Span<Vector3> points = stackalloc Vector3[Steps + 1];
        for (int at = 0; at <= Steps; at++)
        {
            float angle = least + ((most - least) * at / Steps);
            points[at] = middle + (Vector3.Transform(from, Quaternion.CreateFromAxisAngle(axis, angle)) * radius);
        }

        gizmos.Linestrip(points, Blue);
        gizmos.Line(middle, points[0], Blue);
        gizmos.Line(middle, points[Steps], Blue);
    }

    /// <summary>
    /// A ragdoll joint's cone: the axis swung up to <paramref name="swing"/> degrees toward
    /// <paramref name="toward"/> and away, and up to <paramref name="across"/> square to it, an ellipse
    /// between, its rim and four lines out to it.
    /// </summary>
    private static void Cone(Gizmos gizmos, Vector3 anchor, Vector3 axis, Vector3 toward, float swing, float across)
    {
        Vector3 side = Vector3.Cross(axis, toward);
        float a = MathF.Max(swing, 0f) * (MathF.PI / 180f);
        float b = MathF.Max(across, 0f) * (MathF.PI / 180f);
        Span<Vector3> rim = stackalloc Vector3[Steps];
        for (int at = 0; at < Steps; at++)
        {
            (float sin, float cos) = MathF.SinCos(2f * MathF.PI * at / Steps);

            // How far it swings that way: the ellipse's radius there, nothing where either half angle is.
            float reach = a <= 0f || b <= 0f ? 0f : 1f / MathF.Sqrt(((cos / a) * (cos / a)) + ((sin / b) * (sin / b)));
            Vector3 way = (toward * cos) + (side * sin);
            rim[at] = anchor + (((axis * MathF.Cos(reach)) + (way * MathF.Sin(reach))) * Reach);
        }

        gizmos.Lineloop(rim, Blue);
        for (int at = 0; at < Steps; at += Steps / 4)
        {
            gizmos.Line(anchor, rim[at], Blue);
        }
    }

    /// <summary>A way square to <paramref name="axis"/>, a unit long: <paramref name="way"/> made so, or any where it lies along the axis.</summary>
    private static Vector3 Square(Vector3 way, Vector3 axis)
    {
        Vector3 square = way - (Vector3.Dot(way, axis) * axis);
        if (square.LengthSquared() > 1e-10f)
        {
            return Vector3.Normalize(square);
        }

        Vector3 other = MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        return Vector3.Normalize(other - (Vector3.Dot(other, axis) * axis));
    }

    /// <summary>A way a unit long, or <paramref name="otherwise"/> for none.</summary>
    private static Vector3 Unit(Vector3 way, Vector3 otherwise) => way.LengthSquared() > 1e-12f ? Vector3.Normalize(way) : otherwise;

    /// <summary>Where a point of <paramref name="body"/>'s own is in the world, or the point as it is where there is no body.</summary>
    private static Vector3 Placed(World world, ulong body, Vector3 point) => body == 0 ? point : FrameOf(world, body).Apply(point);

    /// <summary>Where an entity's own units are in the world, as its GlobalTransform puts them; as they are where it has none.</summary>
    private static Frame3D FrameOf(World world, ulong entity)
    {
        ComponentId global = world.GlobalTransform().Id;
        if (!world.ComponentsOf(entity).Contains(global))
        {
            return Frame3D.Identity;
        }

        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<GlobalTransform>()];
        world.ReadComponent(entity, global, bytes);
        return Frame3D.Of(MemoryMarshal.Read<GlobalTransform>(bytes));
    }

    /// <summary>What a joint of <typeparamref name="T"/> is drawn as.</summary>
    private delegate Drawing Viewer<T>(in T joint)
        where T : unmanaged;

    /// <summary>
    /// What a joint is drawn as: which it is, its anchors, whether the connected one is worked out as it
    /// is made, the body it names, and what its kind has - an axis, limits, a swing axis and its swings,
    /// angles in degrees.
    /// </summary>
    private readonly record struct Drawing(Joint3DKind Kind, Vector3 Anchor, Vector3 ConnectedAnchor, bool Worked, ulong Body)
    {
        public Vector3 Axis { get; init; } = Vector3.UnitY;

        public Vector3 SwingAxis { get; init; } = Vector3.UnitX;

        public bool Limits { get; init; }

        public float Lower { get; init; }

        public float Upper { get; init; }

        public float Swing { get; init; }

        public float SwingAcross { get; init; }
    }
}
