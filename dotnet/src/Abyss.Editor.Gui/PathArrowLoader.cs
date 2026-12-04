using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// A font source of one character, <see cref="GuiRuntime.PathArrow"/>, which Roboto has none of: a
/// triangle pointing right, its middle where a lowercase letter's is, painted at whatever size and
/// density the text is drawn at.
/// </summary>
/// <remarks>
/// A source with a loader of its own, merged into the text's face after the icons: Dear ImGui makes a
/// glyph of the caller's that way since 1.92 ("AddCustomRectFontGlyph() --> Prefer using custom
/// ImFontLoader inside ImFontConfig", imgui.h:4044 at v1.93.1-docking), as it now rasterizes glyphs
/// when they are first drawn, at each size asked for.
/// </remarks>
internal static unsafe class PathArrowLoader
{
    /// <summary>The one glyph's index in this source; zero is the library's "none".</summary>
    private const int Arrow = 1;

    private static ImFontLoader* s_loader;

    /// <summary>The loader, made once for the life of the process, as the atlas keeps the pointer for as long as it has the source.</summary>
    public static ImFontLoader* Loader
    {
        get
        {
            if (s_loader == null)
            {
                var loader = (ImFontLoader*)NativeMemory.AllocZeroed((nuint)sizeof(ImFontLoader));
                loader->Name = (byte*)Marshal.StringToCoTaskMemUTF8("Abyss path arrow");
                loader->FontSrcGetGlyphIndexFromCodepoint = (nint)(delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, ushort, int>)&IndexOf;
                loader->FontSrcContainsGlyph = (nint)(delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, int, byte>)&Contains;
                loader->FontBakedLoadGlyph = (nint)(delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, ImFontBaked*, void*, int, ImFontGlyph*, float*, byte>)&LoadGlyph;
                s_loader = loader;
            }

            return s_loader;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int IndexOf(ImFontAtlas* atlas, ImFontConfig* source, ushort character) => character == GuiRuntime.PathArrow ? Arrow : 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte Contains(ImFontAtlas* atlas, ImFontConfig* source, int glyph) => glyph == Arrow ? (byte)1 : (byte)0;

    /// <summary>
    /// Lays out the arrow at <paramref name="baked"/>'s size and paints it into the atlas; or, where
    /// <paramref name="advance"/> is given, only says how far it moves the text along.
    /// </summary>
    /// <remarks>
    /// Measured in the texels it is painted in, at the size times the density it is drawn at, so its
    /// edges and its point fall on whole texels; the library takes a glyph's corners and advance in the
    /// text's own units, the texels over the density (imgui_draw.cpp:6378-6387 at v1.93.1-docking). Its
    /// top is from the line's top, at the baseline the library puts every glyph on: the ascent, rounded
    /// (<c>:6377</c>).
    /// </remarks>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte LoadGlyph(ImFontAtlas* atlas, ImFontConfig* source, ImFontBaked* baked, void* data, int glyph, ImFontGlyph* outGlyph, float* advance)
    {
        float density = baked->RasterizerDensity * source->RasterizerDensity;
        float size = baked->Size * density;
        (int wide, int tall, int side) = Measure(size);
        float across = (wide + (2f * side)) / density;

        if (advance != null)
        {
            *advance = across;
            return 1;
        }

        int pack = ImGuiNative.igImFontAtlasPackAddRect(atlas, wide, tall, null);
        if (pack < 0)
        {
            return 0;
        }

        ImTextureRect* room = ImGuiNative.igImFontAtlasPackGetRect(atlas, pack);
        Span<byte> alpha = stackalloc byte[wide * tall];
        Paint(alpha, wide, tall);

        float baseline = MathF.Round(baked->Ascent) * density;
        float top = MathF.Round(baseline - (size * 0.28f) - (tall / 2f));
        outGlyph->AdvanceX = across;
        outGlyph->X0 = side / density;
        outGlyph->Y0 = top / density;
        outGlyph->X1 = (side + wide) / density;
        outGlyph->Y1 = (top + tall) / density;
        outGlyph->Visible = 1;
        outGlyph->PackId = pack;

        fixed (byte* pixels = alpha)
        {
            ImGuiNative.igImFontAtlasBakedSetFontGlyphBitmap(atlas, baked, source, outGlyph, room, pixels, ImTextureFormat.Alpha8, wide);
        }

        return 1;
    }

    /// <summary>
    /// The arrow's width and height, and the room on each side of it, in texels, for text
    /// <paramref name="size"/> texels tall: odd in height, so its point is the middle of a texel.
    /// </summary>
    internal static (int Wide, int Tall, int Side) Measure(float size)
    {
        int tall = Math.Max(3, (int)MathF.Round(size * 0.36f)) | 1;
        int wide = Math.Max(2, (int)MathF.Round(tall * 0.8f));
        int side = (int)MathF.Max(1f, MathF.Round(size * 0.12f));
        return (wide, tall, side);
    }

    /// <summary>
    /// Paints the arrow into <paramref name="alpha"/>, a byte of coverage a texel, row by row: its left
    /// side whole, its point at the middle of its right, its edges softened by sixteen samples a texel.
    /// </summary>
    internal static void Paint(Span<byte> alpha, int wide, int tall)
    {
        const int Samples = 4;
        float half = tall / 2f;
        for (int row = 0; row < tall; row++)
        {
            for (int column = 0; column < wide; column++)
            {
                int inside = 0;
                for (int down = 0; down < Samples; down++)
                {
                    for (int across = 0; across < Samples; across++)
                    {
                        float at = column + ((across + 0.5f) / Samples);
                        float from = MathF.Abs(row + ((down + 0.5f) / Samples) - half);
                        inside += at <= wide * (1f - (from / half)) ? 1 : 0;
                    }
                }

                alpha[(row * wide) + column] = (byte)(inside * 255 / (Samples * Samples));
            }
        }
    }
}
