using System.Globalization;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// The layout file: which panels and windows are open, where the main window is, and what each
/// panel was left showing, written as the editor closes and read as it opens.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>What the layout file says while the Sprite Editor is open: it starts closed.</summary>
    private const string SpriteEditorOpenKey = "SpriteEditorOpen";

    /// <summary>What the layout file says while the Animation window is open: it starts closed too.</summary>
    private const string AnimationOpenKey = "AnimationOpen";

    /// <summary>What the layout file says while the Style Sheets panel is open: it starts closed too.</summary>
    private const string StyleSheetsOpenKey = "StyleSheetsOpen";

    /// <summary>The panels that start closed, each with what the layout file says while it is open.</summary>
    private static readonly (string Panel, string OpenKey)[] StartClosed = [(SpriteEditorPanel, SpriteEditorOpenKey), (AnimationPanel, AnimationOpenKey), (StyleSheetsPanel, StyleSheetsOpenKey), (TilePalettePanel, TilePaletteOpenKey), (ProfilerPanel, ProfilerOpenKey), (LocalizationPanel, LocalizationOpenKey), (VersionControlPanel, VersionControlOpenKey)];

    /// <summary>
    /// The first of the paint textures the Animation window shows the images of its clip's frames in,
    /// one an image, as many as <see cref="AnimationWindowViewModel.MostPictures"/>: after the Sprite Editor's.
    /// </summary>
    internal const uint AnimationTextures = 17;

    /// <summary>
    /// The paint texture the canvas of the UI document open on its own is drawn in, which the Scene
    /// panel shows in place of the scene: after the Animation window's.
    /// </summary>
    internal const uint CanvasTexture = AnimationTextures + AnimationWindowViewModel.MostPictures;

    /// <summary>
    /// The first of the paint textures the Package Manager draws the store's icons in, as many as
    /// <see cref="StoreIconSlots"/>, each a package's while it is shown: after the canvas's.
    /// </summary>
    internal const uint StoreIconTextures = CanvasTexture + 1;

    /// <summary>How many of the store's icons there are textures for at once; past it, they are handed out again.</summary>
    internal const int StoreIconSlots = 64;

    /// <summary>
    /// The first of the paint textures the Project panel draws its images' pictures in, as many as
    /// <see cref="ThumbnailSlots"/>, each a tile's while it is shown: after the About window's.
    /// </summary>
    internal const uint ThumbnailTextures = AboutTexture + 1;

    /// <summary>How many of the Project panel's pictures there are textures for at once; past it, the one drawn longest ago gives its up.</summary>
    internal const int ThumbnailSlots = 256;

    /// <summary>How tall a preview is at an inspector's foot, a model's or a material's, its row and its picture, in logical pixels.</summary>
    internal const float ModelPaneHeight = 240f;

    /// <summary>What the closed panels are written as in the layout file.</summary>
    private const string ClosedKey = "Closed=";

    /// <summary>What the severities the Logs panel hides are written as in the layout file.</summary>
    private const string LogsHiddenKey = "LogsHidden=";

    /// <summary>What the share of the Logs panel its details take is written as in the layout file.</summary>
    private const string LogsDetailsKey = "LogsDetails=";

    /// <summary>What the Logs panel's Collapse is written as in the layout file, when it is on.</summary>
    private const string LogsCollapsedKey = "LogsCollapsed=1";

    /// <summary>What the inspector's Debug view is written as in the layout file, when it is on.</summary>
    private const string InspectorDebugKey = "InspectorDebug=1";

    /// <summary>What the width of the Project panel's folder tree is written as in the layout file.</summary>
    private const string ProjectTreeKey = "ProjectTree=";

    /// <summary>What the Project panel's icon size is written as in the layout file.</summary>
    private const string ProjectIconsKey = "ProjectIcons=";

    /// <summary>How the Scene panel draws the scene, written as in the layout file when it is not shaded.</summary>
    private const string SceneDrawKey = "SceneDraw=";

    /// <summary>The line the layout file has while the Scene panel is in its 2D view.</summary>
    private const string Scene2DKey = "Scene2D";

    /// <summary>The line the layout file has while the Scene panel draws every skin's bones.</summary>
    private const string SceneBonesKey = "SceneBones";

    /// <summary>The line the layout file has while the Scene panel's grid is switched off.</summary>
    private const string SceneNoGridKey = "SceneNoGrid";

    /// <summary>The line the layout file has while the Scene panel's gizmos are switched off.</summary>
    private const string SceneNoGizmosKey = "SceneNoGizmos";

    /// <summary>The line the layout file has while the Scene panel is lit by the editor's lights, not the scene's.</summary>
    private const string SceneNoLightingKey = "SceneNoLighting";

    /// <summary>The line the layout file has while the Scene panel draws the clear color in place of the game's sky.</summary>
    private const string SceneNoSkyKey = "SceneNoSky";

    /// <summary>The line the layout file has while the Scene panel's magnet is on, the handles snapping without Ctrl.</summary>
    private const string SceneSnapKey = "SceneSnap";

    /// <summary>The line the layout file has while the Game panel's Mute Audio is on.</summary>
    private const string GameMuteKey = "GameMute";

    /// <summary>The line the layout file has while the Game panel's Maximize on Play is on.</summary>
    private const string GameMaximizeKey = "GameMaximizeOnPlay";

    /// <summary>The start of the layout file's line saying what separates a spreadsheet's cells, <c>Semicolon</c>, unless a comma does.</summary>
    private const string SheetSeparatorKey = "SheetSeparator=";

    /// <summary>The line the layout file has while a spreadsheet exported has only the entries missing a translation.</summary>
    private const string SheetMissingKey = "SheetMissing";

    /// <summary>The start of the layout file's line saying the size screenshots are taken at, <c>1920x1080</c>, unless it is the Game view's own.</summary>
    private const string ScreenshotSizeKey = "ScreenshotSize=";

    /// <summary>The line the layout file has while the size screenshots are taken at is turned.</summary>
    private const string ScreenshotRotatedKey = "ScreenshotRotated";

    /// <summary>The start of the layout file's line saying the size the Game panel draws the game at, <c>1920x1080</c>, unless it is the panel's own.</summary>
    private const string GameSizeKey = "GameViewSize=";

    /// <summary>The start of the layout file's line the Project Settings window has while it is open, its page after it.</summary>
    private const string SettingsOpenKey = "ProjectSettingsOpen=";

    /// <summary>
    /// The windows of their own, beside Project Settings, kept open from one start to the next: the
    /// layout file's line for each while it is open, whether it is, and how it is opened again - as
    /// the menu opens it, but brought forward by nobody.
    /// </summary>
    private static readonly (string Key, Func<Panels, bool> Open, Action<Panels> Reopen)[] UtilityWindows =
    [
        ("PreferencesOpen", panels => panels._preferencesOpen, panels => panels._preferencesOpen = true),
        ("PackageManagerOpen", panels => panels._packagesOpen, panels =>
        {
            panels._packagesOpen = true;
            panels._editor.Packages.Refresh();
            panels._editor.Packages.AskWebsite();
        }),
        ("BuildSettingsOpen", panels => panels._buildOpen, panels =>
        {
            panels._buildOpen = true;
            panels._editor.BuildSettings.Reload();
        }),
        ("AddressablesOpen", panels => panels._addressablesOpen, panels => panels._addressablesOpen = true),
    ];

    /// <summary>The windows of their own a layout file read says were open, opened again with the next frame drawn.</summary>
    private (string? Settings, List<Action<Panels>> Others)? _reopen;

    /// <summary>
    /// Where the editor's main window is, kept with the layout so that it opens there again: told by
    /// the frame loop, from what the engine says of the window, and saved when it changes.
    /// </summary>
    public EditorWindowPlace? MainWindow
    {
        get => _mainWindow;
        set
        {
            if (value != _mainWindow)
            {
                _mainWindow = value;
                Layout.Changed();
            }
        }
    }

    private EditorWindowPlace? _mainWindow;

    /// <summary>The line the layout file has while the size the Game panel draws the game at is turned.</summary>
    private const string GameRotatedKey = "GameViewRotated";

    /// <summary>The start of the layout file's line listing the sizes typed under Custom, <c>320x240;1000x1000</c>.</summary>
    private const string CustomSizesKey = "ViewSizesCustom=";

    /// <summary>The start of the layout file's line saying how many times screenshots are supersampled, unless once.</summary>
    private const string ScreenshotSupersampleKey = "ScreenshotSupersample=";

    /// <summary>The start of the layout file's line saying how screenshots are kept, by name, unless saved to a file alone.</summary>
    private const string ScreenshotSaveKey = "ScreenshotSave=";

    /// <summary>The start of the layout file's line saying the kind of file screenshots are saved as, by name, unless a PNG.</summary>
    private const string ScreenshotFormatKey = "ScreenshotFormat=";

    /// <summary>The start of the layout file's line saying the size videos are recorded at, <c>1920x1080</c>, unless it is the Game view's own.</summary>
    private const string VideoSizeKey = "VideoSize=";

    /// <summary>The line the layout file has while the size videos are recorded at is turned.</summary>
    private const string VideoRotatedKey = "VideoRotated";

    /// <summary>The start of the layout file's line saying how many pictures a second videos are, unless 60.</summary>
    private const string VideoFpsKey = "VideoFps=";

    /// <summary>The start of the layout file's line saying how good videos' pictures are, by name, unless Medium.</summary>
    private const string VideoQualityKey = "VideoQuality=";

    /// <summary>The line the layout file has while videos are recorded as the game plays, rather than steadily.</summary>
    private const string VideoRealTimeKey = "VideoRealTime";

    /// <summary>The line the layout file has while videos are recorded without the game's sound.</summary>
    private const string VideoSilentKey = "VideoSilent";

    /// <summary>The line the layout file has while videos are recorded without the mouse cursor.</summary>
    private const string VideoNoCursorKey = "VideoNoCursor";

    /// <summary>What the layout file keeps for the panels.</summary>
    /// <remarks>
    /// Which panels are closed, which severities the Logs panel hides - a filter somebody turned
    /// off every morning is a filter the editor forgot - how much of the Logs panel the details
    /// take, whether the inspector is in its Debug view, and how the Scene panel draws. Nothing is written for what is as it
    /// starts, so an untouched arrangement writes nothing.
    /// </remarks>
    private IEnumerable<string> WriteSection()
    {
        // In the menu's order rather than the set's, so the file does not change for nothing; the Sprite
        // Editor, which starts closed, is written down only when it is open.
        string[] closed = [.. WindowMenu.Select(panel => panel.Title).Where(title => !StartClosed.Any(start => start.Panel == title) && _closed.Contains(title))];
        if (closed.Length > 0)
        {
            yield return ClosedKey + string.Join(',', closed);
        }

        foreach ((string panel, string key) in StartClosed)
        {
            if (!_closed.Contains(panel))
            {
                yield return key;
            }
        }

        string[] hidden = [.. Severities.Where(filter => !_editor.Logs.Shows(filter.Severity)).Select(filter => filter.Name)];

        if (hidden.Length > 0)
        {
            yield return LogsHiddenKey + string.Join(',', hidden);
        }

        if (_editor.Logs.Collapse)
        {
            yield return LogsCollapsedKey;
        }

        // Whatever the machine's language, so a file written with a decimal comma reads back.
        string share = _detailsShare.ToString("0.###", CultureInfo.InvariantCulture);

        if (share != DefaultDetailsShare.ToString("0.###", CultureInfo.InvariantCulture))
        {
            yield return LogsDetailsKey + share;
        }

        // The inspector's mode is kept; somebody who debugs with it every day does not want to ask
        // for it every morning.
        if (_editor.Inspector.Debug)
        {
            yield return InspectorDebugKey;
        }

        // The Project panel's shape: how wide its folders are and how big its icons.
        if (_treeWidth != DefaultTreeWidth)
        {
            yield return ProjectTreeKey + _treeWidth.ToString("0", CultureInfo.InvariantCulture);
        }

        if (_editor.Project.IconSize != ProjectViewModel.DefaultIconSize)
        {
            yield return ProjectIconsKey + _editor.Project.IconSize.ToString(CultureInfo.InvariantCulture);
        }

        // How the Scene panel draws, as asked: a wireframe asked for where the GPU draws no lines is
        // still what was asked for.
        if (_editor.Scene.Draw != SceneDraw.Shaded)
        {
            yield return SceneDrawKey + _editor.Scene.Draw;
        }

        // And whether it is in its 2D view, which a project making a 2D game opens in again.
        if (_editor.Scene.Camera.TwoD)
        {
            yield return Scene2DKey;
        }

        // And whether it draws the skins' bones.
        if (_editor.Scene.Bones)
        {
            yield return SceneBonesKey;
        }

        // And whether its grid is switched off, which it is not until somebody does.
        if (!_editor.Scene.Grid)
        {
            yield return SceneNoGridKey;
        }

        // And whether it draws gizmos, the same.
        if (!_editor.Scene.Gizmos)
        {
            yield return SceneNoGizmosKey;
        }

        // And whether it is lit by the scene's own lights, the same.
        if (!_editor.Scene.Lighting)
        {
            yield return SceneNoLightingKey;
        }

        // And whether it draws the game's sky, the same.
        if (!_editor.Scene.Sky)
        {
            yield return SceneNoSkyKey;
        }

        // And whether its handles snap without Ctrl, as whoever drags them works.
        if (_editor.Scene.Snap)
        {
            yield return SceneSnapKey;
        }

        // And whether the game is heard: somebody who works with it muted wants it muted tomorrow.
        if (_editor.MuteAudio)
        {
            yield return GameMuteKey;
        }

        // And whether it fills the editor as the game plays, as whoever plays it works.
        if (MaximizeOnPlay)
        {
            yield return GameMaximizeKey;
        }

        // And how spreadsheets are exported, as the program they open in reads them.
        if (SheetSeparator != SheetSeparator.Comma)
        {
            yield return SheetSeparatorKey + SheetSeparator;
        }

        if (SheetRows == SheetRows.Missing)
        {
            yield return SheetMissingKey;
        }

        // And the sizes typed under Custom, kept for next time, before the sizes picked, which may be them.
        if (_editor.CustomSizes.Sizes.Count > 0)
        {
            yield return CustomSizesKey + string.Join(';', _editor.CustomSizes.Sizes.Select(size => SizeText(size.Width, size.Height)));
        }

        // And the size the Game panel draws the game at.
        foreach (string line in SizeLines(_editor.GameSize, GameSizeKey, GameRotatedKey))
        {
            yield return line;
        }

        // And how screenshots are taken, as whoever takes them set it.
        ScreenshotViewModel shots = _editor.Screenshots;
        foreach (string line in SizeLines(shots.Choice, ScreenshotSizeKey, ScreenshotRotatedKey))
        {
            yield return line;
        }

        if (shots.Supersample != 1)
        {
            yield return ScreenshotSupersampleKey + shots.Supersample.ToString(CultureInfo.InvariantCulture);
        }

        if (shots.Saving != ScreenshotSaving.File)
        {
            yield return ScreenshotSaveKey + shots.Saving;
        }

        if (shots.Format != ScreenshotFormat.Png)
        {
            yield return ScreenshotFormatKey + shots.Format;
        }

        // And how videos are recorded.
        VideoViewModel video = _editor.Video;
        foreach (string line in SizeLines(video.Choice, VideoSizeKey, VideoRotatedKey))
        {
            yield return line;
        }

        if (video.Fps != 60)
        {
            yield return VideoFpsKey + video.Fps.ToString(CultureInfo.InvariantCulture);
        }

        if (video.Quality != RecordingQuality.Medium)
        {
            yield return VideoQualityKey + video.Quality;
        }

        if (video.Timing == VideoTiming.RealTime)
        {
            yield return VideoRealTimeKey;
        }

        if (!video.Sound)
        {
            yield return VideoSilentKey;
        }

        if (!video.Cursor)
        {
            yield return VideoNoCursorKey;
        }

        // Where the main window was, so it opens there again; read before the window is opened,
        // from the file itself (EditorWindowPlace.Read).
        if (MainWindow is { } place)
        {
            yield return place.Line;
        }

        // The windows of their own that were open, so they are open again, where the library keeps
        // them; Project Settings at its page.
        if (_settingsOpen)
        {
            yield return SettingsOpenKey + _editor.ProjectSettings.Category;
        }

        foreach ((string key, Func<Panels, bool> open, _) in UtilityWindows)
        {
            if (open(this))
            {
                yield return key;
            }
        }
    }

    /// <summary>A size as the layout file writes it: <c>1920x1080</c>.</summary>
    private static string SizeText(uint width, uint height) => string.Create(CultureInfo.InvariantCulture, $"{width}x{height}");

    /// <summary>The layout file's lines for a size picked: its size, unless Automatic, and whether it is turned.</summary>
    private static IEnumerable<string> SizeLines(SizeChoice choice, string sizeKey, string rotatedKey)
    {
        if (choice.Size is { } size)
        {
            yield return sizeKey + SizeText(size.Width, size.Height);
            if (choice.Rotated)
            {
                yield return rotatedKey;
            }
        }
    }

    /// <summary>A size as the layout file writes it, read back; null for what is not one.</summary>
    private static (uint Width, uint Height)? ReadSize(ReadOnlySpan<char> said)
    {
        int by = said.IndexOf('x');
        return by > 0 &&
            uint.TryParse(said[..by], NumberStyles.None, CultureInfo.InvariantCulture, out uint width) &&
            uint.TryParse(said[(by + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out uint height) &&
            width > 0 && height > 0
            ? (width, height)
            : null;
    }

    /// <summary>The size a layout file's line picks: the list's, with its name, one of the person's, or one of its own.</summary>
    private ViewSize? PickedSize(ReadOnlySpan<char> said) => ReadSize(said) is { } read
        ? ViewSizes.Find(read.Width, read.Height)
            ?? _editor.CustomSizes.Sizes.FirstOrDefault(size => size.Is(read.Width, read.Height))
            ?? new ViewSize(read.Width, read.Height)
        : null;

    private void ReadSection(IReadOnlyList<string> lines)
    {
        _closed.Clear();
        foreach ((string panel, string key) in StartClosed)
        {
            if (!lines.Contains(key))
            {
                _closed.Add(panel);
            }
        }
        _detailsShare = DefaultDetailsShare;
        _treeWidth = DefaultTreeWidth;
        _editor.Project.IconSize = ProjectViewModel.DefaultIconSize;
        _editor.Inspector.Debug = lines.Contains(InspectorDebugKey);
        _editor.Scene.Draw = SceneDraw.Shaded;
        _editor.Scene.Bones = lines.Contains(SceneBonesKey);
        _editor.Scene.Grid = !lines.Contains(SceneNoGridKey);
        _editor.Scene.Gizmos = !lines.Contains(SceneNoGizmosKey);
        _editor.Scene.Lighting = !lines.Contains(SceneNoLightingKey);
        _editor.Scene.Sky = !lines.Contains(SceneNoSkyKey);
        _editor.Scene.Snap = lines.Contains(SceneSnapKey);
        _editor.MuteAudio = lines.Contains(GameMuteKey);
        MaximizeOnPlay = lines.Contains(GameMaximizeKey);
        SheetRows = lines.Contains(SheetMissingKey) ? SheetRows.Missing : SheetRows.All;
        SheetSeparator = lines.FirstOrDefault(line => line.StartsWith(SheetSeparatorKey, StringComparison.Ordinal)) is { } separated
            && Enum.TryParse(separated.AsSpan(SheetSeparatorKey.Length), out SheetSeparator told)
            ? told
            : SheetSeparator.Comma;
        ScreenshotViewModel shots = _editor.Screenshots;
        _editor.CustomSizes.Clear();
        _editor.GameSize.Size = null;
        _editor.GameSize.Rotated = lines.Contains(GameRotatedKey);
        shots.Choice.Size = null;
        shots.Choice.Rotated = lines.Contains(ScreenshotRotatedKey);
        shots.Supersample = 1;
        shots.Saving = ScreenshotSaving.File;
        shots.Format = ScreenshotFormat.Png;
        VideoViewModel video = _editor.Video;
        video.Choice.Size = null;
        video.Choice.Rotated = lines.Contains(VideoRotatedKey);
        video.Fps = 60;
        video.Quality = RecordingQuality.Medium;
        video.Timing = lines.Contains(VideoRealTimeKey) ? VideoTiming.RealTime : VideoTiming.Steady;
        video.Sound = !lines.Contains(VideoSilentKey);
        video.Cursor = !lines.Contains(VideoNoCursorKey);
        if (lines.Contains(Scene2DKey))
        {
            _editor.Scene.Camera.OpenInTwoD();
        }
        else
        {
            _editor.Scene.Camera.SetTwoD(false, instant: true);
        }

        foreach ((LogSeverity severity, _) in Severities)
        {
            _editor.Logs.Show(severity, true);
        }

        foreach (string line in lines)
        {
            if (line.StartsWith(ClosedKey, StringComparison.Ordinal))
            {
                // Only names this editor has: a file from a version with a panel since removed
                // should not leave a title nobody can open again counted as closed.
                foreach (string title in line[ClosedKey.Length..].Split(','))
                {
                    if (WindowMenu.Any(panel => panel.Title == title))
                    {
                        _closed.Add(title);
                    }
                }
            }
            else if (line.StartsWith(LogsHiddenKey, StringComparison.Ordinal))
            {
                foreach (string name in line[LogsHiddenKey.Length..].Split(','))
                {
                    foreach ((LogSeverity severity, string known) in Severities)
                    {
                        if (known == name)
                        {
                            _editor.Logs.Show(severity, false);
                        }
                    }
                }
            }
            else if (line == LogsCollapsedKey)
            {
                _editor.Logs.Collapse = true;
            }
            else if (line.StartsWith(LogsDetailsKey, StringComparison.Ordinal) &&
                float.TryParse(line.AsSpan(LogsDetailsKey.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float share) &&
                float.IsFinite(share))
            {
                DetailsShare = share;
            }
            else if (line.StartsWith(ProjectTreeKey, StringComparison.Ordinal) &&
                float.TryParse(line.AsSpan(ProjectTreeKey.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float tree) &&
                float.IsFinite(tree))
            {
                _treeWidth = Math.Clamp(tree, LeastTreeWidth, MostTreeWidth);
            }
            else if (line.StartsWith(ProjectIconsKey, StringComparison.Ordinal) &&
                int.TryParse(line.AsSpan(ProjectIconsKey.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int icons))
            {
                _editor.Project.IconSize = icons;
            }
            else if (line.StartsWith(SceneDrawKey, StringComparison.Ordinal) &&
                Enum.TryParse(line.AsSpan(SceneDrawKey.Length), out SceneDraw draw) &&
                Enum.IsDefined(draw) && !char.IsDigit(line[SceneDrawKey.Length]))
            {
                // By name only: a number, which the parse would take too, is no way the file writes.
                _editor.Scene.Draw = draw;
            }
            else if (line.StartsWith(CustomSizesKey, StringComparison.Ordinal))
            {
                foreach (string each in line[CustomSizesKey.Length..].Split(';'))
                {
                    if (ReadSize(each) is { } custom)
                    {
                        _editor.CustomSizes.Remember(custom.Width, custom.Height);
                    }
                }
            }
            else if (line.StartsWith(GameSizeKey, StringComparison.Ordinal))
            {
                _editor.GameSize.Size = PickedSize(line.AsSpan(GameSizeKey.Length));
            }
            else if (line.StartsWith(ScreenshotSizeKey, StringComparison.Ordinal))
            {
                shots.Choice.Size = PickedSize(line.AsSpan(ScreenshotSizeKey.Length));
            }
            else if (line.StartsWith(ScreenshotSupersampleKey, StringComparison.Ordinal) &&
                uint.TryParse(line.AsSpan(ScreenshotSupersampleKey.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint times))
            {
                shots.Supersample = times;
            }
            else if (line.StartsWith(ScreenshotSaveKey, StringComparison.Ordinal) &&
                Enum.TryParse(line.AsSpan(ScreenshotSaveKey.Length), out ScreenshotSaving saving) &&
                Enum.IsDefined(saving) && !char.IsDigit(line[ScreenshotSaveKey.Length]))
            {
                shots.Saving = saving;
            }
            else if (line.StartsWith(ScreenshotFormatKey, StringComparison.Ordinal) &&
                Enum.TryParse(line.AsSpan(ScreenshotFormatKey.Length), out ScreenshotFormat format) &&
                Enum.IsDefined(format) && !char.IsDigit(line[ScreenshotFormatKey.Length]))
            {
                shots.Format = format;
            }
            else if (line.StartsWith(VideoSizeKey, StringComparison.Ordinal))
            {
                video.Choice.Size = PickedSize(line.AsSpan(VideoSizeKey.Length));
            }
            else if (line.StartsWith(VideoFpsKey, StringComparison.Ordinal) &&
                uint.TryParse(line.AsSpan(VideoFpsKey.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint fps))
            {
                video.Fps = fps;
            }
            else if (line.StartsWith(VideoQualityKey, StringComparison.Ordinal) &&
                Enum.TryParse(line.AsSpan(VideoQualityKey.Length), out RecordingQuality quality) &&
                Enum.IsDefined(quality) && !char.IsDigit(line[VideoQualityKey.Length]))
            {
                video.Quality = quality;
            }
        }

        // The windows of their own as the file has them: those it says were open opened again with
        // the next frame, and the rest closed.
        _settingsOpen = false;
        _preferencesOpen = false;
        _packagesOpen = false;
        _buildOpen = false;
        _addressablesOpen = false;
        string? settings = lines.FirstOrDefault(line => line.StartsWith(SettingsOpenKey, StringComparison.Ordinal))?[SettingsOpenKey.Length..];
        List<Action<Panels>> others = [.. UtilityWindows.Where(window => lines.Contains(window.Key)).Select(window => window.Reopen)];
        _reopen = settings is not null || others.Count > 0 ? (settings, others) : null;
    }

    /// <summary>
    /// Opens again the windows of their own the layout file said were open (<see cref="ReadSection"/>),
    /// as the menu opens each but bringing none forward, and Project Settings at the page it was at,
    /// or Player for a page there is no more.
    /// </summary>
    private void Reopen()
    {
        if (_reopen is not { } reopen)
        {
            return;
        }

        _reopen = null;
        (string? page, List<Action<Panels>> windows) = reopen;
        if (page is not null)
        {
            ProjectSettingsViewModel project = _editor.ProjectSettings;
            project.Category = project.Categories.Contains(page) ? page : ProjectSettingsViewModel.PlayerCategory;
            project.Reload();
            _settingsOpen = true;
        }

        foreach (Action<Panels> open in windows)
        {
            open(this);
        }
    }
}
