using System.Numerics;
using Abyss.Core;
using Abyss.Physics2D;

[assembly: AbyssPlugin<Colliders2DEditing>]

namespace Abyss.Physics2D;

/// <summary>
/// Every 2D collider edited in the Scene view with Edit Collider: a box's and a capsule's dot in
/// the middle of each side, which moves that side, the far one staying, a circle's four on its edge,
/// which set its radius, and a polygon's and an edge's at each point, dragged, added on a line
/// between two and deleted with Ctrl — a polygon three to 64, an edge two to 32.
/// </summary>
/// <remarks>
/// By the Rect tool's rule a side is dragged with Shift to keep the shape, the other side growing
/// with it about its middle, and with Alt about the middle, the far side moving with it. Each in the
/// entity's own units, where its Transform puts it, so a scaled or turned entity's handles are on
/// its collider as it is drawn.
/// </remarks>
[EditorOnly]
public sealed class Colliders2DEditing : IPlugin
{
    /// <summary>What the Inspector's button reads.</summary>
    public const string Button = "Edit Collider";

    /// <summary>The least a size dragged is, so a side dragged onto the far one leaves a box to drag back.</summary>
    private const float Least = 0.001f;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        schedule.EditInScene(
            Button,
            static (World _, ulong _, in BoxCollider2D box, SceneEditHandles handles) => Sides(handles, box.Size, box.Offset),
            static (World _, ulong _, ref BoxCollider2D box, in SceneEdit edit) => (box.Size, box.Offset) = Side(box.Size, box.Offset, edit));

        schedule.EditInScene(
            Button,
            static (World _, ulong _, in CapsuleCollider2D capsule, SceneEditHandles handles) => Sides(handles, capsule.Size, capsule.Offset),
            static (World _, ulong _, ref CapsuleCollider2D capsule, in SceneEdit edit) => (capsule.Size, capsule.Offset) = Side(capsule.Size, capsule.Offset, edit));

        schedule.EditInScene(
            Button,
            static (World _, ulong _, in CircleCollider2D circle, SceneEditHandles handles) =>
                Sides(handles, new Vector2(MathF.Abs(circle.Radius) * 2f), circle.Offset),
            static (World _, ulong _, ref CircleCollider2D circle, in SceneEdit edit) =>
            {
                if (edit.Kind == SceneEditKind.Moved)
                {
                    Vector2 from = edit.At - circle.Offset;
                    circle.Radius = MathF.Max(MathF.Abs(edit.Index % 2 == 0 ? from.X : from.Y), Least);
                }
            });

        schedule.EditInScene(
            Button,
            static (World _, ulong _, in PolygonCollider2D polygon, SceneEditHandles handles) =>
                Points(handles, polygon.Points.AsReadOnlySpan(), polygon.Offset, closed: true, least: 3, most: FixedList64<Vector2>.Capacity),
            static (World _, ulong _, ref PolygonCollider2D polygon, in SceneEdit edit) =>
            {
                Vector2 at = edit.At - polygon.Offset;
                switch (edit.Kind)
                {
                    case SceneEditKind.Moved when edit.Index < polygon.Points.Count:
                        polygon.Points[edit.Index] = at;
                        break;
                    case SceneEditKind.Added when !polygon.Points.IsFull && edit.Index < polygon.Points.Count:
                        polygon.Points.Insert(edit.Index + 1, at);
                        break;
                    case SceneEditKind.Deleted when polygon.Points.Count > 3 && edit.Index < polygon.Points.Count:
                        polygon.Points.RemoveAt(edit.Index);
                        break;
                }
            });

        schedule.EditInScene(
            Button,
            static (World _, ulong _, in EdgeCollider2D edge, SceneEditHandles handles) =>
                Points(handles, edge.Points.AsReadOnlySpan(), edge.Offset, closed: false, least: 2, most: FixedList32<Vector2>.Capacity),
            static (World _, ulong _, ref EdgeCollider2D edge, in SceneEdit edit) =>
            {
                Vector2 at = edit.At - edge.Offset;
                switch (edit.Kind)
                {
                    case SceneEditKind.Moved when edit.Index < edge.Points.Count:
                        edge.Points[edit.Index] = at;
                        break;
                    case SceneEditKind.Added when !edge.Points.IsFull && edit.Index + 1 < edge.Points.Count:
                        edge.Points.Insert(edit.Index + 1, at);
                        break;
                    case SceneEditKind.Deleted when edge.Points.Count > 2 && edit.Index < edge.Points.Count:
                        edge.Points.RemoveAt(edit.Index);
                        break;
                }
            });
    }

    /// <summary>A dot in the middle of each side of a box this size about this middle: right, top, left, bottom.</summary>
    private static void Sides(SceneEditHandles handles, Vector2 size, Vector2 middle)
    {
        Vector2 half = Vector2.Abs(size) / 2f;
        handles.Color = Physics2DGizmos.Green;
        handles.Dot(middle + new Vector2(half.X, 0f));
        handles.Dot(middle + new Vector2(0f, half.Y));
        handles.Dot(middle - new Vector2(half.X, 0f));
        handles.Dot(middle - new Vector2(0f, half.Y));
    }

    /// <summary>
    /// A box's size and middle with the side of dot <see cref="SceneEdit.Index"/> — right, top, left,
    /// bottom — where it is dragged to: the far side staying, or with Alt the middle; with Shift the
    /// other way grown as much, about its middle.
    /// </summary>
    private static (Vector2 Size, Vector2 Middle) Side(Vector2 size, Vector2 middle, in SceneEdit edit)
    {
        if (edit.Kind != SceneEditKind.Moved || edit.Index is < 0 or > 3)
        {
            return (size, middle);
        }

        bool across = edit.Index % 2 == 0;
        float sign = edit.Index < 2 ? 1f : -1f;
        Vector2 was = Vector2.Abs(size);
        float half = (across ? was.X : was.Y) / 2f;
        float center = across ? middle.X : middle.Y;
        float to = across ? edit.At.X : edit.At.Y;

        float far = center - (sign * half);
        (float length, float mid) = edit.Alt
            ? (MathF.Abs(to - center) * 2f, center)
            : (MathF.Abs(to - far), (to + far) / 2f);
        length = MathF.Max(length, Least);

        Vector2 grown = across ? new Vector2(length, was.Y) : new Vector2(was.X, length);
        Vector2 placed = across ? new Vector2(mid, middle.Y) : new Vector2(middle.X, mid);
        if (edit.Shift && (across ? was.X : was.Y) > 0f)
        {
            float by = length / (across ? was.X : was.Y);
            grown = across ? grown with { Y = MathF.Max(was.Y * by, Least) } : grown with { X = MathF.Max(was.X * by, Least) };
        }

        return (grown, placed);
    }

    /// <summary>A dot at each point, offset, and a line between each two next to each other: round to the first where it is closed.</summary>
    private static void Points(SceneEditHandles handles, ReadOnlySpan<Vector2> points, Vector2 offset, bool closed, int least, int most)
    {
        handles.Color = Physics2DGizmos.Green;
        handles.Deletable = points.Length > least;
        foreach (Vector2 point in points)
        {
            handles.Dot(point + offset);
        }

        if (points.Length >= most)
        {
            return;
        }

        int lines = closed && points.Length > 2 ? points.Length : points.Length - 1;
        for (int at = 0; at < lines; at++)
        {
            handles.Line(points[at] + offset, points[(at + 1) % points.Length] + offset);
        }
    }
}
