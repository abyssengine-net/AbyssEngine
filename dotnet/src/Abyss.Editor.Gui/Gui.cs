using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Dear ImGui, drawn by the engine.
/// </summary>
/// <remarks>
/// <para>
/// What reaches the engine is <see cref="World.Paint"/>'s input: vertices, indices and draw commands
/// with a texture and a clip rectangle, which is what an immediate-mode library produces.
/// </para>
/// <para>
/// A frame is <see cref="BeginFrame"/>, whatever the editor draws, then <see cref="EndFrame"/>, with
/// ordinary <c>ImGui.*</c> calls in between. The library is not wrapped: wrapping one immediate-mode
/// API in another gains nothing and hides controls.
/// </para>
/// <para>
/// The interface claims the mouse and keyboard, since a click on a panel must not also turn the
/// camera: the game reads <see cref="WantsMouse"/> and <see cref="WantsKeyboard"/>, which answer for
/// the frame just built, before acting on input.
/// </para>
/// </remarks>
public sealed unsafe partial class GuiRuntime : IDisposable
{
    private readonly World _world;

    private IntPtr _context;

    /// <summary>
    /// How many physical pixels a logical one is where there are no windows of the interface's own
    /// to ask: the scale the interface was made with.
    /// </summary>
    private float _density = 1f;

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
        MovePointer = MoveOnDesktop;
        ScreenAt = MonitorAt;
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

        // The engine makes and updates the textures the library asks for (ServeTextures), so glyphs
        // are rasterized as they are first drawn, at each size and density they are drawn at.
        io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
        io.Fonts.TexGlyphPadding = GlyphPadding;

        (int unitsPerEm, short ascender, short descender) = FontFile.Metrics(File.ReadAllBytes(options.FontPath), 0);
        var gui = new GuiRuntime(world, context)
        {
            _sections = sections,
            _density = options.DpiScale <= 0f ? 1f : options.DpiScale,
            _fontPath = options.FontPath,
            _fontSize = options.FontSize,
            _iconPath = options.IconFontPath,
            _textEm = unitsPerEm / (float)(ascender - descender),
            _fallbacks = options.FallbackFonts,
        };
        gui.AddFonts();

        GuiStyle.Apply(options.DpiScale);

        gui.InstallViewports(options);
        gui.InstallClipboard(options.Clipboard);
        gui.InstallInputMethod();
        return gui;
    }

    /// <summary>
    /// Begins a frame. Every <c>ImGui.*</c> call must come between this and <see cref="EndFrame"/>.
    /// </summary>
    /// <param name="deltaSeconds">How long the last frame took.</param>
    /// <param name="width">The surface's width in logical pixels.</param>
    /// <param name="height">The surface's height in logical pixels.</param>
    /// <param name="input">
    /// What the engine saw this frame: the whole snapshot, since an interface needs the buttons, the
    /// wheel and the modifier keys too.
    /// </param>
    /// <param name="typed">
    /// What was typed this frame, from <see cref="World.ReadText"/>. Passed in because reading it
    /// consumes it, so a caller that also wants the characters reads them once and hands them to both.
    /// Without it nothing can be typed.
    /// </param>
    /// <param name="keys">
    /// The keys that went down and up this frame, in order, from <see cref="World.ReadKeys"/>; passed in
    /// for the same reason as <paramref name="typed"/>. Without it no key reaches the interface: no
    /// shortcuts, arrows or Backspace.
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

        // Zero is not a legal frame time: the library divides by it. It happens on the first frame
        // and after a breakpoint.
        io.DeltaTime = deltaSeconds > 0f ? deltaSeconds : 1f / 60f;

        // With panels in windows of their own, the library measures from the desktop's corner and
        // needs to know what those windows are doing before it starts the frame.
        Vector2? pointer = _viewports ? Wrapped(PrepareViewports(input, io.DisplaySize)) : null;

        // The engine's positions are in logical pixels and so are the interface's, and the one
        // conversion to the screen's happens in the engine. The library reads the framebuffer scale
        // only for how densely to rasterize glyphs and how wide to soften edges (imgui.cpp:4923,
        // :5533 and :8711 at v1.93.1-docking), never to place anything, so it is the window's scale:
        // two places that both moved things by it is how a cursor ends up half a panel away from
        // where it looks.
        io.DisplayFramebufferScale = new Vector2(_viewports ? _scale : _density);

        GuiInput.Feed(io, input, typed, keys, _sent, pointer);
        if (_viewports)
        {
            FeedViewportUnderPointer(io);
        }

        TakeFontChanges();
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
        DrawComposition();
        Wrap();
        ImGui.Render();
        TellInputMethod();
        ServeTextures();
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
        RemoveInputMethod();

        _sections?.Dispose();
        _sections = null;
    }

    /// <summary>
    /// Turns a frame of Dear ImGui's draw data into the engine's three spans.
    /// </summary>
    /// <remarks>
    /// The library keeps one vertex and index buffer per draw list, with indices local to the list, and
    /// the engine takes one of each per frame. So the lists are concatenated and each index gets its
    /// list's base added, which is also where a command's own vertex offset is applied, as the renderer
    /// flag above promised. Vertices are copied, not converted, since <see cref="PaintVertex"/> has the
    /// library's vertex layout, making it one memory move per list. Indices are converted, from the
    /// library's 16 bits to the engine's 32, since the base is added anyway.
    /// </remarks>
    private void Flatten(ImDrawDataPtr data)
    {
        _vertexCount = 0;
        _indexCount = 0;
        _batchCount = 0;

        if (!data.Valid || data.CmdLists.Size == 0)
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

        for (int list = 0; list < data.CmdLists.Size; list++)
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
                    Texture: (uint)command.GetTexID());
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
