using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>A glyph in the atlas as the library keeps it, and where the last frame drew it.</summary>
/// <param name="AdvanceX">How far the pen moves on after it.</param>
/// <param name="X0">Its left edge, from the pen.</param>
/// <param name="Y0">Its top, from the top of the line.</param>
/// <param name="X1">Its right edge, from the pen.</param>
/// <param name="Y1">Its bottom, from the top of the line.</param>
/// <param name="Uv">Where its top-left corner is in the atlas.</param>
public readonly record struct AtlasGlyph(float AdvanceX, float X0, float Y0, float X1, float Y1, Vector2 Uv)
{
    /// <summary>
    /// The glyph the font draws for a character at <paramref name="size"/> logical pixels, the size it
    /// was added at when none is given, made if it was not yet; or null if it has none.
    /// </summary>
    public static unsafe AtlasGlyph? Of(ImFontPtr face, char character, float? size = null)
    {
        ImFontGlyphPtr glyph = face.GetFontBaked(size ?? face.LegacySize).FindGlyphNoFallback(character);
        return glyph.NativePtr == null
            ? null
            : new AtlasGlyph(glyph.AdvanceX, glyph.X0, glyph.Y0, glyph.X1, glyph.Y1, new Vector2(glyph.U0, glyph.V0));
    }

    /// <summary>
    /// The glyph the font has made for a character at <paramref name="size"/> logical pixels, or null
    /// where it made none, as for one never drawn at that size; asking makes nothing.
    /// </summary>
    public static AtlasGlyph? Made(ImFontPtr face, char character, float size) =>
        face.GetFontBaked(size).IsGlyphLoaded(character) ? Of(face, character, size) : null;

    /// <summary>
    /// The colors the last frame drew this glyph in, one for each time it was drawn.
    /// </summary>
    /// <remarks>
    /// A glyph is drawn as a quad whose top-left vertex takes the glyph's own top-left texture
    /// coordinate, copied rather than computed, so a vertex with exactly that coordinate is one
    /// drawing of it. Nothing else in the atlas is at the same place.
    /// </remarks>
    public List<uint> Drawings()
    {
        var colors = new List<uint>();
        ImDrawDataPtr data = ImGui.GetDrawData();

        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                if (vertices[vertex].uv == Uv)
                {
                    colors.Add(vertices[vertex].col);
                }
            }
        }

        return colors;
    }

    /// <summary>
    /// Where the last frame drew this glyph, a top-left and a bottom-right corner for each time.
    /// </summary>
    /// <remarks>
    /// The library writes a glyph's quad as its top-left, top-right, bottom-right and bottom-left
    /// corners, in that order (imgui_draw.cpp:7524-7527 at v1.93.1-docking),
    /// so the bottom-right is two vertices on from the one found by <see cref="Drawings"/>.
    /// </remarks>
    public List<(Vector2 TopLeft, Vector2 BottomRight)> Places()
    {
        var places = new List<(Vector2, Vector2)>();
        ImDrawDataPtr data = ImGui.GetDrawData();

        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex + 2 < vertices.Size; vertex++)
            {
                if (vertices[vertex].uv == Uv)
                {
                    places.Add((vertices[vertex].pos, vertices[vertex + 2].pos));
                }
            }
        }

        return places;
    }
}
