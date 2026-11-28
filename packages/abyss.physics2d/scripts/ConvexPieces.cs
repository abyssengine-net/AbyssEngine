using System.Numerics;

namespace Abyss.Physics2D;

/// <summary>
/// A polygon cut into the pieces Box2D's polygons are: convex, eight corners at most each, which
/// together cover what the polygon's outline does, its hollows left out.
/// </summary>
/// <remarks>
/// <para>
/// <b>Cleaned first</b>: points nearer than a tenth of a millimeter are one, and a point on a line
/// between its neighbors is no corner. Wound clockwise, it is turned round.
/// </para>
/// <para>
/// <b>Convex</b>, it is one piece, or fanned from its first corner into pieces of eight. <b>Concave</b>,
/// it is cut into triangles by clipping its ears, and each two triangles or pieces that share a side
/// are made one while that stays convex and eight corners at most (Hertel and Mehlhorn's way).
/// <b>Crossing itself</b>, it has no inside to cut, and is its points' hull, fanned as a convex one is.
/// </para>
/// </remarks>
internal static class ConvexPieces
{
    /// <summary>The most corners a Box2D polygon has: <c>B2_MAX_POLYGON_VERTICES</c>.</summary>
    internal const int Most = 8;

    /// <summary>How near two points are to be one, in meters.</summary>
    private const float Near = 1e-4f;

    /// <summary>How small a turn is to be none, as a cross product of the two sides' directions.</summary>
    private const float Straight = 1e-6f;

    /// <summary>The convex pieces of the polygon through <paramref name="points"/>, each wound anticlockwise; none for fewer than three corners.</summary>
    internal static List<Vector2[]> Of(ReadOnlySpan<Vector2> points)
    {
        List<Vector2> outline = Cleaned(points);
        if (outline.Count < 3)
        {
            return [];
        }

        if (Area(outline) < 0f)
        {
            outline.Reverse();
        }

        if (Convex(outline))
        {
            return Fanned(outline);
        }

        return Simple(outline) && Triangles(outline) is { } triangles
            ? Merged(outline, triangles)
            : Fanned(Hull(outline));
    }

    /// <summary>Points nearer than <see cref="Near"/> to the one before made one, and those on a line between their neighbors taken out.</summary>
    private static List<Vector2> Cleaned(ReadOnlySpan<Vector2> points)
    {
        var kept = new List<Vector2>(points.Length);
        foreach (Vector2 point in points)
        {
            if (kept.Count == 0 || Vector2.Distance(kept[^1], point) > Near)
            {
                kept.Add(point);
            }
        }

        while (kept.Count > 1 && Vector2.Distance(kept[0], kept[^1]) <= Near)
        {
            kept.RemoveAt(kept.Count - 1);
        }

        for (bool removed = true; removed && kept.Count >= 3;)
        {
            removed = false;
            for (int at = 0; at < kept.Count && kept.Count >= 3; at++)
            {
                Vector2 before = kept[(at + kept.Count - 1) % kept.Count];
                Vector2 after = kept[(at + 1) % kept.Count];
                if (MathF.Abs(Turn(before, kept[at], after)) <= Straight * Vector2.Distance(before, kept[at]) * Vector2.Distance(kept[at], after))
                {
                    kept.RemoveAt(at);
                    removed = true;
                    at--;
                }
            }
        }

        return kept;
    }

    /// <summary>Twice its area, positive wound anticlockwise.</summary>
    private static float Area(IReadOnlyList<Vector2> outline)
    {
        float twice = 0f;
        for (int at = 0; at < outline.Count; at++)
        {
            Vector2 from = outline[at];
            Vector2 to = outline[(at + 1) % outline.Count];
            twice += (from.X * to.Y) - (to.X * from.Y);
        }

        return twice;
    }

    /// <summary>How <paramref name="b"/> turns from <paramref name="a"/> to <paramref name="c"/>: positive to the left.</summary>
    private static float Turn(Vector2 a, Vector2 b, Vector2 c) => Cross(b - a, c - b);

    private static float Cross(Vector2 one, Vector2 other) => (one.X * other.Y) - (one.Y * other.X);

    /// <summary>Whether it turns left at every corner and once round, so no corner points in and it does not wind round twice.</summary>
    private static bool Convex(IReadOnlyList<Vector2> outline)
    {
        float turned = 0f;
        for (int at = 0; at < outline.Count; at++)
        {
            Vector2 a = outline[(at + outline.Count - 1) % outline.Count];
            Vector2 b = outline[at];
            Vector2 c = outline[(at + 1) % outline.Count];
            if (Turn(a, b, c) <= 0f)
            {
                return false;
            }

            turned += MathF.Atan2(Cross(b - a, c - b), Vector2.Dot(b - a, c - b));
        }

        return MathF.Abs(turned - MathF.Tau) < 0.01f;
    }

    /// <summary>Whether no two of its sides cross, but those that meet at a corner.</summary>
    private static bool Simple(IReadOnlyList<Vector2> outline)
    {
        int count = outline.Count;
        for (int one = 0; one < count; one++)
        {
            for (int other = one + 1; other < count; other++)
            {
                if (other == one + 1 || (one == 0 && other == count - 1))
                {
                    continue;
                }

                if (Crossing(outline[one], outline[(one + 1) % count], outline[other], outline[(other + 1) % count]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Whether the line from <paramref name="a"/> to <paramref name="b"/> meets the one from <paramref name="c"/> to <paramref name="d"/>.</summary>
    private static bool Crossing(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        float abc = Turn(a, b, c);
        float abd = Turn(a, b, d);
        float cda = Turn(c, d, a);
        float cdb = Turn(c, d, b);
        return ((abc > 0f) != (abd > 0f) || abc == 0f || abd == 0f) && ((cda > 0f) != (cdb > 0f) || cda == 0f || cdb == 0f)
            && MathF.Min(a.X, b.X) <= MathF.Max(c.X, d.X) && MathF.Min(c.X, d.X) <= MathF.Max(a.X, b.X)
            && MathF.Min(a.Y, b.Y) <= MathF.Max(c.Y, d.Y) && MathF.Min(c.Y, d.Y) <= MathF.Max(a.Y, b.Y);
    }

    /// <summary>
    /// The triangles an anticlockwise outline that does not cross itself is cut into by clipping its
    /// ears - a corner turning left with no other corner in or on the triangle it makes with its
    /// neighbors - each by its corners' places in the outline; null where no ear is left to clip.
    /// </summary>
    private static List<int[]>? Triangles(IReadOnlyList<Vector2> outline)
    {
        var left = Enumerable.Range(0, outline.Count).ToList();
        var triangles = new List<int[]>(outline.Count - 2);
        while (left.Count > 3)
        {
            int ear = -1;
            for (int at = 0; at < left.Count && ear < 0; at++)
            {
                int a = left[(at + left.Count - 1) % left.Count];
                int b = left[at];
                int c = left[(at + 1) % left.Count];
                if (Turn(outline[a], outline[b], outline[c]) <= 0f)
                {
                    continue;
                }

                bool empty = true;
                foreach (int other in left)
                {
                    if (other != a && other != b && other != c && Within(outline[other], outline[a], outline[b], outline[c]))
                    {
                        empty = false;
                        break;
                    }
                }

                if (empty)
                {
                    ear = at;
                    triangles.Add([a, b, c]);
                }
            }

            if (ear < 0)
            {
                return null;
            }

            left.RemoveAt(ear);
        }

        triangles.Add([left[0], left[1], left[2]]);
        return triangles;
    }

    /// <summary>Whether <paramref name="point"/> is in the anticlockwise triangle, or on its sides.</summary>
    private static bool Within(Vector2 point, Vector2 a, Vector2 b, Vector2 c) =>
        Turn(a, b, point) >= 0f && Turn(b, c, point) >= 0f && Turn(c, a, point) >= 0f;

    /// <summary>
    /// Each two pieces that share a side made one, while the one they make is convex and has eight
    /// corners at most, until no two are left that can be; each piece by its corners' places.
    /// </summary>
    /// <remarks>
    /// A point of the outline that two pieces made one leave on a straight side is kept in the piece,
    /// so a piece beside it still shares the side's halves with it, but is no corner: it is not
    /// counted, and is left out of the piece given to Box2D.
    /// </remarks>
    private static List<Vector2[]> Merged(IReadOnlyList<Vector2> outline, List<int[]> triangles)
    {
        List<int[]> pieces = triangles;
        for (bool merged = true; merged;)
        {
            merged = false;
            for (int one = 0; one < pieces.Count && !merged; one++)
            {
                for (int other = one + 1; other < pieces.Count && !merged; other++)
                {
                    if (Joined(pieces[one], pieces[other]) is { } joined && Bent(Corners(outline, joined)) is { Count: <= Most } bent && Convex(bent))
                    {
                        pieces[one] = joined;
                        pieces.RemoveAt(other);
                        merged = true;
                    }
                }
            }
        }

        return [.. pieces.Select(piece => Bent(Corners(outline, piece)).ToArray())];
    }

    /// <summary>The corners of a piece that turn, those on a straight side left out.</summary>
    private static List<Vector2> Bent(Vector2[] piece)
    {
        var bent = new List<Vector2>(piece.Length);
        for (int at = 0; at < piece.Length; at++)
        {
            Vector2 before = piece[(at + piece.Length - 1) % piece.Length];
            Vector2 after = piece[(at + 1) % piece.Length];
            if (MathF.Abs(Turn(before, piece[at], after)) > Straight * Vector2.Distance(before, piece[at]) * Vector2.Distance(piece[at], after))
            {
                bent.Add(piece[at]);
            }
        }

        return bent;
    }

    /// <summary>
    /// Two anticlockwise pieces that share a side, as one, anticlockwise: from the shared side's far
    /// end round the first to its near end, then round the second; null where they share none.
    /// </summary>
    private static int[]? Joined(int[] one, int[] other)
    {
        for (int at = 0; at < one.Length; at++)
        {
            int from = one[at];
            int to = one[(at + 1) % one.Length];
            int back = Array.IndexOf(other, to);
            if (back < 0 || other[(back + 1) % other.Length] != from)
            {
                continue;
            }

            var joined = new List<int>(one.Length + other.Length - 2);
            for (int step = 0; step < one.Length; step++)
            {
                joined.Add(one[(at + 1 + step) % one.Length]);
            }

            for (int step = 2; step < other.Length; step++)
            {
                joined.Add(other[(back + step) % other.Length]);
            }

            return [.. joined];
        }

        return null;
    }

    private static Vector2[] Corners(IReadOnlyList<Vector2> outline, int[] piece) => [.. piece.Select(at => outline[at])];

    /// <summary>A convex outline as one piece, or fanned from its first corner into pieces of eight corners at most.</summary>
    private static List<Vector2[]> Fanned(IReadOnlyList<Vector2> convex)
    {
        if (convex.Count <= Most)
        {
            return [[.. convex]];
        }

        var pieces = new List<Vector2[]>();
        for (int from = 1; from < convex.Count - 1; from += Most - 2)
        {
            int to = Math.Min(from + Most - 2, convex.Count - 1);
            pieces.Add([convex[0], .. Enumerable.Range(from, to - from + 1).Select(at => convex[at])]);
        }

        return pieces;
    }

    /// <summary>The convex hull of the points, anticlockwise, no corner on a line between two others (Andrew's monotone chain).</summary>
    private static List<Vector2> Hull(IReadOnlyList<Vector2> points)
    {
        Vector2[] sorted = [.. points.OrderBy(point => point.X).ThenBy(point => point.Y)];
        var hull = new List<Vector2>(sorted.Length + 1);
        foreach (IEnumerable<Vector2> half in new[] { sorted, sorted.Reverse() })
        {
            int start = hull.Count;
            foreach (Vector2 point in half)
            {
                while (hull.Count >= start + 2 && Turn(hull[^2], hull[^1], point) <= 0f)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(point);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        return hull;
    }
}
