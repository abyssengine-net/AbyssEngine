using System.Numerics;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The pictures on Node's icon rows (<see cref="IconsRow"/>): filled shapes, as every icon of the
/// editor's is, drawn in a 20 by 16 box for a row - boxes along an arrow, packed to an edge, spread
/// apart - and turned across their diagonal for a column, mirrored for a reversed axis.
/// </summary>
/// <remarks>
/// Drawn rather than read from the icon font, which has arrows and a few alignments but nothing for
/// space-between, stretch or baseline.
/// </remarks>
internal static class NodeIcons
{
    /// <summary>The box a picture is drawn in, before it is fitted to its button.</summary>
    private const float BoxWidth = 20f;
    private const float BoxHeight = 16f;

    /// <summary>One shape of a picture: a rounded box, an edge drawn faint, or a filled triangle.</summary>
    private readonly record struct Part(Vector2 A, Vector2 B, Vector2 C, PartKind Kind, float Alpha = 1f);

    private enum PartKind
    {
        Box,
        Triangle,
    }

    private static Part Box(float x, float y, float width, float height, float alpha = 1f) =>
        new(new Vector2(x, y), new Vector2(x + width, y + height), default, PartKind.Box, alpha);

    /// <summary>The element's edge across the main axis, at <paramref name="x"/>: a faint upright line.</summary>
    private static Part EdgeAcross(float x) => Box(x, 1f, 1f, 14f, 0.55f);

    /// <summary>The element's edge along the main axis, at <paramref name="y"/>: a faint level line.</summary>
    private static Part EdgeAlong(float y) => Box(1f, y, 18f, 1f, 0.55f);

    private static Part Triangle(float ax, float ay, float bx, float by, float cx, float cy) =>
        new(new Vector2(ax, ay), new Vector2(bx, by), new Vector2(cx, cy), PartKind.Triangle);

    /// <summary>Each picture, by its list and its value, as for a row.</summary>
    private static readonly Dictionary<(IconKind Kind, string Variant), Part[]> Pictures = new()
    {
        // Boxes along the main axis, an arrowhead at the end they run to.
        [(IconKind.Direction, "Row")] = [Box(2f, 6f, 3.5f, 4f), Box(7f, 6f, 3.5f, 4f), Box(12f, 6f, 3.5f, 4f), Triangle(16.5f, 4.5f, 19.5f, 8f, 16.5f, 11.5f)],
        [(IconKind.Direction, "RowReverse")] = [Box(4.5f, 6f, 3.5f, 4f), Box(9.5f, 6f, 3.5f, 4f), Box(14.5f, 6f, 3.5f, 4f), Triangle(3.5f, 4.5f, 0.5f, 8f, 3.5f, 11.5f)],

        // One line, or a second under it - over it, reversed - with a faint box where the next goes.
        [(IconKind.Wrap, "NoWrap")] = [Box(1f, 6f, 3.5f, 4f), Box(6f, 6f, 3.5f, 4f), Box(11f, 6f, 3.5f, 4f), Box(16f, 6f, 3.5f, 4f)],
        [(IconKind.Wrap, "Wrap")] = [Box(3f, 2.5f, 4f, 4f), Box(9f, 2.5f, 4f, 4f), Box(3f, 9.5f, 4f, 4f), Box(9f, 9.5f, 4f, 4f, 0.45f), Triangle(15f, 9f, 18f, 11.5f, 15f, 14f)],
        [(IconKind.Wrap, "WrapReverse")] = [Box(3f, 9.5f, 4f, 4f), Box(9f, 9.5f, 4f, 4f), Box(3f, 2.5f, 4f, 4f), Box(9f, 2.5f, 4f, 4f, 0.45f), Triangle(15f, 2f, 18f, 4.5f, 15f, 7f)],

        // Across the cross axis - up and down, for a row - three children of three lengths.
        [(IconKind.Items, "FlexStart")] = [EdgeAlong(1f), Box(3f, 3f, 3.5f, 6f), Box(8.25f, 3f, 3.5f, 9f), Box(13.5f, 3f, 3.5f, 4f)],
        [(IconKind.Items, "Center")] = [EdgeAlong(1f), EdgeAlong(14f), Box(3f, 5f, 3.5f, 6f), Box(8.25f, 3.5f, 3.5f, 9f), Box(13.5f, 6f, 3.5f, 4f)],
        [(IconKind.Items, "FlexEnd")] = [EdgeAlong(14f), Box(3f, 7f, 3.5f, 6f), Box(8.25f, 4f, 3.5f, 9f), Box(13.5f, 9f, 3.5f, 4f)],
        [(IconKind.Items, "Stretch")] = [EdgeAlong(1f), EdgeAlong(14f), Box(3f, 3f, 3.5f, 10f), Box(8.25f, 3f, 3.5f, 10f), Box(13.5f, 3f, 3.5f, 10f)],

        // Along the main axis - left to right, for a row - three narrow children.
        [(IconKind.Justify, "FlexStart")] = [EdgeAcross(1f), Box(3f, 4f, 3f, 8f), Box(7f, 4f, 3f, 8f), Box(11f, 4f, 3f, 8f)],
        [(IconKind.Justify, "Center")] = [EdgeAcross(1f), EdgeAcross(18f), Box(4.5f, 4f, 3f, 8f), Box(8.5f, 4f, 3f, 8f), Box(12.5f, 4f, 3f, 8f)],
        [(IconKind.Justify, "FlexEnd")] = [EdgeAcross(18f), Box(6f, 4f, 3f, 8f), Box(10f, 4f, 3f, 8f), Box(14f, 4f, 3f, 8f)],
        [(IconKind.Justify, "SpaceBetween")] = [EdgeAcross(1f), EdgeAcross(18f), Box(3f, 4f, 3f, 8f), Box(8.5f, 4f, 3f, 8f), Box(14f, 4f, 3f, 8f)],
        [(IconKind.Justify, "SpaceAround")] = [EdgeAcross(1f), EdgeAcross(18f), Box(3.8f, 4f, 3f, 8f), Box(8.5f, 4f, 3f, 8f), Box(13.2f, 4f, 3f, 8f)],
        [(IconKind.Justify, "SpaceEvenly")] = [EdgeAcross(1f), EdgeAcross(18f), Box(4.5f, 4f, 2.6f, 8f), Box(8.7f, 4f, 2.6f, 8f), Box(12.9f, 4f, 2.6f, 8f)],

        // The element itself across its parent's cross axis.
        [(IconKind.Self, "FlexStart")] = [EdgeAlong(1f), Box(8f, 3f, 4f, 6f)],
        [(IconKind.Self, "Center")] = [EdgeAlong(1f), EdgeAlong(14f), Box(8f, 5f, 4f, 6f)],
        [(IconKind.Self, "FlexEnd")] = [EdgeAlong(14f), Box(8f, 7f, 4f, 6f)],
        [(IconKind.Self, "Stretch")] = [EdgeAlong(1f), EdgeAlong(14f), Box(8f, 3f, 4f, 10f)],

        // Lines of children across the cross axis.
        [(IconKind.Content, "FlexStart")] = [EdgeAlong(1f), Box(3f, 3f, 14f, 3f), Box(3f, 7f, 14f, 3f)],
        [(IconKind.Content, "Center")] = [EdgeAlong(1f), EdgeAlong(14f), Box(3f, 4.5f, 14f, 3f), Box(3f, 8.5f, 14f, 3f)],
        [(IconKind.Content, "FlexEnd")] = [EdgeAlong(14f), Box(3f, 6f, 14f, 3f), Box(3f, 10f, 14f, 3f)],
        [(IconKind.Content, "Stretch")] = [EdgeAlong(1f), EdgeAlong(14f), Box(3f, 3f, 14f, 5f), Box(3f, 8.5f, 14f, 4.5f)],
        [(IconKind.Content, "SpaceBetween")] = [EdgeAlong(1f), EdgeAlong(14f), Box(3f, 3f, 14f, 3f), Box(3f, 10f, 14f, 3f)],
        [(IconKind.Content, "SpaceAround")] = [EdgeAlong(1f), EdgeAlong(14f), Box(3f, 4f, 14f, 3f), Box(3f, 9f, 14f, 3f)],
    };

    /// <summary>Whether there is a picture of <paramref name="variant"/> in <paramref name="kind"/>'s list.</summary>
    public static bool Has(IconKind kind, string variant) => Pictures.ContainsKey(Key(kind, variant));

    /// <summary>
    /// Draws the picture of <paramref name="variant"/> in the button from <paramref name="min"/> to
    /// <paramref name="max"/>, in <paramref name="ink"/>: turned for a column, its main axis or its
    /// cross axis run the other way as the row says.
    /// </summary>
    public static void Draw(ImDrawListPtr draw, IconsRow row, string variant, Vector2 min, Vector2 max, uint ink)
    {
        if (!Pictures.TryGetValue(Key(row.Kind, variant), out Part[]? parts))
        {
            return;
        }

        // Direction's own column values are its row values turned; every other list turns as the element runs.
        bool column = row.Kind == IconKind.Direction ? variant.StartsWith("Column", StringComparison.Ordinal) : row.Column;
        Vector2 size = max - min;
        float scale = MathF.Max(0.1f, MathF.Min((size.X - 4f) / BoxWidth, (size.Y - 4f) / BoxHeight));
        Vector2 origin = ((min + max) / 2f) - (new Vector2(BoxWidth, BoxHeight) * (scale / 2f));

        Vector2 Place(Vector2 point)
        {
            float x = row.MainReversed ? BoxWidth - point.X : point.X;
            float y = row.CrossReversed ? BoxHeight - point.Y : point.Y;
            if (column)
            {
                // Across the diagonal, made to fit: the page's translate(10 8) matrix(0 .8 .8 0) translate(-10 -8).
                (x, y) = ((BoxWidth / 2f) + (0.8f * (y - (BoxHeight / 2f))), (BoxHeight / 2f) + (0.8f * (x - (BoxWidth / 2f))));
            }

            return origin + (new Vector2(x, y) * scale);
        }

        foreach (Part part in parts)
        {
            uint color = Faded(ink, part.Alpha);
            if (part.Kind == PartKind.Triangle)
            {
                draw.AddTriangleFilled(Place(part.A), Place(part.B), Place(part.C), color);
                continue;
            }

            Vector2 one = Place(part.A);
            Vector2 other = Place(part.B);
            draw.AddRectFilled(Vector2.Min(one, other), Vector2.Max(one, other), color, 0.8f * scale);
        }
    }

    /// <summary>Three dots in the middle of the button from <paramref name="min"/> to <paramref name="max"/>: the three dots of the values seldom used.</summary>
    public static void DrawMore(ImDrawListPtr draw, Vector2 min, Vector2 max, uint ink)
    {
        Vector2 middle = (min + max) / 2f;
        float step = MathF.Max(3f, (max.Y - min.Y) * 0.2f);
        float radius = MathF.Max(1.2f, step * 0.3f);
        for (int dot = -1; dot <= 1; dot++)
        {
            draw.AddCircleFilled(middle + new Vector2(dot * step, 0f), radius, ink);
        }
    }

    /// <summary>The picture's key: Direction's column values are its row values, turned.</summary>
    private static (IconKind, string) Key(IconKind kind, string variant) =>
        kind == IconKind.Direction && variant.StartsWith("Column", StringComparison.Ordinal)
            ? (kind, string.Concat("Row", variant.AsSpan("Column".Length)))
            : (kind, variant);

    /// <summary><paramref name="ink"/> with its alpha scaled by <paramref name="alpha"/>.</summary>
    private static uint Faded(uint ink, float alpha) =>
        alpha >= 1f ? ink : (ink & 0x00FFFFFFu) | ((uint)MathF.Round(((ink >> 24) & 0xFFu) * alpha) << 24);
}
