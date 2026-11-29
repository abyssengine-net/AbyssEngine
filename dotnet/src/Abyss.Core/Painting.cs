using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// One vertex of a painted frame: its position, its texture coordinates and its color.
/// </summary>
/// <remarks>
/// The layout is the contract: twenty bytes, sequential, mirrored by
/// <c>abyss_core::paint::PaintVertex</c>, and byte for byte what immediate-mode UI libraries produce, so
/// a library's vertex buffer goes to <see cref="World.Paint"/> as a span of these without conversion.
/// Positions are in logical pixels from the top left, the space a UI and its clip rectangles are laid
/// out in, not clip space; the engine does the one division.
/// </remarks>
/// <param name="X">Horizontal position, in logical pixels from the surface's left.</param>
/// <param name="Y">Vertical position, in logical pixels from the surface's top.</param>
/// <param name="U">Horizontal texture coordinate, zero at the texture's left.</param>
/// <param name="V">Vertical texture coordinate, zero at the texture's top.</param>
/// <param name="Color">
/// Red, green, blue and alpha, one byte each, least significant first, as <c>IM_COL32</c> packs them;
/// sRGB, which the engine converts to linear for the shader.
/// </param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct PaintVertex(float X, float Y, float U, float V, uint Color);

/// <summary>
/// A run of indices drawn with one texture, clipped to one rectangle.
/// </summary>
/// <remarks>
/// <para>
/// Thirty-two bytes, sequential, mirrored by <c>abyss_core::paint::PaintBatch</c>: the draw command an
/// immediate-mode library emits.
/// </para>
/// <para>
/// An empty or inverted rectangle means nothing of the batch is visible (a collapsed panel, a row
/// scrolled out), not an error.
/// </para>
/// </remarks>
/// <param name="ClipMinX">Left edge of the clip rectangle, in logical pixels.</param>
/// <param name="ClipMinY">Top edge of the clip rectangle.</param>
/// <param name="ClipMaxX">Right edge of the clip rectangle.</param>
/// <param name="ClipMaxY">Bottom edge of the clip rectangle.</param>
/// <param name="IndexOffset">Where this batch's indices start.</param>
/// <param name="IndexCount">How many indices it uses. A multiple of three.</param>
/// <param name="Texture">
/// Which texture to draw it with, from <see cref="World.SetPaintTexture(uint, uint, uint, ReadOnlySpan{byte})"/>.
/// <see cref="Painting.WhiteTexture"/> for none.
/// </param>
/// <param name="Reserved">
/// Always zero, so the struct has no implicit tail padding for the two sides to disagree about.
/// </param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct PaintBatch(
    float ClipMinX,
    float ClipMinY,
    float ClipMaxX,
    float ClipMaxY,
    uint IndexOffset,
    uint IndexCount,
    uint Texture,
    uint Reserved = 0);

/// <summary>Constants shared by everything that paints.</summary>
public static class Painting
{
    /// <summary>
    /// The texture id that always exists: a single white pixel.
    /// </summary>
    /// <remarks>
    /// Created when painting is enabled, so untextured triangles have a texture to name: every batch names
    /// one, and an unknown id is refused.
    /// </remarks>
    public const uint WhiteTexture = 0;
}
