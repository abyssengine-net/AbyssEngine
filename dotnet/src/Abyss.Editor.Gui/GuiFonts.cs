using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// The faces the interface draws with: the text's, with the icons, the path arrow and the fallbacks for
/// other scripts merged into it, and the icons on their own for drawing big.
/// </summary>
/// <remarks>
/// Every size is in logical pixels, and the library rasterizes a glyph the first time it is drawn at a
/// size, at that size times the density of the window it is drawn in, the framebuffer scale
/// (imgui.cpp:4923 at v1.93.1-docking): text is sharp at any size on any display without the atlas
/// holding every glyph from the start.
/// </remarks>
public sealed unsafe partial class GuiRuntime
{
    /// <summary>The character the engine's words write a menu's path with: <c>Project Settings > Navigation</c>.</summary>
    internal const char PathArrow = '▸';

    /// <summary>
    /// How many empty texels the atlas leaves between glyphs: two, where the library leaves one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The interface is drawn with four samples per pixel, and a partly covered edge pixel samples the
    /// atlas outside the glyph. A Bevy camera has <c>Msaa</c>, four samples by default
    /// (bevy_render 0.20.1, <c>src/camera.rs:66</c> and <c>src/view/mod.rs:248-253</c>), and the interface's material
    /// takes its texture coordinate without an interpolation attribute (bevy_pbr 0.20.1,
    /// <c>src/render/forward_io.wesl:105</c>), which WGSL treats as <c>@interpolate(perspective, center)</c>:
    /// "Interpolation is performed at the center of the pixel" (WGSL, section 13.3.1.4
    /// <i>Interpolation</i>). A pixel is drawn if any sample is inside the quad, so its center can be
    /// half a pixel outside it, past the glyph's box.
    /// </para>
    /// <para>
    /// A glyph up to 36 texels tall is rasterized at twice its width (imgui_draw.cpp:4747 at
    /// v1.93.1-docking), so half a pixel is a texel, and the linear filter reads the second texel past
    /// the box. With the library's one texel of padding ("Padding between glyphs within texture in
    /// pixels. Defaults to 1", imgui.h:4057), that is the next glyph, showing as a faint line of another
    /// glyph along an icon's edge.
    /// </para>
    /// </remarks>
    public const int GlyphPadding = 2;

    /// <summary>How big, in logical pixels, the Scene panel draws the icons it marks lights, cameras and the like with.</summary>
    public const float MarkIconSize = 26f;

    /// <summary>Everything but the Private Use Area, where icon fonts put their icons: what an icon source is kept out of.</summary>
    private static readonly IntPtr s_outsidePrivateUse = Ranges([0x0001, 0xDFFF, 0xF900, 0xFFFF, 0]);

    /// <summary>The Private Use Area, U+E000 to U+F8FF: what the text's face is kept out of.</summary>
    private static readonly IntPtr s_privateUse = Ranges([0xE000, 0xF8FF, 0]);

    /// <summary>The text face's file and size in logical pixels, and the icon font's file, if any.</summary>
    private string _fontPath = string.Empty;
    private float _fontSize;
    private string? _iconPath;

    /// <summary>The text face's units per em over its ascender to descender, which the fallbacks' em is matched to.</summary>
    private float _textEm;

    /// <summary>Whether the faces are to be added again before the next frame, as the fallbacks changed.</summary>
    private bool _fontsChanged;

    /// <summary>
    /// Adds every face: the text's with the icons, the arrow and the fallbacks merged into it, then the
    /// icons on their own. As the interface starts, and again between frames when the fallbacks change.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The text's face leaves the Private Use Area out, U+E000 to U+F8FF: icon fonts, Phosphor's
    /// included, put their glyphs there (<see cref="Icons"/>), and the library draws a character from
    /// the first source that has it (imgui_draw.cpp:6119-6149 at v1.93.1-docking), so a text font's glyph
    /// there would replace the icon. Roboto has three there, U+EE01, U+EE02 and U+F6C3, none typed by
    /// anyone; U+EE02 is Phosphor's racquet.
    /// </para>
    /// <para>
    /// A character the typeface cannot draw shows as <c>�</c>, not as a <c>?</c> that passes for a
    /// typo: the library draws U+FFFD when the face has it. Scripts Roboto lacks come from the faces
    /// merged in after it (<see cref="GuiOptions.FallbackFonts"/>).
    /// </para>
    /// </remarks>
    private void AddFonts()
    {
        ImFontAtlasPtr atlas = ImGui.GetIO().Fonts;

        ImFontConfigPtr text = ImGuiNative.ImFontConfig_ImFontConfig();
        text.GlyphExcludeRanges = s_privateUse;
        atlas.AddFontFromFileTTF(_fontPath, _fontSize, text);
        text.Destroy();

        if (_iconPath is { } icons)
        {
            MergeIcons(atlas, icons);
        }

        ImFontConfigPtr arrow = ImGuiNative.ImFontConfig_ImFontConfig();
        arrow.MergeMode = true;
        arrow.NativePtr->FontLoader = PathArrowLoader.Loader;
        atlas.AddFont(arrow);
        arrow.Destroy();

        MergeFallbacks(atlas);

        if (_iconPath is { } big)
        {
            // On its own rather than merged: a merged glyph is moved to sit on the text's line, and a
            // big one is drawn in a box of its own. Phosphor's line is as tall as its em and as wide as
            // its advance, so the box a face puts a glyph in is a square with the icon in the middle.
            ImFontConfigPtr face = ImGuiNative.ImFontConfig_ImFontConfig();
            face.GlyphExcludeRanges = s_outsidePrivateUse;
            atlas.AddFontFromFileTTF(big, MarkIconSize, face);
            face.Destroy();
        }
    }

    /// <summary>
    /// Merges the icons into the text's face, as tall as its text and centered on its capitals.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A merged glyph stands on the text's baseline, placed from the ascent of the face it joins, not
    /// its own (imgui_draw.cpp:6377 at v1.93.1-docking). So each icon is moved down by the height of its
    /// em's middle above the baseline, minus that of the text line's middle.
    /// </para>
    /// <para>
    /// The icon's middle is read from its file: a pixel size is the distance from a typeface's ascender
    /// to its descender (<see cref="FontFile"/>), and Phosphor's em reaches 960 units above the baseline
    /// and 64 below, which puts its middle at seven sixteenths of the size, not half. The text's middle
    /// is the library's own, from the ascent and descent it rounds outward (<c>:6304-6305</c>). The move
    /// is given at the text's size, and the library scales it to each size the text is drawn at, to
    /// whole pixels (<c>:6373-6375</c>).
    /// </para>
    /// <para>
    /// Glyphs move by whole pixels, rounded up the screen: a line's middle is below its capitals' middle,
    /// since the line keeps room for descenders, and rounding up puts an icon's middle within half a
    /// pixel of the capitals'.
    /// </para>
    /// <para>
    /// The icons are not made as wide as they are tall, as Dear ImGui suggests for icon fonts
    /// (<c>docs/FONTS.md</c>, "Using Icon Fonts"), since Phosphor 2.1.2 already advances a whole em
    /// after every icon.
    /// </para>
    /// </remarks>
    private void MergeIcons(ImFontAtlasPtr atlas, string path)
    {
        (short textAscender, short textDescender) = FontFile.VerticalMetrics(_fontPath);
        (short iconAscender, short iconDescender) = FontFile.VerticalMetrics(path);
        float scale = _fontSize / (textAscender - textDescender);
        float textMiddle = (MathF.Ceiling(textAscender * scale) + MathF.Floor(textDescender * scale)) / 2f;
        float iconMiddle = _fontSize * (iconAscender + iconDescender) / (2f * (iconAscender - iconDescender));

        ImFontConfigPtr config = ImGuiNative.ImFontConfig_ImFontConfig();
        config.MergeMode = true;
        config.GlyphOffset = new Vector2(0f, MathF.Floor(iconMiddle - textMiddle));
        config.GlyphExcludeRanges = s_outsidePrivateUse;
        atlas.AddFontFromFileTTF(path, _fontSize, config);
        config.Destroy();
    }

    /// <summary>Adds the faces again before the next frame, where the atlas can change.</summary>
    private void TakeFontChanges()
    {
        if (!_fontsChanged)
        {
            return;
        }

        _fontsChanged = false;
        ImGui.GetIO().Fonts.ClearFonts();
        AddFonts();
    }

    /// <summary>The face an icon bigger than the text is drawn from, a Project panel tile's or a Scene panel mark's; the text's own when there is no icon font.</summary>
    public static ImFontPtr IconFace()
    {
        ImVector<ImFontPtr> fonts = ImGui.GetIO().Fonts.Fonts;
        return fonts.Size > 1 ? fonts[1] : fonts[0];
    }

    /// <summary>
    /// Draws one of <see cref="Icons"/> <see cref="MarkIconSize"/> logical pixels tall, as the Scene panel marks a light, with the
    /// middle of its picture at <paramref name="center"/>; see <see cref="DrawLargeIcon"/>.
    /// </summary>
    public static void DrawMarkIcon(ImDrawListPtr list, string icon, Vector2 center, uint color)
    {
        ArgumentException.ThrowIfNullOrEmpty(icon);
        DrawIcon(list, IconFace(), icon, center, MarkIconSize, color);
    }

    /// <summary>
    /// Draws one of <see cref="Icons"/> <paramref name="size"/> logical pixels tall, as a Project panel tile, with the
    /// middle of its picture at <paramref name="center"/>.
    /// </summary>
    /// <remarks>
    /// <b>Centered on the glyph's own box, not on the space the font gives it.</b> Phosphor 2.1.2's
    /// icons fill their em from top to bottom but not from side to side: each stands at the left of
    /// an advance as wide as the em is tall, a cube 91 hundredths of it wide and a file 85, so a
    /// tile centered on the advance had every icon a few pixels to the left of its name.
    /// </remarks>
    public static void DrawLargeIcon(ImDrawListPtr list, string icon, Vector2 center, float size, uint color)
    {
        ArgumentException.ThrowIfNullOrEmpty(icon);
        DrawIcon(list, IconFace(), icon, center, size, color);
    }

    /// <summary>
    /// Draws one of <see cref="Icons"/> as tall as the text, from the text's own face, with the
    /// middle of its picture at <paramref name="center"/>; see <see cref="DrawLargeIcon"/> and
    /// <see cref="Buttons.Icon"/>.
    /// </summary>
    public static void DrawTextIcon(ImDrawListPtr list, string icon, Vector2 center, uint color)
    {
        ArgumentException.ThrowIfNullOrEmpty(icon);
        DrawIcon(list, ImGui.GetFont(), icon, center, ImGui.GetFontSize(), color);
    }

    /// <summary>
    /// Draws one of <see cref="Icons"/> from the text's own face at <paramref name="size"/> logical
    /// pixels, with the middle of its picture at <paramref name="center"/>.
    /// </summary>
    public static void DrawTextIcon(ImDrawListPtr list, string icon, Vector2 center, float size, uint color)
    {
        ArgumentException.ThrowIfNullOrEmpty(icon);
        DrawIcon(list, ImGui.GetFont(), icon, center, size, color);
    }

    /// <summary>
    /// Whether the text's face has a glyph of each of <paramref name="text"/>'s characters, so none
    /// is drawn as the box a missing one is: Roboto's letters are Latin, Greek and Cyrillic, and the
    /// fallbacks' the scripts merged into it (see <see cref="FallbackFont"/>).
    /// </summary>
    /// <remarks>
    /// Asked of each source as the library asks when it draws, a source's left-out characters passed
    /// over (imgui_draw.cpp:6128-6130 at v1.93.1-docking), which the library's own
    /// <c>IsGlyphInFont</c> does not do (<c>:6934-6937</c>). The text's face, the atlas's first,
    /// rather than the one drawn with now, which is none before a frame.
    /// </remarks>
    public static bool Draws(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ImFontAtlasPtr atlas = ImGui.GetIO().Fonts;
        ImVector<ImFontConfigPtr> sources = atlas.Fonts[0].Sources;
        foreach (char each in text)
        {
            bool found = false;
            for (int at = 0; at < sources.Size && !found; at++)
            {
                ImFontConfig* source = sources[at].NativePtr;
                ImFontLoader* loader = source->FontLoader != null ? source->FontLoader : atlas.NativePtr->FontLoader;
                var indexOf = (delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, ushort, int>)loader->FontSrcGetGlyphIndexFromCodepoint;
                found = !Excludes(source->GlyphExcludeRanges, each) && indexOf(atlas.NativePtr, source, each) != 0;
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether a zero-ended list of first and last characters has <paramref name="character"/> in one of its runs.</summary>
    private static bool Excludes(ushort* ranges, char character)
    {
        for (ushort* run = ranges; run != null && run[0] != 0; run += 2)
        {
            if (character >= run[0] && character <= run[1])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Draws <paramref name="icon"/> from <paramref name="face"/>, <paramref name="size"/> tall, centered on its picture.</summary>
    /// <remarks>
    /// At the density the text is drawn at: a face draws at its own, which the library sets only on
    /// the face it draws the text with (imgui.cpp:10005-10006 at v1.93.1-docking), so the icons' face
    /// would stay at one and be blurred on a display that scales.
    /// </remarks>
    private static void DrawIcon(ImDrawListPtr list, ImFontPtr face, string icon, Vector2 center, float size, uint color)
    {
        face.CurrentRasterizerDensity = ImGui.GetFont().CurrentRasterizerDensity;
        ImFontGlyphPtr glyph = face.GetFontBaked(size).FindGlyphNoFallback(icon[0]);
        Vector2 middle = glyph.NativePtr == null
            ? new Vector2(size / 2f)
            : new Vector2(glyph.X0 + glyph.X1, glyph.Y0 + glyph.Y1) / 2f;

        Vector2 corner = center - middle;
        list.AddText(face, size, new Vector2(MathF.Round(corner.X), MathF.Round(corner.Y)), color, icon);
    }

    /// <summary>Copies a zero-ended list of ranges to memory the library can keep.</summary>
    private static IntPtr Ranges(ReadOnlySpan<ushort> ranges)
    {
        IntPtr memory = Marshal.AllocHGlobal(ranges.Length * sizeof(ushort));
        ranges.CopyTo(new Span<ushort>((void*)memory, ranges.Length));
        return memory;
    }
}
