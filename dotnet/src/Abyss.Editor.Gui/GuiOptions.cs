namespace Abyss.Editor.Gui;

/// <summary>
/// How a <see cref="GuiRuntime"/> should be set up.
/// </summary>
/// <remarks>
/// Everything here is a decision somebody could reasonably want to make differently. What is not
/// here is anything the engine would have to agree with - the interface's arrangement, its
/// styling and its font are the editor's business and reach the engine as triangles either way.
/// </remarks>
public sealed record GuiOptions
{
    /// <summary>
    /// The TrueType file the interface is drawn with.
    /// </summary>
    /// <remarks>
    /// Required, with no default: without one Dear ImGui falls back to its built-in bitmap font, which
    /// renders without error and looks like a debug overlay, so a missing file fails at startup instead.
    /// A variable font renders at its default instance, since Dear ImGui's rasterizer applies no variation
    /// axis; for Roboto that is Regular.
    /// </remarks>
    public required string FontPath { get; init; }

    /// <summary>
    /// Phosphor's filled font, whose glyphs <see cref="Icons"/> names, or null for an interface with no
    /// icons.
    /// </summary>
    /// <remarks>
    /// It is merged into the text font, as Dear ImGui advises for icon fonts (Dear ImGui 1.93.1,
    /// <c>docs/FONTS.md</c>, "Using Icon Fonts"), so an icon is a character: it fits in any label, takes
    /// the text's color (a warning's yellow, a disabled button's gray), and is sharp at any scale, being
    /// rasterized at the text's physical size. Only the icons <see cref="Icons"/> names are rasterized,
    /// not the file's 1,530. A path that names nothing fails at startup, as for <see cref="FontPath"/>,
    /// since without icons every icon-only button would be an empty box.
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
    /// then laid out in logical pixels as though it were not - so text is sharp on a display that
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
    /// Dear ImGui's multi-viewport mode: a panel pulled past the main window's edge gets a system window
    /// the engine opens for it, which can go on another monitor and returns inside when docked again; off,
    /// a torn-off panel floats inside the main window. It works on Windows, macOS and Linux (X11) and is
    /// quietly off elsewhere, since it needs the cursor's desktop position, which the engine does not
    /// give; see <c>Desktop</c>, <c>MacDesktop</c> and <c>X11Desktop</c>.
    /// </remarks>
    public bool Viewports { get; init; }

    /// <summary>
    /// Whether every floating panel is its own window, even one wholly inside the main window, not only
    /// one hanging off its edge. Only with <see cref="Viewports"/>.
    /// </summary>
    /// <remarks>
    /// Off, Dear ImGui merges a floating panel that fits inside the main window into it
    /// (<c>ConfigViewportsNoAutoMerge</c>, <c>imgui.h</c> at <c>v1.93.1-docking</c>, line 2587), so it is
    /// drawn as part of the main window. A panel hanging off the edge is a window owned by the main one,
    /// so it is always above every merged panel, whichever was clicked last, and two floating panels stack
    /// by position instead of by use. On, every floating panel is a system window and they stack as
    /// windows do. Tooltips, menus and popups stay merged (<c>imgui.cpp</c>, lines 17106 to 17116).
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
    /// The arrangement to start from when <see cref="LayoutPath"/> names nothing yet.
    /// </summary>
    /// <remarks>
    /// An ini document in Dear ImGui's own format. It is a string rather than code because the
    /// API that builds a dock tree programmatically is internal and is not exposed by the binding -
    /// so the honest way to ship a default layout is to ship the file the library would have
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
