using System.Runtime.InteropServices;
using Abyss.Native;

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

public sealed unsafe partial class World
{
    /// <summary>
    /// Installs the camera painted triangles are drawn by, and the white texture. Safe to call more than
    /// once; needs assets but not a renderer, so painting is testable without a window.
    /// </summary>
    /// <returns>The camera entity, an ordinary entity.</returns>
    public ulong EnablePainting()
    {
        ThrowIfDisposed();

        ulong camera;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_paint_enable(_handle, &camera));

        RefreshVersion();
        return camera;
    }

    /// <summary>
    /// Puts an RGBA image where batches naming <paramref name="id"/> find it; replacing an id keeps the
    /// image, so what was drawn with it needs no rebuilding, as a font atlas remade at another size.
    /// </summary>
    /// <param name="id">What batches name: any number but <see cref="uint.MaxValue"/>, the engine's.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="pixels">Exactly <c>width * height * 4</c> bytes, red first; anything else is refused.</param>
    public void SetPaintTexture(uint id, uint width, uint height, ReadOnlySpan<byte> pixels) =>
        SetPaintTexture(id, width, height, pixels, nearest: false);

    /// <summary>
    /// <see cref="SetPaintTexture(uint, uint, uint, ReadOnlySpan{byte})"/>, its pixels drawn as
    /// squares however large it is drawn where <paramref name="nearest"/> says so, rather than
    /// smoothed: an image whose Filter Mode is Point, as the Sprite Editor draws it.
    /// </summary>
    public void SetPaintTexture(uint id, uint width, uint height, ReadOnlySpan<byte> pixels, bool nearest)
    {
        ThrowIfDisposed();

        fixed (byte* data = pixels)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_paint_texture_sampled(_handle, id, width, height, data, (uint)pixels.Length, nearest ? (byte)1 : (byte)0));
        }

        RefreshVersion();
    }

    /// <summary>
    /// Has batches naming <paramref name="id"/> show <paramref name="image"/>, an image of the world's,
    /// as it is at each frame: a render texture's picture as its camera draws it. Showing the image it
    /// shows already changes nothing, so a caller may say it at every frame.
    /// </summary>
    /// <param name="id">What batches name: any number but <see cref="uint.MaxValue"/>, the engine's.</param>
    /// <param name="image">The image.</param>
    /// <exception cref="AbyssException">The id is the engine's, or the image is not one of the world's.</exception>
    public void ShowImageIn(uint id, ImageId image)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_paint_show_image(_handle, id, image.Value));
        RefreshVersion();
    }

    /// <summary>Draws one frame of triangles, in one crossing however many controls it has.</summary>
    /// <param name="vertices">Every vertex of the frame.</param>
    /// <param name="indices">Triangle indices into <paramref name="vertices"/>.</param>
    /// <param name="batches">The draw commands, in the order they are drawn, which is the whole of the z order.</param>
    /// <returns>
    /// How many triangles reached a mesh, after clipping removed some and cut others: what tells a
    /// frame clipped away from one that never arrived.
    /// </returns>
    public uint Paint(
        ReadOnlySpan<PaintVertex> vertices,
        ReadOnlySpan<uint> indices,
        ReadOnlySpan<PaintBatch> batches)
    {
        ThrowIfDisposed();

        uint drawn;

        fixed (PaintVertex* vertex = vertices)
        fixed (uint* index = indices)
        fixed (PaintBatch* batch = batches)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_paint_submit(
                    _handle,
                    vertex,
                    (uint)vertices.Length,
                    index,
                    (uint)indices.Length,
                    batch,
                    (uint)batches.Length,
                    &drawn));
        }

        // A frame can add a pooled entity, which is a structural change like any other.
        RefreshVersion();
        return drawn;
    }

    /// <summary>
    /// How many draw calls the last painted frame needed: one for an interface with a single texture,
    /// one more for each texture added.
    /// </summary>
    public uint PaintDrawCalls()
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_paint_draw_calls(_handle, &count));

        return count;
    }
}
