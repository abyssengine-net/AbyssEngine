using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using ImGuiNET;

namespace Abyss.Editor.Gui;

/// <summary>
/// Dear ImGui, drawn by the engine.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the only type in the repository that knows what Dear ImGui is.</b> What reaches the
/// engine is <see cref="World.Paint"/>'s vocabulary - vertices, indices, and draw commands with a
/// texture and a clip rectangle - which is what every immediate-mode library produces because it
/// is what a graphics API takes. Replacing the library is replacing this assembly.
/// </para>
/// <para>
/// <b>A frame is three calls.</b> <see cref="BeginFrame"/>, then whatever the editor draws, then
/// <see cref="EndFrame"/>. In between, ordinary <c>ImGui.*</c> calls - the library is not wrapped,
/// because wrapping an immediate-mode API in another immediate-mode API buys nothing and costs
/// every control anybody ever wants.
/// </para>
/// <para>
/// <b>The interface arbitrates the mouse and the keyboard</b>, as a click on a panel must not also
/// turn the camera. <see cref="WantsMouse"/> and
/// <see cref="WantsKeyboard"/> are what the game reads before acting on input, and they answer for
/// the frame that has just been built.
/// </para>
/// </remarks>
public sealed unsafe partial class GuiRuntime : IDisposable
{
    /// <summary>
    /// The texture id the font atlas is uploaded as.
    /// </summary>
    /// <remarks>
    /// One, because zero is the engine's built-in white pixel and is therefore already taken.
    /// Everything an interface draws - panels, borders, the solid parts of a slider - is drawn
    /// with the atlas's own white texel, so in practice this is the only texture a frame names and
    /// the whole interface is one draw call.
    /// </remarks>
    public const uint FontTexture = 1;

    private readonly World _world;
    private static IntPtr _glyphs;
    private static IntPtr _iconGlyphs;
    private static IntPtr _largeGlyphs;
    private static IntPtr _markGlyphs;

    private IntPtr _context;

    // Grown, never shrunk, and reused every frame. An interface's vertex count moves around
    // constantly; reallocating for each frame would make the steady state allocate, which is the
    // one thing every per-frame path in this engine promises not to do.
    private PaintVertex[] _vertices = [];
    private uint[] _indices = [];
    private PaintBatch[] _batches = [];

    private int _vertexCount;
    private int _indexCount;
    private int _batchCount;
    private bool _inFrame;

    /// <summary>Which keys the library has been told are down, by the engine's number.</summary>
    private readonly bool[] _sent = new bool[GuiInput.KeyCount];

    /// <summary>The caller's own lines in the layout file, if it gave any.</summary>
    private LayoutSections? _sections;

    private GuiRuntime(World world, IntPtr context)
    {
        _world = world;
        _context = context;
    }

    /// <summary>How many triangles the last frame put on screen.</summary>
    /// <remarks>
    /// What the engine drew after clipping, not what Dear ImGui produced. See
    /// <see cref="World.Paint"/> for why those are different numbers and why the difference is
    /// the useful one.
    /// </remarks>
    public uint Triangles { get; private set; }

    /// <summary>How many draw calls the last frame needed.</summary>
    public uint DrawCalls { get; private set; }

    /// <summary>
    /// Whether the interface is using the mouse, so the game should not.
    /// </summary>
    /// <remarks>
    /// True while the cursor is over a panel or something in one is being dragged. A game that
    /// ignores this turns its camera every time somebody drags a slider.
    /// </remarks>
    public bool WantsMouse => ImGui.GetIO().WantCaptureMouse;

    /// <summary>
    /// Whether the interface is using the keyboard, so the game should not.
    /// </summary>
    /// <remarks>
    /// True while a text field has focus. A game that ignores this walks forward while somebody
    /// types the letter W into a name.
    /// </remarks>
    public bool WantsKeyboard => ImGui.GetIO().WantCaptureKeyboard;

    /// <summary>
    /// Starts Dear ImGui and gives the engine its font atlas.
    /// </summary>
    /// <remarks>
    /// The world must already have painting enabled; this does not do it, because enabling is a
    /// decision about the world and this is a decision about an interface.
    /// </remarks>
    /// <exception cref="FileNotFoundException">
    /// If <see cref="GuiOptions.FontPath"/> names nothing, or <see cref="GuiOptions.IconFontPath"/>
    /// is given and names nothing. See those properties for why this is not a fallback.
    /// </exception>
    public static GuiRuntime Create(World world, GuiOptions options)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(options);

        if (!File.Exists(options.FontPath))
        {
            throw new FileNotFoundException(
                $"the interface font is missing, and there is deliberately no fallback: {options.FontPath}",
                options.FontPath);
        }

        if (options.IconFontPath is { } iconFont && !File.Exists(iconFont))
        {
            throw new FileNotFoundException(
                $"the icon font is missing, and there is deliberately no fallback: {iconFont}",
                iconFont);
        }

        IntPtr context = ImGui.CreateContext();
        ImGui.SetCurrentContext(context);

        ImGuiIOPtr io = ImGui.GetIO();

        if (options.Docking)
        {
            io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
        }

        // Without this the library splits a draw list every time it passes sixty-five thousand
        // vertices, because its indices are sixteen bits. The engine's are thirty-two and the
        // conversion adds the offset, so saying so here is free and saves the split.
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;

        // The pointer's shape is passed on to every window the interface is in; see Cursors. The
        // library asks for a resize arrow over a splitter or a panel's edge whether or not anybody
        // shows it, and without it the only sign that an edge can be dragged is dragging it.
        io.BackendFlags |= ImGuiBackendFlags.HasMouseCursors;

        // A number box takes typing on a click, as a text box would: dragging it still drags, and a
        // press let go of where it was pressed starts typing, where the library waits for a double
        // click by default and nothing on the box says so.
        io.ConfigDragClickToInputText = true;

        // Before the layout file is read, which is the only time the library reads it.
        LayoutSections? sections = LayoutSections.Install(options.LayoutSections);

        // The library writes this file itself, on its own schedule, so it is given a path rather
        // than asked for a string. Null means an arrangement is not remembered at all, which is
        // what a test and a sample want.
        io.NativePtr->IniFilename = null;
        if (options.LayoutPath is { Length: > 0 } path)
        {
            Layout.Attach(io, path, options.DefaultLayout);
        }
        else if (options.DefaultLayout is { Length: > 0 } ini)
        {
            ImGui.LoadIniSettingsFromMemory(ini);
        }

        // Rasterized at the physical size and laid out at the logical one, so that text is sharp
        // on a display that scales without the whole interface being measured in a different unit.
        float scale = options.DpiScale <= 0f ? 1f : options.DpiScale;

        // As tall as what is in it rather than the next power of two: the big icons take a strip
        // under the text, and rounding that up would double the atlas. The engine takes a
        // texture of any size (wgpu has no power-of-two rule) and the library then uses the height it
        // packed, plus one (Dear ImGui 1.91.6, imgui_draw.cpp:3023).
        io.Fonts.Flags |= ImFontAtlasFlags.NoPowerOfTwoHeight;
        io.Fonts.TexGlyphPadding = GlyphPadding;

        ImFontConfigPtr config = ImGuiNative.ImFontConfig_ImFontConfig();
        io.Fonts.AddFontFromFileTTF(options.FontPath, options.FontSize * scale, config, Glyphs());
        config.Destroy();

        if (options.IconFontPath is { } icons)
        {
            MergeIcons(io, icons, options.FontSize * scale);
            AddLargeIcons(io, icons, scale);
        }

        var gui = new GuiRuntime(world, context) { _sections = sections };
        gui._arrow = AddPathArrow(io, options.FontSize * scale);
        io.FontGlobalScale = 1f / scale;

        // After the text and the arrow are measured, as the builds that measure them would put every
        // fallback's glyphs in the atlas each time.
        gui.AddFallbacks(io, options.FontPath, options.FontSize * scale, options.FallbackFonts);
        gui.UploadAtlas(io);
        s_current = gui;

        GuiStyle.Apply(options.DpiScale);

        gui.InstallViewports(options);
        gui.InstallClipboard(options.Clipboard);
        return gui;
    }

    /// <summary>
    /// Which characters the font atlas is built for: every one the typeface has.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A character outside the atlas is drawn as the fallback glyph</b>, and that reads as a bug
    /// in the text rather than as a missing glyph. Dear ImGui's default range stops at U+00FF, which
    /// leaves out the em dash and every Cyrillic letter.
    /// </para>
    /// <para>
    /// <b>So the atlas asks for the whole of the Basic Multilingual Plane</b>, and gets whatever the
    /// typeface has in it; the library skips a character the face has no glyph for rather than
    /// reserving room. For Roboto that is Latin with Extended-A and what Vietnamese needs, Greek, all
    /// of Cyrillic and its supplement, punctuation, currency (₽, €, £) and the letterlike symbols
    /// (№). Latin and Cyrillic alone take half the room, so a hand-picked list would save little and
    /// have to be kept up.
    /// </para>
    /// <para>
    /// <b>All of it but the Private Use Area</b>, U+E000 to U+F8FF, which is where an icon font
    /// puts its glyphs - Phosphor's among them; see <see cref="Icons"/>. The library keeps the
    /// first glyph a character is given and skips the rest (Dear ImGui 1.91.6,
    /// <c>imgui_draw.cpp:2910</c>), so a text font with anything there would be drawn instead of
    /// the icon at the same place. Roboto has three there, U+EE01, U+EE02 and U+F6C3, none of them a
    /// character anybody types; U+EE02 is Phosphor's racquet.
    /// </para>
    /// <para>
    /// <b>A character the typeface cannot draw shows as <c>�</c></b>, not as a <c>?</c> passing for
    /// a typo: the library draws U+FFFD when the face has it, and <c>?</c> only when it does not.
    /// The scripts Roboto has no letters of come from the faces merged in after it
    /// (<see cref="GuiOptions.FallbackFonts"/>).
    /// </para>
    /// <para>
    /// The memory is allocated once and never released. The library keeps the pointer and reads it
    /// when the atlas is built, which is after this returns; a managed array would have to stay
    /// pinned for exactly as long, and ten bytes for the life of the process is the cheaper
    /// promise to keep.
    /// </para>
    /// </remarks>
    private static IntPtr Glyphs()
    {
        if (_glyphs != IntPtr.Zero)
        {
            return _glyphs;
        }

        // Pairs of first and last, terminated by a zero. A character is sixteen bits in this build
        // of the library, so the plane is as far as a range can go.
        ReadOnlySpan<ushort> ranges =
        [
            0x0020, 0xDFFF, // The Basic Multilingual Plane, from the space up...
            0xF900, 0xFFFF, // ...and on past the Private Use Area, which is the icons'
            0,
        ];

        _glyphs = Ranges(ranges);
        return _glyphs;
    }

    /// <summary>
    /// Merges the icons into the text font, as tall as its text and centered on its capitals.
    /// </summary>
    /// <param name="io">The library's state, with the text font already added.</param>
    /// <param name="path">Phosphor's font.</param>
    /// <param name="size">The text's size, in physical pixels.</param>
    /// <remarks>
    /// <para>
    /// <b>A merged glyph stands on the text's baseline</b>, placed from the ascent of the font it
    /// joins rather than its own (Dear ImGui 1.91.6, <c>imgui_draw.cpp:3075</c>; <c>:3127</c>
    /// leaves the joined font's metrics as they were). So an icon is moved down by how far the
    /// middle of its em is above the baseline, less how far the middle of the text's line is.
    /// </para>
    /// <para>
    /// <b>The icon's middle is read from its file.</b> A size in pixels is the distance from a
    /// typeface's ascender to its descender (see <see cref="FontFile"/>), so the em's middle is
    /// that share of the size above the baseline. Phosphor's em reaches 960 of its units above the
    /// baseline and 64 below, which puts its middle at seven sixteenths of the size, not half.
    /// </para>
    /// <para>
    /// <b>The text's middle is the library's own</b>, from the ascent and descent it rounds
    /// outward when it builds (<c>:3071-3072</c>). So the atlas is built once with the text alone,
    /// and again once the icons are in: a font added after a build throws the texture away, and
    /// the next request for it builds anew (<c>:2579-2581</c> and <c>:2509-2510</c>).
    /// </para>
    /// <para>
    /// <b>Rounded up the screen.</b> A glyph moves by whole pixels. The middle of a line is below
    /// the middle of its capitals, since the line keeps room under the baseline for descenders, and
    /// rounding towards the top puts an icon's middle on the capitals' within half a pixel at every
    /// scale from 1 to 3.
    /// </para>
    /// <para>
    /// The library truncates a font's size to whole pixels (<c>:2571</c>), and the icon's middle is
    /// worked out from the size it will use: at 25.5 pixels the size as given puts the icons a
    /// pixel low.
    /// </para>
    /// <para>
    /// Nothing makes the icons as wide as they are tall, which Dear ImGui's advice for icon fonts
    /// suggests so that a column of them lines up (<c>docs/FONTS.md</c>, "Using Icon Fonts"):
    /// Phosphor 2.1.2 moves on by its whole em after every icon, whatever its shape.
    /// </para>
    /// </remarks>
    private static void MergeIcons(ImGuiIOPtr io, string path, float size)
    {
        io.Fonts.Build();
        ImFontPtr text = io.Fonts.Fonts[0];

        float tall = MathF.Floor(size);
        (short ascender, short descender) = FontFile.VerticalMetrics(path);
        float iconMiddle = tall * (ascender + descender) / (2f * (ascender - descender));
        float textMiddle = (text.Ascent + text.Descent) / 2f;
        float down = MathF.Floor(iconMiddle - textMiddle);

        ImFontConfigPtr config = ImGuiNative.ImFontConfig_ImFontConfig();
        config.MergeMode = true;
        config.GlyphOffset = new Vector2(0f, down);
        io.Fonts.AddFontFromFileTTF(path, tall, config, IconGlyphs());
        config.Destroy();
    }

    /// <summary>The character the engine's words write a menu's path with: <c>Project Settings > Navigation</c>.</summary>
    internal const char PathArrow = '▸';

    /// <summary>
    /// Room in the atlas for <see cref="PathArrow"/>, which Roboto has none of, so the text would show
    /// the missing-character glyph: a glyph of the text's own, a triangle pointing right, its middle
    /// where a lowercase letter's is, painted once the atlas is built (<see cref="PaintPathArrow"/>).
    /// </summary>
    /// <returns>Its index among the atlas's own rectangles.</returns>
    private static int AddPathArrow(ImGuiIOPtr io, float size)
    {
        io.Fonts.Build();
        ImFontPtr text = io.Fonts.Fonts[0];

        // Odd, so its point is the middle of a pixel.
        int tall = Math.Max(3, (int)MathF.Round(size * 0.36f)) | 1;
        int wide = Math.Max(2, (int)MathF.Round(tall * 0.8f));
        float side = MathF.Max(1f, MathF.Round(size * 0.12f));
        float middle = text.Ascent - (size * 0.28f);
        int index = io.Fonts.AddCustomRectFontGlyph(text, PathArrow, wide, tall, wide + (2f * side), new Vector2(side, MathF.Round(middle - (tall / 2f))));

        // A rectangle added is no change the library sees, as a font added is: it is built again.
        io.Fonts.ClearTexData();
        return index;
    }

    /// <summary>
    /// Paints <see cref="PathArrow"/> into its room of an atlas's texels, white with its edges softened:
    /// its left side whole, its point at the middle of its right.
    /// </summary>
    /// <param name="texels">The atlas, a texel each, as the library writes them: red in the low byte, alpha in the high.</param>
    /// <param name="width">The atlas's width, in texels.</param>
    /// <param name="x">Its room's left, in texels.</param>
    /// <param name="y">Its room's top.</param>
    /// <param name="wide">How wide it is.</param>
    /// <param name="tall">How tall.</param>
    internal static void PaintPathArrow(Span<uint> texels, int width, int x, int y, int wide, int tall)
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

                uint alpha = (uint)(inside * 255 / (Samples * Samples));
                texels[((y + row) * width) + x + column] = (alpha << 24) | 0x00FFFFFFu;
            }
        }
    }

    /// <summary>Which characters the icon font is asked for: the icons <see cref="Icons"/> names.</summary>
    /// <remarks>Kept for the life of the process, as <see cref="Glyphs"/> is and for its reason.</remarks>
    private static IntPtr IconGlyphs()
    {
        if (_iconGlyphs == IntPtr.Zero)
        {
            _iconGlyphs = IconRanges(Icons.All);
        }

        return _iconGlyphs;
    }

    /// <summary>Which characters each big size is asked for: <see cref="Icons.Large"/>.</summary>
    private static IntPtr LargeGlyphs()
    {
        if (_largeGlyphs == IntPtr.Zero)
        {
            _largeGlyphs = IconRanges(Icons.Large);
        }

        return _largeGlyphs;
    }

    /// <summary>Which characters the Scene panel's face is asked for: <see cref="Icons.Marks"/>.</summary>
    private static IntPtr MarkGlyphs()
    {
        if (_markGlyphs == IntPtr.Zero)
        {
            _markGlyphs = IconRanges(Icons.Marks);
        }

        return _markGlyphs;
    }

    private static IntPtr IconRanges(IEnumerable<string> icons)
    {
        // A range of one for each, which the library takes as well as a longer one.
        var ranges = new List<ushort>();
        foreach (string icon in icons)
        {
            ranges.Add(icon[0]);
            ranges.Add(icon[0]);
        }

        ranges.Add(0);
        return Ranges(CollectionsMarshal.AsSpan(ranges));
    }

    /// <summary>
    /// How many empty texels the atlas leaves between one glyph and the next: two, where the
    /// library leaves one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The interface is drawn with four samples a pixel, and a pixel an edge only partly covers
    /// reads the atlas outside the glyph.</b> A Bevy camera has <c>Msaa</c>, four samples by default
    /// (bevy_render 0.19.1, <c>src/camera.rs:65</c> and <c>src/view/mod.rs:240-245</c>), and the
    /// material the interface is drawn with takes its texture coordinate with no interpolation
    /// attribute (bevy_pbr 0.19.1, <c>src/render/forward_io.wgsl:39</c>), which WGSL takes as
    /// <c>@interpolate(perspective, center)</c>: "Interpolation is performed at the center of the
    /// pixel" (WGSL, section 13.3.1.4 <i>Interpolation</i>). A pixel is drawn if any of its samples is
    /// inside the quad, so its center can be up to half a pixel outside it, and the coordinate there
    /// is past the glyph's box.
    /// </para>
    /// <para>
    /// <b>How far past is how many texels a pixel spans.</b> Glyphs are rasterized at twice their
    /// width (the library's default, <c>imgui_draw.cpp:2381</c>), and a big icon is drawn from a
    /// face up to half as big again as it is drawn (see <see cref="LargeIconSizes"/>), so half a
    /// pixel is at most a texel and a half, where the linear filter reads the second texel past the
    /// box and no further. With the library's one texel between glyphs, that is the next glyph's, a
    /// faint line of another icon down a big icon's edge. The library's own word on the setting is
    /// "Padding between glyphs within texture in pixels. Defaults to 1" (Dear ImGui 1.91.6,
    /// <c>imgui.h:3511</c>).
    /// </para>
    /// </remarks>
    public const int GlyphPadding = 2;

    /// <summary>
    /// The sizes, in logical pixels, that <see cref="Icons.Large"/> are put in the atlas at, each as
    /// a face of its own after the text's.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This build of Dear ImGui draws a glyph at one size only</b>, the one it was rasterized at,
    /// and anything else by stretching that picture: sizes on demand arrived in 1.92, and this
    /// binding is 1.91.6. An icon drawn at 96 pixels from the text's 15 is a blur, and one drawn at
    /// 32 from a face baked at 96 has two in every three of its pixels thrown away.
    /// </para>
    /// <para>
    /// <b>So each is baked at four sizes, and drawn from the smallest that is at least as big</b>
    /// (<see cref="LargeIconFace"/>), which the engine's linear filter then shrinks by a third at the
    /// most. The project browser's slider runs from 32 to 96.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<float> LargeIconSizes { get; } = [32f, 48f, 64f, 96f];

    /// <summary>
    /// How big, in logical pixels, the icons of <see cref="Icons.Marks"/> are put in the atlas, and
    /// drawn: one size, since the Scene panel draws them at one.
    /// </summary>
    public const float MarkIconSize = 26f;

    /// <summary>
    /// Adds a face of <see cref="Icons.Large"/> at each of <see cref="LargeIconSizes"/>, and one of
    /// <see cref="Icons.Marks"/> at <see cref="MarkIconSize"/> after them.
    /// </summary>
    /// <remarks>
    /// On their own rather than merged: a merged glyph is moved to sit on the text's line, and a big
    /// one is drawn in a box of its own. Phosphor's line is as tall as its em and as wide as its
    /// advance, so the box a face puts a glyph in is a square with the icon in the middle of it.
    /// </remarks>
    private static void AddLargeIcons(ImGuiIOPtr io, string path, float scale)
    {
        foreach (float size in LargeIconSizes)
        {
            ImFontConfigPtr config = ImGuiNative.ImFontConfig_ImFontConfig();
            io.Fonts.AddFontFromFileTTF(path, MathF.Floor(size * scale), config, LargeGlyphs());
            config.Destroy();
        }

        ImFontConfigPtr marks = ImGuiNative.ImFontConfig_ImFontConfig();
        io.Fonts.AddFontFromFileTTF(path, MathF.Floor(MarkIconSize * scale), marks, MarkGlyphs());
        marks.Destroy();
    }

    /// <summary>
    /// The face to draw an icon from at <paramref name="size"/> logical pixels: the smallest baked
    /// at least that big, or the biggest there is. The text's own face when none were baked.
    /// </summary>
    /// <remarks>Only for <see cref="Icons.Large"/>; the faces have no other characters.</remarks>
    public static ImFontPtr LargeIconFace(float size)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        ImVector<ImFontPtr> fonts = io.Fonts.Fonts;

        // The faces after the text's are the big icons, smallest first, in physical pixels; then
        // the Scene panel's, which are not among them.
        float wanted = MathF.Floor(size / io.FontGlobalScale);
        ImFontPtr chosen = fonts[0];

        for (int at = 1; at < Math.Min(fonts.Size, 1 + LargeIconSizes.Count); at++)
        {
            chosen = fonts[at];
            if (chosen.FontSize >= wanted)
            {
                break;
            }
        }

        return chosen;
    }

    /// <summary>The face <see cref="Icons.Marks"/> are drawn from; the text's own when none was baked.</summary>
    public static ImFontPtr MarkIconFace()
    {
        ImVector<ImFontPtr> fonts = ImGui.GetIO().Fonts.Fonts;
        int at = 1 + LargeIconSizes.Count;
        return at < fonts.Size ? fonts[at] : fonts[0];
    }

    /// <summary>
    /// Draws one of <see cref="Icons.Marks"/> <see cref="MarkIconSize"/> logical pixels tall, with the
    /// middle of its picture at <paramref name="center"/>; see <see cref="DrawLargeIcon"/>.
    /// </summary>
    public static void DrawMarkIcon(ImDrawListPtr list, string icon, Vector2 center, uint color)
    {
        ArgumentException.ThrowIfNullOrEmpty(icon);
        DrawIcon(list, MarkIconFace(), icon, center, MarkIconSize, color);
    }

    /// <summary>
    /// Draws one of <see cref="Icons.Large"/> <paramref name="size"/> logical pixels tall, with the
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
        DrawIcon(list, LargeIconFace(size), icon, center, size, color);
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
    /// Draws one of <see cref="Icons"/> from the text's own face, which has every one, at
    /// <paramref name="size"/> logical pixels, with the middle of its picture at
    /// <paramref name="center"/>: a small sign the big faces of <see cref="Icons.Large"/> do not have.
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
    /// <remarks>The text's face, the atlas's first, rather than the one drawn with now, which is none before a frame.</remarks>
    public static bool Draws(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        foreach (char each in text)
        {
            if (face.FindGlyphNoFallback(each).NativePtr == null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Draws <paramref name="icon"/> from <paramref name="face"/>, <paramref name="size"/> tall, centered on its picture.</summary>
    private static void DrawIcon(ImDrawListPtr list, ImFontPtr face, string icon, Vector2 center, float size, uint color)
    {
        ImFontGlyphPtr glyph = face.FindGlyphNoFallback(icon[0]);

        // The box as the library keeps it: after a 32-bit field of flags and the codepoint come
        // AdvanceX, X0, Y0, X1 and Y1 (Dear ImGui 1.91.6, imgui.h:3373-3381). ImGui.NET declares
        // the flags as three fields and so reads each of these eight bytes off.
        Vector2 middle = new(size / 2f);
        if (glyph.NativePtr != null)
        {
            float* at = (float*)glyph.NativePtr;
            middle = new Vector2(at[2] + at[4], at[3] + at[5]) * (size / face.FontSize / 2f);
        }

        Vector2 corner = center - middle;
        list.AddText(face, size, new Vector2(MathF.Round(corner.X), MathF.Round(corner.Y)), color, icon);
    }

    /// <summary>Copies a zero-terminated list of ranges to memory the library can keep.</summary>
    private static IntPtr Ranges(ReadOnlySpan<ushort> ranges)
    {
        IntPtr memory = Marshal.AllocHGlobal(ranges.Length * sizeof(ushort));

        for (int at = 0; at < ranges.Length; at++)
        {
            Marshal.WriteInt16(memory, at * sizeof(ushort), (short)ranges[at]);
        }

        return memory;
    }

    /// <summary>
    /// Begins a frame. Every <c>ImGui.*</c> call must sit between this and <see cref="EndFrame"/>.
    /// </summary>
    /// <param name="deltaSeconds">How long the last frame took.</param>
    /// <param name="width">The surface's width in logical pixels.</param>
    /// <param name="height">The surface's height in logical pixels.</param>
    /// <param name="input">
    /// What the engine saw this frame. The whole snapshot rather than a cursor position, because
    /// an interface needs buttons, the wheel and the modifier keys as well - and because reading
    /// it once is the arrangement the rest of the engine already uses.
    /// </param>
    /// <param name="typed">
    /// What was typed this frame, from <see cref="World.ReadText"/>. Passed in rather than read
    /// here, because reading it advances past it: a caller that wants the characters as well must
    /// read them once and hand them to both. Leaving it out means nothing can be typed, which is
    /// the right default for an interface with no text in it.
    /// </param>
    /// <param name="keys">
    /// The keys that went down and came up this frame, in order, from <see cref="World.ReadKeys"/>.
    /// Passed in for the same reason <paramref name="typed"/> is. Leaving it out means no key reaches
    /// the interface - no shortcuts, no arrows, no Backspace.
    /// </param>
    public void BeginFrame(
        float deltaSeconds,
        float width,
        float height,
        in InputState input,
        ReadOnlySpan<uint> typed = default,
        ReadOnlySpan<KeyEvent> keys = default)
    {
        ObjectDisposedException.ThrowIf(_context == IntPtr.Zero, this);

        if (_inFrame)
        {
            throw new InvalidOperationException("BeginFrame was called twice without an EndFrame.");
        }

        ImGui.SetCurrentContext(_context);
        ImGuiIOPtr io = ImGui.GetIO();

        io.DisplaySize = new Vector2(width, height);

        // The engine's positions are in logical pixels and so are the interface's, so the
        // framebuffer scale stays at one and the one conversion to clip space happens in the
        // engine. Two places that both scale is how a cursor ends up half a panel away from where
        // it looks.
        io.DisplayFramebufferScale = Vector2.One;

        // Zero is not a legal frame time: the library divides by it. It happens on the first frame
        // and after a breakpoint.
        io.DeltaTime = deltaSeconds > 0f ? deltaSeconds : 1f / 60f;

        // With panels in windows of their own, the library measures from the desktop's corner and
        // needs to know what those windows are doing before it starts the frame.
        Vector2? pointer = _viewports ? PrepareViewports(input, io.DisplaySize) : null;

        GuiInput.Feed(io, input, typed, keys, _sent, pointer);
        if (_viewports)
        {
            FeedViewportUnderPointer(io);
        }

        // A character typed is in the atlas the frame it is first drawn, from a fallback that has it.
        s_current = this;
        foreach (uint character in typed)
        {
            if (character <= char.MaxValue)
            {
                char each = (char)character;
                Want(new ReadOnlySpan<char>(in each));
            }
        }

        TakeWanted();
        ImGui.NewFrame();
        Popups.FrameBegun();
        _inFrame = true;

        // The library asked the platform about focus and position while starting the frame, and
        // it read or saved the layout file then too - the first frame's is where a section's
        // failure to read surfaces.
        Rethrow();
        _sections?.Rethrow();
    }

    /// <summary>
    /// Ends the frame and draws it.
    /// </summary>
    /// <returns>How many triangles reached the screen.</returns>
    public uint EndFrame()
    {
        ObjectDisposedException.ThrowIf(_context == IntPtr.Zero, this);

        if (!_inFrame)
        {
            throw new InvalidOperationException("EndFrame was called without a BeginFrame.");
        }

        _inFrame = false;

        // Escape closes the popups on top once all that is drawn has had its chance to hear it.
        Popups.CloseOnEscape();
        ImGui.Render();
        Flatten(ImGui.GetDrawData());

        Triangles = _world.Paint(
            _vertices.AsSpan(0, _vertexCount),
            _indices.AsSpan(0, _indexCount),
            _batches.AsSpan(0, _batchCount));

        if (_viewports)
        {
            Triangles += PresentViewports();
        }

        ShowCursor();

        DrawCalls = _world.PaintDrawCalls();
        return Triangles;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_context == IntPtr.Zero)
        {
            return;
        }

        ImGui.SetCurrentContext(_context);
        RemoveViewports();

        // The library saves the layout as the context goes, which asks the sections for their lines
        // one last time, so they are let go of after it.
        ImGui.DestroyContext(_context);
        _context = IntPtr.Zero;
        RemoveClipboard();
        if (ReferenceEquals(s_current, this))
        {
            s_current = null;
        }

        foreach (Slot slot in _slots.Values)
        {
            Marshal.FreeHGlobal(slot.Ranges);
        }

        _slots.Clear();

        _sections?.Dispose();
        _sections = null;
    }

    /// <summary>
    /// Turns a frame of Dear ImGui's draw data into the engine's three spans.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The library keeps one vertex and index buffer per draw list and numbers its indices within
    /// a list; the engine takes one of each for the frame. So the lists are concatenated and every
    /// index has its list's base added to it - which is also where a command's own vertex offset
    /// is applied, the one the renderer flag above said this side would handle.
    /// </para>
    /// <para>
    /// <b>Vertices are copied rather than converted.</b> <see cref="PaintVertex"/> is laid out as
    /// the library's own vertex is, so a list's buffer is a block of memory that already has the
    /// right shape - the copy is one memory move per list rather than a conversion per vertex.
    /// </para>
    /// <para>
    /// <b>Indices are converted</b>, because the library's are sixteen bits and the engine's are
    /// thirty-two, and because the base has to be added anyway.
    /// </para>
    /// </remarks>
    private void Flatten(ImDrawDataPtr data)
    {
        _vertexCount = 0;
        _indexCount = 0;
        _batchCount = 0;

        if (!data.Valid || data.CmdListsCount == 0)
        {
            return;
        }

        Reserve(ref _vertices, data.TotalVtxCount);
        Reserve(ref _indices, data.TotalIdxCount);

        // Where this viewport's corner is in the interface's coordinates. Zero for a single window,
        // where everything is already the window's own. With panels in windows of their own the
        // library measures from the desktop's corner instead, and every position and every clip
        // rectangle has to be moved by this - both, because moving only the rectangles clips every
        // triangle away.
        Vector2 origin = data.DisplayPos;
        bool moved = origin != Vector2.Zero;

        for (int list = 0; list < data.CmdListsCount; list++)
        {
            ImDrawListPtr commands = data.CmdLists[list];

            int vertexBase = _vertexCount;
            int vertices = commands.VtxBuffer.Size;

            var source = new ReadOnlySpan<PaintVertex>((void*)commands.VtxBuffer.Data, vertices);
            Span<PaintVertex> target = _vertices.AsSpan(vertexBase, vertices);
            source.CopyTo(target);
            _vertexCount += vertices;

            if (moved)
            {
                foreach (ref PaintVertex vertex in target)
                {
                    vertex = vertex with { X = vertex.X - origin.X, Y = vertex.Y - origin.Y };
                }
            }

            ushort* source16 = (ushort*)commands.IdxBuffer.Data;

            for (int at = 0; at < commands.CmdBuffer.Size; at++)
            {
                ImDrawCmdPtr command = commands.CmdBuffer[at];

                // A draw callback is the library's escape hatch for changing render state in the
                // middle of a list. Nothing here uses one, and honoring it would mean the engine
                // learning what render state is - so it is skipped rather than half-supported.
                if (command.UserCallback != IntPtr.Zero || command.ElemCount == 0)
                {
                    continue;
                }

                Reserve(ref _batches, _batchCount + 1);

                int start = _indexCount;
                uint offset = (uint)vertexBase + command.VtxOffset;

                for (uint element = 0; element < command.ElemCount; element++)
                {
                    _indices[_indexCount++] = source16[command.IdxOffset + element] + offset;
                }

                Vector4 clip = command.ClipRect;

                _batches[_batchCount++] = new PaintBatch(
                    ClipMinX: clip.X - origin.X,
                    ClipMinY: clip.Y - origin.Y,
                    ClipMaxX: clip.Z - origin.X,
                    ClipMaxY: clip.W - origin.Y,
                    IndexOffset: (uint)start,
                    IndexCount: command.ElemCount,
                    Texture: (uint)command.TextureId);
            }
        }
    }

    /// <summary>Makes sure an array holds at least <paramref name="wanted"/> items.</summary>
    /// <remarks>
    /// Doubling rather than fitting exactly, because an interface's size changes every frame and
    /// growing to fit each one would reallocate on almost all of them.
    /// </remarks>
    private static void Reserve<T>(ref T[] array, int wanted)
    {
        if (array.Length >= wanted)
        {
            return;
        }

        int size = Math.Max(array.Length == 0 ? 1024 : array.Length * 2, wanted);
        Array.Resize(ref array, size);
    }
}
