using System.Numerics;
using Abyss.Core;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Colliders3DEditing>]

namespace Abyss.Physics3D;

/// <summary>
/// The sized 3D colliders, edited in the Scene view with Edit Collider: a box has a dot in the middle of
/// each face, which moves that face while the opposite one stays; a sphere one at each end of its three
/// axes, which set its radius; and a capsule or a cylinder four around its middle, which set its
/// radius, and one at each end, which set its height. A mesh collider is its mesh, and has none.
/// </summary>
/// <remarks>
/// Each dot slides only along its own line (out of its face, along its radius) and snaps to the Move
/// tool's step along it with Ctrl or the magnet. As with the Rect tool, Alt drags about the middle,
/// moving the opposite side too, and Shift keeps the proportions, growing the other sizes about their
/// middles. Dots are in the entity's local units, placed by its Transform, so a scaled or rotated
/// entity's dots sit on its collider as drawn.
/// </remarks>
[EditorOnly]
public sealed class Colliders3DEditing : IPlugin
{
    /// <summary>What the Inspector's button reads.</summary>
    public const string Button = "Edit Collider";

    /// <summary>The least a size or a radius dragged is, so a side dragged onto the far one leaves a collider to drag back.</summary>
    private const float Least = 0.001f;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        schedule.EditInScene(
            Button,
            static (World _, ulong _, in BoxCollider3D box, SceneEditHandles handles) => Faces(handles, box.Size, box.Offset),
            static (World _, ulong _, ref BoxCollider3D box, in SceneEdit edit) => (box.Size, box.Offset) = Face(box.Size, box.Offset, edit));
        schedule.EditInScene(
            Button,
            static (World _, ulong _, in SphereCollider3D sphere, SceneEditHandles handles) => Faces(handles, new Vector3(MathF.Abs(sphere.Radius) * 2f), sphere.Offset),
            static (World _, ulong _, ref SphereCollider3D sphere, in SceneEdit edit) =>
            {
                if (edit.Kind != SceneEditKind.PointMoved || edit.Index is < 0 or > 5)
                {
                    return;
                }

                (float radius, sphere.Offset) = Reach(MathF.Abs(sphere.Radius), sphere.Offset, edit.Index % 3, edit.Index < 3 ? 1f : -1f, edit);
                sphere.Radius = radius;
            });
        schedule.EditInScene(
            Button,
            static (World _, ulong _, in CapsuleCollider3D capsule, SceneEditHandles handles) => Ends(handles, (int)capsule.Direction, capsule.Radius, capsule.Height, capsule.Offset),
            static (World _, ulong _, ref CapsuleCollider3D capsule, in SceneEdit edit) =>
                Moved(ref capsule.Radius, ref capsule.Height, ref capsule.Offset, (int)capsule.Direction, edit));
        schedule.EditInScene(
            Button,
            static (World _, ulong _, in CylinderCollider3D cylinder, SceneEditHandles handles) => Ends(handles, (int)cylinder.Direction, cylinder.Radius, cylinder.Height, cylinder.Offset),
            static (World _, ulong _, ref CylinderCollider3D cylinder, in SceneEdit edit) =>
                Moved(ref cylinder.Radius, ref cylinder.Height, ref cylinder.Offset, (int)cylinder.Direction, edit));
    }

    /// <summary>A dot in the middle of each face of a box this size about this middle: +X, +Y, +Z, -X, -Y, -Z, each sliding out of its face.</summary>
    private static void Faces(SceneEditHandles handles, Vector3 size, Vector3 middle)
    {
        Vector3 half = Vector3.Abs(size) / 2f;
        handles.Color = Physics3DGizmos.Green;
        for (int face = 0; face < 6; face++)
        {
            Vector3 way = Axis(face % 3) * (face < 3 ? 1f : -1f);
            handles.Slide(middle + (way * half[face % 3]), way);
        }
    }

    /// <summary>
    /// A box's size and middle with the face of dot <see cref="SceneEdit.Index"/> where it is dragged
    /// to: the far face staying, or with Alt the middle; with Shift the other ways grown as much,
    /// about their middles.
    /// </summary>
    private static (Vector3 Size, Vector3 Middle) Face(Vector3 size, Vector3 middle, in SceneEdit edit)
    {
        if (edit.Kind != SceneEditKind.PointMoved || edit.Index is < 0 or > 5)
        {
            return (size, middle);
        }

        int axis = edit.Index % 3;
        Vector3 was = Vector3.Abs(size);
        (float length, float mid) = Along(was[axis], middle[axis], edit.Index < 3 ? 1f : -1f, edit.Point[axis], edit.Alt);
        Vector3 grown = was;
        grown[axis] = length;
        Vector3 placed = middle;
        placed[axis] = mid;
        if (edit.Shift && was[axis] > 0f)
        {
            float by = length / was[axis];
            for (int other = 0; other < 3; other++)
            {
                grown[other] = other == axis ? grown[other] : MathF.Max(was[other] * by, Least);
            }
        }

        return (grown, placed);
    }

    /// <summary>
    /// A radius and its middle with the end of it along <paramref name="axis"/> that way dragged to
    /// where <paramref name="edit"/> says: the far end staying, or with Alt the middle.
    /// </summary>
    private static (float Radius, Vector3 Middle) Reach(float radius, Vector3 middle, int axis, float sign, in SceneEdit edit)
    {
        (float length, float mid) = Along(radius * 2f, middle[axis], sign, edit.Point[axis], edit.Alt);
        Vector3 placed = middle;
        placed[axis] = mid;
        return (MathF.Max(length / 2f, Least), placed);
    }

    /// <summary>
    /// How long a span about <paramref name="middle"/> is, and its middle, with its end that way
    /// dragged to <paramref name="to"/>: the far end staying, or with <paramref name="alt"/> the middle.
    /// </summary>
    private static (float Length, float Middle) Along(float length, float middle, float sign, float to, bool alt)
    {
        float far = middle - (sign * length / 2f);
        (float grown, float mid) = alt ? (MathF.Abs(to - middle) * 2f, middle) : (MathF.Abs(to - far), (to + far) / 2f);
        return (MathF.Max(grown, Least), mid);
    }

    /// <summary>
    /// A capsule's or a cylinder's dots, lying along <paramref name="direction"/> (0 X, 1 Y, 2 Z): four
    /// round its middle, square to the way it lies, which set its radius - one way, the other, then each
    /// the other way round - and one at each end, which set its height.
    /// </summary>
    private static void Ends(SceneEditHandles handles, int direction, float radius, float height, Vector3 offset)
    {
        (int along, int first, int second) = Ways(direction);
        radius = MathF.Abs(radius);
        handles.Color = Physics3DGizmos.Green;
        foreach ((int axis, float sign) in new[] { (first, 1f), (second, 1f), (first, -1f), (second, -1f) })
        {
            handles.Slide(offset + (Axis(axis) * (sign * radius)), Axis(axis) * sign);
        }

        float half = MathF.Abs(height) / 2f;
        handles.Slide(offset + (Axis(along) * half), Axis(along));
        handles.Slide(offset - (Axis(along) * half), -Axis(along));
    }

    /// <summary>
    /// A capsule's or a cylinder's radius, height and middle with dot <see cref="SceneEdit.Index"/> where
    /// it is dragged to: its radius or its height, the far side staying or with Alt the middle; with
    /// Shift the other grown as much.
    /// </summary>
    private static void Moved(ref float radius, ref float height, ref Vector3 offset, int direction, in SceneEdit edit)
    {
        if (edit.Kind != SceneEditKind.PointMoved || edit.Index is < 0 or > 5)
        {
            return;
        }

        (int along, int first, int second) = Ways(direction);
        float was = MathF.Abs(radius);
        float tall = MathF.Abs(height);
        if (edit.Index < 4)
        {
            int axis = edit.Index % 2 == 0 ? first : second;
            (float grown, Vector3 middle) = Reach(was, offset, axis, edit.Index < 2 ? 1f : -1f, edit);
            radius = grown;
            offset = middle;
            if (edit.Shift && was > 0f)
            {
                height = MathF.Max(tall * grown / was, Least);
            }

            return;
        }

        (float length, float mid) = Along(tall, offset[along], edit.Index == 4 ? 1f : -1f, edit.Point[along], edit.Alt);
        Vector3 placed = offset;
        placed[along] = mid;
        height = length;
        offset = placed;
        if (edit.Shift && tall > 0f)
        {
            radius = MathF.Max(was * length / tall, Least);
        }
    }

    /// <summary>The axis a capsule or a cylinder lies along (0 X, 1 Y, 2 Z), and the two square to it, in order.</summary>
    private static (int Along, int First, int Second) Ways(int direction) => direction switch
    {
        0 => (0, 1, 2),
        2 => (2, 0, 1),
        _ => (1, 0, 2),
    };

    private static Vector3 Axis(int axis) => axis switch
    {
        0 => Vector3.UnitX,
        1 => Vector3.UnitY,
        _ => Vector3.UnitZ,
    };
}
