using System.Globalization;
using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The editor's panels, drawn.
/// </summary>
/// <remarks>
/// The panels only draw; behavior is in <c>Abyss.Editor.ViewModels</c>, which references no UI library
/// and is tested without one (a selection surviving a refresh, a value not moved while typed, an edit
/// landing at the right byte offset, what a search matches). The default arrangement
/// (<see cref="Arrange"/>) puts the hierarchy on the left, the Inspector full height on the right, the
/// Project, Logs, Audio and Animator tabs along the bottom, and the Scene and Game panels in the
/// middle; any change a person makes is remembered.
/// </remarks>
internal sealed partial class Panels
{
    /// <summary>How tall the line along the bottom is, in logical pixels.</summary>
    private const float StatusHeight = 26f;

    /// <summary>
    /// The panel titles, which are also how Dear ImGui knows each panel, after the icon its tab
    /// shows; see <see cref="Label"/>.
    /// </summary>
    internal const string Hierarchy = "Hierarchy";
    internal const string Inspector = "Inspector";
    internal const string Project = "Project";
    internal const string Logs = "Logs";
    internal const string Audio = "Audio";
    internal const string Animator = "Animator";

    /// <summary>The Style Sheets panel, which lists a stylesheet's rules for the Inspector to edit.</summary>
    internal const string StyleSheetsPanel = "Style Sheets";
    internal const string SpriteEditorPanel = "Sprite Editor";

    /// <summary>The Animation window, which edits a clip on a timeline.</summary>
    internal const string AnimationPanel = "Animation";
    internal const string Viewport = "Scene";
    internal const string Game = "Game";

    /// <summary>The paint texture the game's cameras draw into, which the Game panel shows.</summary>
    /// <remarks>After the font atlas, which is <see cref="GuiRuntime.FontTexture"/>, the only other one.</remarks>
    internal const uint GameTexture = 2;

    /// <summary>The paint texture a texture's preview is shown in, under its import settings; see <see cref="UploadTexture"/>.</summary>
    internal const uint PreviewTexture = 3;

    /// <summary>
    /// The first of the paint textures the Project Settings window shows the game's icon in: the
    /// slot's, its three sizes beside it, then each of the Windows executable's sizes.
    /// </summary>
    internal const uint IconTextures = 4;

    /// <summary>
    /// The paint texture a model's preview camera draws into, which the model's inspector shows: after
    /// the icons' eleven.
    /// </summary>
    internal const uint ModelTexture = 15;

    /// <summary>The paint texture the Sprite Editor draws the image it cuts in: after the model preview's.</summary>
    internal const uint SpriteEditorTexture = 16;

    /// <summary>How wide the Project panel's folder tree is until somebody drags it, in logical pixels.</summary>
    internal const float DefaultTreeWidth = 200f;

    /// <summary>The narrowest and the widest the folder tree can be dragged to.</summary>
    private const float LeastTreeWidth = 120f;
    private const float MostTreeWidth = 420f;

    /// <summary>How wide the bar between the folder tree and the contents is, which is what is dragged.</summary>
    private const float TreeSplitterWidth = 5f;

    /// <summary>How wide the Project panel's search box is, when the panel has room for it.</summary>
    private const float ProjectSearchWidth = 260f;

    /// <summary>How wide the Project panel's icon size slider is.</summary>
    private const float IconSliderWidth = 120f;

    /// <summary>The least width of an icon's tile, which is what fits two lines of a name under a small icon.</summary>
    private const float TileLeast = 76f;

    /// <summary>The room in a tile above its icon, between the icon and the name, and below the name.</summary>
    private const float TileAbove = 6f;
    private const float TileBetween = 5f;
    private const float TileBelow = 5f;

    /// <summary>The gap between two tiles.</summary>
    private const float TileGap = 2f;

    /// <summary>How many lines a name has under its icon before it is cut.</summary>
    private const int NameLinesMost = 2;

    /// <summary>
    /// What color a folder's icon is drawn in, in the Project panel: amber, #D9B36B.
    /// </summary>
    /// <remarks>
    /// Warm, so the folders make the panel look alive; softer than <see cref="WarningColor"/>, so a
    /// folder does not read as a warning.
    /// </remarks>
    internal static readonly Vector4 FolderColor = new(217f / 255f, 179f / 255f, 107f / 255f, 1f);

    /// <summary>
    /// What color a C# file's icon is drawn in, in the Project panel: sage green, #8FC27A.
    /// </summary>
    /// <remarks>
    /// So C# files are easy to pick out beside the amber folders. As light and as muted as
    /// <see cref="FolderColor"/>, so neither stands out over the other.
    /// </remarks>
    internal static readonly Vector4 ScriptColor = new(143f / 255f, 194f / 255f, 122f / 255f, 1f);

    /// <summary>What color a shader's icon is drawn in, in the Project panel: violet, #B48EF0.</summary>
    /// <remarks>
    /// As light as the amber folders and the green scripts and apart from both, so a game's three
    /// kinds of file are told apart at a glance.
    /// </remarks>
    internal static readonly Vector4 ShaderColor = new(180f / 255f, 142f / 255f, 240f / 255f, 1f);

    /// <summary>What color a material file's icon is drawn in, in the Project panel: sky, #6FB7F0.</summary>
    /// <remarks>
    /// As light as the amber folders, the green scripts and the violet shaders, and apart from all three.
    /// </remarks>
    internal static readonly Vector4 MaterialColor = new(111f / 255f, 183f / 255f, 240f / 255f, 1f);

    /// <summary>What color a data asset's icon is drawn in, in the Project panel: saffron, #E8C14E.</summary>
    /// <remarks>Apart from the other files' colors, with Phosphor's blueprint.</remarks>
    internal static readonly Vector4 DataAssetColor = new(232f / 255f, 193f / 255f, 78f / 255f, 1f);

    /// <summary>What color a sound clip's icon is drawn in, in the Project panel: coral, #F0826E.</summary>
    /// <remarks>
    /// As light as the amber folders, the green scripts, the violet shaders and the sky materials, and
    /// apart from them all.
    /// </remarks>
    internal static readonly Vector4 AudioColor = new(240f / 255f, 130f / 255f, 110f / 255f, 1f);

    /// <summary>What color an animator controller's icon is drawn in, in the Project panel and the Animator panel: rose, #E07CB4.</summary>
    /// <remarks>As light as the other files' colors and apart from them.</remarks>
    internal static readonly Vector4 ControllerColor = new(224f / 255f, 124f / 255f, 180f / 255f, 1f);

    /// <summary>What color a UI document's icon is drawn in, in the Project panel and its slot: lime, #C8DE64.</summary>
    internal static readonly Vector4 UiDocumentColor = new(200f / 255f, 222f / 255f, 100f / 255f, 1f);

    /// <summary>What color a stylesheet's icon is drawn in, in the Project panel and its slots: cornflower, #6E92F5.</summary>
    internal static readonly Vector4 StyleSheetColor = new(110f / 255f, 146f / 255f, 245f / 255f, 1f);

    /// <summary>What color a string table's icon is drawn in, in the Project panel: orchid, #D98BE8.</summary>
    internal static readonly Vector4 StringTableColor = new(217f / 255f, 139f / 255f, 232f / 255f, 1f);

    /// <summary>What color a localized asset's globe is drawn in, in the Project panel and its slots: turquoise, #56D4C4.</summary>
    internal static readonly Vector4 LocalizedColor = new(86f / 255f, 212f / 255f, 196f / 255f, 1f);

    /// <summary>What color a crate's Rust is drawn in, its code and its manifest, in the Project panel: Rust's orange, #DEA584.</summary>
    /// <remarks>The color code hosts show Rust in, light beside the amber folders.</remarks>
    internal static readonly Vector4 RustColor = new(222f / 255f, 165f / 255f, 132f / 255f, 1f);

    /// <summary>What color a script of a game's page is drawn in, in the Project panel: JavaScript's yellow, #F1E05A.</summary>
    /// <remarks>As Rust's is: the color code hosts show JavaScript in, lighter and greener than the amber folders and data assets.</remarks>
    internal static readonly Vector4 WebScriptColor = new(241f / 255f, 224f / 255f, 90f / 255f, 1f);

    /// <summary>What a state's row is lit with while its layer plays it.</summary>
    private static readonly Vector4 PlayingRow = new(0.16f, 0.27f, 0.42f, 0.85f);

    /// <summary>What a state's dot is lit with while its condition holds.</summary>
    private static readonly Vector4 HoldsColor = new(0.55f, 0.86f, 0.58f, 1f);

    /// <summary>
    /// What color a prefab is drawn in: its file's icon in the Project panel, and an instance's rows in
    /// the hierarchy, icon and name. Teal, #48C7B4.
    /// </summary>
    /// <remarks>
    /// A color of its own, apart from the sky materials and like nothing else in the panel.
    /// </remarks>
    internal static readonly Vector4 PrefabColor = new(72f / 255f, 199f / 255f, 180f / 255f, 1f);

    /// <summary>What a scene's heading says it is loading or unloading in: amber, a state still changing.</summary>
    internal static readonly Vector4 LoadingColor = new(232f / 255f, 196f / 255f, 106f / 255f, 1f);

    /// <summary>What a scene's heading says the game holds it ready in: green.</summary>
    internal static readonly Vector4 HeldColor = new(140f / 255f, 219f / 255f, 148f / 255f, 1f);

    /// <summary>What a file the engine cannot read is written in, and its icon drawn in.</summary>
    internal static readonly Vector4 FaintText = new(0.55f, 0.58f, 0.64f, 1f);

    /// <summary>What the Project panel's empty search box says, with the syntax spelled out as the hierarchy's is.</summary>
    internal const string ProjectSearchHint = Icons.MagnifyingGlass + " Search: name, t:Image";

    /// <summary>What the Project panel's search box understands, as its tooltip says it.</summary>
    private const string ProjectSearchSyntax =
        "Looks through every folder. Every word has to be in a file's name, and t: says what it is: " +
        "t:image, t:model or t:scene.";

    /// <summary>The longest name the inspector's field takes, in bytes. Longer than any worth typing.</summary>
    private const uint NameLimit = 256;

    /// <summary>What a drag inside the project browser is called to the library: an item of the browser's.</summary>
    private const string AssetPayload = "abyss-project-item";

    /// <summary>Whether a drag of <paramref name="payload"/> was let go of on the drop target begun last.</summary>
    private static unsafe bool Dropped(string payload) => ImGui.AcceptDragDropPayload(payload).NativePtr != null;

    /// <summary>What a drag inside the hierarchy is called to the library: one of its rows.</summary>
    private const string EntityPayload = "abyss-hierarchy-entity";

    /// <summary>How many of the rows dragged the pointer names.</summary>
    private const int DraggedNamed = 10;

    /// <summary>The title of the question that comes before a delete.</summary>
    internal const string DeleteTitle = "Delete##project";

    /// <summary>The title of the question that comes before what would lose the open scene's changes.</summary>
    internal const string SaveTitle = "Save Changes##scene";

    /// <summary>What the question about import settings left not applied is called.</summary>
    internal const string ApplyTitle = "Unapplied Import Settings##leaving";

    /// <summary>What the question after Create Localized Asset is called.</summary>
    internal const string LocalizedTitle = "Localized Asset##uses";

    /// <summary>The title of File > New Scene's window.</summary>
    internal const string NewSceneTitle = "New Scene##scene";

    /// <summary>What the question about the open project's engine version is known as, whichever way it is headed.</summary>
    internal const string VersionTitle = "###project-version";

    /// <summary>What the question about restarting the editor for the game's changed Rust is known as.</summary>
    internal const string RestartTitle = "###editor-restart";

    /// <summary>What the question about a scene's backup, asked as the scene opens, is known as.</summary>
    internal const string BackupTitle = "###scene-backup";

    /// <summary>What the question about the open scene's file written by something else is known as.</summary>
    internal const string SceneChangedTitle = "###scene-changed";

    /// <summary>What the question asked as instances are dropped on a folder to be made prefabs is known as.</summary>
    internal const string PrefabQuestionTitle = "###make-prefab";

    /// <summary>How much of the Logs panel the details of a picked line take, until somebody drags.</summary>
    internal const float DefaultDetailsShare = 0.5f;

    /// <summary>The least and the most of the Logs panel the details can be dragged to take.</summary>
    private const float LeastDetailsShare = 0.1f;
    private const float MostDetailsShare = 0.9f;

    /// <summary>How tall the bar between the lines and their details is, which is what is dragged.</summary>
    private const float SplitterHeight = 6f;

    /// <summary>
    /// The line along the bottom's own background, a dark blue off the interface's accent.
    /// </summary>
    /// <remarks>
    /// With the panels' background the line read as one more row of the Project panel, and where the
    /// panels stopped could not be seen. A color of its own, and a rule along its top edge, make it
    /// the frame of the window rather than part of what is in it, as VS Code's status bar reads.
    /// </remarks>
    private static readonly Vector4 StatusBackground = new(0.11f, 0.19f, 0.31f, 1f);

    /// <summary>What a warning is written in: amber.</summary>
    internal static readonly Vector4 WarningColor = new(0.96f, 0.78f, 0.32f, 1f);

    /// <summary>A clip's film strip: amber-orange, apart from a folder's amber and a prefab's teal.</summary>
    internal static readonly Vector4 ClipColor = new(0.89f, 0.61f, 0.42f, 1f);

    /// <summary>A curve on a clip's timeline: sage green, its line and its keys.</summary>
    private static readonly Vector4 CurveColor = new(0.55f, 0.86f, 0.58f, 1f);

    /// <summary>An event on a clip's timeline: amber, as its lightning.</summary>
    private static readonly Vector4 EventColor = new(0.96f, 0.78f, 0.32f, 1f);

    /// <summary>A sync marker on a clip's timeline: blue, as the playhead it lines a fade up by.</summary>
    private static readonly Vector4 SyncColor = new(0.478f, 0.729f, 1f, 1f);

    /// <summary>A clip timeline's playhead: the accent's lighter blue, as a turning wheel's.</summary>
    private static readonly Vector4 PlayheadColor = new(0.478f, 0.725f, 1f, 1f);

    /// <summary>Record, and the ruler while it is on: what is changed becomes a key, as a red light says.</summary>
    private static readonly Vector4 RecordColor = new(0.93f, 0.33f, 0.33f, 1f);

    /// <summary>What an error is written in.</summary>
    private static readonly Vector4 ErrorColor = new(1.00f, 0.46f, 0.43f, 1f);

    /// <summary>What turns while a texture imports: the interface's accent, #7AB9FF.</summary>
    private static readonly Vector4 TurningColor = new(0.478f, 0.725f, 1f, 1f);

    /// <summary>The Logs panel's filters, in the order its buttons are.</summary>
    private static readonly (LogSeverity Severity, string Name)[] Severities =
    [
        (LogSeverity.Info, "Info"),
        (LogSeverity.Warning, "Warning"),
        (LogSeverity.Error, "Error"),
    ];

    /// <summary>
    /// The panels as the Window menu lists them, with the icon each has on its tab and in the menu,
    /// the SF Symbol each has in a Mac's menu bar, and the shortcut that opens each.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The log's panel is Logs, for the lines it holds. Animation and Animator are side by side: a
    /// clip's keys and the states that play it are worked on together.
    /// </para>
    /// <para>
    /// Each panel's icon is shown on its tab and beside its name in the Window menu; its symbol is
    /// the same picture as the system draws it, beside its name in the Window menu of a Mac's menu bar.
    /// </para>
    /// </remarks>
    private static readonly (string Title, string Icon, string Symbol, string Shortcut, ImGuiKey Chord)[] WindowMenu =
    [
        (Viewport, Icons.CubeFocus, "cube.transparent", "Ctrl+1", ImGuiKey.ModCtrl | ImGuiKey._1),
        (Game, Icons.GameController, "gamecontroller", "Ctrl+2", ImGuiKey.ModCtrl | ImGuiKey._2),
        (Inspector, Icons.Wrench, "wrench.adjustable", "Ctrl+3", ImGuiKey.ModCtrl | ImGuiKey._3),
        (Hierarchy, Icons.TreeView, "list.bullet.indent", "Ctrl+4", ImGuiKey.ModCtrl | ImGuiKey._4),
        (Project, Icons.FolderOpen, "folder", "Ctrl+5", ImGuiKey.ModCtrl | ImGuiKey._5),
        (Logs, Icons.Scroll, "scroll", "Ctrl+Shift+C", ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.C),
        (Audio, Icons.Faders, "slider.vertical.3", "Ctrl+8", ImGuiKey.ModCtrl | ImGuiKey._8),
        (AnimationPanel, Icons.FilmStrip, "film", "Ctrl+6", ImGuiKey.ModCtrl | ImGuiKey._6),
        (Animator, Icons.PersonSimpleRun, "figure.run", "Ctrl+9", ImGuiKey.ModCtrl | ImGuiKey._9),
        (SpriteEditorPanel, Icons.SquaresFour, "square.grid.2x2", "Ctrl+7", ImGuiKey.ModCtrl | ImGuiKey._7),
        (StyleSheetsPanel, Icons.FileCss, "paintbrush", string.Empty, ImGuiKey.None),
        (TilePalettePanel, Icons.Palette, "paintpalette", string.Empty, ImGuiKey.None),
        (ProfilerPanel, Icons.Gauge, "gauge.with.dots.needle.67percent", string.Empty, ImGuiKey.None),
        (LocalizationPanel, Icons.Translate, "character.bubble", string.Empty, ImGuiKey.None),
        (VersionControlPanel, Icons.GitBranch, "arrow.triangle.branch", string.Empty, ImGuiKey.None),
    ];

    /// <summary>
    /// What a panel's tab says, and what it is called to Dear ImGui: its icon and title, and after
    /// <c>###</c> the title alone.
    /// </summary>
    /// <remarks>
    /// The library draws a window's name up to <c>###</c> and knows the window by what follows,
    /// so the icon is only drawn. The layout file keeps the window under <c>###</c> and its title.
    /// </remarks>
    /// <param name="title">One of the titles above.</param>
    internal static string Label(string title) => $"{IconOf(title)} {title}###{title}";

    /// <summary>The icon a panel's tab and its Window menu item show.</summary>
    /// <param name="title">One of the titles above.</param>
    internal static string IconOf(string title) => WindowMenu.First(panel => panel.Title == title).Icon;

    /// <summary>Every panel's title, in the Window menu's order.</summary>
    internal static IReadOnlyList<string> PanelTitles { get; } = [.. WindowMenu.Select(panel => panel.Title)];

    /// <summary>How long a search may be. Longer than any entity name worth typing.</summary>
    private const uint SearchLimit = 128;

    /// <summary>
    /// What an empty search box says: a magnifying glass, then the syntax spelled out.
    /// </summary>
    internal const string SearchHint = Icons.MagnifyingGlass + " Search: name, t:Component";

    /// <summary>What the search box understands, as its tooltip lists it.</summary>
    private static readonly (string Typed, string Means)[] SearchSyntax =
    [
        ("cube", "a name with 'cube' in it"),
        ("#412", "entity 412"),
        ("t:spin", "carries a component with 'spin' in its name"),
        ("t=Transform", "carries exactly that component"),
        ("t:spin cube", "every word has to hold"),
    ];

    /// <summary>How big the table of <see cref="SearchSyntax"/> is, measured before it is drawn.</summary>
    /// <remarks>
    /// A column is as wide as its widest line, with a cell's padding on both sides, and a row as
    /// tall as a line with the same above and below. Rounded up rather than down where the library's
    /// arithmetic differs, since a tooltip placed as if it were a little bigger still fits.
    /// </remarks>
    private static Vector2 SyntaxSize()
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float typed = 0f;
        float means = 0f;

        foreach ((string each, string meaning) in SearchSyntax)
        {
            typed = MathF.Max(typed, ImGui.CalcTextSize(each).X);
            means = MathF.Max(means, ImGui.CalcTextSize(meaning).X);
        }

        float row = ImGui.GetTextLineHeight() + (style.CellPadding.Y * 2f);
        return new Vector2(typed + means + (style.CellPadding.X * 4f), row * SearchSyntax.Length);
    }

    private readonly EditorViewModel _editor;

    private uint _dockspace;
    private bool _arranged;

    /// <summary>Whether somebody asked for the default arrangement since it was last built.</summary>
    private bool _reset;

    /// <summary>The panels somebody closed, by title. Every panel is open until then.</summary>
    private readonly HashSet<string> _closed = new(StartClosed.Select(panel => panel.Panel), StringComparer.Ordinal);

    /// <summary>The panels drawn with something visible this frame; a panel behind another's tab is not.</summary>
    private readonly HashSet<string> _showing = new(StringComparer.Ordinal);

    /// <summary>The dock node each panel drawn this frame is in.</summary>
    private readonly Dictionary<string, uint> _docks = new(StringComparer.Ordinal);

    /// <summary>Where each panel drawn this frame is, corner and size, in the interface's coordinates.</summary>
    private readonly Dictionary<string, (Vector2 Corner, Vector2 Size)> _places = new(StringComparer.Ordinal);

    /// <summary>
    /// The dock node the Project panel was last in, which is where a Logs panel with no place of
    /// its own goes; see <see cref="DrawLogs"/>.
    /// </summary>
    private uint _projectDock;

    /// <summary>Whether the Project panel was in front when it was last drawn, rather than a tab behind another.</summary>
    private bool _projectVisible;

    /// <summary>Which of the Project panel's pings it has scrolled to; see <see cref="ProjectViewModel.Pings"/>.</summary>
    private int _pingScrolled;

    /// <summary>When the Project panel last marked what a slot's click showed, in the library's seconds.</summary>
    private double _pingedAt = double.NegativeInfinity;

    /// <summary>How long the Project panel marks what a slot's click showed, fading, in seconds.</summary>
    private const double PingSeconds = 1.5;

    /// <summary>
    /// The dock node the Logs panel was last in, which is where an Audio panel with no place of its
    /// own goes; see <see cref="DrawAudio"/>.
    /// </summary>
    private uint _logsDock;

    /// <summary>The bus whose name is being typed, and what is typed so far; null while none is.</summary>
    private (ulong Bus, string Text)? _busDraft;

    /// <summary>The bus whose name is being typed over, or null: for the tests.</summary>
    internal ulong? RenamingBus => _busDraft?.Bus;

    /// <summary>Whether the bus name being typed has had the keyboard yet: it is given it the frame it opens.</summary>
    private bool _busDraftFocused;

    /// <summary>How much of the Logs panel the details take; see <see cref="DrawLogDetails"/>.</summary>
    private float _detailsShare = DefaultDetailsShare;

    /// <summary>How wide the Project panel's folder tree is; see <see cref="DrawTreeSplitter"/>.</summary>
    private float _treeWidth = DefaultTreeWidth;

    /// <summary>The lines each name takes under its icon, at <see cref="_nameWidth"/>; see <see cref="LinesOf"/>.</summary>
    private readonly Dictionary<string, IReadOnlyList<string>> _nameLines = new(StringComparer.Ordinal);
    private float _nameWidth;

    /// <summary>Where the Project panel's items were drawn; see <see cref="PlaceOfProjectItem"/>.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _projectPlaces = new(StringComparer.Ordinal);

    /// <summary>Where the buttons of the question about the open scene's changes were; see <see cref="PlaceOfSaveButton"/>.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _savePlaces = new(StringComparer.Ordinal);

    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _applyPlaces = new(StringComparer.Ordinal);

    /// <summary>Where the New Scene window's templates and buttons were; see <see cref="PlaceOfNewScene"/>.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _newScenePlaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _versionPlaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _restartPlaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _backupPlaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _sceneChangedPlaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _prefabQuestionPlaces = new(StringComparer.Ordinal);

    /// <summary>Where the inspector's buttons for what is picked of each kind were; see <see cref="PlaceOfPickedKind"/>.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _kindPlaces = new(StringComparer.Ordinal);

    /// <summary>Where the inspector's section headers were, by the code's name; see <see cref="PlaceOfSection"/>.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _sectionPlaces = new(StringComparer.Ordinal);

    /// <summary>Where a material's Shader list and asset slots were, and what their buttons list; see <see cref="PlaceOfMaterialItem"/>.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _inspectorPlaces = new(StringComparer.Ordinal);

    /// <summary>Keeps where the item just drawn is in <paramref name="places"/>, by <paramref name="key"/>, for the tests to find it.</summary>
    private static void Placed<TKey>(Dictionary<TKey, (Vector2 Min, Vector2 Max)> places, TKey key)
        where TKey : notnull =>
        places[key] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    /// <summary>The Project panel's textures drawn importing this frame, by their paths; see <see cref="ShowsImporting"/>.</summary>
    private readonly HashSet<string> _importing = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The texture importer, or the importer's image, whose preview was uploaded last, and which picture of it.</summary>
    private object? _previewOf;
    private int _previewVersion;
    private bool _previewShown;

    /// <summary>Whether a model's preview was drawn this frame, which keeps the model it shows.</summary>
    private bool _previewFollowed;

    /// <summary>Whether a material's preview was drawn this frame; one not drawn lets go of the material it showed.</summary>
    private bool _materialPreviewFollowed;

    /// <summary>Whether a sound clip's inspector was drawn this frame, which its sound follows; see <see cref="DrawSound"/>.</summary>
    private bool _soundFollowed;

    /// <summary>Whether a store page's playlist was drawn this frame; see <see cref="DrawGallerySounds"/>.</summary>
    private bool _storeSoundsFollowed;

    /// <summary>Whether a store page's video was drawn this frame; see <see cref="DrawGalleryVideo"/>.</summary>
    private bool _storeVideoFollowed;
    private bool _storeModelFollowed;

    /// <summary>Where the Add Component list's lines were, by the component's name; see <see cref="PlaceOfAddable"/>.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _addablePlaces = new(StringComparer.Ordinal);

    /// <summary>What is being dragged in the project browser, which the library's payload stands for, found as the drag began.</summary>
    private IReadOnlyList<ProjectItemViewModel>? _dragging;

    /// <summary>What was let go of on a folder this frame, moved once the panel is drawn; see <see cref="DrawProject"/>.</summary>
    private (IReadOnlyList<ProjectItemViewModel> Items, FolderViewModel Into)? _dropped;

    /// <summary>What a panel left until after the panels were drawn this frame; see <see cref="Later"/>.</summary>
    private Action? _later;

    /// <summary>Whether the Project panel had the keyboard after the hierarchy last did; see <see cref="FilesEdited"/>.</summary>
    private bool _filesLast;

    /// <summary>Whether the Scene panel had the keyboard after the hierarchy and the Project panel last did; see <see cref="TilesEdited"/>.</summary>
    private bool _tilesLast;

    /// <summary>Where the hierarchy's rows were drawn; see <see cref="PlaceOfEntity"/>.</summary>
    private readonly Dictionary<ulong, (Vector2 Min, Vector2 Max)> _entityPlaces = [];

    /// <summary>The row a drag of entities began on, drawn while it goes on wherever it is scrolled to: the library shows a drag's own tooltip only while its source is drawn.</summary>
    private ulong _entityDragRow;

    /// <summary>The row whose menu was open as the last frame ended, drawn wherever it is scrolled to: a row's menu is drawn by the row.</summary>
    private ulong _entityMenuRow;

    /// <summary>The hierarchy's rows being dragged, which the library's payload stands for; see <see cref="HierarchyViewModel.Dragged"/>.</summary>
    private IReadOnlyList<EntityViewModel>? _draggingEntity;

    /// <summary>Where a row was let go of this frame, moved once the rows are drawn; see <see cref="DrawHierarchy"/>.</summary>
    private HierarchyDrop? _droppedEntity;

    /// <summary>What a hierarchy menu asked to make this frame, and under which row, made once the rows are drawn.</summary>
    private (NewEntity What, EntityViewModel? Under)? _creating;

    /// <summary>Where the hierarchy's + button was last drawn, from its top left to its bottom right.</summary>
    private (Vector2 Min, Vector2 Max) _createAt;

    /// <summary>Where each item of a hierarchy menu was drawn, by what it reads, this frame.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _hierarchyItems = new(StringComparer.Ordinal);

    /// <summary>Where the Edit menu and its items that rename and delete were drawn, this frame.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _menuItems = new(StringComparer.Ordinal);

    /// <summary>What a hierarchy menu or key asked for this frame - a rename, a delete - done once the rows are drawn.</summary>
    private Action? _hierarchyLater;

    /// <summary>The row the hierarchy's name box was last drawn for, so the frame it appears for a new one is known.</summary>
    private EntityViewModel? _entityRenameSeen;

    /// <summary>The row the hierarchy's name box was given the keyboard for, so it is given it the first frame it is drawn.</summary>
    private EntityViewModel? _entityRenameFocused;

    /// <summary>Whether the hierarchy's name box was drawn this frame.</summary>
    private bool _entityRenameDrawn;

    /// <summary>The spacing between controls outside the hierarchy's rows, which meet, for the menus opened among them.</summary>
    private Vector2 _menuSpacing;

    /// <summary>The script's lines last measured, and how wide the widest of them is; see <see cref="DrawScriptText"/>.</summary>
    private IReadOnlyList<string>? _measuredLines;

    private float _widestLine;

    /// <summary>See <see cref="ScriptDrawn"/>.</summary>
    private ScriptDrawing? _scriptDrawn;

    /// <summary>How often the inspector asks whether the script it shows changed, in seconds.</summary>
    private const double ScriptLookEvery = 0.25;

    /// <summary>When it last asked, in the library's seconds.</summary>
    private double _scriptLooked = double.NegativeInfinity;

    /// <summary>
    /// Why the dragged row cannot go where it was over last frame, which what is dragged says; and
    /// the same being found this frame. A second tooltip beside the drag's own would cover it.
    /// </summary>
    private string? _refused;

    private string? _refusing;

    /// <summary>What the rename box was last drawn for, so the frame it appears for a new one is known.</summary>
    private ProjectItemViewModel? _renameSeen;

    /// <summary>What the rename box was given the keyboard for, so it is given it the first frame it is drawn.</summary>
    private ProjectItemViewModel? _renameFocused;

    /// <summary>Where the rename box goes this frame, found while the tree or the contents are drawn.</summary>
    private (Vector2 At, float Width, bool Compact)? _renameAt;

    /// <summary>Whether the rename box was drawn this frame.</summary>
    private bool _renameDrawn;

    /// <summary>
    /// How many bytes of a name the rename box selects the first frame it has the keyboard: the name
    /// up to its extension. Less than zero once done. Static because the box's callback is.
    /// </summary>
    private static int _renameSelect = -1;

    /// <summary>
    /// The line the Logs panel's details showed last frame, so a line picked since is scrolled to.
    /// </summary>
    private LogLineViewModel? _logsPicked;

    /// <summary>
    /// What is in the inspector's name field while somebody is typing in it: committed when they
    /// leave it or press Enter, rather than a rename for every letter.
    /// </summary>
    private string _nameDraft = string.Empty;

    /// <summary>What is typed in the Add Component list's search box.</summary>
    private string _addSearch = string.Empty;

    /// <summary>Whether the Add Component list opened this frame, so its search box takes the keyboard.</summary>
    private bool _addOpening;

    /// <summary>What is typed in a material's Shader list's search box.</summary>
    private string _shaderSearch = string.Empty;

    /// <summary>The color picker open, or null; see <see cref="DrawColor"/>.</summary>
    private ColorPickerViewModel? _picker;

    /// <summary>Whether the picker was drawn this frame: one whose row was not, which went away, closes.</summary>
    private bool _pickerDrawn;

    /// <summary>
    /// What the last picker's sliders were, for an ordinary color and for an HDR one, which are
    /// kept apart and which the next picker opens with; for as long as the editor is open.
    /// </summary>
    private ColorSliders _sliders = ColorSliders.Rgb255;

    /// <inheritdoc cref="_sliders"/>
    private ColorSliders _hdrSliders = ColorSliders.Rgb255;

    /// <summary>The hexadecimal typed so far, while its box has the keyboard.</summary>
    private string _hexDraft = string.Empty;

    /// <summary>Whether the hexadecimal box had the keyboard last frame.</summary>
    private bool _hexTyping;

    /// <summary>How far the mouse moved this frame, as the engine's raw motion says; see <see cref="Draw"/>.</summary>
    private Vector2 _motion;

    /// <summary>Whether the Scene panel's view was drawn this frame: a camera flying in one that was not stops.</summary>
    private bool _viewDrawn;

    /// <summary>When the wheel last changed the camera's speed, in the library's seconds, to say it for a moment.</summary>
    private double _speedChanged = double.NegativeInfinity;

    /// <summary>A panel asked for from the Window menu, to be brought forward as it is next drawn.</summary>
    private string? _focus;
    private ulong _scrollTo;

    /// <summary>A row a key moved the pick to, to scroll to as it is drawn, if it is not on screen.</summary>
    private ulong _keepInView;

    /// <summary>
    /// How far the pointer may go from where the left button went down in the Scene panel's view and
    /// still click, in pixels.
    /// </summary>
    private const float ClickSlack = 6f;

    /// <summary>
    /// Where the left button went down in the Scene panel's view, from its corner, and whether Shift
    /// and Ctrl were held; null while it is up. See <see cref="Click"/>.
    /// </summary>
    private (Vector2 At, bool Shift, bool Ctrl)? _viewPress;

    // A move of the Scene panel's camera the mouse is making, other than flying; see Fly.
    private ViewMove _viewMove;

    // A part of the orientation gizmo pressed, whether with Shift or the middle button, and whether
    // as the second click of two; it is clicked if let go of over the same part.
    private (OrientationPart Part, bool Flat, bool Twice)? _gizmoPress;

    // F was pressed, or a hierarchy row double-clicked: the Scene panel frames what is picked when it
    // next reads where that is.
    private bool _frameAsked;

    /// <summary>Whether the pointer has gone further than a click allows since the left button went down in the view.</summary>
    private bool _viewDragged;

    /// <summary>
    /// What was picked as the left button went down in the Scene panel's view, which a rectangle
    /// dragged from there picks from, and Escape puts back; see <see cref="Box"/>.
    /// </summary>
    private ulong[] _viewBefore = [];

    /// <summary>
    /// The rectangle dragged out in the Scene panel's view, from where the left button went down to
    /// where the pointer last was inside the view, from its corner; null while there is none.
    /// </summary>
    private (Vector2 From, Vector2 To)? _viewBox;

    /// <summary>Whether Escape let go of the rectangle with the button still down, which then does nothing more.</summary>
    private bool _viewBoxEscaped;

    /// <summary>
    /// The rectangle dragged out over the Project panel's empty space, while the button is down;
    /// see <see cref="DragItemBox"/>.
    /// </summary>
    private ItemBox? _itemBox;

    /// <summary>Where the Project panel's items were laid out as they were last drawn; see <see cref="ItemLayout"/>.</summary>
    private ItemLayout? _itemLayout;

    /// <summary>Whether Escape let go of a rectangle over the Project panel this frame, which is all it does then.</summary>
    private bool _itemBoxEscaped;

    /// <summary>
    /// How fast the Project panel's items scroll while a rectangle is dragged past their top or
    /// bottom: each pixel the pointer is beyond the edge scrolls this many a second.
    /// </summary>
    private const float BoxScrollRate = 12f;

    /// <summary>
    /// The inside of a rectangle dragged out to pick, in the Scene panel and over the Project
    /// panel's items: the interface's accent, faint, so what is under it still shows.
    /// </summary>
    internal static readonly Vector4 BoxFill = new(0.48f, 0.73f, 1.00f, 0.15f);

    /// <summary>Its edge, a pixel wide: the accent, nearly whole.</summary>
    internal static readonly Vector4 BoxEdge = new(0.48f, 0.73f, 1.00f, 0.85f);

    /// <summary>How big a light's or a camera's icon is in the Scene panel's view, in logical pixels.</summary>
    private const float IconSize = GuiRuntime.MarkIconSize;

    /// <summary>How thick the outline of what is picked is, in logical pixels; drawn outside what it goes round.</summary>
    private const float OutlineWidth = 2f;

    /// <summary>How thick the lines of a picked light's or camera's shape are, in logical pixels.</summary>
    private const float ShapeWidth = 1.5f;

    /// <summary>The lights and cameras marked in the Scene panel's view as it was last drawn, whose icons a click there picks.</summary>
    private IReadOnlyList<SceneMarker> _markers = [];

    /// <summary>The joints whose bones the Scene panel's view drew as it was last drawn, which a click there picks; none while its bones are off.</summary>
    private IReadOnlyList<SceneBone> _bones = [];

    /// <summary>The joint whose bone or dot is under the pointer in the Scene panel's view; zero for none.</summary>
    private ulong _boneHover;

    /// <summary>How thick the lines of a skin's bones are, in logical pixels.</summary>
    private const float BoneWidth = 1.5f;

    /// <summary>What is picked, as the engine placed it for the Scene panel's handle at this frame.</summary>
    private IReadOnlyList<HandlePlacement> _placements = [];

    /// <summary>What plugins edit in the Scene view, as the world said at the last frame: what has an Edit Collider button.</summary>
    private IReadOnlyList<SceneEditable> _editables = [];

    /// <summary>The handles of the component edited in the Scene view on what is picked, at the last frame.</summary>
    private IReadOnlyList<SceneEditShape> _edits = [];

    /// <summary>What the press or drag of a handle of an edited component last did, or null for nothing yet.</summary>
    private Change? _editedLast;

    /// <summary>What a drag of the handle last gave what it moves, so a frame that moves nothing writes nothing; null before it has moved.</summary>
    private IReadOnlyList<Placed>? _handled;

    /// <summary>What a drag of the Rect tool last did, as <see cref="_handled"/> is for the other tools; null before it has done anything.</summary>
    private RectState? _rectHandled;

    /// <summary>Where the Rect tool was pressed, in the view, which a press of its inside let go of without moving picks at.</summary>
    private Vector2 _rectPressed;

    /// <summary>How big a button of the Scene panel's tools is, in logical pixels.</summary>
    private const float ToolButton = 28f;

    /// <summary>How high the Scene panel's row of tools is: a button and two pixels above and below it.</summary>
    private const float ToolbarHeight = ToolButton + 4f;

    /// <summary>What a drag of a dot on a shape last did, so a frame that moves nothing writes nothing.</summary>
    private Change? _shapedLast;

    /// <summary>A row whose arrow was clicked, and whether Alt was held, which turns what is under it too.</summary>
    private (EntityViewModel Row, bool Under)? _folding;

    /// <summary>A scene's heading folded or opened this frame: done after the rows, as a row's fold is.</summary>
    private SceneHeadingViewModel? _foldingHeading;

    /// <summary>What a scene heading's menu asked for this frame, which the frame's request is then.</summary>
    private Request _headingRequest;

    /// <summary>How many rows the hierarchy had room for when last drawn, which Page Up and Page Down go by.</summary>
    private int _hierarchyPage;

    /// <summary>Creates the panels for an editor.</summary>
    public Panels(EditorViewModel editor)
    {
        _editor = editor;
        _editor.Scene.Camera.Ahead = AheadInView;

        // An animator controller opened brings the Animator panel forward, open or closed.
        _editor.AnimatorShown += () => Show(Animator);

        // An image opened in the Sprite Editor brings its panel forward, open or closed.
        _editor.SpriteEditorShown += () => Show(SpriteEditorPanel);

        // And a clip opened, the Animation window.
        _editor.AnimationWindowShown += () => Show(AnimationPanel);
        _editor.LocalizationShown += () => Show(LocalizationPanel);
        _editor.TilePainting.Chosen += RevealPalette;

        // The list is virtual as far as the interface is concerned - it is rebuilt every frame -
        // so revealing a row means remembering which one and scrolling to it as it is drawn.
        _editor.Hierarchy.ScrollTo += row => _scrollTo = row.Id;
        _editor.Hierarchy.KeepInView += row => _keepInView = row.Id;

        // A file opened on its own brings the Scene panel forward, open or closed, where a UI
        // document's canvas is drawn and a prefab's entities.
        _editor.StageOpened += opened =>
        {
            Show(Viewport);

            // And, for a UI document, the Style Sheets panel open, its sheets listed, the hierarchy
            // left in front.
            if (opened.IsUi)
            {
                OpenBehind(StyleSheetsPanel);
            }
        };

        // A name to type brings the hierarchy forward, open or closed, so its box can be seen.
        _editor.Hierarchy.Edits.RenameStarted += () => Show(Hierarchy);

        Layout = new LayoutSection("Panels", WriteSection, ReadSection);
    }

    /// <summary>
    /// Which panels are closed, kept in the layout file with the rest of the arrangement.
    /// </summary>
    /// <remarks>
    /// Dear ImGui remembers where a closed panel was docked but not that it was closed - whether a
    /// window is open is the application's to know - so without this a panel somebody closed would
    /// be back at the next start with everything else exactly as they left it.
    /// </remarks>
    public LayoutSection Layout { get; }

    /// <summary>Whether a panel is open. See the titles above.</summary>
    internal bool IsOpen(string title) => !_closed.Contains(title);

    /// <summary>
    /// Whether a panel had anything on screen in the last frame drawn: open, and not behind another
    /// panel's tab.
    /// </summary>
    internal bool IsShowing(string title) => _showing.Contains(title);

    /// <summary>The dock node a panel was in during the last frame drawn, or zero if it floats.</summary>
    internal uint DockOf(string title) => _docks.TryGetValue(title, out uint dock) ? dock : 0;

    /// <summary>Where a panel was during the last frame drawn - its corner and its size - or null if it was not drawn.</summary>
    internal (Vector2 Corner, Vector2 Size)? PlaceOf(string title) =>
        _places.TryGetValue(title, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// How much of the Logs panel's height the details of a picked line take, as a share of what
    /// the lines and the details have between them. Dragged with the bar between the two, and kept
    /// with the layout.
    /// </summary>
    internal float DetailsShare
    {
        get => _detailsShare;
        set => _detailsShare = Math.Clamp(value, LeastDetailsShare, MostDetailsShare);
    }

    /// <summary>How wide the Project panel's folder tree is, in logical pixels: dragged, and kept with the layout.</summary>
    internal float TreeWidth => _treeWidth;

    /// <summary>
    /// Where something of the Project panel was during the last frame drawn, or null if it was not:
    /// an item of the contents by its path, a row of the tree by <c>tree:</c> and its path, that
    /// row's folder icon by <c>tree-icon:</c> and its path, and the + button by <c>make</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfProjectItem(string key) =>
        _projectPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a button of the question about the open scene's changes was during the last frame drawn,
    /// or null if it was not: <c>save</c>, <c>dont-save</c> or <c>cancel</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfSaveButton(string key) =>
        _savePlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a button of the question about import settings left not applied was during the last frame
    /// drawn, or null if it was not: <c>apply</c>, <c>revert</c> or <c>cancel</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfApplyButton(string key) =>
        _applyPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a template's row or a button of the New Scene window was during the last frame drawn, or
    /// null if it was not: <c>template:Basic</c>, <c>template:Empty</c>, <c>create</c> or <c>cancel</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfNewScene(string key) =>
        _newScenePlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a button of the question about the project's engine version was during the last frame
    /// drawn, or null if it was not: <c>open</c> or <c>quit</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfVersionButton(string key) =>
        _versionPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a button of the question about restarting the editor was during the last frame drawn,
    /// or null if it was not: <c>restart</c> or <c>later</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfRestartButton(string key) =>
        _restartPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a button of the question about a scene's backup was during the last frame drawn, or null
    /// if it was not: <c>restore</c> or <c>decline</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfBackupButton(string key) =>
        _backupPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a button of the question about the open scene's file written by something else was during
    /// the last frame drawn, or null if it was not: <c>keep</c> or <c>reload</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfSceneChangedButton(string key) =>
        _sceneChangedPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a button of the question asked as instances are dropped on a folder was during the last
    /// frame drawn, or null if it was not: <c>variant</c>, <c>original</c> or <c>cancel</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfPrefabQuestionButton(string key) =>
        _prefabQuestionPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>Whether something of the Project panel was being dragged at the last frame drawn.</summary>
    internal bool ProjectDragging => _dragging is not null;

    /// <summary>How the inspector drew the picked script at the last frame drawn, or null if it did not.</summary>
    internal ScriptDrawing? ScriptDrawn => _scriptDrawn;

    /// <summary>The color picker open, or null; see <see cref="DrawColor"/>.</summary>
    internal ColorPickerViewModel? Picking => _picker;

    /// <summary>Where the open picker drew its parts last frame, or null; see <see cref="PickerDrawing"/>.</summary>
    internal PickerDrawing? PickerDrawn { get; private set; }

    /// <summary>Whether a texture's tile was drawn turning, importing, the last frame.</summary>
    internal bool ShowsImporting(string path) => _importing.Contains(path);

    /// <summary>What the status bar said of textures importing the last frame, or null for nothing.</summary>
    internal string? StatusImporting { get; private set; }

    /// <summary>How far along the status bar's bar was the last frame, below nothing for work going on with nothing to count; null for no bar.</summary>
    internal float? StatusFraction { get; private set; }

    /// <summary>
    /// Puts four bytes a pixel, a width by a height of them, where batches naming a paint texture
    /// find it - <c>World.SetPaintTexture</c>, given by whoever owns the world. A texture's preview
    /// is drawn only once it has been; null draws none.
    /// </summary>
    public Action<uint, uint, uint, byte[]>? UploadTexture { get; set; }

    /// <summary>
    /// <see cref="UploadTexture"/>, its pixels drawn as squares however large it is drawn: the
    /// Sprite Editor's picture of an image whose Filter Mode is Point. Null draws it smoothed.
    /// </summary>
    public Action<uint, uint, uint, byte[]>? UploadNearestTexture { get; set; }

    /// <summary>Where the speed was said over the Scene panel's view last frame, or null if it was not; see <see cref="SaySpeed"/>.</summary>
    internal (Vector2 Min, Vector2 Max, string Text, float Alpha)? SpeedSaid { get; private set; }

    /// <summary>How the inspector drew a script: where its Open button and its text were, which lines it drew, and how wide the text is.</summary>
    /// <param name="Open">Where the Open button was.</param>
    /// <param name="Text">Where the text was, scroll bars and all.</param>
    /// <param name="First">The first line drawn, from zero.</param>
    /// <param name="Last">The last line drawn.</param>
    /// <param name="Wide">How wide the numbers and the widest line are together.</param>
    /// <param name="Reach">How far the text scrolls sideways.</param>
    internal sealed record ScriptDrawing((Vector2 Min, Vector2 Max) Open, (Vector2 Min, Vector2 Max) Text, int First, int Last, float Wide, float Reach);

    /// <summary>Where the hierarchy's row for an entity was during the last frame drawn, or null if it was not.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfEntity(ulong entity) =>
        _entityPlaces.TryGetValue(entity, out (Vector2, Vector2) place) ? place : null;

    /// <summary>Where the hierarchy's + button was during the last frame drawn.</summary>
    internal (Vector2 Min, Vector2 Max) PlaceOfCreate => _createAt;

    /// <summary>
    /// Where the inspector's button for those picked of a kind that reads <paramref name="label"/>
    /// (<c>2 images</c>) was during the last frame drawn, or null; see <see cref="DrawPickedItems"/>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfPickedKind(string label) =>
        _kindPlaces.TryGetValue(label, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where the header of the inspector's section for <paramref name="title"/> - the code's name,
    /// <see cref="InspectorSection.Title"/> - was during the last frame drawn, or null.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfSection(string title) =>
        _sectionPlaces.TryGetValue(title, out (Vector2, Vector2) place) ? place : null;

    /// <summary>How many channels the last sound clip's waveform drew and how many pixels across, or null.</summary>
    internal (int Channels, int Columns)? WaveDrawn { get; private set; }

    /// <summary>Where across its waveform the last sound clip's playhead was drawn, in pixels from its left.</summary>
    internal float Playhead { get; private set; }

    /// <summary>
    /// Where a part of a material shown in the inspector was during the last frame drawn, or null:
    /// <c>shader</c>, its list; a slot by its name - <c>material-slot</c>, a UI element's
    /// <c>ui-material-slot</c>, or a texture's - and its button, the name and <c>:pick</c>; and what
    /// the button lists, the name, a colon and the path.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfMaterialItem(string key) =>
        _inspectorPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where a part of the inspector was during the last frame drawn, or null: a file's Addressable row -
    /// <c>addressable</c>, <c>address</c>, <c>simplify</c>, a label's chip <c>label:</c> and its name,
    /// <c>add-label</c>, and in its list <c>labels:</c> and a name and <c>new-label</c> - and a field's
    /// prefab slot, <c>prefab-slot</c>, with its button and list as a material's slot has; and the
    /// Prefab row's Open, <c>open-prefab</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfInspectorItem(string key) => PlaceOfMaterialItem(key);

    /// <summary>
    /// Where the Add Component list's line for <paramref name="component"/>, by the code's name, was
    /// the last time the list was drawn, or null.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfAddable(string component) =>
        _addablePlaces.TryGetValue(component, out (Vector2, Vector2) place) ? place : null;

    /// <summary>Where the item of an open hierarchy menu that reads <paramref name="label"/> was during the last frame drawn, or null.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfHierarchyItem(string label) =>
        _hierarchyItems.TryGetValue(label, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where the File, Edit or Window menu (<c>Edit</c>), or an item of one that is open
    /// (<c>File/New Scene...</c>, <c>Edit/Delete</c>, <c>Window/Addressables</c>), was during the last
    /// frame drawn, or null.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfMenuItem(string path) =>
        _menuItems.TryGetValue(path, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where what stands for <paramref name="value"/> in the inspector was during the last frame
    /// drawn - a row's name, a box - or null; the last of them where it is both.
    /// </summary>
    internal static (Vector2 Min, Vector2 Max)? PlaceOfCopyable(ICopyable value) =>
        s_copyPlaces.TryGetValue(value, out (Vector2, Vector2) place) ? place : null;

    /// <summary>What in the inspector had the keyboard during the last frame drawn, which Control+C and Control+V act on.</summary>
    internal static ICopyable? CopyableFocused => s_copyFocus;

    /// <summary>Where the item of the inspector's open Copy and Paste menu that reads <paramref name="label"/> was, or null.</summary>
    internal static (Vector2 Min, Vector2 Max)? PlaceOfCopyItem(string label) =>
        s_copyItems.TryGetValue(label, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// Where something of the Logs panel was during the last frame drawn, or null: a line, by its
    /// sequence number (<c>line 3</c>); a line's menu's <c>Copy</c>; the details' <c>Copy all</c>
    /// and <c>Close</c>.
    /// </summary>
    internal static (Vector2 Min, Vector2 Max)? PlaceOfLogItem(string key) =>
        s_logPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>Where each thing <see cref="PlaceOfLogItem"/> finds was drawn, this frame.</summary>
    private static readonly Dictionary<string, (Vector2 Min, Vector2 Max)> s_logPlaces = new(StringComparer.Ordinal);

    /// <summary>The picked log line's message, under the line, which can be picked out in part and copied.</summary>
    internal SelectableText LogText { get; } = new();

    /// <summary>Closes a panel, as the button on its tab does.</summary>
    internal void Close(string title)
    {
        if (_closed.Add(title))
        {
            Layout.Changed();
        }
    }

    /// <summary>Opens a panel if it is closed, whatever is in front left in front.</summary>
    internal void OpenBehind(string title)
    {
        if (_closed.Remove(title))
        {
            Layout.Changed();
        }
    }

    /// <summary>
    /// Opens a panel if it is closed and brings it forward either way, as the Window menu does.
    /// </summary>
    /// <remarks>
    /// Asking for a panel that is already open is asking to see it.
    /// </remarks>
    internal void Show(string title)
    {
        if (_closed.Remove(title))
        {
            Layout.Changed();
        }

        _focus = title;
    }

    /// <summary>What the menu bar asked for that the editor has to act on.</summary>
    internal enum Request
    {
        /// <summary>Nothing.</summary>
        None,

        /// <summary>Put up the New Scene window, to replace the open scene with one made from a template.</summary>
        NewScene,

        /// <summary>Replace the open scene with one from a file somebody picks.</summary>
        OpenScene,

        /// <summary>Write the open scene where it came from, asking first if it came from nowhere.</summary>
        SaveScene,

        /// <summary>Write the open scene to a file somebody picks.</summary>
        SaveSceneAs,

        /// <summary>Build the game's scripts and load what changed.</summary>
        Refresh,

        /// <summary>Put the panels back where they started.</summary>
        ResetLayout,

        /// <summary>Close the editor.</summary>
        Quit,

        /// <summary>Close the UI document open on its own and go back to the scene it set aside, asking about its changes first.</summary>
        LeaveDocument,
    }

    /// <summary>
    /// Where the game should be drawn, or null while nothing asks: which of the interface's
    /// viewports the Scene panel is in, and its rectangle there in logical pixels from that
    /// viewport's corner.
    /// </summary>
    /// <remarks>
    /// The viewport is the half that is new. A Scene panel dragged out of the main window is in a
    /// window of its own, and the game has to follow it there - so saying where the panel is means
    /// saying which window as well as where in it.
    /// </remarks>
    public (uint Viewport, float X, float Y, float Width, float Height)? Scene { get; private set; }

    /// <summary>
    /// How big the Game panel's picture is, in logical pixels, or null while nothing shows it:
    /// closed, or behind another panel's tab.
    /// </summary>
    /// <remarks>
    /// Only the size, where the Scene panel says where it is too: the game's cameras draw into a
    /// texture of this size, and the panel paints the texture wherever it is, in whichever window.
    /// </remarks>
    public (float Width, float Height)? GameView { get; private set; }

    /// <summary>
    /// Where the Game panel's picture is: the viewport it is in, and its rectangle there in logical
    /// pixels, from the viewport's corner, which the game's cursor is measured in; null while nothing
    /// shows it.
    /// </summary>
    public (uint Viewport, float X, float Y, float Width, float Height)? GamePicture { get; private set; }

    /// <summary>
    /// Whether the Game panel has the keyboard: what gives the playing game the keyboard and the
    /// mouse. Play gives it the focus, and a click into it gives it back.
    /// </summary>
    public bool GameFocused { get; private set; }

    /// <summary>Whether the pointer is over the Game panel's picture.</summary>
    public bool GameHovered { get; private set; }

    /// <summary>
    /// Whether a plugin's drawing over the Game panel's picture covers the whole game, as a phone's
    /// own view does (<see cref="GameViewUi.CoverGame"/>): the game then gets no input, and a cursor it
    /// hides or holds is let go of.
    /// </summary>
    public bool GameCovered { get; private set; }

    /// <summary>
    /// How many of the game's pixels are drawn to one of its logical pixels, as the game was last
    /// shown: the editor's scale where it is drawn at the panel's size, 1 at a size picked.
    /// </summary>
    internal float GameScale { get; set; } = 1f;

    /// <summary>
    /// Whether Escape has let go of a cursor the game holds, until a click into the Game panel's
    /// picture takes it again. Play starts with it held, where the game asks for it held.
    /// </summary>
    public bool CursorLetGo { get; set; }

    /// <summary>Whether the playing game has the keyboard, whose keys the editor's own then leave alone.</summary>
    private bool GameHasKeyboard => _editor.Play.IsPlaying && GameFocused && !GameCovered;

    /// <summary>Whether the texture the Game panel paints exists yet, which the engine says.</summary>
    /// <remarks>
    /// Painting a texture the engine has not made is a frame it refuses, so nothing is painted
    /// until the first time the panel's size has been handed to it.
    /// </remarks>
    public bool GameShown { get; set; }

    /// <summary>How many of the game's own cameras are drawing, which the engine says.</summary>
    public int GameCameras { get; set; }

    /// <summary>
    /// How many of the game's sprites none of its cameras draws, for want of a 2D camera, which the
    /// engine says. The Game panel says so along its top.
    /// </summary>
    public int UnseenSprites { get; set; }

    /// <summary>
    /// What the Game panel's row says at its left this frame, and where, or null where it says
    /// nothing; for tests.
    /// </summary>
    internal (string Said, Vector2 Min, Vector2 Max)? GameNotice { get; private set; }

    /// <summary>
    /// The size a model's preview was drawn at this frame, in logical pixels, or null where no
    /// model's inspector showed one: what the preview's camera draws into, and whether it draws.
    /// </summary>
    public (float Width, float Height)? PreviewView { get; private set; }

    /// <summary>
    /// The size a store page's model was drawn at this frame on its gallery's stage, in logical pixels, or null where
    /// none was: what the Package Manager preview's camera draws into, and whether it draws.
    /// </summary>
    public (float Width, float Height)? StoreModelView { get; private set; }

    /// <summary>Whether the texture a store page's model is painted from exists yet, which the engine says; as <see cref="PreviewShown"/>.</summary>
    public bool StoreModelShown { get; set; }

    /// <summary>
    /// The size the canvas of the UI document open on its own was drawn at this frame, in logical
    /// pixels, and the screen it is laid out as, in pixels; null while none is open, or the Scene
    /// panel is closed. What the canvas's camera draws into, and whether it draws.
    /// </summary>
    public (float Width, float Height, Vector2 Screen)? CanvasView { get; private set; }

    /// <summary>Whether the texture the canvas paints exists yet, which the engine says.</summary>
    public bool CanvasShown { get; set; }

    /// <summary>Whether the texture a model's preview paints exists yet, which the engine says.</summary>
    /// <remarks>As <see cref="GameShown"/>: painting a texture the engine has not made is a frame it refuses.</remarks>
    public bool PreviewShown { get; set; }

    /// <summary>
    /// What is drawn over the Scene panel's view, asked of the world as it is drawn: the lights' and
    /// cameras' icons, the shapes of what is picked of them, and the outline of what is picked. Null
    /// draws none of it. See <see cref="DrawOverlay"/>. The editor asks it too which rules set what on
    /// an element of a UI document, so what the Inspector sets there is set over them.
    /// </summary>
    public ISceneOverlay? Overlay
    {
        get => _overlay;
        set
        {
            _overlay = value;
            _editor.RuleOverrides.CanvasRules = value is null ? null : value.CanvasRules;
        }
    }

    private ISceneOverlay? _overlay;

    /// <summary>
    /// What was drawn over the Scene panel's view at the last frame: how many edges of the outline
    /// of what is picked and of what is under it, how many lines of shapes, and each icon, where and
    /// in what color; null where it was not drawn.
    /// </summary>
    internal (int Picked, int Under, int Shapes, IReadOnlyList<(ulong Entity, Vector2 At, Vector4 Color)> Icons)? Overlaid { get; private set; }

    /// <summary>
    /// The skins' bones drawn over the Scene panel's view at the last frame: how many lines, and each
    /// joint's dot, where and in what color; none while its bones are off.
    /// </summary>
    internal (int Lines, IReadOnlyList<(ulong Joint, Vector2 At, Vector4 Color)> Dots) BonesDrawn { get; private set; } = (0, []);

    /// <summary>The joint whose bone or dot was under the pointer in the Scene panel's view at the last frame; zero for none.</summary>
    internal ulong BoneHover => _boneHover;

    /// <summary>
    /// The handle drawn over the Scene panel's view at the last frame: where, which tool, what was
    /// drawn of it, and the part under the pointer; null where none was.
    /// </summary>
    internal (HandleFrame Frame, SceneTool Tool, IReadOnlyList<HandleStroke> Strokes, HandlePart Hover)? HandleDrawn { get; private set; }

    /// <summary>The Scene panel's tool buttons as they were last drawn, each by what it is called, from the screen's corner.</summary>
    internal Dictionary<string, (Vector2 Min, Vector2 Max)> ToolButtons { get; } = [];

    /// <summary>Every button that is an icon, as it was last drawn: by what tells it from the others, its icon and where it was.</summary>
    internal Dictionary<string, (string Icon, Vector2 Min, Vector2 Max)> IconButtons { get; } = [];

    /// <summary>The library's id of each enum's list last drawn in the inspector, by the enum's name, for the tests.</summary>
    internal Dictionary<string, uint> ChoiceIds { get; } = [];

    /// <summary>The size of a small button showing <paramref name="icon"/>: as wide as it and its padding, a line of text high.</summary>
    private static Vector2 SmallIcon(string icon) =>
        new(ImGui.CalcTextSize(icon).X + (ImGui.GetStyle().FramePadding.X * 2f), ImGui.GetFontSize());

    /// <summary>A button that is an icon, with the icon in its middle; see <see cref="Buttons.Icon"/>.</summary>
    private bool IconButton(string id, string icon, Vector2 size)
    {
        bool pressed = Buttons.Icon(id, icon, size);
        IconButtons[id] = (icon, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        return pressed;
    }

    /// <summary>How many dots on the shapes of picked lights and cameras the Scene panel drew at the last frame.</summary>
    internal int DotsDrawn { get; private set; }

    /// <summary>How many lines a game's gizmos drew that the Scene panel drew at the last frame.</summary>
    internal int GameGizmosDrawn { get; private set; }

    /// <summary>Whether the game was playing at the last frame, so the one Play starts is known.</summary>
    private bool _wasPlaying;

    /// <summary>Whether files were being dragged in from the desktop at the last frame.</summary>
    private bool _wasHovering;

    /// <summary>
    /// Whether the last frame drew the Project panel saying where files dragged in from the desktop
    /// will go; see <see cref="DrawDropTarget"/>.
    /// </summary>
    internal bool DropShown { get; private set; }

    /// <summary>Whether the last frame asked whether to delete something of the project's; see <see cref="DrawDeleteQuestion"/>.</summary>
    internal bool DeleteShown { get; private set; }

    /// <summary>Whether the last frame asked whether to save the open scene's changes; see <see cref="DrawSaveQuestion"/>.</summary>
    internal bool SaveShown { get; private set; }

    /// <summary>Whether the last frame asked about import settings left not applied; see <see cref="DrawApplyQuestion"/>.</summary>
    internal bool ApplyShown { get; private set; }

    /// <summary>Whether the last frame asked about the project's engine version; see <see cref="DrawVersionQuestion"/>.</summary>
    internal bool VersionShown { get; private set; }

    /// <summary>Whether the last frame asked about restarting the editor; see <see cref="DrawRestartQuestion"/>.</summary>
    internal bool RestartShown { get; private set; }

    /// <summary>Whether the last frame asked about a scene's backup; see <see cref="DrawBackupQuestion"/>.</summary>
    internal bool BackupShown { get; private set; }

    // Whether a question has been drawn this frame, or is about to be; see Waits.
    private bool _asked;

    /// <summary>
    /// Whether a question waits for one asked before it this frame: two modal popups opened at the same level close
    /// each other every frame, so neither is ever seen while together they keep every click from the editor. The
    /// first asked in the order they are drawn is shown; the rest wait, unopened, until it is answered.
    /// </summary>
    private bool Waits()
    {
        if (_asked)
        {
            return true;
        }

        _asked = true;
        return false;
    }

    /// <summary>Whether the last frame asked about the open scene's file written by something else; see <see cref="DrawSceneChangedQuestion"/>.</summary>
    internal bool SceneChangedShown { get; private set; }

    /// <summary>Whether the last frame asked what instances dropped on a folder are made; see <see cref="DrawPrefabQuestion"/>.</summary>
    internal bool PrefabQuestionShown { get; private set; }

    /// <summary>What the Inspector's Prefab row said of the prefab the last frame it was drawn, or null where it said nothing: <c>Red Chest, a variant of Chest</c>.</summary>
    internal string? PrefabRowSaid { get; private set; }

    /// <summary>The failures a panel threw that were reported, each once however many frames it throws.</summary>
    private readonly HashSet<string> _failures = [];

    /// <summary>
    /// Draws a panel with <paramref name="draw"/>; one that throws is reported and what it had begun is
    /// ended, so the panels after it are drawn and the editor goes on, as a throwing system does in the
    /// engine and posted work does in <see cref="Host.Drain"/>. A panic is not caught: a world a panic
    /// went through is not drawn from again.
    /// </summary>
    internal void Guarded(string panel, Action draw)
    {
        Recovery.State before = Recovery.Store();
        try
        {
            draw();
        }
        catch (Exception error) when (error is not AbyssException { Status: AbyssStatus.Poisoned or AbyssStatus.Panic })
        {
            Recovery.Recover(before);
            if (_failures.Add($"{panel}: {error}"))
            {
                Log.Write(LogSeverity.Error, Program.LogSource, $"The {panel} panel failed, and the editor went on without it: {error}");
            }
        }
    }

    /// <summary>Draws one frame of the editor.</summary>
    /// <param name="restored">Whether the arrangement came from a layout file rather than the default.</param>
    /// <param name="motion">
    /// How far the mouse moved this frame, from <see cref="InputState.MotionX"/> and
    /// <see cref="InputState.MotionY"/>: what turns the Scene panel's camera, and not the pointer's
    /// position, which stops at the edge of the screen while the mouse goes on.
    /// </param>
    /// <returns>Whatever the menus asked for.</returns>
    public Request Draw(bool restored, Vector2 motion = default)
    {
        _motion = motion;
        s_entityNamed = entity => _editor.Hierarchy.RowOf(entity)?.Label;

        // The windows of their own the layout file read as the frame began said were open.
        Reopen();

        // Before anything is begun, so every window this frame is drawn with it.
        int tinted = _editor.Play.IsPlaying ? Tint() : 0;

        // Play brings the Game panel forward, so the game playing is seen. Opened, if it had been
        // closed. Stop leaves it in front.
        if (_editor.Play.IsPlaying && !_wasPlaying)
        {
            Show(Game);
            CursorLetGo = false;
        }

        _wasPlaying = _editor.Play.IsPlaying;

        // Files dragged in from the desktop go into the folder the Project panel has open, so the
        // panel comes forward while they are on their way, opened if it had been closed, to show
        // which folder that is.
        bool hovering = _editor.Project.Hovering.Count > 0;
        if (hovering && !_wasHovering)
        {
            Show(Project);
        }

        _wasHovering = hovering;
        PreviewView = null;
        StoreModelView = null;
        RenderTextureView = null;
        _previewFollowed = false;
        _materialPreviewFollowed = false;
        _soundFollowed = false;
        _storeSoundsFollowed = false;
        _storeVideoFollowed = false;
        _storeModelFollowed = false;
        DropShown = false;
        DeleteShown = false;
        SaveShown = false;
        ApplyShown = false;
        VersionShown = false;
        RestartShown = false;
        PlayerDataShown = false;
        BackupShown = false;
        SceneChangedShown = false;
        PrefabQuestionShown = false;
        AboutShown = false;
        CrashReportShown = false;
        _padlocks.Clear();
        _pickerDrawn = false;
        PickerDrawn = null;
        _viewDrawn = false;
        SpeedSaid = null;
        Overlaid = null;
        HandleDrawn = null;
        ToolButtons.Clear();
        IconButtons.Clear();
        DotsDrawn = 0;
        BonesDrawn = (0, []);
        GameGizmosDrawn = 0;

        Request request = Menu();

        _showing.Clear();
        _lastDocks.Clear();
        foreach ((string title, uint dock) in _docks)
        {
            _lastDocks[title] = dock;
        }

        _docks.Clear();
        _places.Clear();

        Dock(restored);

        // While the game plays maximized, the Game panel is drawn over the panels' space and they
        // are not drawn: nothing under it is seen, and the Scene panel's camera is off. Each docked
        // one is still there, empty, so its tab keeps its place and its dock the tab it showed:
        // Dear ImGui takes the tab of a window not drawn out of its dock, and adds it back last.
        bool wasMaximized = _gameMaximized;
        _gameMaximized = MaximizeOnPlay && _editor.Play.IsPlaying && IsOpen(Game) && _gameInMainWindow;
        _justMaximized = _gameMaximized && !wasMaximized;
        if (!wasMaximized)
        {
            _docked.Clear();
            _docked.UnionWith(_lastDocks.Where(dock => dock.Value != 0).Select(dock => dock.Key));
        }

        void Docked(string panel, Action draw)
        {
            if (!_gameMaximized)
            {
                Guarded(panel, draw);
            }
            else if (IsOpen(panel) && _docked.Contains(panel))
            {
                ImGui.Begin(Label(panel), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
                ImGui.End();
            }
        }

        if (_gameMaximized)
        {
            Scene = null;
            CanvasView = null;
        }
        else if (wasMaximized)
        {
            // The game in front as the panels come back, as Stop leaves it.
            _focus = Game;
        }

        // And the panels coming back taking no focus as they reappear, which Dear ImGui gives a
        // window that does: the last of the Game panel's dock drawn would be its tab in front.
        _quietlyBack = wasMaximized && !_gameMaximized;

        Docked("Hierarchy", DrawHierarchy);

        // A scene heading's Save is the File menu's, for the scene that is open.
        if (_headingRequest != Request.None)
        {
            request = request == Request.None ? _headingRequest : request;
            _headingRequest = Request.None;
        }

        Docked("Inspector", DrawInspector);

        // A model's preview not drawn this frame - another file picked, the inspector closed - lets
        // go of the model it showed.
        if (!_previewFollowed)
        {
            _editor.Preview.Follow(null);
        }

        if (!_materialPreviewFollowed)
        {
            _editor.MaterialPreview.Follow(null);
        }

        // And a sound clip's not drawn stops the sound of it that played.
        if (!_soundFollowed)
        {
            _editor.Sounds.Follow(null);
        }

        // The Project panel before the Logs panel, which may need to know where it is.
        Docked("Style Sheets", DrawStyleSheets);
        Docked("Project", DrawProject);
        Docked("Logs", DrawLogs);

        // After the Logs panel, whose dock an Audio panel the layout file never heard of joins, and
        // an Animator panel too.
        Docked("Audio", DrawAudio);
        Docked("Animator", DrawAnimator);
        Docked("Animation", DrawAnimationWindow);
        Docked("Profiler", DrawProfiler);
        Docked("Localization", DrawLocalization);

        // Before the Scene panel, whose tools paint the Tilemap it follows, and whose brushes stroke
        // the Terrain the Inspector shows.
        _editor.TerrainPainting.Follow();
        Docked("Tile Palette", DrawTilePalette);
        Docked("Scene", DrawScene);

        // After the Scene panel, whose dock a Game panel the layout file never heard of joins; and
        // the Sprite Editor, which joins it as it is first opened.
        Guarded("Game", DrawGame);
        Docked("Sprite Editor", DrawSpriteEditor);

        // After the Scene panel, whose dock a Version Control panel the layout file never heard of joins.
        Docked("Version Control", DrawVersionControl);

        // Windows of their own, floating unless they were docked, over the panels.
        Guarded("Build Settings", DrawBuildSettings);
        Guarded("Project Settings", DrawProjectSettings);
        Guarded("Addressables", DrawAddressables);
        Guarded("Preferences", DrawPreferences);
        Guarded("Package Manager", DrawPackages);

        // A store page's playlist or video not drawn this frame - another entry or package picked, the window closed -
        // stops, and its model is let go of.
        if (!_storeSoundsFollowed)
        {
            _editor.StoreSounds.Release();
        }

        if (!_storeVideoFollowed)
        {
            _editor.StoreVideo.Follow(null, StoreVideoTexture);
        }

        if (!_storeModelFollowed)
        {
            _editor.StoreModel.Follow(null);
        }

        Guarded("plugins' windows", DrawPluginWindows);
        Guarded("status line", Status);

        // Over everything, each in a window of its own, as the question it is: nothing else is clicked until
        // it is answered. The New Scene window first, as its Create asks about the open scene's changes.
        Guarded("New Scene", DrawNewScene);
        _asked = false;
        Guarded("Apply question", DrawApplyQuestion);
        Guarded("Save question", DrawSaveQuestion);
        Guarded("Version question", DrawVersionQuestion);
        Guarded("Restart question", DrawRestartQuestion);
        Guarded("Player data question", DrawPlayerDataQuestion);
        Guarded("Backup question", DrawBackupQuestion);
        Guarded("Scene changed question", DrawSceneChangedQuestion);
        Guarded("Prefab question", DrawPrefabQuestion);
        Guarded("Localized question", DrawLocalizedQuestion);
        Guarded("About", DrawAbout);
        Guarded("Crash report", DrawCrashReport);

        // A picker whose color was not drawn - the section folded, another entity picked - closes,
        // keeping what was picked.
        if (_picker is { } picker && !_pickerDrawn)
        {
            picker.Close();
            _picker = null;
        }

        // A camera flying in a view that was not drawn - the Game panel brought in front of it by
        // Play, the panel closed - stops, as the button holding it has gone; and a click or a
        // rectangle begun in it is let go of where it is.
        if (!_viewDrawn)
        {
            _editor.Scene.Camera.End();
            _viewPress = null;
            _viewBox = null;
            _viewBoxEscaped = false;
        }

        // What the panels left until after they were drawn, each reading again what it changes, done
        // once a frame whichever of them were drawn: it was done by the Project panel, and was lost
        // while that panel was shut or another tab in front of it, a Time page number among it.
        Action? later = _later;
        _later = null;
        later?.Invoke();

        // Once a frame, after everything, so a drag's changes fold into one entry: the history
        // gives what this frame changed to the control held now. A picker open is held the whole
        // time it is open, so all it changes from its opening to its closing is one entry.
        _editor.History.Hold(_picker is not null ? ImGui.GetID(PickerPopup) : HeldControl.Id);

        ImGui.PopStyleColor(tinted);
        return request;
    }

    /// <summary>What turns orange while the game plays.</summary>
    /// <remarks>
    /// The panels' backgrounds, bars, tabs, fields and popups - not the text on them, which has to
    /// stay as readable as it was, and not the Scene panel, which draws no background of its own:
    /// the game is what is behind it.
    /// </remarks>
    internal static readonly ImGuiCol[] Tinted =
    [
        ImGuiCol.WindowBg, ImGuiCol.ChildBg, ImGuiCol.PopupBg, ImGuiCol.MenuBarBg, ImGuiCol.TitleBg,
        ImGuiCol.TitleBgActive, ImGuiCol.TitleBgCollapsed, ImGuiCol.FrameBg, ImGuiCol.FrameBgHovered,
        ImGuiCol.FrameBgActive, ImGuiCol.ScrollbarBg, ImGuiCol.Tab, ImGuiCol.TabSelected,
        ImGuiCol.TabDimmed, ImGuiCol.TabDimmedSelected, ImGuiCol.Header, ImGuiCol.DockingEmptyBg,
    ];

    /// <summary>The dark orange the interface is drawn towards while the game plays.</summary>
    internal static readonly Vector4 PlayTint = new(0.34f, 0.14f, 0f, 1f);

    /// <summary>How far towards <see cref="PlayTint"/>, as a share of the way.</summary>
    /// <remarks>
    /// Nearly half, because the panels' own gray leans blue, and less of the orange reads as brown.
    /// </remarks>
    private const float TintShare = 0.45f;

    /// <summary>
    /// Turns the interface a dark orange for as long as the game plays, paused included.
    /// </summary>
    /// <remarks>
    /// <para>
    /// So that the game playing is seen at a glance, since an edit made while it plays does not
    /// last. Darker alone is easy to miss, so the tint is a color.
    /// </para>
    /// <para>
    /// Mixed towards the orange rather than multiplied by it, so a color's own difference from its
    /// neighbors survives: a field being edited still stands out from the ones beside it.
    /// </para>
    /// </remarks>
    /// <returns>How many colors were pushed, to pop at the end of the frame.</returns>
    private static int Tint()
    {
        ImGuiStylePtr style = ImGui.GetStyle();

        foreach (ImGuiCol color in Tinted)
        {
            ImGui.PushStyleColor(color, PlayTinted(style.Colors[(int)color]));
        }

        return Tinted.Length;
    }

    /// <summary>A color as Dear ImGui takes one: its four numbers, red first, as a screen shows them.</summary>
    internal static Vector4 Drawn(Abyss.Core.Color color) => new(color.R, color.G, color.B, color.A);

    /// <summary>What a color of the interface is drawn as while the game plays.</summary>
    /// <param name="color">The color as the editor's style has it.</param>
    internal static Vector4 PlayTinted(Vector4 color) =>
        new(
            color.X + ((PlayTint.X - color.X) * TintShare),
            color.Y + ((PlayTint.Y - color.Y) * TintShare),
            color.Z + ((PlayTint.Z - color.Z) * TintShare),
            color.W);

    /// <summary>Throws the arrangement away and builds the default one on the next frame.</summary>
    public void ResetLayout()
    {
        _arranged = false;
        _reset = true;

        // The default arrangement has every panel in it but the Sprite Editor, which opens when an
        // image is cut, and the Animation window, which opens when a clip is.
        if (!_closed.SetEquals(StartClosed.Select(panel => panel.Panel)))
        {
            _closed.Clear();
            _closed.UnionWith(StartClosed.Select(panel => panel.Panel));
            Layout.Changed();
        }
    }

    // -------------------------------------------------------------------------------------------
    // Frame furniture
    // -------------------------------------------------------------------------------------------

    /// <summary>Play, Pause and Step, in the middle of the bar across the top.</summary>
    /// <remarks>
    /// Phosphor's filled play, pause and skip-forward. A button that is on - Play while the game
    /// plays, Pause while it is held - is shown pressed.
    /// </remarks>
    private void PlayControls()
    {
        PlayViewModel play = _editor.Play;

        float tall = ImGui.GetFrameHeight();
        Vector2 size = new(tall * 1.6f, tall);
        float gap = ImGui.GetStyle().ItemSpacing.X;
        float wide = (size.X * 3f) + (gap * 2f);

        // In the middle, unless the menus already reach past it on a narrow window.
        float middle = (ImGui.GetWindowWidth() - wide) * 0.5f;
        ImGui.SetCursorPosX(MathF.Max(middle, ImGui.GetCursorPosX()));

        if (PlayButton("play", Icons.Play, play.IsPlaying, true, size, play.IsPlaying ? $"Stop ({Menus.Shortcut("Ctrl+P")})" : $"Play ({Menus.Shortcut("Ctrl+P")})"))
        {
            play.Play.Execute();
        }

        ImGui.SameLine();
        if (PlayButton("pause", Icons.Pause, play.IsPaused, play.IsPlaying, size, $"Pause ({Menus.Shortcut("Ctrl+Shift+P")})"))
        {
            play.Pause.Execute();
        }

        ImGui.SameLine();
        if (PlayButton("step", Icons.SkipForward, false, true, size, $"Step ({Menus.Shortcut("Ctrl+Alt+P")})"))
        {
            play.Step.Execute();
        }
    }

    /// <summary>
    /// The Build Profile picked on this computer, at the right end of the bar across the top: its platform's icon
    /// and its name, and under it every profile to pick another, which compiles the game with its symbols, and
    /// Build Settings. Not while the game plays, which a compile would end.
    /// </summary>
    private void ProfileMenu(bool playing)
    {
        BuildSettingsViewModel build = _editor.BuildSettings;
        BuildProfile active = build.Active;
        string label = $"{PlatformIcon(BuildProfiles.PlatformOf(active))} {active.Name} {Icons.CaretDown}";

        // At the right end, unless the menus and the Play controls already reach past it on a narrow window.
        ImGuiStylePtr style = ImGui.GetStyle();
        float wide = ImGui.CalcTextSize(label).X + style.ItemSpacing.X;
        float right = ImGui.GetWindowWidth() - style.WindowPadding.X - wide;
        ImGui.SetCursorPosX(MathF.Max(right, ImGui.GetCursorPosX() + style.ItemSpacing.X));

        ImGui.BeginDisabled(playing);
        bool open = Buttons.BeginMenu($"{label}##build-profile");
        Placed(_menuItems, "BuildProfile");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled) && !open)
        {
            Tooltips.Show(playing ? "Another profile is picked once the game stops" : "The Build Profile picked on this computer: the editor compiles the game with its symbols");
        }

        if (open)
        {
            foreach (BuildProfile profile in build.Profiles)
            {
                if (Buttons.MenuItem($"{PlatformIcon(BuildProfiles.PlatformOf(profile))}  {profile.Name}##pick:{profile.Id}", null, profile == active))
                {
                    _later += () => build.Activate(profile);
                }
            }

            ImGui.Separator();
            if (Buttons.MenuItem($"{Icons.Hammer}  Build Settings..."))
            {
                OpenBuildSettings();
            }

            ImGui.EndMenu();
        }

        ImGui.EndDisabled();
    }

    /// <summary>One of the Play controls: a button that is an icon.</summary>
    private bool PlayButton(string id, string icon, bool on, bool enabled, Vector2 size, string tip)
    {
        ImGui.BeginDisabled(!enabled);

        if (on)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
        }
        else
        {
            ImGui.PushStyleColor(ImGuiCol.Button, 0u);
        }

        bool clicked = IconButton(id, icon, size);
        ImGui.PopStyleColor();

        // Through the editor's own tooltip, like every other, and said while the button cannot be
        // pressed as well - Pause, before Play - since that is when somebody wonders what it is.
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled))
        {
            Tooltips.Show(tip);
        }

        ImGui.EndDisabled();
        return clicked && enabled;
    }

    /// <summary>
    /// Closes the picker open, keeping what it picked, before an undo or a redo: what the undo takes
    /// back is then the one entry the picker made, and the picker is not left holding a color the
    /// world no longer has.
    /// </summary>
    private void ClosePicker() => _picker?.Close();

    /// <summary>
    /// Begins a panel with a close button on its tab.
    /// </summary>
    /// <returns>Whether anything of it is visible, as <c>ImGui.Begin</c> says; End follows either way.</returns>
    /// <remarks>
    /// Only for a panel that is open; see <see cref="IsOpen"/>. Clicking the button closes it from
    /// the next frame, and so do the close button of its window's title bar and Alt+F4 on a panel
    /// in a window of its own, which the library treats as a click on the same button.
    /// </remarks>
    private bool BeginPanel(string title, ImGuiWindowFlags flags = ImGuiWindowFlags.None)
    {
        if (_focus == title)
        {
            _focus = null;
            ImGui.SetNextWindowFocus();
        }

        bool open = true;
        bool visible = ImGui.Begin(Label(title), ref open, _quietlyBack ? flags | ImGuiWindowFlags.NoFocusOnAppearing : flags);
        if (visible)
        {
            PlatformFrames.LeaveSizingToThePlatform();
        }

        if (!open)
        {
            Close(title);
        }

        if (visible)
        {
            _showing.Add(title);
            Helped(title);
        }

        _docks[title] = ImGui.GetWindowDockID();
        _places[title] = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        return visible;
    }

    /// <summary>
    /// The dock space every panel lives in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A window of its own rather than <c>DockSpaceOverViewport</c>, because the status line along
    /// the bottom is not a panel and must not be dockable - so the space has to stop short of it,
    /// and the shorthand always fills the whole work area.
    /// </para>
    /// <para>
    /// <c>PassthruCentralNode</c> is what makes the game visible: the middle of the arrangement is
    /// not painted, so what was already in the frame shows through it.
    /// </para>
    /// </remarks>
    private void Dock(bool restored)
    {
        ImGuiViewportPtr window = ImGui.GetMainViewport();
        Vector2 size = new(window.WorkSize.X, window.WorkSize.Y - StatusHeight);

        ImGui.SetNextWindowPos(window.WorkPos);
        ImGui.SetNextWindowSize(size);
        ImGui.SetNextWindowViewport(window.ID);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);

        ImGui.Begin(
            "##dockhost",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus |
            ImGuiWindowFlags.NoNavFocus | ImGuiWindowFlags.NoDocking |
            ImGuiWindowFlags.NoBackground);

        ImGui.PopStyleVar(3);

        _dockspace = DockLayout.SpaceId("AbyssDockSpace");

        if (!_arranged)
        {
            _arranged = true;

            // Only when there is nothing to restore, or when somebody asked. A saved arrangement is
            // somebody's, and rebuilding over it every start would be the editor forgetting what it
            // was told - but "Reset to default" is being told.
            if (!restored || _reset)
            {
                Arrange(size);
            }

            _reset = false;
        }

        // Deliberately not PassthruCentralNode. That flag is for the arrangement where the middle
        // is left empty, and what it does is make DockSpace paint a background over everything
        // *except* an empty central node - so with a window docked in the middle it paints over
        // the game as well. The scene shows through because its own window asks for no background
        // and nothing above it paints one.
        ImGui.DockSpace(_dockspace, Vector2.Zero, ImGuiDockNodeFlags.None);
        ImGui.End();
    }

    /// <summary>How much of the height under the menu the bottom dock takes in the default arrangement: Project, Logs and Audio.</summary>
    /// <remarks>A test of what a taller panel shows asks for more.</remarks>
    internal float BottomShare { get; init; } = 0.28f;

    /// <summary>Builds the default arrangement.</summary>
    /// <remarks>
    /// The order of the cuts is the shape. The inspector is taken first, so it runs the whole
    /// height; the bottom next, so the project browser runs under the hierarchy as well as the
    /// scene; the hierarchy last, from what is left above it - so the Project and Logs tabs span
    /// everything but the inspector. The shares keep each panel the size it had when the hierarchy
    /// was cut first: a fifth of the width, and a little under a quarter for the inspector.
    /// </remarks>
    private void Arrange(Vector2 size)
    {
        DockLayout layout = DockLayout.Rebuild(_dockspace, size);

        uint center = _dockspace;
        uint right = DockLayout.Split(ref center, ImGuiDir.Right, 0.225f);
        uint bottom = DockLayout.Split(ref center, ImGuiDir.Down, BottomShare);
        uint left = DockLayout.Split(ref center, ImGuiDir.Left, 0.20f / (1f - 0.225f));

        DockLayout.Dock(Label(Hierarchy), left);
        DockLayout.Dock(Label(Inspector), right);
        // Three tabs along the bottom, the project browser in front.
        DockLayout.Dock(Label(Project), bottom);
        DockLayout.Dock(Label(Logs), bottom);
        DockLayout.Dock(Label(Audio), bottom);
        DockLayout.Dock(Label(Animator), bottom);
        // And two in the middle, the scene in front.
        DockLayout.Dock(Label(Viewport), center);
        DockLayout.Dock(Label(Game), center);

        layout.Finish();
    }

    /// <summary>The line along the bottom, which is not a panel and cannot be docked.</summary>
    private void Status()
    {
        ImGuiViewportPtr window = ImGui.GetMainViewport();

        ImGui.SetNextWindowPos(new Vector2(
            window.WorkPos.X,
            window.WorkPos.Y + window.WorkSize.Y - StatusHeight));
        ImGui.SetNextWindowSize(new Vector2(window.WorkSize.X, StatusHeight));
        ImGui.SetNextWindowViewport(window.ID);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10f, 4f));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, StatusBackground);

        ImGui.Begin(
            "##status",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoNavFocus |
            ImGuiWindowFlags.NoBringToFrontOnFocus);

        ImGui.PopStyleColor();
        ImGui.PopStyleVar(3);

        // A rule along the top edge. Outside the clipping a window gives its contents, which stops
        // half its padding short of the edge the rule is on.
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 corner = ImGui.GetWindowPos();
        Vector2 across = new(ImGui.GetWindowWidth(), 0f);
        draw.PushClipRect(corner, corner + across + new Vector2(0f, StatusHeight), false);
        draw.AddLine(corner + new Vector2(0f, 0.5f), corner + across + new Vector2(0f, 0.5f), ImGui.GetColorU32(ImGuiCol.Border), 1f);
        draw.PopClipRect();

        // The account at the right end; what the line says stops short of it.
        string account = AccountLabel();
        float accountLeft = ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X - ImGui.CalcTextSize(account).X;

        // An AI agent at work with the editor, left of the account, so whoever sits at it knows why it changes.
        float? robotLeft = _editor.Agents.Busy(Environment.TickCount64)
            ? accountLeft - 16f - ImGui.CalcTextSize(Icons.Robot).X
            : null;
        ImGui.PushClipRect(corner, corner + new Vector2((robotLeft ?? accountLeft) - 16f, StatusHeight), true);

        // Textures importing come first, turning, with how far along they are: Importing 2 of 5;
        // then models importing, then sound clips; and shaders' variants compiling when nothing
        // imports: Compiling shaders 2 of 6.
        (string? busy, float progress) = _editor.Textures.Status is { } textures
            ? (textures, _editor.Textures.Progress)
            : _editor.Models.Status is { } models
                ? (models, _editor.Models.Progress)
                : _editor.Clips.Status is { } clips
                    ? (clips, _editor.Clips.Progress)
                    : _editor.Variants.Status is { } compiling
                        ? (compiling, _editor.Variants.Progress)
                        : _editor.Pack.Status is { } packing
                            ? (packing, _editor.Pack.Progress)
                            // The player's build, which has nothing to count: the bar going on, as
                            // Build Settings' does, never standing empty.
                            : (_editor.Build.Status, -(float)ImGui.GetTime());

        if (busy is { } importing)
        {
            Vector2 at = ImGui.GetCursorScreenPos();
            float size = ImGui.GetTextLineHeight();
            Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
            ImGui.Dummy(new Vector2(size, size));
            ImGui.SameLine();
            ImGui.TextUnformatted(importing);
            ImGui.SameLine();
            float middle = ImGui.GetCursorPosY() + (size * 0.3f);
            ImGui.SetCursorPosY(middle);

            // No frame padding: the bar's tells the line its words sit that much lower (ItemSize's text_baseline_y,
            // imgui_widgets.cpp ProgressBar), which moved what follows, the account too, below the words before it.
            // The bar's height is given, so the padding draws nothing.
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 0f));
            ImGui.ProgressBar(progress, new Vector2(120f, size * 0.4f), string.Empty);
            ImGui.PopStyleVar();
            ImGui.SameLine(0f, 16f);
            StatusImporting = importing;
            StatusFraction = progress;
        }
        else
        {
            StatusImporting = null;
            StatusFraction = null;
        }

        ImGui.TextUnformatted(_editor.Status);
        ImGui.PopClipRect();
        if (robotLeft is { } robot)
        {
            ImGui.SameLine();
            ImGui.SetCursorPosX(robot);
            ImGui.TextUnformatted(Icons.Robot);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
            {
                Tooltips.Show($"Agent: {_editor.Agents.Tool}");
            }
        }

        AccountMenu(account, accountLeft);

        // A click on the line opens the Logs panel. What is said here is in the log too, so the
        // whole of it is a click away; a click on the account is the account's.
        //
        // No tooltip saying so. One had been here, and it hung below the window, so the library
        // gave it a window of its own each time it appeared - which Bevy logged, opening and
        // closing, with a warning about the closed window's last event, at every hover.
        if (ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            Show(Logs);
        }

        ImGui.End();
    }

    /// <summary>
    /// The one prefab or model being dragged from the Project panel, by its path under the asset root: a
    /// prefab an importer made too, unfolded beside its file, or the file whose import made one first;
    /// null for anything else.
    /// </summary>
    private string? DraggedPrefab => _dragging switch
    {
        [AssetEntryViewModel { Flavor: AssetFlavor.Prefab or AssetFlavor.Model, AssetPath: { } path }] => path,
        [ImportedPartViewModel { Kind: ImportedKind.Prefab, Reference: { } made }] => made,
        [AssetEntryViewModel { Flavor: AssetFlavor.Imported, AssetPath: { } imported }] when _editor.Project.MadeAPrefabFirst(imported) => imported,
        _ => null,
    };

    /// <summary>The one model being dragged from the Project panel, by its path under the asset root; null for anything else.</summary>
    private string? DraggedModel =>
        _dragging is [AssetEntryViewModel { Flavor: AssetFlavor.Model, AssetPath: { } path }] ? path : null;

    /// <summary>
    /// The one clip being dragged from the Project panel, as a state names it: a model's clip unfolded
    /// beside it (<c>models/dino.fbx#Idle</c>), a model holding only one, or a clip file; null for anything else.
    /// </summary>
    private string? DraggedClip => _dragging switch
    {
        [ModelPartViewModel { Kind: ModelPartKind.Clip, Reference: { } clip }] => clip,
        [ImportedPartViewModel { Kind: ImportedKind.Clip, Reference: { } made }] => made,
        [AssetEntryViewModel { IsAnimationClip: true, AssetPath: { } path }] => path,
        [AssetEntryViewModel { Flavor: AssetFlavor.Model } model] when _editor.Project.PartsOf(model).Where(part => part.Kind == ModelPartKind.Clip).ToList() is [{ Reference: { } only }] => only,
        _ => null,
    };

    /// <summary>The one mesh of a model being dragged from the Project panel, unfolded beside it, as a Mesh slot names it (<c>models/dino.fbx#Meshes/Body</c>); null for anything else.</summary>
    private string? DraggedMesh => _dragging switch
    {
        [ModelPartViewModel { Kind: ModelPartKind.Mesh, Reference: { } mesh }] => mesh,
        [ImportedPartViewModel { Kind: ImportedKind.Mesh, Reference: { } made }] => made,
        _ => null,
    };

    /// <summary>
    /// The one material of a model being dragged from the Project panel, unfolded beside it, as a
    /// material slot names it (<c>models/dino.fbx#Materials/Skin</c>), or one an importer made of a file
    /// (<c>props/rocks.vox#Stone</c>); null for anything else.
    /// </summary>
    private string? DraggedModelMaterial => _dragging switch
    {
        [ModelPartViewModel { Kind: ModelPartKind.Material, Reference: { } material }] => material,
        [ImportedPartViewModel { Kind: ImportedKind.Material, Reference: { } made }] => made,
        _ => null,
    };

    /// <summary>The one sound clip being dragged from the Project panel, by its path under the asset root - a sound file's, a localized one's, or one an importer made's, <c>sfx/bank.sfx#Jump</c>; null for anything else.</summary>
    private string? DraggedAudio => _dragging switch
    {
        [AssetEntryViewModel { IsAudio: true, AssetPath: { } path }] => path,
        [ImportedPartViewModel { Kind: ImportedKind.Sound, Reference: { } made }] => made,
        _ => DraggedLocalized(LocalizedKind.Sound),
    };

    /// <summary>The one localized asset of <paramref name="kind"/> being dragged from the Project panel, by its path under the asset root; null for anything else.</summary>
    private string? DraggedLocalized(LocalizedKind kind) =>
        _dragging is [AssetEntryViewModel { IsLocalized: true, Localizes: { } localizes, AssetPath: { } path }] && localizes == kind ? path : null;

    /// <summary>The one image, sound or font being dragged from the Project panel, which a localized asset's slot takes, by its path under the asset root; null for anything else.</summary>
    private string? DraggedLocalizable =>
        _dragging is [AssetEntryViewModel { IsLocalized: false, AssetPath: { } path }] && LocalizedAsset.KindOf(path) is not null ? path : null;

    /// <summary>The one animator controller being dragged from the Project panel, by its path under the asset root; null for anything else.</summary>
    private string? DraggedController =>
        _dragging is [AssetEntryViewModel { IsController: true, AssetPath: { } path }] ? path : null;

    /// <summary>The render texture being dragged from the Project panel, alone, by its path under the assets; null for anything else.</summary>
    private string? DraggedRenderTexture =>
        _dragging is [AssetEntryViewModel { IsRenderTexture: true, AssetPath: { } path }] ? path : null;

    /// <summary>The video being dragged from the Project panel, alone, by its path under the assets; null for anything else.</summary>
    private string? DraggedVideo =>
        _dragging is [AssetEntryViewModel { IsVideo: true, AssetPath: { } path }] ? path : null;

    /// <summary>
    /// The data asset being dragged from the Project panel, by its path under the assets - a file's, or
    /// one an importer made's, <c>items.csv#Sword</c> - where it is of the kind <paramref name="type"/>
    /// names; null otherwise.
    /// </summary>
    private string? DraggedData(string? type) => type is null ? null : _dragging switch
    {
        [AssetEntryViewModel { IsDataAsset: true, AssetPath: { } path } entry] when _editor.Project.DataAssetKindOf(entry) == type => path,
        [ImportedPartViewModel { Kind: ImportedKind.Data, Reference: { } made } part] when part.DataType == type => made,
        _ => null,
    };

    /// <summary>
    /// The one file being dragged from the Project panel, by its path under the assets, where it ends in
    /// <paramref name="ending"/> - or, for none, where the engine has no kind of its own for it; null otherwise.
    /// </summary>
    private string? DraggedFile(string? ending) =>
        _dragging is [AssetEntryViewModel { AssetPath: { } path } entry]
            && (ending is null ? entry.Flavor == AssetFlavor.Unknown : path.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            ? path
            : null;

    /// <summary>The one scene being dragged from the Project panel, by its path under the asset root; null for anything else.</summary>
    private string? DraggedScene =>
        _dragging is [AssetEntryViewModel { IsScene: true, AssetPath: { } path }] ? path : null;

    /// <summary>The one UI document being dragged from the Project panel, by its path under the asset root; null for anything else.</summary>
    private string? DraggedUiDocument =>
        _dragging is [AssetEntryViewModel { IsUiDocument: true, AssetPath: { } path }] ? path : null;

    /// <summary>The UI document last asked whether it can be placed in the one open on its own, and why not; see <see cref="WhyNotPlaced"/>.</summary>
    private (string Document, string? Why)? _placing;

    /// <summary>
    /// Why what the Project panel drags cannot go where it was over last frame, which what is dragged
    /// says, as a row's drag does; and the same being found this frame.
    /// </summary>
    private string? _assetRefused;

    private string? _assetRefusing;

    /// <summary>The one material file being dragged from the Project panel, by its path under the asset root; null for anything else.</summary>
    private string? DraggedMaterial =>
        _dragging is [AssetEntryViewModel { IsMaterial: true, AssetPath: { } path }] ? path : null;

    /// <summary>
    /// The one image being dragged from the Project panel, by its path under the asset root; null for
    /// anything else, and for an image imported as a Cubemap or a 3D texture, which nothing but a sky
    /// or a fog volume draws.
    /// </summary>
    private string? DraggedImage => _dragging switch
    {
        [AssetEntryViewModel { Flavor: AssetFlavor.Image, AssetPath: { } path }] when !_editor.Project.IsCubemap(path) && !_editor.Project.IsVolume(path) => path,
        [ImportedPartViewModel { Kind: ImportedKind.Image, Reference: { } made }] => made,

        // A file an importer made an image of first is that image, as its path names it.
        [AssetEntryViewModel { Flavor: AssetFlavor.Imported, AssetPath: { } file } entry] when _editor.Project.ImportedOf(entry) is [ImportedPartViewModel { Kind: ImportedKind.Image }, ..] => file,
        _ => null,
    };

    /// <summary>The one image imported as a 3D texture being dragged from the Project panel, by its path under the asset root: what a fog volume takes; null for anything else.</summary>
    private string? DraggedVolume =>
        _dragging is [AssetEntryViewModel { Flavor: AssetFlavor.Image, AssetPath: { } path }] && _editor.Project.IsVolume(path) ? path : null;

    /// <summary>The one image imported as a Cubemap being dragged from the Project panel, by its path under the asset root: what a skybox takes; null for anything else.</summary>
    private string? DraggedCubemap =>
        _dragging is [AssetEntryViewModel { Flavor: AssetFlavor.Image, AssetPath: { } path }] && _editor.Project.IsCubemap(path) ? path : null;

    /// <summary>The one image, or localized image, being dragged from the Project panel, by its path under the asset root: what a sprite or an image slot takes; null for anything else.</summary>
    private string? DraggedImageOrLocalized => DraggedImage ?? DraggedLocalized(LocalizedKind.Image);

    /// <summary>The slice the Project panel is dragging, alone, with its image's path under the asset root; null for anything else.</summary>
    private (string Image, SpriteSlice Slice)? DraggedSlice =>
        _dragging is [SliceEntryViewModel { ImagePath: { } path } slice] ? (path, slice.Slice) : null;

    /// <summary>
    /// Images and slices the Project panel is dragging together, two or more and nothing else: the
    /// frames of a sprite that plays them (<see cref="SpriteAnimation"/>); null for anything else.
    /// </summary>
    private List<DraggedFrame>? DraggedFrames
    {
        get
        {
            if (_dragging is not { Count: >= 2 } dragging)
            {
                return null;
            }

            var frames = new List<DraggedFrame>(dragging.Count);
            foreach (ProjectItemViewModel item in dragging)
            {
                switch (item)
                {
                    case AssetEntryViewModel { Flavor: AssetFlavor.Image, AssetPath: { } image }:
                        frames.Add(new DraggedFrame(image, null));
                        break;
                    case SliceEntryViewModel { ImagePath: { } sliced } slice:
                        frames.Add(new DraggedFrame(sliced, slice.Slice));
                        break;
                    case ImportedPartViewModel { Kind: ImportedKind.Image, Reference: { } made }:
                        frames.Add(new DraggedFrame(made, null));
                        break;
                    default:
                        return null;
                }
            }

            return frames;
        }
    }
}
