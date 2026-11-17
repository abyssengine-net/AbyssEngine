using System.Numerics;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// A polygon cut into the convex pieces of eight corners at most Box2D's polygons are: a convex one as
/// it is, or fanned past eight; a concave one cut so its hollows are left out, with fewer pieces than
/// triangles; wound either way, cleaned of repeated and straight points; a self-crossing one its hull.
/// </summary>
public sealed class ConvexPiecesTests
{
    private static readonly Vector2[] Square = [new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f)];

    [Fact]
    public void AConvexPolygonIsOnePieceAsItIs()
    {
        Assert.Equal(Square, Assert.Single(ConvexPieces.Of(Square)));
        Vector2[] clockwise = [.. Square.Reverse()];
        Vector2[] turned = Assert.Single(ConvexPieces.Of(clockwise));
        Assert.True(Area(turned) > 0f, "wound anticlockwise");
        Assert.Equal(1f, Area(turned), 5);
    }

    [Fact]
    public void ConcavePolygonsAreCutIntoConvexPiecesTheirHollowsLeftOut()
    {
        Vector2[] ell = [new(0f, 0f), new(2f, 0f), new(2f, 1f), new(1f, 1f), new(1f, 2f), new(0f, 2f)];
        IReadOnlyList<Vector2[]> ellPieces = Cut(ell, area: 3f, inside: [new(0.5f, 1.5f), new(1.5f, 0.5f)], hollow: [new(1.5f, 1.5f)]);
        Assert.Equal(2, ellPieces.Count);

        Vector2[] cross =
        [
            new(1f, 0f), new(2f, 0f), new(2f, 1f), new(3f, 1f), new(3f, 2f), new(2f, 2f),
            new(2f, 3f), new(1f, 3f), new(1f, 2f), new(0f, 2f), new(0f, 1f), new(1f, 1f),
        ];
        IReadOnlyList<Vector2[]> crossPieces = Cut(cross, area: 5f, inside: [new(1.5f, 1.5f), new(0.5f, 1.5f), new(1.5f, 2.5f)], hollow: [new(0.5f, 0.5f), new(2.5f, 2.5f)]);
        Assert.InRange(crossPieces.Count, 3, 5);

        // Ground with a notch in its top: the notch's floor a meter under the hull's top.
        Vector2[] notched = [new(-3f, 0f), new(3f, 0f), new(3f, 2f), new(1f, 2f), new(1f, 1f), new(-1f, 1f), new(-1f, 2f), new(-3f, 2f)];
        Cut(notched, area: 10f, inside: [new(0f, 0.5f), new(-2f, 1.5f), new(2f, 1.5f)], hollow: [new(0f, 1.5f)]);

        // The same, clockwise.
        Cut([.. notched.Reverse()], area: 10f, inside: [new(0f, 0.5f)], hollow: [new(0f, 1.5f)]);
    }

    [Fact]
    public void AConvexPolygonOfMoreThanEightCornersIsFannedIntoPiecesOfEight()
    {
        Vector2[] round = [.. Enumerable.Range(0, 12).Select(at => new Vector2(MathF.Cos(at * MathF.Tau / 12f), MathF.Sin(at * MathF.Tau / 12f)))];
        IReadOnlyList<Vector2[]> pieces = Cut(round, area: Area(round), inside: [Vector2.Zero, new(0.8f, 0f), new(-0.8f, 0f)], hollow: [new(1f, 1f)]);
        Assert.Equal(2, pieces.Count);
    }

    [Fact]
    public void RepeatedAndStraightPointsAreNoCorners()
    {
        Vector2[] messy = [new(0f, 0f), new(0.5f, 0f), new(1f, 0f), new(1.00001f, 0.00001f), new(1f, 1f), new(0f, 1f), new(0f, 0.00001f)];
        Assert.Equal(Square, Assert.Single(ConvexPieces.Of(messy)));
    }

    [Fact]
    public void APolygonCrossingItselfIsItsHullAndTooFewPointsAreNothing()
    {
        Vector2[] bow = [new(0f, 0f), new(2f, 2f), new(2f, 0f), new(0f, 2f)];
        Vector2[] hull = Assert.Single(ConvexPieces.Of(bow));
        Assert.Equal(4f, Area(hull), 5);
        Assert.Equal(4, hull.Length);

        // A star turns left at every point but goes round twice: it crosses itself, and is its hull.
        Vector2[] star = [.. Enumerable.Range(0, 5).Select(at => new Vector2(MathF.Cos((at * 144f + 90f) * MathF.PI / 180f), MathF.Sin((at * 144f + 90f) * MathF.PI / 180f)))];
        Vector2[] pentagon = Assert.Single(ConvexPieces.Of(star));
        Assert.Equal(2.5f * MathF.Sin(72f * MathF.PI / 180f), Area(pentagon), 4);

        Assert.Empty(ConvexPieces.Of([new(0f, 0f), new(1f, 0f)]));
        Assert.Empty(ConvexPieces.Of([new(0f, 0f), new(1f, 0f), new(2f, 0f)]));
        Assert.Empty(ConvexPieces.Of([]));
    }

    /// <summary>
    /// <paramref name="outline"/> cut: every piece convex, anticlockwise and eight corners at most,
    /// their areas the outline's, each of <paramref name="inside"/> in one or on its side and each of
    /// <paramref name="hollow"/> in none.
    /// </summary>
    private static IReadOnlyList<Vector2[]> Cut(Vector2[] outline, float area, Vector2[] inside, Vector2[] hollow)
    {
        List<Vector2[]> pieces = ConvexPieces.Of(outline);
        Assert.NotEmpty(pieces);
        foreach (Vector2[] piece in pieces)
        {
            Assert.InRange(piece.Length, 3, ConvexPieces.Most);
            for (int at = 0; at < piece.Length; at++)
            {
                Vector2 a = piece[at];
                Vector2 b = piece[(at + 1) % piece.Length];
                Vector2 c = piece[(at + 2) % piece.Length];
                Assert.True(Cross(b - a, c - b) > 0f, $"a piece turns left at every corner: {string.Join(" ", piece)}");
            }
        }

        Assert.Equal(area, pieces.Sum(Area), 4);
        Assert.All(inside, point => Assert.Contains(pieces, piece => Within(point, piece)));
        Assert.All(hollow, point => Assert.DoesNotContain(pieces, piece => Within(point, piece)));
        return pieces;
    }

    private static float Area(Vector2[] polygon)
    {
        float twice = 0f;
        for (int at = 0; at < polygon.Length; at++)
        {
            twice += Cross(polygon[at], polygon[(at + 1) % polygon.Length]);
        }

        return twice / 2f;
    }

    private static bool Within(Vector2 point, Vector2[] convex)
    {
        for (int at = 0; at < convex.Length; at++)
        {
            if (Cross(convex[(at + 1) % convex.Length] - convex[at], point - convex[at]) < 0f)
            {
                return false;
            }
        }

        return true;
    }

    private static float Cross(Vector2 one, Vector2 other) => (one.X * other.Y) - (one.Y * other.X);
}
