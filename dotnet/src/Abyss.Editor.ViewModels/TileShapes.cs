using System.Numerics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the Tile Palette and the Sprite Editor show and make of a slice's shape: the loops round
/// what a tile of it fills, traced from the image's picture as the engine traces it, and a Drawn
/// shape to start from.
/// </summary>
public static class TileShapes
{
    /// <summary>
    /// The loops round what a tile of <paramref name="slice"/> fills of its cell, each its corners
    /// in the slice's pixels from its top left corner down: its rectangle for Full, what
    /// <paramref name="traced"/> gives for its smoothing for Traced, and its shapes for Drawn.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Loops(SpriteSlice slice, Func<float, IReadOnlyList<IReadOnlyList<Vector2>>> traced)
    {
        ArgumentNullException.ThrowIfNull(traced);
        return slice.Shape.Kind switch
        {
            TileShapeKind.Traced => traced(slice.Shape.Smoothing),
            TileShapeKind.Drawn => slice.Shape.Shapes,
            _ => [Whole(slice)],
        };
    }

    /// <summary>
    /// What of <paramref name="slice"/> shows in <paramref name="picture"/>, outlined as a Traced tile
    /// of it is met, straightened by <paramref name="smoothing"/>; none where there is no picture or
    /// it cannot be traced.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Traced(SourcePicture? picture, SpriteSlice slice, float smoothing)
    {
        if (picture is null)
        {
            return [];
        }

        try
        {
            return SpriteSheet.Trace(picture, slice, smoothing);
        }
        catch (AbyssException)
        {
            return [];
        }
    }

    /// <summary>
    /// A Drawn shape of what <paramref name="traced"/> outlines of <paramref name="slice"/>: each loop
    /// round what shows, its holes left out, or the whole slice where nothing shows.
    /// </summary>
    public static TileShape DrawnFrom(IReadOnlyList<IReadOnlyList<Vector2>> traced, SpriteSlice slice)
    {
        ArgumentNullException.ThrowIfNull(traced);
        IReadOnlyList<Vector2>[] round = [.. traced.Where(loop => loop.Count >= 3 && Area(loop) < 0f)];
        return round.Length > 0 ? TileShape.Drawn(round) : TileShape.Drawn([Whole(slice)]);
    }

    /// <summary>
    /// A Drawn box round what <paramref name="traced"/> outlines of <paramref name="slice"/>, or the
    /// whole slice where nothing shows.
    /// </summary>
    public static TileShape Box(IReadOnlyList<IReadOnlyList<Vector2>> traced, SpriteSlice slice)
    {
        ArgumentNullException.ThrowIfNull(traced);
        Vector2[] corners = [.. traced.SelectMany(loop => loop)];
        if (corners.Length == 0)
        {
            return TileShape.Drawn([Whole(slice)]);
        }

        Vector2 low = corners.Aggregate(Vector2.Min);
        Vector2 high = corners.Aggregate(Vector2.Max);
        return TileShape.Drawn([[low, new Vector2(high.X, low.Y), high, new Vector2(low.X, high.Y)]]);
    }

    /// <summary>The corners of a slice's whole rectangle, from its top left corner.</summary>
    public static IReadOnlyList<Vector2> Whole(SpriteSlice slice) =>
        [Vector2.Zero, new Vector2(slice.Width, 0f), new Vector2(slice.Width, slice.Height), new Vector2(0f, slice.Height)];

    /// <summary>
    /// A loop's area, its corners from a top left corner down: below zero where it goes round
    /// anticlockwise as it is seen.
    /// </summary>
    public static float Area(IReadOnlyList<Vector2> loop)
    {
        ArgumentNullException.ThrowIfNull(loop);
        float twice = 0f;
        for (int at = 0; at < loop.Count; at++)
        {
            Vector2 a = loop[at];
            Vector2 b = loop[(at + 1) % loop.Count];
            twice += (a.X * b.Y) - (b.X * a.Y);
        }

        return twice / 2f;
    }
}
