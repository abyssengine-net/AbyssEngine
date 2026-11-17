using System.Numerics;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// How far a point on the screen is from a line, a run of lines or a shape there, in pixels: what a
/// handle is held by. A cone or a cube is measured as the shape round its corners on the screen.
/// </summary>
public static class ScreenShapes
{
    /// <summary>How far <paramref name="point"/> is from the line from <paramref name="from"/> to <paramref name="to"/>, its ends included.</summary>
    public static float ToSegment(Vector2 point, Vector2 from, Vector2 to)
    {
        Vector2 along = to - from;
        float length = along.LengthSquared();
        if (length <= 0f)
        {
            return Vector2.Distance(point, from);
        }

        float t = Math.Clamp(Vector2.Dot(point - from, along) / length, 0f, 1f);
        return Vector2.Distance(point, from + (along * t));
    }

    /// <summary>How far <paramref name="point"/> is from a run of lines through <paramref name="points"/>; infinitely far from none.</summary>
    public static float ToRun(Vector2 point, IReadOnlyList<Vector2> points)
    {
        if (points.Count == 1)
        {
            return Vector2.Distance(point, points[0]);
        }

        float nearest = float.PositiveInfinity;
        for (int i = 1; i < points.Count; i++)
        {
            nearest = MathF.Min(nearest, ToSegment(point, points[i - 1], points[i]));
        }

        return nearest;
    }

    /// <summary>
    /// How far <paramref name="point"/> is from the shape round <paramref name="corners"/>: none
    /// inside it, and how far from its edge outside it.
    /// </summary>
    public static float ToShape(Vector2 point, IReadOnlyList<Vector2> corners)
    {
        IReadOnlyList<Vector2> hull = Hull(corners);
        if (hull.Count == 0)
        {
            return float.PositiveInfinity;
        }

        if (hull.Count >= 3 && Inside(point, hull))
        {
            return 0f;
        }

        var closed = new List<Vector2>(hull) { hull[0] };
        return ToRun(point, closed);
    }

    /// <summary>The corners of the smallest shape with no dent round <paramref name="points"/>, in order round it.</summary>
    /// <remarks>Andrew's monotone chain, which needs nothing but sorting.</remarks>
    public static IReadOnlyList<Vector2> Hull(IReadOnlyList<Vector2> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3)
        {
            return sorted;
        }

        List<Vector2> lower = Chain(sorted);
        sorted.Reverse();
        List<Vector2> upper = Chain(sorted);

        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        return [.. lower, .. upper];
    }

    /// <summary>One side of the hull: the points in order, each kept only while it turns the same way as the last.</summary>
    private static List<Vector2> Chain(List<Vector2> sorted)
    {
        var chain = new List<Vector2>();
        foreach (Vector2 p in sorted)
        {
            while (chain.Count >= 2 && Turn(chain[^2], chain[^1], p) <= 0f)
            {
                chain.RemoveAt(chain.Count - 1);
            }

            chain.Add(p);
        }

        return chain;
    }

    /// <summary>Whether <paramref name="point"/> is inside the shape with no dent round <paramref name="hull"/>, its edge included.</summary>
    private static bool Inside(Vector2 point, IReadOnlyList<Vector2> hull)
    {
        bool left = false;
        bool right = false;

        for (int i = 0; i < hull.Count; i++)
        {
            float turn = Turn(hull[i], hull[(i + 1) % hull.Count], point);
            left |= turn > 0f;
            right |= turn < 0f;
        }

        return !(left && right);
    }

    /// <summary>Which way the way from <paramref name="a"/> to <paramref name="b"/> turns to reach <paramref name="c"/>: its sign.</summary>
    private static float Turn(Vector2 a, Vector2 b, Vector2 c) =>
        ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
}
