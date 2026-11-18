using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// Painting a Tilemap: the Scene panel's Select, Paint, Rectangle, Fill, Erase and Pick tools,
/// offered while one is picked, and the Tile Palette, its tile set to pick the brush from. See
/// <see cref="TilePainting"/> and <see cref="TilePaletteViewModel"/>.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The Tile Palette, which shows the picked Tilemap's tile set to pick the brush from.</summary>
    internal const string TilePalettePanel = "Tile Palette";

    /// <summary>What the layout file says while the Tile Palette is open: it starts closed.</summary>
    private const string TilePaletteOpenKey = "TilePaletteOpen";

    /// <summary>The paint texture the Tile Palette draws its tile set in, which the Scene panel draws the brush from: after the Project panel's pictures.</summary>
    internal const uint TilePaletteTexture = ThumbnailTextures + ThumbnailSlots;

    /// <summary>
    /// The first of the paint textures Player's layered icons are drawn in, macOS's, Android's and
    /// iOS's, four each in that order: each platform's icon as it is shown, then its layers'
    /// pictures, after the Tile Palette's.
    /// </summary>
    internal const uint LayeredIconTextures = TilePaletteTexture + 1;

    /// <summary>The tools for a Tilemap, in the Scene row's order: each one's icon, its name and its key.</summary>
    private static readonly (TileTool Tool, string Icon, string Name, string Key, ImGuiKey Chord)[] TileTools =
    [
        (TileTool.Select, Icons.Selection, "Select", "S", ImGuiKey.S),
        (TileTool.Paint, Icons.PaintBrush, "Paint", "B", ImGuiKey.B),
        (TileTool.Rectangle, Icons.Rectangle, "Rectangle", "U", ImGuiKey.U),
        (TileTool.Fill, Icons.PaintBucket, "Fill", "G", ImGuiKey.G),
        (TileTool.Erase, Icons.Eraser, "Erase", "D", ImGuiKey.D),
        (TileTool.Pick, Icons.Eyedropper, "Pick", "I", ImGuiKey.I),
    ];

    /// <summary>What each tool does, as its button says when the pointer rests on it.</summary>
    private static string TileToolTip(TileTool tool, string name, string key) => tool switch
    {
        TileTool.Paint => $"{name} ({key}): lay the brush where the pointer is, dragged to lay it all the way",
        TileTool.Rectangle => $"{name} ({key}): fill a rectangle of cells with the brush, dragged from corner to corner",
        TileTool.Fill => $"{name} ({key}): fill the cells joined to the one clicked, holding what it holds",
        TileTool.Erase => $"{name} ({key}): take away the tile under the pointer, dragged to take every one it passes",
        TileTool.Select => $"{name} ({key}): pick a rectangle of cells, with Shift more, with Ctrl fewer; drag them to move their tiles, Delete to take them away, Ctrl+C to take them up as the brush",
        _ => $"{name} ({key}): take the tile under the pointer up as the brush, dragged to take a rectangle of them",
    };

    /// <summary>The faintness the brush is drawn with where it would go.</summary>
    private const float TileGhostAlpha = 0.6f;

    /// <summary>
    /// What the painting tools read of a Tilemap and change in it: the world's, which the editor gives
    /// the panels; none draws no tool.
    /// </summary>
    public ITileSurface? Tiles { get; set; }

    /// <summary>The tile set's picture version the Tile Palette's texture holds; none while it holds none.</summary>
    private int _paletteUploaded = -1;

    /// <summary>Whether the Tile Palette's texture holds the tile set it shows.</summary>
    private bool _paletteShown;

    /// <summary>Whether the Tile Palette was in front when it was last drawn: open, and no tab behind another.</summary>
    private bool _paletteVisible;

    /// <summary>How big a pixel of the tile set is drawn in the Tile Palette; none until it is fitted to the panel.</summary>
    private float _paletteZoom;

    /// <summary>The pixel of the tile set at the middle of the Tile Palette's canvas.</summary>
    private Vector2 _palettePan;

    /// <summary>Where a press on the Tile Palette's canvas started, in the tile set's pixels, and whether it pans.</summary>
    private (Vector2 From, bool Pans)? _palettePress;

    /// <summary>Where each of the Tile Palette's parts was last drawn, for a test to find.</summary>
    internal Dictionary<string, (Vector2 Min, Vector2 Max)> PalettePlaces { get; } = [];

    /// <summary>Where the right button went down over the Scene panel with a tool for a Tilemap chosen, for a click there to pick a tile.</summary>
    private bool _tileRightPress;

    /// <summary>
    /// Follows what is picked: the Tilemap the tools paint, when exactly one entity is picked and it
    /// carries one. Asked once a frame, before the Scene panel's handle is placed.
    /// </summary>
    private void FollowTiles()
    {
        TilePainting painting = _editor.TilePainting;
        TileTarget? target = Tiles is { } surface && _editor.Hierarchy.PickedIds is [var only] && !_editor.Play.IsPlaying
            ? surface.Target(only)
            : null;
        painting.Follow(target);
    }

    /// <summary>
    /// The tools for a Tilemap in the Scene panel's row, from <paramref name="at"/>, the end of the
    /// transform tools, after a line; <paramref name="at"/> left at the end of the last. Drawn only
    /// while one is picked.
    /// </summary>
    private void DrawTileTools(ref Vector2 at, ImDrawListPtr draw, Vector2 min, float gap, float apart)
    {
        TilePainting painting = _editor.TilePainting;
        if (painting.Target is null)
        {
            return;
        }

        // From the end of the last tool, as the line after them is.
        at.X += apart;
        float inset = ToolbarHeight / 2f - 9f;
        draw.AddLine(new Vector2(at.X + 0.5f, min.Y + inset), new Vector2(at.X + 0.5f, min.Y + ToolbarHeight - inset), ImGui.GetColorU32(ImGuiCol.Separator));
        at.X += 1f + apart;

        foreach ((TileTool tool, string icon, string name, string key, _) in TileTools)
        {
            if (ToolButtonAt(at, icon, null, new Vector2(ToolButton), painting.Tool == tool, TileToolTip(tool, name, key), $"Tile{name}"))
            {
                ChooseTileTool(tool);
            }

            at.X += ToolButton + gap;
        }

        at.X -= gap;
    }

    /// <summary>S, B, U, G, D and I, which choose a tool for the picked Tilemap; false where none is picked or none was pressed.</summary>
    private bool TileChord()
    {
        if (_editor.TilePainting.Target is null)
        {
            return false;
        }

        foreach ((TileTool tool, _, _, _, ImGuiKey chord) in TileTools)
        {
            if (ImGui.IsKeyChordPressed(chord))
            {
                ChooseTileTool(tool);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A tool chosen for a Tilemap shows the Tile Palette to pick a brush from: opened where it is
    /// closed, and brought forward where it is a tab behind another. Where it is in front already it is
    /// left be, so the panel the tool was chosen from keeps the keyboard.
    /// </summary>
    private void RevealPalette()
    {
        if (!_paletteVisible)
        {
            Show(TilePalettePanel);
        }
    }

    /// <summary>A tool for a Tilemap chosen: what was edited in the Scene view is no longer, and the Tile Palette is shown.</summary>
    private void ChooseTileTool(TileTool tool)
    {
        _editor.TilePainting.Choose(tool);
        if (!_editor.Scene.Editing.Dragging)
        {
            _editor.Scene.Editing.Stop();
        }
    }

    /// <summary>
    /// The cell of the picked Tilemap under the pointer at <paramref name="at"/> in the view, told to
    /// the tools while the pointer is over the view and nothing else holds it.
    /// </summary>
    private void PointTiles(Vector2 at, Vector2 size, bool pointing)
    {
        TilePainting painting = _editor.TilePainting;
        if (painting.Target is not { } target || (!pointing && !painting.Painting))
        {
            painting.Point(null);
            return;
        }

        painting.Point(target.CellOf(SceneEditing.PointerOn(target.World, at, _editor.Scene.Camera, size)));
    }

    /// <summary>
    /// A press over the view with a tool for a Tilemap chosen: it paints, or with Select picks cells,
    /// Shift adding to those picked and Ctrl taking from them. False where none is chosen, or no cell
    /// is under the pointer.
    /// </summary>
    private bool PressTiles()
    {
        TilePainting painting = _editor.TilePainting;
        ImGuiIOPtr io = ImGui.GetIO();
        TileSelectMode mode = io.KeyShift ? TileSelectMode.Add : io.KeyCtrl ? TileSelectMode.Remove : TileSelectMode.Replace;
        return painting.Active && Tiles is { } surface && painting.Hover is { } cell && painting.Begin(cell, surface, mode);
    }

    /// <summary>
    /// What a key does with Select chosen for the picked Tilemap, the Scene panel having the keyboard:
    /// Delete takes the picked cells' tiles away, Ctrl+X and Ctrl+C take them up as the brush, the
    /// first taking them away too, Ctrl+V chooses Paint to lay the brush, Ctrl+A picks every cell
    /// holding a tile, and Escape lets go of the cells — on a Mac, Cmd+Backspace deletes, and Cmd is
    /// Ctrl. Those keys do nothing else meanwhile, so Delete never takes the Tilemap away; null for
    /// any other key, and with another tool chosen.
    /// </summary>
    /// <returns>What to do, once the panel is drawn.</returns>
    private Action? TileSelectionChord()
    {
        TilePainting painting = _editor.TilePainting;
        if (painting.Tool != TileTool.Select || painting.Target is null || Tiles is null)
        {
            return null;
        }

        bool mac = OperatingSystem.IsMacOS();
        if (mac ? ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.Backspace) : ImGui.IsKeyPressed(ImGuiKey.Delete, false))
        {
            return DeleteTiles;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.X))
        {
            return CutTiles;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.C))
        {
            return CopyTiles;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.V))
        {
            return () => painting.PasteBrush();
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.A))
        {
            return SelectAllTiles;
        }

        return painting.HasSelection && ImGui.IsKeyPressed(ImGuiKey.Escape, false) ? () => painting.ClearSelection() : null;
    }

    /// <summary>
    /// Whether the Edit menu's Cut, Copy, Paste, Delete and Select All act on the cells Select picks:
    /// Select chosen for the picked Tilemap, and the Scene panel the last of it, the hierarchy and the
    /// Project panel to have had the keyboard, as its keys do.
    /// </summary>
    private bool TilesEdited() =>
        _tilesLast && Tiles is not null && _editor.TilePainting is { Tool: TileTool.Select, Target: not null };

    /// <summary>Takes the tiles of the cells Select picked away: Delete, one step of the undo.</summary>
    private void DeleteTiles()
    {
        if (Tiles is { } surface)
        {
            DoTiles(_editor.TilePainting.DeleteSelected(surface));
        }
    }

    /// <summary>Takes the tiles of the cells Select picked up as the brush and away: Ctrl+X, one step of the undo.</summary>
    private void CutTiles()
    {
        if (Tiles is { } surface)
        {
            DoTiles(_editor.TilePainting.CutSelected(surface));
        }
    }

    /// <summary>Takes the tiles of the cells Select picked up as the brush: Ctrl+C.</summary>
    private void CopyTiles()
    {
        if (Tiles is { } surface)
        {
            _editor.TilePainting.CopySelected(surface);
        }
    }

    /// <summary>Picks every cell of the Tilemap holding a tile: Ctrl+A.</summary>
    private void SelectAllTiles()
    {
        if (Tiles is { } surface)
        {
            _editor.TilePainting.SelectAll(surface);
        }
    }

    /// <summary>Makes <paramref name="change"/> a step of the undo, where there is one.</summary>
    private void DoTiles(Change? change)
    {
        if (change is not null)
        {
            _editor.Do(change);
        }
    }

    /// <summary>
    /// A stroke held on: the tools told where the pointer is, Escape putting the tiles back, and the
    /// button let go of making the stroke one step of the undo. A right-click — the right button let
    /// go of where it went down — picks the tile under the pointer as the brush.
    /// </summary>
    private void DragTiles(Vector2 at, Vector2 size)
    {
        TilePainting painting = _editor.TilePainting;
        if (Tiles is not { } surface)
        {
            return;
        }

        if (painting.Active && ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            _tileRightPress = true;
        }

        if (_tileRightPress && ImGui.IsMouseReleased(ImGuiMouseButton.Right))
        {
            _tileRightPress = false;
            ImGuiIOPtr io = ImGui.GetIO();
            if (io.MouseDragMaxDistanceSqr[(int)ImGuiMouseButton.Right] < 16f
                && painting.Target is { } target
                && target.CellOf(SceneEditing.PointerOn(target.World, at, _editor.Scene.Camera, size)) is { } under)
            {
                painting.PickAt(under, surface);
            }
        }

        if (!painting.Painting)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            painting.Cancel(surface);
        }
        else if (!ImGui.IsItemActive())
        {
            if (painting.End(surface) is { } change)
            {
                _editor.Do(change);
            }
        }
        else if (painting.Hover is { } cell)
        {
            painting.DragTo(cell, surface);
        }
    }

    /// <summary>
    /// What a press would lay, faint where it would go, and the cells it would take outlined: white,
    /// or red where they are taken away. Over the scene, under the handles.
    /// </summary>
    private void DrawTilePreview(Vector2 min, Vector2 size)
    {
        TilePainting painting = _editor.TilePainting;
        if (painting.Target is not { } target || (!painting.Active && !painting.Painting))
        {
            return;
        }

        FlyCamera camera = _editor.Scene.Camera;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        TilePaletteViewModel palette = _editor.TilePalette;
        Vector2[]? Screen(Vector3[] corners)
        {
            var points = new Vector2[corners.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                if (SceneLens.ToScreen(camera, corners[i], size) is not { } point)
                {
                    return null;
                }

                points[i] = min + point;
            }

            return points;
        }

        if (_paletteShown && string.Equals(palette.Tileset, target.Tileset, StringComparison.Ordinal))
        {
            uint faint = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, TileGhostAlpha));
            foreach (PlacedTile ghost in painting.Ghosts)
            {
                if (palette.PartOf(ghost.Tile.Slice) is not var (low, high)
                    || Screen(target.Corners(new TileArea(ghost.X, ghost.Y, ghost.X, ghost.Y))) is not [var bottomLeft, var bottomRight, var topRight, var topLeft])
                {
                    continue;
                }

                // An image's rows run down from its top: a tile's bottom is its slice's greatest row.
                (float left, float right) = ghost.Tile.FlipX ? (high.X, low.X) : (low.X, high.X);
                (float top, float bottom) = ghost.Tile.FlipY ? (high.Y, low.Y) : (low.Y, high.Y);
                draw.AddImageQuad(
                    (IntPtr)TilePaletteTexture,
                    bottomLeft,
                    bottomRight,
                    topRight,
                    topLeft,
                    new Vector2(left, bottom),
                    new Vector2(right, bottom),
                    new Vector2(right, top),
                    new Vector2(left, top),
                    faint);
            }
        }

        // The cells Select picked: faint inside, their outline the accent, as a rectangle dragged out
        // to pick entities is.
        if (painting.Tool == TileTool.Select && painting.Selected.Count > 0)
        {
            uint fill = ImGui.GetColorU32(BoxFill);
            foreach ((int x, int y) in painting.Selected)
            {
                if (Screen(target.Corners(new TileArea(x, y, x, y))) is [var bottomLeft, var bottomRight, var topRight, var topLeft])
                {
                    draw.AddQuadFilled(bottomLeft, bottomRight, topRight, topLeft, fill);
                }
            }

            uint edge = ImGui.GetColorU32(BoxEdge);
            foreach (((int X, int Y) from, (int X, int Y) to) in painting.SelectionEdges)
            {
                if (Screen([target.CornerAt(from.X, from.Y), target.CornerAt(to.X, to.Y)]) is [var start, var end])
                {
                    draw.AddLine(start, end, edge, 1.5f);
                }
            }
        }

        if (painting.Outline is { } area && Screen(target.Corners(area)) is { } outline)
        {
            Vector4 color = painting.Erasing ? SceneEditing.DeleteColor : painting.Tool == TileTool.Select ? BoxEdge : new Vector4(1f, 1f, 1f, 0.9f);
            unsafe
            {
                fixed (Vector2* first = outline)
                {
                    draw.AddPolyline(ref *first, outline.Length, ImGui.GetColorU32(color), ImDrawFlags.Closed, 1.5f);
                }
            }
        }
    }

    /// <summary>
    /// The Tile Palette: the picked Tilemap's tile set, each of its slices a tile, a click picking one
    /// as the brush and a drag a block; the brush flipped across and up by the buttons over it, and
    /// what it is said under it. A tile set not cut into tiles has its Sprite Editor a button away.
    /// </summary>
    private void DrawTilePalette()
    {
        TilePaletteViewModel palette = _editor.TilePalette;
        TilePainting painting = _editor.TilePainting;
        PalettePlaces.Clear();
        FollowTiles();
        palette.Follow(painting.Target?.Tileset ?? string.Empty);

        _paletteVisible = false;
        if (!IsOpen(TilePalettePanel))
        {
            return;
        }

        if (_logsDock != 0)
        {
            ImGui.SetNextWindowDockID(_logsDock, ImGuiCond.FirstUseEver);
        }

        // Never given the keyboard by appearing: torn off into a window of its own, opened as a tool is
        // chosen, that window would be, and the press that followed in the Scene panel only brought the
        // editor's back.
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoFocusOnAppearing;
        if (!BeginPanel(TilePalettePanel, flags))
        {
            ImGui.End();
            return;
        }

        _paletteVisible = true;

        PalettePlaces["Panel"] = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());

        if (painting.Target is null)
        {
            Dim("No Tilemap is picked.");
            ImGui.End();
            return;
        }

        if (palette.Tileset.Length == 0)
        {
            Dim("The Tilemap has no Tile Set.");
            ImGui.End();
            return;
        }

        if (!palette.HasTiles)
        {
            Dim($"{Path.GetFileName(palette.Tileset)} is not cut into tiles.");
            if (Buttons.Text($"{Icons.SquaresFour} Sprite Editor##palette-sheet"))
            {
                _editor.OpenSpriteEditor(palette.Tileset);
            }

            PalettePlaces["SpriteEditor"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.End();
            return;
        }

        if (palette.Picture is not { } picture)
        {
            Dim($"{Path.GetFileName(palette.Tileset)} cannot be read.");
            ImGui.End();
            return;
        }

        // Sent to its texture once for each picture, crisp where the image is imported so.
        if (_paletteUploaded != palette.Version)
        {
            _paletteUploaded = palette.Version;
            _paletteShown = false;
            _paletteZoom = 0f;
            bool point = _editor.Project.Database.SettingsOf(palette.Tileset).Filter == ImportFilter.Point;
            Action<uint, uint, uint, byte[]>? upload = point ? UploadNearestTexture ?? UploadTexture : UploadTexture;
            try
            {
                upload?.Invoke(TilePaletteTexture, picture.Width, picture.Height, picture.Pixels);
                _paletteShown = upload is not null;
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "tiles", $"{palette.Tileset} could not be shown: {refused.Message}");
            }
        }

        DrawPaletteRow(palette, painting);
        Vector2 room = ImGui.GetContentRegionAvail();
        float said = ImGui.GetFrameHeightWithSpacing() * 2f;
        DrawPaletteCanvas(palette, picture, new Vector2(MathF.Max(40f, room.X), MathF.Max(40f, room.Y - said)));
        ImGui.AlignTextToFramePadding();
        Dim("Brush");
        ImGui.SameLine();
        ImGui.TextUnformatted(palette.Said);
        PalettePlaces["Brush"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        DrawTileCollision(palette);
        DrawTileShape(palette);
        ImGui.End();
    }

    /// <summary>What a tile's shape is called in the Tile Palette's list.</summary>
    private static string ShapeName(TileShapeKind kind) => kind.ToString();

    /// <summary>
    /// What of its cell each of the brush's tiles fills, a list under its collision's on the Tile
    /// Palette's last line, a dash where they differ; and Edit Shape before it, which shows the
    /// brush's first slice's shape in the Sprite Editor to drag its points.
    /// </summary>
    private void DrawTileShape(TilePaletteViewModel palette)
    {
        const float Width = 110f;
        float label = ImGui.CalcTextSize("Shape").X + ImGui.GetStyle().ItemSpacing.X;
        float button = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - Width - label - button));
        ImGui.BeginDisabled(!palette.CanSetCollision);
        if (Buttons.Icon("##tile-shape-edit", Icons.PencilSimple, new Vector2(ImGui.GetFrameHeight())) && palette.ShapeSlice is { } slice)
        {
            _editor.EditSliceShape(palette.Tileset, slice.Id);
        }

        PalettePlaces["EditShape"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Edit Shape: drag the corners of the brush's first slice's shape in the Sprite Editor");
        ImGui.SameLine();
        Dim("Shape");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Width);
        TileShapeKind? now = palette.ShapeKind;
        if (ImGui.BeginCombo("##tile-shape", now is { } shown ? ShapeName(shown) : Mixed))
        {
            foreach (TileShapeKind kind in Enum.GetValues<TileShapeKind>())
            {
                if (Buttons.Selectable(ShapeName(kind), now == kind) && !palette.SetShape(kind) && palette.Note.Length > 0)
                {
                    Log.Write(LogSeverity.Warning, "tiles", palette.Note);
                }
            }

            ImGui.EndCombo();
        }

        PalettePlaces["Shape"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("What of its cell each of the brush's tiles fills, as Physics 2D meets it and light casts from it: all of it, what of its art shows, or shapes drawn on it");
        ImGui.EndDisabled();
    }

    /// <summary>What a tile's collision is called in the Tile Palette's list.</summary>
    private static string CollisionName(TileCollision collision) => collision == TileCollision.OneWay ? "One-Way" : collision.ToString();

    /// <summary>
    /// How Physics 2D meets the brush's tiles, a list at the end of the Tile Palette's last line: a
    /// dash where its tiles are met in different ways, and greyed where it holds none of the tile set.
    /// </summary>
    private void DrawTileCollision(TilePaletteViewModel palette)
    {
        const float Width = 110f;
        float label = ImGui.CalcTextSize("Collision").X + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - Width - label));
        ImGui.BeginDisabled(!palette.CanSetCollision);
        Dim("Collision");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Width);
        TileCollision? now = palette.Collision;
        if (ImGui.BeginCombo("##tile-collision", now is { } shown ? CollisionName(shown) : Mixed))
        {
            foreach (TileCollision collision in Enum.GetValues<TileCollision>())
            {
                if (Buttons.Selectable(CollisionName(collision), now == collision) && !palette.SetCollision(collision) && palette.Note.Length > 0)
                {
                    Log.Write(LogSeverity.Warning, "tiles", palette.Note);
                }
            }

            ImGui.EndCombo();
        }

        PalettePlaces["Collision"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("How Physics 2D's Tilemap Collider 2D meets the brush's tiles: from every side, not at all, or from above alone");
        ImGui.EndDisabled();
    }

    /// <summary>
    /// The Tile Palette's row: the tile set's name, and the buttons that flip the brush, or the cells
    /// Select picked while it has picked any.
    /// </summary>
    private void DrawPaletteRow(TilePaletteViewModel palette, TilePainting painting)
    {
        bool cells = painting is { Tool: TileTool.Select, HasSelection: true } && Tiles is not null;
        void Flip(bool up)
        {
            if (cells && Tiles is { } surface)
            {
                DoTiles(painting.FlipSelected(surface, up));
            }
            else
            {
                painting.Flip(up);
            }
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"{Icons.ImageSquare} {Path.GetFileNameWithoutExtension(palette.Tileset)}");
        float side = ImGui.GetFrameHeight();
        float buttons = (side * 2f) + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - buttons));
        ImGui.BeginDisabled(!cells && painting.Brush.IsEmpty);
        if (IconButton("palette-flip-x", Icons.FlipHorizontal, new Vector2(side)))
        {
            Flip(up: false);
        }

        PalettePlaces["FlipX"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(cells ? "Flip the picked tiles across" : "Flip the brush across");
        ImGui.SameLine();
        if (IconButton("palette-flip-y", Icons.FlipVertical, new Vector2(side)))
        {
            Flip(up: true);
        }

        PalettePlaces["FlipY"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(cells ? "Flip the picked tiles up" : "Flip the brush up");
        ImGui.EndDisabled();
    }

    /// <summary>
    /// The tile set, each slice outlined, those in the brush in the accent: a click picks the slice
    /// under it, a drag every one it covers; the wheel zooms about the pointer, the middle or right
    /// button drags it about, and F fits it again.
    /// </summary>
    private void DrawPaletteCanvas(TilePaletteViewModel palette, SourcePicture picture, Vector2 size)
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGuiIOPtr io = ImGui.GetIO();
        Vector2 min = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##palette", size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonMiddle | ImGuiButtonFlags.MouseButtonRight);
        PalettePlaces["Canvas"] = (min, min + size);
        bool hovered = ImGui.IsItemHovered();

        var image = new Vector2(Math.Max(1u, picture.SourceWidth), Math.Max(1u, picture.SourceHeight));
        Vector2 middle = min + (size / 2f);
        float Fitted()
        {
            float fit = MathF.Min(size.X / image.X, size.Y / image.Y) * 0.95f;
            return fit >= 1f ? MathF.Floor(fit) : fit;
        }

        if (_paletteZoom <= 0f)
        {
            _palettePan = image / 2f;
        }

        float zoom = _paletteZoom > 0f ? _paletteZoom : Fitted();
        if (hovered && io.MouseWheel != 0f)
        {
            Vector2 under = _palettePan + ((io.MousePos - middle) / zoom);
            zoom = Math.Clamp(zoom * MathF.Pow(1.2f, io.MouseWheel), 0.05f, 64f);
            _palettePan = under - ((io.MousePos - middle) / zoom);
            _paletteZoom = zoom;
        }

        if (hovered && !io.WantTextInput && ImGui.IsKeyPressed(ImGuiKey.F, false))
        {
            _paletteZoom = 0f;
            _palettePan = image / 2f;
            zoom = Fitted();
        }

        Vector2 Screen(Vector2 pixel) => middle + ((pixel - _palettePan) * zoom);
        Vector2 pointer = _palettePan + ((io.MousePos - middle) / zoom);

        if (ImGui.IsItemActivated())
        {
            bool pans = ImGui.IsMouseClicked(ImGuiMouseButton.Middle) || ImGui.IsMouseClicked(ImGuiMouseButton.Right);
            _palettePress = (pointer, pans);
        }

        if (_palettePress is var (from, panning))
        {
            if (panning && ImGui.IsItemActive())
            {
                _palettePan -= io.MouseDelta / zoom;
                if (_paletteZoom <= 0f)
                {
                    _paletteZoom = zoom;
                }
            }
            else if (!ImGui.IsItemActive())
            {
                if (!panning)
                {
                    palette.Pick(from, pointer);
                }

                _palettePress = null;
            }
            else if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
            {
                _palettePress = null;
            }
        }

        draw.PushClipRect(min, min + size, true);
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(SheetBackground));

        // A checker under the tile set, so what is clear shows as clear.
        Vector2 low = Screen(Vector2.Zero);
        Vector2 high = Screen(image);
        Vector2 shownLow = Vector2.Max(low, min);
        Vector2 shownHigh = Vector2.Min(high, min + size);
        uint light = ImGui.GetColorU32(CheckerLight);
        for (float y = shownLow.Y; y < shownHigh.Y; y += CheckerCell)
        {
            for (float x = shownLow.X; x < shownHigh.X; x += CheckerCell)
            {
                if (((int)((x - low.X) / CheckerCell) + (int)((y - low.Y) / CheckerCell)) % 2 == 0)
                {
                    draw.AddRectFilled(new Vector2(x, y), Vector2.Min(new Vector2(x + CheckerCell, y + CheckerCell), shownHigh), light);
                }
            }
        }

        if (_paletteShown)
        {
            draw.AddImage((IntPtr)TilePaletteTexture, low, high);
        }

        // Each slice's collision: dimmed where it is met by nothing, a band along its top where it is
        // one-way. Then each slice faint, the one under the pointer brighter, those in the brush in
        // the accent.
        uint dimmed = ImGui.GetColorU32(new Vector4(0.05f, 0.05f, 0.08f, 0.55f));
        uint band = ImGui.GetColorU32(WarningColor);
        foreach (SpriteSlice slice in palette.Sheet.Slices)
        {
            Vector2 corner = Screen(new Vector2(slice.X, slice.Y));
            Vector2 across = Screen(new Vector2(slice.X + slice.Width, slice.Y + slice.Height));
            if (slice.Collision == TileCollision.None)
            {
                draw.AddRectFilled(corner, across, dimmed);
            }
            else if (slice.Collision == TileCollision.OneWay)
            {
                draw.AddRectFilled(corner, new Vector2(across.X, corner.Y + MathF.Max(2f, MathF.Min(4f, (across.Y - corner.Y) / 6f))), band);
            }
        }

        // Each slice's shape where it is not its whole cell, in the green its collider is drawn in.
        uint shaped = ImGui.GetColorU32(ShapeLine);
        foreach (SpriteSlice slice in palette.Sheet.Slices)
        {
            if (slice.Shape.Kind != TileShapeKind.Full && slice.Collision != TileCollision.None)
            {
                DrawShapeLoops(draw, palette.ShapeOf(slice), corner => Screen(new Vector2(slice.X, slice.Y) + corner), shaped, 1.5f);
            }
        }

        uint faint = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.18f));
        uint lit = ImGui.GetColorU32(SliceOutline);
        uint picked = ImGui.GetColorU32(BoxEdge);
        foreach (SpriteSlice slice in palette.Sheet.Slices)
        {
            Vector2 corner = Screen(new Vector2(slice.X, slice.Y));
            Vector2 across = Screen(new Vector2(slice.X + slice.Width, slice.Y + slice.Height));
            bool under = hovered && _palettePress is null && pointer.X >= slice.X && pointer.Y >= slice.Y && pointer.X < slice.X + slice.Width && pointer.Y < slice.Y + slice.Height;
            if (palette.IsPicked(slice.Id))
            {
                draw.AddRectFilled(corner, across, ImGui.GetColorU32(BoxEdge with { W = 0.18f }));
                draw.AddRect(corner, across, picked, 0f, ImDrawFlags.None, 2f);
            }
            else
            {
                draw.AddRect(corner, across, under ? lit : faint);
            }
        }

        // The rectangle a drag covers.
        if (_palettePress is (var start, false))
        {
            draw.AddRect(Screen(Vector2.Min(start, pointer)), Screen(Vector2.Max(start, pointer)), ImGui.GetColorU32(BoxEdge));
        }

        draw.PopClipRect();
    }
}
