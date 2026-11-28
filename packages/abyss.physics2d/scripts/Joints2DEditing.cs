using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Physics2D;

[assembly: AbyssPlugin<Joints2DEditing>]

namespace Abyss.Physics2D;

/// <summary>
/// Joints in the editor: put on an entity, a joint brings a Rigidbody 2D where there is none on the
/// entity or above it; Edit Joint drags its anchors in the Scene view; and the joints of what is
/// picked are drawn there - where each holds its own body and the other, the line between, and which
/// way a slider and a wheel's suspension move.
/// </summary>
/// <remarks>
/// <para>
/// <b>Edit Joint</b> puts a dot on <c>Anchor</c>, which moves where the joint holds its own body, and
/// one on <c>Connected Anchor</c> where it is not worked out as the joint is made, which moves where it
/// holds the other: in that body's own units, or the world's where the joint names none. Each in the
/// entity's own units, where its GlobalTransform puts them.
/// </para>
/// <para>
/// Where the connected anchor is worked out, it is drawn where the anchor is, where the joint makes it.
/// </para>
/// </remarks>
[EditorOnly]
public sealed class Joints2DEditing : IPlugin
{
    /// <summary>What the Inspector's button reads.</summary>
    public const string Button = "Edit Joint";

    /// <summary>What joints are drawn in: a light blue, #6FB8FF, apart from the colliders' green.</summary>
    public static readonly Vector4 Blue = new(111f / 255f, 184f / 255f, 1f, 1f);

    /// <summary>How big the ring drawn at an anchor is, in meters.</summary>
    private const float Ring = 0.08f;

    /// <summary>How far a slider's and a suspension's line is drawn each way, in meters.</summary>
    private const float Reach = 0.75f;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref HingeJoint2D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref SliderJoint2D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref WheelJoint2D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref DistanceJoint2D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref SpringJoint2D _) => Bodied(world, entity));
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref FixedJoint2D _) => Bodied(world, entity));

        schedule.NoteInEditor(static (World world, ulong entity, in HingeJoint2D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in SliderJoint2D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in WheelJoint2D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in DistanceJoint2D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in SpringJoint2D j) => Unheld(world, entity, j.ConnectedBody.Entity));
        schedule.NoteInEditor(static (World world, ulong entity, in FixedJoint2D j) => Unheld(world, entity, j.ConnectedBody.Entity));

        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in HingeJoint2D j, SceneEditHandles handles) => Dots(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref HingeJoint2D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in SliderJoint2D j, SceneEditHandles handles) => Dots(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref SliderJoint2D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in WheelJoint2D j, SceneEditHandles handles) => Dots(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref WheelJoint2D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in DistanceJoint2D j, SceneEditHandles handles) => Dots(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref DistanceJoint2D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in SpringJoint2D j, SceneEditHandles handles) => Dots(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref SpringJoint2D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));
        schedule.EditInScene(
            Button,
            static (World world, ulong entity, in FixedJoint2D j, SceneEditHandles handles) => Dots(world, entity, j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, handles),
            static (World world, ulong entity, ref FixedJoint2D j, in SceneEdit edit) => Moved(world, entity, ref j.Anchor, ref j.ConnectedAnchor, j.ConnectedBody.Entity, edit));

        ComponentType<GlobalTransform> global = world.GlobalTransform();
        Drawn(schedule, world, global, world.Component<HingeJoint2D>(), static (in HingeJoint2D j) => new Drawing(j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, null));
        Drawn(schedule, world, global, world.Component<SliderJoint2D>(), static (in SliderJoint2D j) => new Drawing(j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, j.Angle));
        Drawn(schedule, world, global, world.Component<WheelJoint2D>(), static (in WheelJoint2D j) => new Drawing(j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, j.SuspensionAngle));
        Drawn(schedule, world, global, world.Component<DistanceJoint2D>(), static (in DistanceJoint2D j) => new Drawing(j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, null));
        Drawn(schedule, world, global, world.Component<SpringJoint2D>(), static (in SpringJoint2D j) => new Drawing(j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, null));
        Drawn(schedule, world, global, world.Component<FixedJoint2D>(), static (in FixedJoint2D j) => new Drawing(j.Anchor, j.ConnectedAnchor, j.AutoConfigureConnectedAnchor, j.ConnectedBody.Entity, null));
    }

    /// <summary>A Rigidbody 2D on <paramref name="entity"/>, filled as the editor fills one, where neither it nor anything above it has one.</summary>
    private static void Bodied(World world, ulong entity)
    {
        ComponentId rigidbody = world.Component<Rigidbody2D>().Id;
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

    /// <summary>
    /// What the Inspector says under a joint that holds nothing, as the step finds it: one on no body,
    /// one whose Connected Body names an entity with no body above it and no collider, and one whose ends
    /// are one body; null for one that holds, and for one naming an entity that is gone, which its slot says.
    /// </summary>
    internal static string? Unheld(World world, ulong entity, ulong connected)
    {
        try
        {
            ulong? own = BodyAt(world, entity);
            if (own is null)
            {
                return JointNotes2D.Note(JointNotes2D.NoBody);
            }

            if (connected == 0)
            {
                return null;
            }

            ulong? other = BodyAt(world, connected) ?? (Collides(world, connected) ? connected : null);
            return other is null ? JointNotes2D.Note(JointNotes2D.NoConnectedBody)
                : other == own ? JointNotes2D.Note(JointNotes2D.SameBody)
                : null;
        }
        catch (Native.AbyssException)
        {
            return null;
        }
    }

    /// <summary>The nearest entity with a Rigidbody 2D at or above <paramref name="entity"/>; null for none.</summary>
    private static ulong? BodyAt(World world, ulong entity)
    {
        ComponentId rigidbody = world.Component<Rigidbody2D>().Id;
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
        IReadOnlyList<ComponentId> carried = world.ComponentsOf(entity);
        return carried.Contains(world.Component<BoxCollider2D>().Id)
            || carried.Contains(world.Component<CircleCollider2D>().Id)
            || carried.Contains(world.Component<CapsuleCollider2D>().Id)
            || carried.Contains(world.Component<PolygonCollider2D>().Id)
            || carried.Contains(world.Component<EdgeCollider2D>().Id)
            || carried.Contains(world.Component<TilemapCollider2D>().Id);
    }

    /// <summary>A dot on the anchor, and one on the connected anchor where it is not worked out: in the entity's own units.</summary>
    private static void Dots(World world, ulong entity, Vector2 anchor, Vector2 connected, bool worked, ulong body, SceneEditHandles handles)
    {
        handles.Color = Blue;
        handles.Dot(anchor);
        if (!worked)
        {
            handles.Dot(FrameOf(world, entity).Unapply(Placed(world, body, connected)));
        }
    }

    /// <summary>The anchor moved where dot 0 is dragged, or the connected anchor where dot 1 is, in the other body's own units or the world's.</summary>
    private static void Moved(World world, ulong entity, ref Vector2 anchor, ref Vector2 connected, ulong body, in SceneEdit edit)
    {
        if (edit.Kind != SceneEditKind.Moved)
        {
            return;
        }

        if (edit.Index == 0)
        {
            anchor = edit.At;
            return;
        }

        Vector2 there = FrameOf(world, entity).Apply(edit.At);
        connected = body == 0 ? there : FrameOf(world, body).Unapply(there);
    }

    /// <summary>A system drawing the joints of <typeparamref name="T"/> on each picked entity.</summary>
    private static void Drawn<T>(Schedule schedule, World world, ComponentType<GlobalTransform> global, ComponentType<T> joint, Viewer<T> view)
        where T : unmanaged
    {
        schedule.Add($"Physics 2D joints {typeof(T).Name}", [global.Read(), joint.Read()], context =>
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
                        Draw(context.Gizmos, world, Frame2D.Of(globals[row]), view(joints[row]));
                    }
                }
            }
        });
    }

    /// <summary>One joint: a ring at its anchor, one at its connected anchor and the line between, and a slider's or a suspension's line.</summary>
    private static void Draw(Gizmos gizmos, World world, Frame2D own, in Drawing joint)
    {
        Vector2 anchor = own.Apply(joint.Anchor);
        Vector2 connected = joint.Worked ? anchor : Placed(world, joint.Body, joint.ConnectedAnchor);
        gizmos.Circle(Flat(anchor), Quaternion.Identity, Ring, Blue);
        if (Vector2.Distance(anchor, connected) > 0.0001f)
        {
            gizmos.Circle(Flat(connected), Quaternion.Identity, Ring * 0.75f, Blue);
            gizmos.Line(Flat(anchor), Flat(connected), Blue);
        }

        if (joint.Angle is float degrees)
        {
            (float sin, float cos) = MathF.SinCos(degrees * (MathF.PI / 180f));
            var along = new Vector2(cos, sin) * Reach;
            gizmos.Line(Flat(anchor - along), Flat(anchor + along), Blue);
        }
    }

    /// <summary>Where a point of <paramref name="body"/>'s own is in the world, or the point as it is where there is no body.</summary>
    private static Vector2 Placed(World world, ulong body, Vector2 point) => body == 0 ? point : FrameOf(world, body).Apply(point);

    /// <summary>Where an entity's own units are in the world, as its GlobalTransform puts them; as they are where it has none.</summary>
    private static Frame2D FrameOf(World world, ulong entity)
    {
        ComponentId global = world.GlobalTransform().Id;
        if (!world.ComponentsOf(entity).Contains(global))
        {
            return Frame2D.Identity;
        }

        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<GlobalTransform>()];
        world.ReadComponent(entity, global, bytes);
        return Frame2D.Of(MemoryMarshal.Read<GlobalTransform>(bytes));
    }

    private static Vector3 Flat(Vector2 point) => new(point.X, point.Y, 0f);

    /// <summary>What a joint of <typeparamref name="T"/> is drawn as.</summary>
    private delegate Drawing Viewer<T>(in T joint)
        where T : unmanaged;

    /// <summary>
    /// What a joint is drawn as: its anchors, whether the connected one is worked out as it is made,
    /// the body it names, and which way a slider or a suspension moves, in degrees from the world's X.
    /// </summary>
    private readonly record struct Drawing(Vector2 Anchor, Vector2 ConnectedAnchor, bool Worked, ulong Body, float? Angle);
}
