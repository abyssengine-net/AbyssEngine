using System.Numerics;
using ImGuiNET;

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
    /// The glyph the font draws for a character, or null if it has none.
    /// </summary>
    /// <remarks>
    /// <b>Read from the library's own memory rather than through ImGui.NET's glyph type</b>, whose
    /// fields are eight bytes off. The library packs a glyph's Colored, Visible and Codepoint into
    /// one 32-bit bitfield ahead of its floats (Dear ImGui 1.91.6, <c>imgui.h:3373-3381</c>), and
    /// the binding declares them as three separate fields, so what it calls <c>X0</c> is
    /// <c>X1</c>. Read directly, the floats are AdvanceX, X0, Y0, X1, Y1, U0 and V0, in that order,
    /// after the first four bytes.
    /// </remarks>
    public static unsafe AtlasGlyph? Of(ImFontPtr face, char character)
    {
        ImFontGlyphPtr glyph = face.FindGlyphNoFallback(character);
        if (glyph.NativePtr == null)
        {
            return null;
        }

        float* at = (float*)glyph.NativePtr;
        return new AtlasGlyph(at[1], at[2], at[3], at[4], at[5], new Vector2(at[6], at[7]));
    }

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

        for (int list = 0; list < data.CmdListsCount; list++)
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
    /// corners, in that order (Dear ImGui 1.91.6, <c>imgui_draw.cpp:4252-4255</c>),
    /// so the bottom-right is two vertices on from the one found by <see cref="Drawings"/>.
    /// </remarks>
    public List<(Vector2 TopLeft, Vector2 BottomRight)> Places()
    {
        var places = new List<(Vector2, Vector2)>();
        ImDrawDataPtr data = ImGui.GetDrawData();

        for (int list = 0; list < data.CmdListsCount; list++)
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
