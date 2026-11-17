using Abyss.Core;

namespace Abyss.WindowDemo;

/// <summary>
/// A frame of raw triangles, drawn to prove the three things the engine's own control vocabulary
/// cannot do.
/// </summary>
/// <remarks>
/// <para>
/// This is not an interface and is not meant to become one. It is the smallest thing that puts
/// <see cref="World.Paint"/>'s three claims in front of a camera, because each of them is the kind
/// of claim that is true in a test and wrong on screen:
/// </para>
/// <list type="number">
/// <item><description>
/// <b>A texture is sampled.</b> A checkerboard is uploaded once and drawn stretched across a quad.
/// A flat color would mean the texture coordinates never reached the shader, and a test that only
/// counted triangles would pass either way.
/// </description></item>
/// <item><description>
/// <b>A clip rectangle is honored.</b> The same quad is drawn a second time with a rectangle
/// cutting it in half, so the cut is visible as a straight edge with nothing beyond it — which is
/// what an external UI library needs for a scrolling list and what the engine's own backend gives
/// up on by truncating text instead.
/// </description></item>
/// <item><description>
/// <b>Order is submission order.</b> Two overlapping quads are drawn one after the other, and the
/// second is on top. That is the whole of an immediate-mode interface's z ordering, and it is
/// decided here by an entity's depth — which is exactly the sort of thing that comes out
/// backwards.
/// </description></item>
/// </list>
/// <para>
/// A fourth thing is on screen without being asked for: the strip is drawn over the cubes, which
/// is what compositing after the scene's camera means.
/// </para>
/// </remarks>
internal static class Painted
{
    /// <summary>The texture id the checkerboard is uploaded as.</summary>
    /// <remarks>Any number but <see cref="Painting.WhiteTexture"/>, which is already spoken for.</remarks>
    public const uint Checker = 1;

    /// <summary>How many pixels across the checkerboard is.</summary>
    public const uint CheckerSize = 8;

    /// <summary>Where the strip starts, in logical pixels from the top left of the window.</summary>
    private const float Left = 420f;

    /// <summary>How far down the strip sits.</summary>
    private const float Top = 60f;

    /// <summary>How big each quad in the strip is.</summary>
    private const float Size = 120f;

    /// <summary>A checkerboard, as RGBA bytes with red first.</summary>
    /// <remarks>
    /// Two colors rather than white and black, so a quad drawn with the wrong texture coordinate
    /// is obvious rather than merely dim.
    /// </remarks>
    public static byte[] Checkerboard()
    {
        var pixels = new byte[CheckerSize * CheckerSize * 4];

        for (uint y = 0; y < CheckerSize; y++)
        {
            for (uint x = 0; x < CheckerSize; x++)
            {
                bool light = ((x + y) & 1) == 0;
                uint at = ((y * CheckerSize) + x) * 4;

                pixels[at + 0] = light ? (byte)0xF0 : (byte)0x20;
                pixels[at + 1] = light ? (byte)0xF0 : (byte)0x40;
                pixels[at + 2] = light ? (byte)0xF0 : (byte)0x70;
                pixels[at + 3] = 0xFF;
            }
        }

        return pixels;
    }

    /// <summary>Draws the strip.</summary>
    /// <param name="world">The world to draw into.</param>
    /// <param name="frames">
    /// Which frame this is, used only to slide the clip rectangle back and forth — a still picture
    /// of a clip rectangle and a still picture of a smaller quad look the same.
    /// </param>
    public static void Draw(World world, int frames)
    {
        var vertices = new List<PaintVertex>();
        var indices = new List<uint>();
        var batches = new List<PaintBatch>();

        // Untextured, so the white pixel every caller can name is exercised too.
        Quad(vertices, indices, Left, Top, Size, 0xFF5B3FE0);
        batches.Add(Covering(indices.Count - 6, Painting.WhiteTexture));

        // Overlapping the first and submitted after it, so it must be on top.
        Quad(vertices, indices, Left + (Size * 0.6f), Top + (Size * 0.35f), Size * 0.7f, 0xFF30C0F0);
        batches.Add(Covering(indices.Count - 6, Painting.WhiteTexture));

        // Textured, and stretched over the whole quad so the checkerboard is unmistakable.
        float second = Left + (Size * 1.8f);
        Quad(vertices, indices, second, Top, Size, 0xFFFFFFFF, textured: true);
        batches.Add(Covering(indices.Count - 6, Checker));

        // The same quad again, with a rectangle across it that slides. Everything past the cut is
        // gone rather than faded, which is what makes this different from drawing a smaller quad.
        float third = Left + (Size * 3.2f);
        Quad(vertices, indices, third, Top, Size, 0xFFFFFFFF, textured: true);

        float sweep = (MathF.Sin(frames * 0.03f) * 0.5f) + 0.5f;
        batches.Add(Covering(indices.Count - 6, Checker) with
        {
            ClipMinX = third,
            ClipMinY = Top,
            ClipMaxX = third + (Size * ((sweep * 0.8f) + 0.2f)),
            ClipMaxY = Top + Size,
        });

        world.Paint(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vertices),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(indices),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(batches));
    }

    /// <summary>A batch covering six indices from <paramref name="offset"/>, clipping nothing.</summary>
    private static PaintBatch Covering(int offset, uint texture) => new(
        ClipMinX: 0,
        ClipMinY: 0,
        ClipMaxX: 4096,
        ClipMaxY: 4096,
        IndexOffset: (uint)offset,
        IndexCount: 6,
        Texture: texture);

    /// <summary>Adds one axis-aligned quad as two triangles.</summary>
    private static void Quad(
        List<PaintVertex> vertices,
        List<uint> indices,
        float x,
        float y,
        float size,
        uint color,
        bool textured = false)
    {
        uint origin = (uint)vertices.Count;
        float far = textured ? 1f : 0f;

        vertices.Add(new PaintVertex(x, y, 0f, 0f, color));
        vertices.Add(new PaintVertex(x + size, y, far, 0f, color));
        vertices.Add(new PaintVertex(x + size, y + size, far, far, color));
        vertices.Add(new PaintVertex(x, y + size, 0f, far, color));

        indices.AddRange([origin, origin + 1, origin + 2, origin, origin + 2, origin + 3]);
    }
}
