using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <remarks>
/// <para>
/// A Spline's knots, edited in the Scene view by the engine itself, as a Line's points are, with the
/// button <c>Edit Spline</c>: what is edited is its <c>knots</c> choice, the list as JSON, whose UTF-8 is
/// the editor's bytes and which an undo writes back as the choice.
/// </para>
/// <para>
/// In a 2D Scene view its knots are dots on its entity's XY plane, dragged, added on its curve and
/// deleted with Ctrl, as a 2D collider's are; in 3D they are picked one at a time, the picked one moved
/// by the Move tool's handle, added on its curve and deleted with Ctrl. Its Mirrored and Broken knots'
/// handles are dots or points the same way, after its knots, which Ctrl never deletes; dragging a
/// Mirrored knot's handle turns and stretches its other one too. A knot added on its curve is Auto,
/// where the curve was. There are always at least two.
/// </para>
/// </remarks>
public sealed partial class World
{
    /// <summary>Where a Spline keeps its knots among its choices.</summary>
    public const string SplineKnots = "knots";

    /// <summary>How many straight pieces the Scene view picks each span of a spline's curve by.</summary>
    public const int SplineSteps = 16;

    /// <summary>What a Spline's dots are drawn in: the light blue the Scene view draws its curve in.</summary>
    private static readonly Color SplineDots = new(0.39f, 0.71f, 1f, 0.95f);

    /// <summary>The engine's Spline, once it has been looked for.</summary>
    private ComponentId? _spline;

    /// <summary>Whether the engine's Spline has been looked for.</summary>
    private bool _splineSought;

    /// <summary>The engine's Spline: none in a world with no Splines.</summary>
    private ComponentId? Spline()
    {
        if (!_splineSought)
        {
            _spline = ComponentByName("Spline");
            _splineSought = true;
        }

        return _spline;
    }

    /// <summary>What edits a Spline's knots in the Scene view; none in a world with no Splines.</summary>
    private SceneEditable? SplineEditable() =>
        Spline() is { } spline ? new SceneEditable(spline, "Edit Spline") { Choice = SplineKnots } : null;

    /// <summary>Whether <paramref name="component"/> is the engine's Spline.</summary>
    private bool IsSpline(ComponentId component) => Spline() == component;

    /// <summary>The Spline on <paramref name="entity"/>'s knots as the editor edits them: their JSON's UTF-8; null where it carries none.</summary>
    private byte[]? SplineEditBytes(ulong entity, ComponentId component) =>
        ComponentsOf(entity).Contains(component) && ChoicesIn(entity, component).TryGetValue(SplineKnots, out string? knots)
            ? Encoding.UTF8.GetBytes(knots)
            : null;

    /// <summary>Whether the Spline on <paramref name="entity"/> goes on from its last knot to its first.</summary>
    private bool SplineClosed(ulong entity, ComponentId component)
    {
        if (LayoutOf(component) is not { } layout)
        {
            return false;
        }

        foreach (ComponentField field in layout.Fields)
        {
            if (field.Name == "closed" && field.Kind == FieldKind.Bool)
            {
                var held = new byte[layout.Size];
                ReadComponent(entity, component, held);
                return held[field.Offset] != 0;
            }
        }

        return false;
    }

    /// <summary>Says the handles of the Spline on <paramref name="entity"/>, its knots as <paramref name="bytes"/> hold them: false where they hold none.</summary>
    private bool SplineHandles(ulong entity, ComponentId component, ReadOnlySpan<byte> bytes, SceneEditHandles handles)
    {
        if (SplineKnotsOf(bytes) is not { Count: > 0 } knots)
        {
            return false;
        }

        bool closed = SplineClosed(entity, component);
        Vector3[] shape = SplineShape(knots, closed, SplineSteps);
        List<Vector3> tips = [.. SplineTips(knots, closed).Select(tip => tip.At)];
        handles.Color = SplineDots;
        handles.Deletable = knots.Count > 2;
        if (handles.TwoD)
        {
            foreach (SplineKnot knot in knots)
            {
                handles.Dot(new Vector2(knot.Position.X, knot.Position.Y));
            }

            foreach (Vector3 tip in tips)
            {
                handles.Dot(new Vector2(tip.X, tip.Y), deletable: false);
            }

            for (int piece = 0; piece + 1 < shape.Length; piece++)
            {
                handles.Line(new Vector2(shape[piece].X, shape[piece].Y), new Vector2(shape[piece + 1].X, shape[piece + 1].Y));
            }

            return true;
        }

        handles.PickOne = true;
        foreach (SplineKnot knot in knots)
        {
            handles.Point(knot.Position);
        }

        foreach (Vector3 tip in tips)
        {
            handles.Point(tip, deletable: false);
        }

        for (int piece = 0; piece + 1 < shape.Length; piece++)
        {
            handles.Span(shape[piece], shape[piece + 1]);
        }

        return true;
    }

    /// <summary>
    /// A Spline's knots as <paramref name="from"/> holds them, changed by <paramref name="edit"/>: a knot
    /// or a handle's end dragged on its plane, keeping its Z, or moved; an Auto knot added on its curve,
    /// where the curve was; a knot deleted, where two would be left. Null for an edit of none of them.
    /// </summary>
    private byte[]? SplineEdited(ulong entity, ComponentId component, ReadOnlySpan<byte> from, SceneEdit edit)
    {
        if (SplineKnotsOf(from) is not { Count: > 0 } knots)
        {
            return null;
        }

        bool closed = SplineClosed(entity, component);
        int count = knots.Count;
        int pieces = Math.Max(0, SplineShape(knots, closed, SplineSteps).Length - 1);
        switch (edit.Kind)
        {
            case SceneEditKind.Moved or SceneEditKind.PointMoved when edit.Index >= 0 && edit.Index < count:
                Vector3 was = knots[edit.Index].Position;
                Vector3 to = edit.Kind == SceneEditKind.Moved ? new Vector3(edit.At, was.Z) : edit.Point;
                knots[edit.Index] = knots[edit.Index] with { Position = to };
                break;
            case SceneEditKind.Moved or SceneEditKind.PointMoved when edit.Index >= count:
                List<(int Knot, bool Out, Vector3 At)> tips = SplineTips(knots, closed);
                if (edit.Index - count >= tips.Count)
                {
                    return null;
                }

                (int knot, bool side, Vector3 end) = tips[edit.Index - count];
                Vector3 tip = edit.Kind == SceneEditKind.Moved ? new Vector3(edit.At, end.Z) : edit.Point;
                knots[knot] = Handled(knots[knot], side, tip - knots[knot].Position);
                break;
            case SceneEditKind.Added when edit.Index >= 0 && edit.Index < pieces:
                Vector3[] shape = SplineShape(knots, closed, SplineSteps);
                (Vector3 start, Vector3 finish) = (shape[edit.Index], shape[edit.Index + 1]);
                Vector2 across = new Vector2(finish.X, finish.Y) - new Vector2(start.X, start.Y);
                float share = across.LengthSquared() > 0f
                    ? Math.Clamp(Vector2.Dot(edit.At - new Vector2(start.X, start.Y), across) / across.LengthSquared(), 0f, 1f)
                    : 0f;
                knots.Insert((edit.Index / SplineSteps) + 1, new SplineKnot(new Vector3(edit.At, start.Z + ((finish.Z - start.Z) * share))));
                break;
            case SceneEditKind.PointAdded when edit.Index >= 0 && edit.Index < pieces:
                knots.Insert((edit.Index / SplineSteps) + 1, new SplineKnot(edit.Point));
                break;
            case SceneEditKind.Deleted or SceneEditKind.PointDeleted when edit.Index >= 0 && edit.Index < count && count > 2:
                knots.RemoveAt(edit.Index);
                break;
            default:
                return null;
        }

        return knots.All(Finite) ? Encoding.UTF8.GetBytes(SplineKnotsWritten(knots)) : null;
    }

    /// <summary>
    /// <paramref name="knot"/> with its handle on <paramref name="side"/> - its Out one where it is true -
    /// made <paramref name="handle"/>: a Mirrored knot's other one turned and stretched to match.
    /// </summary>
    private static SplineKnot Handled(SplineKnot knot, bool side, Vector3 handle) => knot.Mode switch
    {
        KnotMode.Mirrored => knot with { HandleOut = side ? handle : -handle, HandleIn = side ? -handle : handle },
        _ when side => knot with { HandleOut = handle },
        _ => knot with { HandleIn = handle },
    };

    /// <summary>
    /// Where the end of each handle of <paramref name="knots"/> that has one is, in their space: a
    /// Mirrored or Broken knot's In then Out, by knot and side, leaving out one as long as nothing,
    /// which would cover its knot.
    /// </summary>
    private static List<(int Knot, bool Out, Vector3 At)> SplineTips(IReadOnlyList<SplineKnot> knots, bool closed)
    {
        var tips = new List<(int Knot, bool Out, Vector3 At)>();
        (Vector3 In, Vector3 Out)[] handles = SplineHandles(knots, closed);
        for (int knot = 0; knot < knots.Count; knot++)
        {
            if (knots[knot].Mode is not (KnotMode.Mirrored or KnotMode.Broken))
            {
                continue;
            }

            if (handles[knot].In.LengthSquared() > 1e-12f)
            {
                tips.Add((knot, false, knots[knot].Position + handles[knot].In));
            }

            if (handles[knot].Out.LengthSquared() > 1e-12f)
            {
                tips.Add((knot, true, knots[knot].Position + handles[knot].Out));
            }
        }

        return tips;
    }

    /// <summary>Whether every number of <paramref name="knot"/> is one.</summary>
    private static bool Finite(SplineKnot knot) =>
        float.IsFinite(knot.Position.X + knot.Position.Y + knot.Position.Z)
        && float.IsFinite(knot.HandleIn.X + knot.HandleIn.Y + knot.HandleIn.Z)
        && float.IsFinite(knot.HandleOut.X + knot.HandleOut.Y + knot.HandleOut.Z);

    /// <summary>
    /// The handles each of <paramref name="knots"/> is curved by, In and Out, as offsets from it, its mode
    /// applied, for a spline <paramref name="closed"/> or not: what its curve is drawn with, and what a
    /// knot changed to Mirrored or Broken starts from so its curve stays as it was.
    /// </summary>
    internal static unsafe (Vector3 In, Vector3 Out)[] SplineHandles(IReadOnlyList<SplineKnot> knots, bool closed)
    {
        ArgumentNullException.ThrowIfNull(knots);
        SplineKnot[] given = [.. knots];
        var handles = new (Vector3 In, Vector3 Out)[given.Length];
        var written = new Vector3[given.Length * 2];
        fixed (SplineKnot* first = given)
        fixed (Vector3* output = written)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_splines_handles(first, (uint)given.Length, closed ? 1u : 0u, output));
        }

        for (int knot = 0; knot < given.Length; knot++)
        {
            handles[knot] = (written[knot * 2], written[(knot * 2) + 1]);
        }

        return handles;
    }

    /// <summary>
    /// The points of the curve <paramref name="knots"/> make, <paramref name="steps"/> to each span, from
    /// the first knot to the last - or round to the first again, <paramref name="closed"/> - in their
    /// space: what the Scene view picks a spline's curve by.
    /// </summary>
    internal static unsafe Vector3[] SplineShape(IReadOnlyList<SplineKnot> knots, bool closed, int steps)
    {
        ArgumentNullException.ThrowIfNull(knots);
        SplineKnot[] given = [.. knots];
        uint count;
        fixed (SplineKnot* first = given)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_splines_shape(first, (uint)given.Length, closed ? 1u : 0u, (uint)Math.Max(1, steps), null, 0, &count));
            var points = new Vector3[count];
            fixed (Vector3* output = points)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_splines_shape(first, (uint)given.Length, closed ? 1u : 0u, (uint)Math.Max(1, steps), output, count, &count));
            }

            return points;
        }
    }

    /// <summary>A Spline's knots as their JSON's UTF-8 says them, as the engine writes its <c>knots</c> choice; null for anything else.</summary>
    public static List<SplineKnot>? SplineKnotsOf(ReadOnlySpan<byte> json)
    {
        static Vector3? Point(JsonElement knot, string name)
        {
            if (!knot.TryGetProperty(name, out JsonElement point))
            {
                return Vector3.Zero;
            }

            return point.ValueKind == JsonValueKind.Array && point.GetArrayLength() == 3
                ? new Vector3(point[0].GetSingle(), point[1].GetSingle(), point[2].GetSingle())
                : null;
        }

        try
        {
            var reader = new Utf8JsonReader(json);
            using JsonDocument read = JsonDocument.ParseValue(ref reader);
            if (read.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var knots = new List<SplineKnot>();
            foreach (JsonElement knot in read.RootElement.EnumerateArray())
            {
                KnotMode mode = KnotMode.Auto;
                if (knot.ValueKind != JsonValueKind.Object
                    || (knot.TryGetProperty("mode", out JsonElement named) && !Enum.TryParse(named.GetString(), ignoreCase: false, out mode))
                    || Point(knot, "position") is not { } position
                    || Point(knot, "handle_in") is not { } handleIn
                    || Point(knot, "handle_out") is not { } handleOut
                    || !Enum.IsDefined(mode))
                {
                    return null;
                }

                knots.Add(new SplineKnot(position, mode, handleIn, handleOut));
            }

            return knots;
        }
        catch (Exception unread) when (unread is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A Spline's knots written as the engine reads its <c>knots</c> choice.</summary>
    public static string SplineKnotsWritten(IEnumerable<SplineKnot> knots)
    {
        ArgumentNullException.ThrowIfNull(knots);
        static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        static string Point(Vector3 point) => $"[{Number(point.X)},{Number(point.Y)},{Number(point.Z)}]";
        return "[" + string.Join(",", knots.Select(knot =>
            $"{{\"position\":{Point(knot.Position)},\"mode\":\"{knot.Mode}\",\"handle_in\":{Point(knot.HandleIn)},\"handle_out\":{Point(knot.HandleOut)}}}")) + "]";
    }
}
