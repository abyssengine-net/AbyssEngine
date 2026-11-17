namespace Abyss.Editor.Gui;

/// <summary>
/// How a <see cref="GuiRuntime"/> should be set up.
/// </summary>
/// <remarks>
/// Everything here is a decision somebody could reasonably want to make differently. What is not
/// here is anything the engine would have to agree with — the interface's arrangement, its
/// styling and its font are the editor's business and reach the engine as triangles either way.
/// </remarks>
public sealed record GuiOptions
{
    /// <summary>
    /// The TrueType file the interface is drawn with.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Required, and deliberately not defaulted.</b> Dear ImGui falls back to a built-in bitmap
    /// font when none is given, and that fallback is the single most recognizable thing about an
    /// interface that has not been finished — it would render perfectly, look like a debug
    /// overlay, and produce no error anywhere. A missing file is a startup failure instead.
    /// </para>
    /// <para>
    /// <b>A variable font is rendered at its default instance.</b> The rasterizer Dear ImGui ships
    /// reads the glyph outlines and does not apply a variation axis, so a weight-variable file
    /// comes out at whatever its default weight is. For Roboto that is Regular, which is what an
    /// editor wants; for a file whose default is Thin or Black it would be a surprise.
    /// </para>
    /// </remarks>
    public required string FontPath { get; init; }

    /// <summary>
    /// Phosphor's filled font, whose glyphs <see cref="Icons"/> names, or null for an interface with
    /// no icons.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Merged into the text font rather than loaded beside it</b>, as Dear ImGui's own advice
    /// for icon fonts has it (Dear ImGui 1.91.6, <c>docs/FONTS.md</c>, "Using Icon Fonts"). An icon
    /// is then a character: it goes in any label, takes the color the text is drawn in — a
    /// warning's yellow, a disabled button's gray — and is sharp at any scale, because it is
    /// rasterized at the physical size the text is.
    /// </para>
    /// <para>
    /// <b>Only the icons <see cref="Icons"/> names are rasterized</b>, not the 1,530 the file has,
    /// so the atlas grows by what the editor draws.
    /// </para>
    /// <para>
    /// A path that names nothing is a startup failure, for the reason <see cref="FontPath"/> is:
    /// an interface drawn without its icons would render, and every button that is only an icon
    /// would be an empty box.
    /// </para>
    /// </remarks>
    public string? IconFontPath { get; init; }

    /// <summary>
    /// Faces merged into <see cref="FontPath"/>'s for the scripts it has no letters of, in the order
    /// they are tried; see <see cref="FallbackFont"/>. One whose file is not there is passed over, as a
    /// system's font may not be.
    /// </summary>
    public IReadOnlyList<FallbackFont> FallbackFonts { get; init; } = [];

    /// <summary>How tall the font is, in logical pixels.</summary>
    public float FontSize { get; init; } = 16f;

    /// <summary>
    /// How many physical pixels there are per logical pixel.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The font atlas is rasterized at <see cref="FontSize"/> times this, and the interface is
    /// then laid out in logical pixels as though it were not — so text is sharp on a display that
    /// scales without every panel in the editor being measured in a different unit.
    /// </para>
    /// <para>
    /// Supplied by the caller, and one where it is not.
    /// </para>
    /// </remarks>
    public float DpiScale { get; init; } = 1f;

    /// <summary>Whether panels can be docked into each other and into the window.</summary>
    public bool Docking { get; init; } = true;

    /// <summary>
    /// Whether a panel dragged out of the window becomes a window of its own.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Dear ImGui's multi-viewport mode: a panel pulled past the edge of the main window gets an
    /// operating-system window the engine opens for it, which can go on another monitor, and goes
    /// back inside when it is docked again. Off, a panel torn off stays a floating window inside
    /// the main one.
    /// </para>
    /// <para>
    /// <b>On Windows, macOS and Linux (X11)</b>, and quietly off elsewhere. What it needs from the
    /// platform that the engine does not give it is where the cursor is on the desktop; see
    /// <c>Desktop</c>, <c>MacDesktop</c> and <c>X11Desktop</c>.
    /// </para>
    /// </remarks>
    public bool Viewports { get; init; }

    /// <summary>
    /// Whether every floating panel is a window of its own — even one wholly inside the main
    /// window — rather than only one that hangs off its edge. Only with <see cref="Viewports"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why an editor wants it.</b> Left off, Dear ImGui <i>merges</i> a floating panel that
    /// fits inside the main window into it (<c>ConfigViewportsNoAutoMerge</c>, <c>imgui.h</c> at
    /// <c>v1.91.6-docking</c>, line 2324): it is drawn as part of the main window and is not a
    /// window at all. A panel that hangs off the edge is one, and is owned by the main window — so
    /// it is always above the main window, and so above every panel merged into it, whichever was
    /// clicked last. Two panels floating over the editor then stack by where they happen to be
    /// rather than by which was used last.
    /// </para>
    /// <para>
    /// On, every floating panel is an operating-system window, and they stack as windows do: a
    /// panel pulled out of the dock is a window, wherever it is put down. Tooltips, menus and popups
    /// are not affected; the library leaves them merged (<c>imgui.cpp</c>, lines 15593 to 15603).
    /// </para>
    /// </remarks>
    public bool FloatingPanelsAreWindows { get; init; }

    /// <summary>
    /// Lines of the caller's own to keep in the layout file; see <see cref="LayoutSection"/>.
    /// </summary>
    /// <remarks>
    /// Registered before the file is loaded, which is the only time it is read. With no
    /// <see cref="LayoutPath"/> they are still asked for and given nothing, so a caller behaves the
    /// same with or without a file.
    /// </remarks>
    public IReadOnlyList<LayoutSection> LayoutSections { get; init; } = [];

    /// <summary>
    /// Where the arrangement of panels is remembered, or null to remember nothing.
    /// </summary>
    /// <remarks>
    /// Dear ImGui writes this itself, on its own schedule. Null is right for a test and for a
    /// sample; an editor gives it a real path so that a layout somebody arranged is still there
    /// tomorrow.
    /// </remarks>
    public string? LayoutPath { get; init; }

    /// <summary>
    /// Windows whose names have changed since a layout was saved: the name then, and the name now.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Dear ImGui keeps a window's place under its name, and the tab in front of a dock under an
    /// identity worked out from that name, so a window renamed without this would come back
    /// floating, wherever the library puts a window it has never seen. With it, a file saved
    /// before the change is read as if it had been saved after: each window keeps its dock, its
    /// place in the dock's tabs, and whether it was the one in front. See
    /// <see cref="Layout.Renamed"/>.
    /// </para>
    /// <para>
    /// Only the window. Whatever else the library kept inside it, such as the widths of a table's
    /// columns, was kept under identities worked out from the window's and the library's own
    /// names for what is inside, and starts again as it would for a new window.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<string, string>? RenamedWindows { get; init; }

    /// <summary>
    /// The arrangement to start from when <see cref="LayoutPath"/> names nothing yet.
    /// </summary>
    /// <remarks>
    /// An ini document in Dear ImGui's own format. It is a string rather than code because the
    /// API that builds a dock tree programmatically is internal and is not exposed by the binding
    /// — so the honest way to ship a default layout is to ship the file the library would have
    /// written.
    /// </remarks>
    public string? DefaultLayout { get; init; }

    /// <summary>
    /// Where what the interface copies goes, and what it pastes comes from: a clipboard of its own
    /// unless it is given another.
    /// </summary>
    /// <remarks>
    /// Of its own because a test copies too, and the platform's is the person's running it. The
    /// editor gives it <see cref="PlatformClipboard"/>, so a value copied in it pastes into any
    /// program, and what any program copied pastes into it.
    /// </remarks>
    public ITextClipboard Clipboard { get; init; } = new OwnClipboard();
}
