using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <remarks>
/// <para>
/// A Line's points, edited in the Scene view by the engine itself, as a plugin's component is
/// (<see cref="Schedule.EditInScene{T}"/>), with the button <c>Edit Points</c>. A Line is the engine's,
/// and its points are a list a plugin's plain data could not hold, so what is edited is its
/// <c>points</c> choice, the list as JSON (<c>[[x, y, z], ...]</c>), whose UTF-8 is the editor's bytes and
/// which an undo writes back as the choice.
/// </para>
/// <para>
/// Flat, its points are dots on its entity's XY plane, dragged, added on the line between two and
/// deleted with Ctrl, like a 2D collider's. In 3D they are selected one at a time, each a dot until
/// selected, the selected one moved by the Move tool's handle, with points added between two and
/// deleted with Ctrl. In World Space they are at their world positions. There are always at least
/// two. A Line drawn along a spline has none to edit: its spline's knots are, with Edit Spline.
/// </para>
/// </remarks>
public sealed partial class World
{
    /// <summary>Where a Line keeps its points among its choices.</summary>
    public const string LinePoints = "points";

    /// <summary>What a Line's dots are drawn in: the aqua the Scene panel marks effects with.</summary>
    private static readonly Vector4 LineDots = new(0.55f, 0.95f, 0.9f, 0.9f);

    /// <summary>The engine's Line, once it has been looked for.</summary>
    private ComponentId? _line;

    /// <summary>Whether the engine's Line has been looked for.</summary>
    private bool _lineSought;

    /// <summary>The engine's Line: none in a world with no Lines.</summary>
    private ComponentId? Line()
    {
        if (!_lineSought)
        {
            _line = ComponentByName("Line");
            _lineSought = true;
        }

        return _line;
    }

    /// <summary>What edits a Line's points in the Scene view; none in a world with no Lines.</summary>
    private SceneEditable? LineEditable() =>
        Line() is { } line ? new SceneEditable(line, "Edit Points") { Choice = LinePoints } : null;

    /// <summary>Whether <paramref name="component"/> is the engine's Line.</summary>
    private bool IsLine(ComponentId component) => Line() == component;

    /// <summary>The Line on <paramref name="entity"/>'s points as the editor edits them: their JSON's UTF-8; null where it carries none.</summary>
    private byte[]? LineEditBytes(ulong entity, ComponentId component)
    {
        if (!ComponentsOf(entity).Contains(component) || !ChoicesIn(entity, component).TryGetValue(LinePoints, out string? points))
        {
            return null;
        }

        return Encoding.UTF8.GetBytes(points);
    }

    /// <summary>
    /// Says the handles of the Line on <paramref name="entity"/>, its points as <paramref name="bytes"/>
    /// hold them: false where they hold none, or where it is drawn along a spline and its points are not.
    /// </summary>
    private bool LineHandles(ulong entity, ComponentId component, ReadOnlySpan<byte> bytes, SceneEditHandles handles)
    {
        if (LinePointsOf(bytes) is not { } points || LayoutOf(component) is not { } layout)
        {
            return false;
        }

        var held = new byte[layout.Size];
        ReadComponent(entity, component, held);
        bool Flag(string name) => layout.Fields.FirstOrDefault(field => field.Name == name && field.Kind == FieldKind.Bool) is { } field
            && held[field.Offset] != 0;

        if (Flag("along_spline"))
        {
            return false;
        }

        bool closed = Flag("looping") && points.Count > 2;
        handles.Color = LineDots;
        handles.InWorld = Flag("world_space");
        handles.Deletable = points.Count > 2;
        int pieces = closed ? points.Count : points.Count - 1;
        if (Flag("flat"))
        {
            foreach (Vector3 point in points)
            {
                handles.Dot(new Vector2(point.X, point.Y));
            }

            for (int piece = 0; piece < pieces; piece++)
            {
                Vector3 from = points[piece];
                Vector3 to = points[(piece + 1) % points.Count];
                handles.Line(new Vector2(from.X, from.Y), new Vector2(to.X, to.Y));
            }

            return true;
        }

        handles.PickOne = true;
        foreach (Vector3 point in points)
        {
            handles.Point(point);
        }

        for (int piece = 0; piece < pieces; piece++)
        {
            handles.Span(points[piece], points[(piece + 1) % points.Count]);
        }

        return true;
    }

    /// <summary>
    /// A Line's points as <paramref name="from"/> holds them, changed by <paramref name="edit"/>: a dot
    /// dragged on its plane, keeping its Z; a dot added on the line between two, halfway along Z; a
    /// point moved or added; one deleted, where two would be left. Null for an edit of none of them.
    /// </summary>
    private static byte[]? LineEdited(ReadOnlySpan<byte> from, SceneEdit edit)
    {
        if (LinePointsOf(from) is not { } points)
        {
            return null;
        }

        int count = points.Count;
        bool there = edit.Index >= 0 && edit.Index < count;
        switch (edit.Kind)
        {
            case SceneEditKind.Moved when there:
                points[edit.Index] = new Vector3(edit.At, points[edit.Index].Z);
                break;
            case SceneEditKind.PointMoved when there:
                points[edit.Index] = edit.Point;
                break;
            case SceneEditKind.Added when there:
                float depth = (points[edit.Index].Z + points[(edit.Index + 1) % count].Z) / 2f;
                points.Insert(edit.Index + 1, new Vector3(edit.At, depth));
                break;
            case SceneEditKind.PointAdded when there:
                points.Insert(edit.Index + 1, edit.Point);
                break;
            case SceneEditKind.Deleted or SceneEditKind.PointDeleted when there && count > 2:
                points.RemoveAt(edit.Index);
                break;
            default:
                return null;
        }

        return points.All(point => float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z))
            ? Encoding.UTF8.GetBytes(LinePointsWritten(points))
            : null;
    }

    /// <summary>A Line's points as their JSON's UTF-8 says them, each <c>[x, y, z]</c>; null for anything else.</summary>
    public static List<Vector3>? LinePointsOf(ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            using JsonDocument read = JsonDocument.ParseValue(ref reader);
            if (read.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var points = new List<Vector3>();
            foreach (JsonElement point in read.RootElement.EnumerateArray())
            {
                if (point.ValueKind != JsonValueKind.Array || point.GetArrayLength() != 3)
                {
                    return null;
                }

                points.Add(new Vector3(point[0].GetSingle(), point[1].GetSingle(), point[2].GetSingle()));
            }

            return points;
        }
        catch (Exception unread) when (unread is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A Line's points written as the engine reads its <c>points</c> choice: <c>[[x, y, z], ...]</c>.</summary>
    public static string LinePointsWritten(IEnumerable<Vector3> points)
    {
        static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        return "[" + string.Join(",", points.Select(point => $"[{Number(point.X)},{Number(point.Y)},{Number(point.Z)}]")) + "]";
    }
}
