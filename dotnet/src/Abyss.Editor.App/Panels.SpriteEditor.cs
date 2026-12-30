using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The Sprite Editor: an image cut into sprites, by hand or by a grid, their shapes, pivots and
/// names.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>What the question before the Sprite Editor opens on settings not applied is called.</summary>
    private const string ApplyFirstTitle = "Unapplied Import Settings";

    /// <summary>What the Sprite Editor's Slice menu is called to Dear ImGui.</summary>
    private const string SliceMenu = "##slice-menu";

    /// <summary>How wide the Sprite Editor's Slice menu is, in the font's sizes.</summary>
    private const float SliceMenuWidth = 22f;

    /// <summary>How wide the Sprite Editor's side, the picked slice's fields, is at most, in logical pixels.</summary>
    private const float SliceFieldsWidth = 250f;

    /// <summary>How large a square of the checker under the Sprite Editor's image is, in pixels.</summary>
    private const float CheckerCell = 8f;

    /// <summary>How large the Sprite Editor's pivot circle is, and how near the pointer takes it, in pixels.</summary>
    private const float SheetPivotRadius = 7f;

    /// <summary>How near the pointer an edge or a corner of the picked slice is taken, in pixels.</summary>
    private const float SheetGripReach = 5f;

    /// <summary>How far the pointer goes before a slice pressed is moved: nearer, a press is a click.</summary>
    private const float SheetMoveSlack = 3f;

    /// <summary>How near one of the nine places a pivot dragged keeps to it, in pixels.</summary>
    private const float SheetPivotSnap = 6f;

    /// <summary>Behind the Sprite Editor's image.</summary>
    private static readonly Vector4 SheetBackground = new(0.13f, 0.14f, 0.17f, 1f);

    /// <summary>The checker's lighter squares, over <see cref="SheetBackground"/>.</summary>
    private static readonly Vector4 CheckerLight = new(0.21f, 0.22f, 0.26f, 1f);

    /// <summary>A slice not picked, outlined.</summary>
    private static readonly Vector4 SliceOutline = new(1f, 1f, 1f, 0.7f);

    /// <summary>A slice's border, in green.</summary>
    private static readonly Vector4 BorderLine = new(0.45f, 0.86f, 0.45f, 1f);

    /// <summary>What of its cell a tile of a slice fills, in the green Physics 2D draws a collider in.</summary>
    private static readonly Vector4 ShapeLine = new(145f / 255f, 244f / 255f, 139f / 255f, 1f);

    /// <summary>How wide the Sprite Editor's list of what its canvas edits is, in the font's sizes.</summary>
    private const float SheetModeWidth = 6f;

    /// <summary>A slice's tile in the Project panel, behind it, so its image's slices read as one run.</summary>
    private static readonly Vector4 SliceTile = new(1f, 1f, 1f, 0.05f);

    /// <summary>The image whose settings not applied the Sprite Editor button asked about; null for none.</summary>
    private ImportViewModel? _sheetAsked;

    /// <summary>How much the Sprite Editor's image is magnified, screen pixels to its pixels; zero fits it to the panel.</summary>
    private float _sheetZoom;

    /// <summary>The image's pixel at the middle of the Sprite Editor's canvas.</summary>
    private Vector2 _sheetPan;

    /// <summary>The picture of the image uploaded last, by its version; minus one for none.</summary>
    private int _sheetUploaded = -1;

    /// <summary>Whether the picture was uploaded, so it can be drawn.</summary>
    private bool _sheetShown;

    /// <summary>Whether the Sprite Editor had the focus as it was last drawn, which its undo and Delete need.</summary>
    private bool _sheetFocused;

    /// <summary>A drag of the Sprite Editor's canvas going on, or null.</summary>
    private SheetDrag? _sheetDrag;

    /// <summary>The picked slice's name as it is being typed, and the slice it is of.</summary>
    private string _sliceName = string.Empty;

    private ulong _sliceNameOf;

    /// <summary>Where each thing in the Sprite Editor was drawn on the last frame, by what it is: for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _sheetPlaces = new(StringComparer.Ordinal);

    /// <summary>Where an item of the Sprite Editor was drawn on the last frame: <c>canvas</c>, <c>slice</c>, <c>apply</c>, <c>picked</c>, <c>pivot</c>, <c>field:size</c>.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfSheetItem(string key) =>
        _sheetPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>The Sprite Editor's canvas as last drawn: its corner, its size, its magnification and the image's pixel at its middle; null where it was not.</summary>
    internal (Vector2 Min, Vector2 Size, float Zoom, Vector2 Pan)? SheetCanvas { get; private set; }

    /// <summary>What part of a slice, or of the canvas, a press of the Sprite Editor takes.</summary>
    private enum SheetGrip
    {
        None,
        Move,
        Draw,
        Pivot,
        Pan,
        Left,
        Top,
        Right,
        Bottom,
        TopLeft,
        TopRight,
        BottomRight,
        BottomLeft,

        /// <summary>A corner of the picked slice's drawn shape, in the Shape mode.</summary>
        Corner,

        /// <summary>A slice picked in the Shape mode, which a drag does not move.</summary>
        Pick,
    }

    /// <summary>
    /// A drag of the Sprite Editor's canvas: what it took, where it was pressed - on the screen, or
    /// in the image's pixels once a slice moves - the slice as it was, whether it has begun to
    /// change it, and the image's pixel it was pressed at; for a corner of a drawn shape, which shape
    /// and which of its corners.
    /// </summary>
    private sealed record SheetDrag(SheetGrip Grip, Vector2 From, SpriteSlice Start, bool Moving, Vector2 Pixel, int Shape = -1, int Corner = -1);

    /// <summary>
    /// The Sprite Editor: the image being cut, zoomed with the wheel and panned with the middle or
    /// the right button, or Alt and the left; its slices over it, picked with a click, moved by their
    /// insides, resized by their edges and corners, their pivots dragged, and drawn by dragging where
    /// there is none; Delete takes the picked one away, F frames the image, and Ctrl+Z takes back
    /// what was done since it was applied. Its Slice menu cuts it by a grid or automatically; the
    /// picked slice's name, place, size, border and pivot are at its side; Revert and Apply at its
    /// top. See <see cref="SpriteEditorViewModel"/>.
    /// </summary>
    /// <remarks>
    /// Opened from an image's inspector, or the Window menu; it starts closed, and joins the Scene
    /// panel's tabs as it is first opened. The image is drawn as its source is, its pixels squares
    /// however large where its Filter Mode is Point.
    /// </remarks>
    private void DrawSpriteEditor()
    {
        SpriteEditorViewModel sheet = _editor.SpriteEditor;
        _sheetPlaces.Clear();
        _sheetFocused = false;
        SheetCanvas = null;

        if (!IsOpen(SpriteEditorPanel))
        {
            return;
        }

        if (DockOf(Viewport) is not 0 and uint scene)
        {
            ImGui.SetNextWindowDockID(scene, ImGuiCond.FirstUseEver);
        }

        if (!BeginPanel(SpriteEditorPanel, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            ImGui.End();
            return;
        }

        _sheetFocused = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);

        if (sheet.Path is not { } path || sheet.Picture is not { } picture)
        {
            Dim("No sprite sheet is open");
            ImGui.End();
            return;
        }

        // Uploaded once for each picture, and drawn only once it has been.
        if (_sheetUploaded != sheet.PictureVersion)
        {
            _sheetUploaded = sheet.PictureVersion;
            _sheetShown = false;
            _sheetZoom = 0f;
            _sheetDrag = null;
            bool point = _editor.Project.Database.SettingsOf(path).Filter == ImportFilter.Point;
            Action<uint, uint, uint, byte[]>? upload = point ? UploadNearestTexture ?? UploadTexture : UploadTexture;
            try
            {
                upload?.Invoke(SpriteEditorTexture, picture.Width, picture.Height, picture.Pixels);
                _sheetShown = upload is not null;
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "sprite", $"{path} could not be shown: {refused.Message}");
            }
        }

        DrawSheetToolbar(sheet, path);

        Vector2 room = ImGui.GetContentRegionAvail();
        float side = MathF.Min(SliceFieldsWidth, MathF.Max(120f, room.X * 0.4f));
        var canvas = new Vector2(MathF.Max(40f, room.X - side - ImGui.GetStyle().ItemSpacing.X), MathF.Max(40f, room.Y));
        DrawSheetCanvas(sheet, canvas);
        ImGui.SameLine();
        ImGui.BeginChild("##slice", new Vector2(side, canvas.Y));
        if (sheet.Mode == SpriteEditorMode.Shape)
        {
            DrawShapeFields(sheet);
        }
        else
        {
            DrawSliceFields(sheet);
        }

        ImGui.EndChild();

        ImGui.End();
    }

    /// <summary>
    /// The Sprite Editor's top row: what its canvas edits, the slices or a slice's shape; Slice, in
    /// the first; the image's path and what happened; and Revert and Apply at its other end.
    /// </summary>
    private void DrawSheetToolbar(SpriteEditorViewModel sheet, string path)
    {
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * SheetModeWidth);
        if (ImGui.BeginCombo("##sheet-mode", SheetModeName(sheet.Mode)))
        {
            foreach (SpriteEditorMode mode in Enum.GetValues<SpriteEditorMode>())
            {
                if (Buttons.Selectable(SheetModeName(mode), sheet.Mode == mode))
                {
                    sheet.Mode = mode;
                    _sheetDrag = null;
                }

                Placed(_sheetPlaces, $"mode:{SheetModeName(mode)}");
            }

            ImGui.EndCombo();
        }

        Placed(_sheetPlaces, "mode");
        Tooltips.ForItem("What the canvas edits: the slices, or what of its cell a tile of the picked slice fills, as Physics 2D meets it and light casts from it");
        ImGui.SameLine();

        ImGui.BeginDisabled(sheet.Mode != SpriteEditorMode.Slices);
        if (Buttons.Text($"Slice {Icons.CaretDown}"))
        {
            ImGui.OpenPopup(SliceMenu);
        }

        ImGui.EndDisabled();
        Placed(_sheetPlaces, "slice");

        // As wide as its rows need, its height its own: a menu sized to what is in it has rows that
        // take what is left of its width, which is nothing.
        ImGui.SetNextWindowSize(new Vector2(ImGui.GetFontSize() * SliceMenuWidth, 0f));
        if (ImGui.BeginPopup(SliceMenu))
        {
            DrawSliceMenu(sheet);
            ImGui.EndPopup();
        }

        ImGui.SameLine();
        Said(sheet.Note.Length > 0 ? $"{path} · {sheet.Note}" : path);

        ImGuiStylePtr style = ImGui.GetStyle();
        float buttons = ImGui.CalcTextSize("Revert").X + ImGui.CalcTextSize("Apply").X + (style.FramePadding.X * 4f) + style.ItemSpacing.X;
        ImGui.SameLine();
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), right - buttons));
        ImGui.BeginDisabled(!sheet.Changed);
        if (Buttons.Text("Revert"))
        {
            sheet.Revert.Execute();
        }

        Placed(_sheetPlaces, "revert");
        ImGui.SameLine();
        if (Buttons.Text("Apply"))
        {
            sheet.Apply.Execute();
        }

        Placed(_sheetPlaces, "apply");
        ImGui.EndDisabled();
    }

    /// <summary>
    /// The Slice menu: how the image is cut - Grid by Cell Size, Grid by Cell Count or Automatic - a
    /// grid's cells, offset and padding and whether an empty cell is kept, the pivot the slices are
    /// given, and Slice, which cuts it.
    /// </summary>
    private void DrawSliceMenu(SpriteEditorViewModel sheet)
    {
        Choose("Type", SpriteEditorViewModel.Kinds, sheet.Kind, chosen => sheet.Kind = chosen, SliceKindName);
        Placed(_sheetPlaces, "slice:type");

        if (sheet.Kind == SliceKind.GridByCellSize)
        {
            sheet.CellSize = Pair("Pixel Size", sheet.CellSize, 1);
        }
        else if (sheet.Kind == SliceKind.GridByCellCount)
        {
            sheet.CellCount = Pair("Column & Row", sheet.CellCount, 1);
        }

        if (sheet.Kind != SliceKind.Automatic)
        {
            sheet.Offset = Pair("Offset", sheet.Offset, 0);
            sheet.Padding = Pair("Padding", sheet.Padding, 0);
            bool keep = sheet.KeepEmpty;
            if (Switch("Keep Empty Rects", ref keep, "Whether a cell with nothing in it is made a slice"))
            {
                sheet.KeepEmpty = keep;
            }
        }

        string place = PivotRow.Places.FirstOrDefault(each => new Vector2((float)each.X, (float)each.Y) == sheet.NewPivot).Name ?? PivotRow.Custom;
        Choose("Pivot", [.. PivotRow.Places.Select(each => each.Name)], place, chosen =>
        {
            (string _, double x, double y) = PivotRow.Places.First(each => each.Name == chosen);
            sheet.NewPivot = new Vector2((float)x, (float)y);
        });

        Placed(_sheetPlaces, "slice:pivot");
        ImGui.Spacing();
        if (Buttons.Text("Slice", new Vector2(ImGui.GetFontSize() * 6f, 0f)))
        {
            sheet.Slice();
            ImGui.CloseCurrentPopup();
        }

        Placed(_sheetPlaces, "slice:go");

        // Two whole numbers, no fewer than the least, under a name.
        Vector2 Pair(string label, Vector2 now, int least)
        {
            int[] pair = [(int)now.X, (int)now.Y];
            ImGui.SetNextItemWidth(Named(label, null));
            Drags.Int2($"##{label}", ref pair[0], 0.25f, least, 8192);
            Placed(_sheetPlaces, $"slice:{label}");
            return new Vector2(Math.Max(least, pair[0]), Math.Max(least, pair[1]));
        }
    }

    /// <summary>What the Sprite Editor's canvas edits, by the name its list gives it.</summary>
    private static string SheetModeName(SpriteEditorMode mode) => mode == SpriteEditorMode.Shape ? "Tile Shape" : "Slices";

    /// <summary>A way of slicing by the name the Slice menu gives it.</summary>
    private static string SliceKindName(SliceKind kind) => kind switch
    {
        SliceKind.GridByCellSize => "Grid By Cell Size",
        SliceKind.GridByCellCount => "Grid By Cell Count",
        _ => "Automatic",
    };

    /// <summary>
    /// The image and its slices; what the pointer does over them. See <see cref="DrawSpriteEditor"/>.
    /// </summary>
    private void DrawSheetCanvas(SpriteEditorViewModel sheet, Vector2 size)
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGuiIOPtr io = ImGui.GetIO();
        Vector2 min = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##sheet", size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonMiddle | ImGuiButtonFlags.MouseButtonRight);
        _sheetPlaces["canvas"] = (min, min + size);
        bool hovered = ImGui.IsItemHovered();
        bool active = ImGui.IsItemActive();

        var image = new Vector2(Math.Max(1, sheet.Width), Math.Max(1, sheet.Height));
        Vector2 middle = min + (size / 2f);
        if (_sheetZoom <= 0f)
        {
            _sheetPan = image / 2f;
        }

        float zoom = _sheetZoom > 0f ? _sheetZoom : MathF.Min(size.X / image.X, size.Y / image.Y) * 0.9f;

        // The wheel zooms about the pointer, and F frames the image again.
        if (hovered && io.MouseWheel != 0f)
        {
            Vector2 under = _sheetPan + ((io.MousePos - middle) / zoom);
            zoom = Math.Clamp(zoom * MathF.Pow(1.2f, io.MouseWheel), 0.05f, 64f);
            _sheetPan = under - ((io.MousePos - middle) / zoom);
            _sheetZoom = zoom;
        }

        if ((hovered || _sheetFocused) && !io.WantTextInput && ImGui.IsKeyPressed(ImGuiKey.F, false))
        {
            _sheetZoom = 0f;
            _sheetPan = image / 2f;
            zoom = MathF.Min(size.X / image.X, size.Y / image.Y) * 0.9f;
        }

        Vector2 pan = _sheetPan;
        Vector2 Screen(Vector2 pixel) => middle + ((pixel - pan) * zoom);
        Vector2 pointer = pan + ((io.MousePos - middle) / zoom);

        bool shaping = sheet.Mode == SpriteEditorMode.Shape;
        if (ImGui.IsItemActivated())
        {
            _sheetDrag = ImGui.IsMouseClicked(ImGuiMouseButton.Middle) || ImGui.IsMouseClicked(ImGuiMouseButton.Right) || io.KeyAlt
                ? new SheetDrag(SheetGrip.Pan, io.MousePos, default, true, pointer)
                : shaping ? GrabShape(sheet, pointer, io.MousePos, zoom) : Grab(sheet, pointer, io.MousePos, zoom);
        }

        if (_sheetDrag is { } drag)
        {
            if (!active)
            {
                LetGoOfSheet(sheet, drag, pointer, io.MousePos);
                _sheetDrag = null;
            }
            else if (Popups.Escaped())
            {
                // Put back as it was, and nothing left to take back.
                if (drag.Grip is not (SheetGrip.Pan or SheetGrip.Draw) && drag.Moving)
                {
                    sheet.Change(drag.Start);
                    sheet.Release();
                }

                _sheetDrag = null;
            }
            else
            {
                _sheetDrag = DragSheet(sheet, drag, pointer, io.MousePos, zoom);
                pan = _sheetPan;
                zoom = _sheetZoom > 0f ? _sheetZoom : zoom;
                pointer = pan + ((io.MousePos - middle) / zoom);
            }
        }

        if ((hovered || _sheetFocused) && !io.WantTextInput && _sheetDrag is null && !shaping && ImGui.IsKeyPressed(ImGuiKey.Delete, false))
        {
            sheet.Remove();
        }

        draw.PushClipRect(min, min + size, true);
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(SheetBackground));

        // A checker under the image, so what is clear shows as clear.
        Vector2 from = Screen(Vector2.Zero);
        Vector2 to = Screen(image);
        Vector2 low = Vector2.Max(from, min);
        Vector2 high = Vector2.Min(to, min + size);
        uint light = ImGui.GetColorU32(CheckerLight);
        for (float y = low.Y; y < high.Y; y += CheckerCell)
        {
            for (float x = low.X; x < high.X; x += CheckerCell)
            {
                if (((int)((x - from.X) / CheckerCell) + (int)((y - from.Y) / CheckerCell)) % 2 == 0)
                {
                    draw.AddRectFilled(new Vector2(x, y), Vector2.Min(new Vector2(x + CheckerCell, y + CheckerCell), high), light);
                }
            }
        }

        if (_sheetShown)
        {
            draw.AddImage((IntPtr)SpriteEditorTexture, from, to);
        }

        draw.AddRect(from, to, ImGui.GetColorU32(ImGuiCol.Border));

        uint outline = ImGui.GetColorU32(SliceOutline);
        uint picked = ImGui.GetColorU32(BoxEdge);
        SpriteSlice? chosen = sheet.Picked;
        if (shaping)
        {
            DrawSheetShapes(sheet, draw, Screen, hovered);
        }

        foreach (SpriteSlice slice in shaping ? [] : sheet.Slices)
        {
            if (chosen is { } held && held.Id == slice.Id)
            {
                continue;
            }

            draw.AddRect(Screen(new Vector2(slice.X, slice.Y)), Screen(new Vector2(slice.X + slice.Width, slice.Y + slice.Height)), outline);
        }

        if (!shaping && chosen is { } shown)
        {
            Vector2 a = Screen(new Vector2(shown.X, shown.Y));
            Vector2 b = Screen(new Vector2(shown.X + shown.Width, shown.Y + shown.Height));

            // Its border, in green, as far in as each side's.
            uint green = ImGui.GetColorU32(BorderLine);
            Vector4 border = shown.Border * zoom;
            if (border.X > 0f)
            {
                draw.AddLine(new Vector2(a.X + border.X, a.Y), new Vector2(a.X + border.X, b.Y), green);
            }

            if (border.Y > 0f)
            {
                draw.AddLine(new Vector2(a.X, a.Y + border.Y), new Vector2(b.X, a.Y + border.Y), green);
            }

            if (border.Z > 0f)
            {
                draw.AddLine(new Vector2(b.X - border.Z, a.Y), new Vector2(b.X - border.Z, b.Y), green);
            }

            if (border.W > 0f)
            {
                draw.AddLine(new Vector2(a.X, b.Y - border.W), new Vector2(b.X, b.Y - border.W), green);
            }

            draw.AddRectFilled(a, b, ImGui.GetColorU32(BoxFill));
            draw.AddRect(a, b, picked, 0f, 2f, ImDrawFlags.None);
            foreach (Vector2 dot in (Vector2[])[a, new Vector2(b.X, a.Y), b, new Vector2(a.X, b.Y), new Vector2((a.X + b.X) / 2f, a.Y), new Vector2(b.X, (a.Y + b.Y) / 2f), new Vector2((a.X + b.X) / 2f, b.Y), new Vector2(a.X, (a.Y + b.Y) / 2f)])
            {
                draw.AddRectFilled(dot - new Vector2(3f), dot + new Vector2(3f), picked);
            }

            Vector2 pivot = Screen(SpriteEditorViewModel.PivotPoint(shown));
            draw.AddCircle(pivot, SheetPivotRadius, picked, 0, 2f);
            draw.AddCircleFilled(pivot, 2f, picked);
            _sheetPlaces["picked"] = (a, b);
            _sheetPlaces["pivot"] = (pivot - new Vector2(SheetPivotRadius), pivot + new Vector2(SheetPivotRadius));
        }

        if (_sheetDrag is { Grip: SheetGrip.Draw } drawing)
        {
            Vector2 start = drawing.Pixel;
            draw.AddRectFilled(Screen(Vector2.Min(start, pointer)), Screen(Vector2.Max(start, pointer)), ImGui.GetColorU32(BoxFill));
            draw.AddRect(Screen(Vector2.Min(start, pointer)), Screen(Vector2.Max(start, pointer)), picked);
        }

        draw.PopClipRect();

        // Over the edges and corners of the picked slice, the way they resize; over its pivot, a hand;
        // over a corner of its drawn shape, a hand too.
        if (hovered || _sheetDrag is not null)
        {
            SheetGrip over = _sheetDrag?.Grip ?? (chosen is { } under
                ? shaping ? CornerAt(under, io.MousePos, Screen) is not null ? SheetGrip.Corner : SheetGrip.None : GripAt(under, pointer, io.MousePos, Screen)
                : SheetGrip.None);
            ImGui.SetMouseCursor(over switch
            {
                SheetGrip.Left or SheetGrip.Right => ImGuiMouseCursor.ResizeEW,
                SheetGrip.Top or SheetGrip.Bottom => ImGuiMouseCursor.ResizeNS,
                SheetGrip.TopLeft or SheetGrip.BottomRight => ImGuiMouseCursor.ResizeNWSE,
                SheetGrip.TopRight or SheetGrip.BottomLeft => ImGuiMouseCursor.ResizeNESW,
                SheetGrip.Pivot or SheetGrip.Corner => ImGuiMouseCursor.Hand,
                SheetGrip.Move when _sheetDrag is { Moving: true } => ImGuiMouseCursor.ResizeAll,
                _ => ImGuiMouseCursor.Arrow,
            });
        }

        SheetCanvas = (min, size, zoom, pan);
    }

    /// <summary>
    /// What a press at <paramref name="pointer"/> takes: the picked slice's pivot, then its corners
    /// and edges, then the slice under it, which is picked and moved once the pointer goes three
    /// pixels, or a new slice drawn from there.
    /// </summary>
    private static SheetDrag Grab(SpriteEditorViewModel sheet, Vector2 pointer, Vector2 at, float zoom)
    {
        if (sheet.Picked is { } picked)
        {
            Vector2 Screen(Vector2 pixel) => at + ((pixel - pointer) * zoom);
            SheetGrip grip = GripAt(picked, pointer, at, Screen);
            if (grip is not SheetGrip.None and not SheetGrip.Move)
            {
                sheet.Hold();
                return new SheetDrag(grip, pointer, picked, true, pointer);
            }
        }

        if (sheet.At((int)MathF.Floor(pointer.X), (int)MathF.Floor(pointer.Y)) is { } hit)
        {
            sheet.Pick(hit.Id);
            return new SheetDrag(SheetGrip.Move, at, hit, false, pointer);
        }

        return new SheetDrag(SheetGrip.Draw, at, default, false, pointer);
    }

    /// <summary>
    /// What a press at <paramref name="pointer"/> takes in the Shape mode: a corner of the picked
    /// slice's drawn shape, dragged; or the slice under it, picked and not moved. A double-click on a
    /// corner takes it out, and on a line of the shape adds one there.
    /// </summary>
    private static SheetDrag GrabShape(SpriteEditorViewModel sheet, Vector2 pointer, Vector2 at, float zoom)
    {
        if (sheet.Picked is { Shape.Kind: TileShapeKind.Drawn } picked)
        {
            Vector2 origin = new(picked.X, picked.Y);
            Vector2 Screen(Vector2 pixel) => at + ((pixel - pointer) * zoom);
            bool twice = ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            if (CornerAt(picked, at, Screen) is var (shape, corner))
            {
                if (twice)
                {
                    sheet.RemoveCorner(shape, corner);
                    return new SheetDrag(SheetGrip.Pick, at, picked, false, pointer);
                }

                sheet.Hold();
                return new SheetDrag(SheetGrip.Corner, at, picked, true, pointer, shape, corner);
            }

            if (twice && LineAt(picked, at, Screen) is var (onShape, after))
            {
                sheet.AddCorner(onShape, after, pointer - origin);
                return new SheetDrag(SheetGrip.Pick, at, picked, false, pointer);
            }
        }

        if (sheet.At((int)MathF.Floor(pointer.X), (int)MathF.Floor(pointer.Y)) is { } hit)
        {
            sheet.Pick(hit.Id);
            return new SheetDrag(SheetGrip.Pick, at, hit, false, pointer);
        }

        return new SheetDrag(SheetGrip.Pick, at, default, false, pointer);
    }

    /// <summary>The corner of <paramref name="slice"/>'s drawn shape within reach of <paramref name="at"/> on the screen: which shape and which corner, or null.</summary>
    private static (int Shape, int Corner)? CornerAt(SpriteSlice slice, Vector2 at, Func<Vector2, Vector2> screen)
    {
        if (slice.Shape.Kind != TileShapeKind.Drawn)
        {
            return null;
        }

        var origin = new Vector2(slice.X, slice.Y);
        (int, int)? found = null;
        float nearest = SheetGripReach + 1f;
        for (int shape = 0; shape < slice.Shape.Shapes.Count; shape++)
        {
            IReadOnlyList<Vector2> corners = slice.Shape.Shapes[shape];
            for (int corner = 0; corner < corners.Count; corner++)
            {
                float away = Vector2.Distance(at, screen(origin + corners[corner]));
                if (away < nearest)
                {
                    (nearest, found) = (away, (shape, corner));
                }
            }
        }

        return found;
    }

    /// <summary>The line of <paramref name="slice"/>'s drawn shape within reach of <paramref name="at"/> on the screen: which shape, and the corner it goes on from; or null.</summary>
    private static (int Shape, int After)? LineAt(SpriteSlice slice, Vector2 at, Func<Vector2, Vector2> screen)
    {
        var origin = new Vector2(slice.X, slice.Y);
        (int, int)? found = null;
        float nearest = SheetGripReach + 1f;
        for (int shape = 0; shape < slice.Shape.Shapes.Count; shape++)
        {
            IReadOnlyList<Vector2> corners = slice.Shape.Shapes[shape];
            for (int corner = 0; corner < corners.Count; corner++)
            {
                Vector2 a = screen(origin + corners[corner]);
                Vector2 b = screen(origin + corners[(corner + 1) % corners.Count]);
                Vector2 along = b - a;
                float share = along.LengthSquared() > 0f ? Math.Clamp(Vector2.Dot(at - a, along) / along.LengthSquared(), 0f, 1f) : 0f;
                float away = Vector2.Distance(at, a + (along * share));
                if (away < nearest)
                {
                    (nearest, found) = (away, (shape, corner));
                }
            }
        }

        return found;
    }

    /// <summary>
    /// The Shape mode's canvas: every slice faint, what of its cell each fills in green - the
    /// picked one's brighter, its rectangle in the accent and, drawn, its corners - the one under the
    /// pointer lit.
    /// </summary>
    private void DrawSheetShapes(SpriteEditorViewModel sheet, ImDrawListPtr draw, Func<Vector2, Vector2> screen, bool hovered)
    {
        uint faint = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.25f));
        uint green = ImGui.GetColorU32(ShapeLine);
        uint dim = ImGui.GetColorU32(ShapeLine with { W = 0.45f });
        uint accent = ImGui.GetColorU32(BoxEdge);
        SpriteSlice? picked = sheet.Picked;
        foreach (SpriteSlice slice in sheet.Slices)
        {
            bool chosen = picked is { } held && held.Id == slice.Id;
            var origin = new Vector2(slice.X, slice.Y);
            draw.AddRect(screen(origin), screen(origin + new Vector2(slice.Width, slice.Height)), chosen ? accent : faint, 0f, chosen ? 2f : 1f, ImDrawFlags.None);
            if (chosen || slice.Shape.Kind != TileShapeKind.Full)
            {
                DrawShapeLoops(draw, sheet.ShapeOf(slice), corner => screen(origin + corner), chosen ? green : dim, chosen ? 2f : 1f);
            }
        }

        if (picked is not { Shape.Kind: TileShapeKind.Drawn } drawn)
        {
            _sheetPlaces.Remove("corner");
            return;
        }

        var start = new Vector2(drawn.X, drawn.Y);
        (int Shape, int Corner)? under = hovered && _sheetDrag is null ? CornerAt(drawn, ImGui.GetIO().MousePos, screen) : null;
        for (int shape = 0; shape < drawn.Shape.Shapes.Count; shape++)
        {
            IReadOnlyList<Vector2> corners = drawn.Shape.Shapes[shape];
            for (int corner = 0; corner < corners.Count; corner++)
            {
                Vector2 dot = screen(start + corners[corner]);
                bool lit = under == (shape, corner) || (_sheetDrag is { Grip: SheetGrip.Corner } dragged && dragged.Shape == shape && dragged.Corner == corner);
                float half = lit ? 4.5f : 3.5f;
                draw.AddRectFilled(dot - new Vector2(half), dot + new Vector2(half), lit ? ImGui.GetColorU32(ImGuiCol.Text) : green);
                if (shape == 0 && corner == 0)
                {
                    _sheetPlaces["corner"] = (dot - new Vector2(half), dot + new Vector2(half));
                }
            }
        }
    }

    /// <summary>Each of <paramref name="loops"/> drawn round, its corners placed on the screen by <paramref name="screen"/>.</summary>
    private static void DrawShapeLoops(ImDrawListPtr draw, IReadOnlyList<IReadOnlyList<Vector2>> loops, Func<Vector2, Vector2> screen, uint color, float thickness)
    {
        foreach (IReadOnlyList<Vector2> loop in loops)
        {
            for (int at = 0; at < loop.Count; at++)
            {
                draw.AddLine(screen(loop[at]), screen(loop[(at + 1) % loop.Count]), color, thickness);
            }
        }
    }

    /// <summary>
    /// The picked slice's shape, at the Sprite Editor's side in the Shape mode: Full, Traced or
    /// Drawn; a Traced one's smoothing; and Trace and Box, which make it Drawn from what of its art
    /// shows.
    /// </summary>
    private void DrawShapeFields(SpriteEditorViewModel sheet)
    {
        ImGui.TextUnformatted("Tile Shape");
        ImGui.Separator();
        if (sheet.Picked is not { } slice)
        {
            Dim("No slice picked");
            return;
        }

        float label = ImGui.CalcTextSize("Smoothing").X + ImGui.GetStyle().ItemSpacing.X;
        float wide = MathF.Max(40f, ImGui.GetContentRegionAvail().X - label);

        Field("Sprite");
        ImGui.TextUnformatted(slice.Name);

        Field("Shape");
        if (ImGui.BeginCombo("##shape-kind", ShapeName(slice.Shape.Kind)))
        {
            foreach (TileShapeKind kind in Enum.GetValues<TileShapeKind>())
            {
                if (Buttons.Selectable(ShapeName(kind), slice.Shape.Kind == kind))
                {
                    sheet.SetShape(kind);
                }

                Placed(_sheetPlaces, $"shape:{ShapeName(kind)}");
            }

            ImGui.EndCombo();
        }

        Placed(_sheetPlaces, "field:shape");
        Tooltips.ForItem("What of its cell a tile of it fills, as Physics 2D meets it and light casts from it: all of it, what of its art shows, or shapes drawn on it");

        if (slice.Shape.Kind == TileShapeKind.Traced)
        {
            float smoothing = slice.Shape.Smoothing;
            Field("Smoothing");
            bool changed = Drags.Float("##smoothing", ref smoothing, 0.05f, 0f, 16f, "%.2f px");
            Placed(_sheetPlaces, "field:smoothing");
            if (ImGui.IsItemActivated())
            {
                sheet.Hold();
            }

            if (changed)
            {
                sheet.SetSmoothing(smoothing);
            }

            if (ImGui.IsItemDeactivated())
            {
                sheet.Release();
            }

            Tooltips.ForItem("How far a corner of the outline may be from a straight line, in pixels, and be straightened: 1 makes stair steps of a pixel a slope, 0 keeps every pixel's corner");
        }

        ImGui.Spacing();
        float button = (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 2f;
        if (Buttons.Text("Trace", new Vector2(button, 0f)))
        {
            sheet.TraceShape();
        }

        Placed(_sheetPlaces, "shape:trace");
        Tooltips.ForItem("Draw the shape round what of its art shows, as Traced would, to move its corners from there");
        ImGui.SameLine();
        if (Buttons.Text("Box", new Vector2(button, 0f)))
        {
            sheet.BoxShape();
        }

        Placed(_sheetPlaces, "shape:box");
        Tooltips.ForItem("Draw the shape as a box round what of its art shows");

        // A row's name, and the box after it as wide as is left.
        void Field(string name)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(name);
            ImGui.SameLine(label);
            ImGui.SetNextItemWidth(wide);
        }
    }

    /// <summary>The part of a slice under the pointer: its pivot, a corner, an edge, its inside, or none.</summary>
    private static SheetGrip GripAt(SpriteSlice slice, Vector2 pointer, Vector2 at, Func<Vector2, Vector2> screen)
    {
        if (Vector2.Distance(at, screen(SpriteEditorViewModel.PivotPoint(slice))) <= SheetPivotRadius)
        {
            return SheetGrip.Pivot;
        }

        Vector2 a = screen(new Vector2(slice.X, slice.Y));
        Vector2 b = screen(new Vector2(slice.X + slice.Width, slice.Y + slice.Height));
        bool left = MathF.Abs(at.X - a.X) <= SheetGripReach;
        bool right = MathF.Abs(at.X - b.X) <= SheetGripReach;
        bool top = MathF.Abs(at.Y - a.Y) <= SheetGripReach;
        bool bottom = MathF.Abs(at.Y - b.Y) <= SheetGripReach;
        bool across = at.X >= a.X - SheetGripReach && at.X <= b.X + SheetGripReach;
        bool down = at.Y >= a.Y - SheetGripReach && at.Y <= b.Y + SheetGripReach;

        return (left, right, top, bottom) switch
        {
            (true, _, true, _) => SheetGrip.TopLeft,
            (_, true, true, _) => SheetGrip.TopRight,
            (_, true, _, true) => SheetGrip.BottomRight,
            (true, _, _, true) => SheetGrip.BottomLeft,
            (true, _, _, _) when down => SheetGrip.Left,
            (_, true, _, _) when down => SheetGrip.Right,
            (_, _, true, _) when across => SheetGrip.Top,
            (_, _, _, true) when across => SheetGrip.Bottom,
            _ when slice.Holds((int)MathF.Floor(pointer.X), (int)MathF.Floor(pointer.Y)) => SheetGrip.Move,
            _ => SheetGrip.None,
        };
    }

    /// <summary>A drag of the Sprite Editor's canvas gone on to <paramref name="pointer"/>, in the image's pixels.</summary>
    private SheetDrag DragSheet(SpriteEditorViewModel sheet, SheetDrag drag, Vector2 pointer, Vector2 at, float zoom)
    {
        switch (drag.Grip)
        {
            case SheetGrip.Pan:
                _sheetZoom = zoom;
                _sheetPan -= ImGui.GetIO().MouseDelta / zoom;
                return drag;

            case SheetGrip.Draw:
            case SheetGrip.Pick:
                return drag;

            case SheetGrip.Corner:
                sheet.MoveCorner(drag.Shape, drag.Corner, pointer - new Vector2(drag.Start.X, drag.Start.Y));
                return drag;

            case SheetGrip.Move:
                if (!drag.Moving)
                {
                    if (Vector2.Distance(at, drag.From) <= SheetMoveSlack)
                    {
                        return drag;
                    }

                    // From where the pointer is as it starts to move.
                    sheet.Hold();
                    drag = drag with { Moving = true, From = pointer };
                }

                Vector2 by = Vector2.Round(pointer - drag.From);
                SpriteSlice moved = drag.Start;
                sheet.Change(moved with
                {
                    X = Math.Clamp(moved.X + (int)by.X, 0, Math.Max(0, sheet.Width - moved.Width)),
                    Y = Math.Clamp(moved.Y + (int)by.Y, 0, Math.Max(0, sheet.Height - moved.Height)),
                });
                return drag;

            case SheetGrip.Pivot:
                if (sheet.Picked is { } pivoted)
                {
                    sheet.Change(pivoted with { Pivot = SpriteEditorViewModel.PivotAt(pivoted, pointer.X, pointer.Y, SheetPivotSnap / zoom) });
                }

                return drag;

            default:
                SpriteSlice start = drag.Start;
                int l = start.X, t = start.Y, r = start.X + start.Width, b = start.Y + start.Height;
                int x = Math.Clamp((int)MathF.Round(pointer.X), 0, sheet.Width);
                int y = Math.Clamp((int)MathF.Round(pointer.Y), 0, sheet.Height);
                if (drag.Grip is SheetGrip.Left or SheetGrip.TopLeft or SheetGrip.BottomLeft)
                {
                    l = Math.Min(x, r - 1);
                }

                if (drag.Grip is SheetGrip.Right or SheetGrip.TopRight or SheetGrip.BottomRight)
                {
                    r = Math.Max(x, l + 1);
                }

                if (drag.Grip is SheetGrip.Top or SheetGrip.TopLeft or SheetGrip.TopRight)
                {
                    t = Math.Min(y, b - 1);
                }

                if (drag.Grip is SheetGrip.Bottom or SheetGrip.BottomLeft or SheetGrip.BottomRight)
                {
                    b = Math.Max(y, t + 1);
                }

                sheet.Change(start with { X = l, Y = t, Width = r - l, Height = b - t });
                return drag;
        }
    }

    /// <summary>A drag of the Sprite Editor's canvas let go of: what it changed is one edit, and one drawn is a new slice, or, no further than a click, lets go of the one picked.</summary>
    private void LetGoOfSheet(SpriteEditorViewModel sheet, SheetDrag drag, Vector2 pointer, Vector2 at)
    {
        switch (drag.Grip)
        {
            case SheetGrip.Pan:
            case SheetGrip.Pick:
                return;

            case SheetGrip.Draw:
                if (Vector2.Distance(at, drag.From) <= SheetMoveSlack)
                {
                    sheet.Pick(0);
                    return;
                }

                Vector2 low = Vector2.Round(Vector2.Min(drag.Pixel, pointer));
                Vector2 high = Vector2.Round(Vector2.Max(drag.Pixel, pointer));
                sheet.Add((int)low.X, (int)low.Y, (int)(high.X - low.X), (int)(high.Y - low.Y));
                return;

            default:
                if (drag.Moving)
                {
                    sheet.Release();
                }

                return;
        }
    }

    /// <summary>
    /// The picked slice, at the Sprite Editor's side: its name, typed; its place and size, its border
    /// and its pivot, dragged or typed, one edit each as it is let go of.
    /// </summary>
    private void DrawSliceFields(SpriteEditorViewModel sheet)
    {
        ImGui.TextUnformatted("Sprite");
        ImGui.Separator();

        if (sheet.Picked is not { } slice)
        {
            ImGui.PushTextWrapPos(0f);
            Dim("Click a slice to see it, or drag where there is none to draw one.");
            Dim(sheet.Slices.Count == 1 ? "1 slice" : $"{sheet.Slices.Count} slices");
            ImGui.PopTextWrapPos();
            return;
        }

        if (_sliceNameOf != slice.Id)
        {
            _sliceNameOf = slice.Id;
            _sliceName = slice.Name;
        }

        float label = ImGui.CalcTextSize("Position").X + ImGui.GetStyle().ItemSpacing.X;
        float wide = MathF.Max(40f, ImGui.GetContentRegionAvail().X - label);

        Field("Name");
        ImGui.InputText("##name", ref _sliceName, 128);
        Placed(_sheetPlaces, "field:name");
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            sheet.Change(slice with { Name = _sliceName });
            _sliceName = sheet.Picked?.Name ?? _sliceName;
        }

        int[] place = [slice.X, slice.Y];
        Field("Position");
        Held(Drags.Int2("##position", ref place[0], 0.25f, 0, 16384), "position", () => sheet.Change(slice with { X = place[0], Y = place[1] }));

        int[] size = [slice.Width, slice.Height];
        Field("Size");
        Held(Drags.Int2("##size", ref size[0], 0.25f, 1, 16384), "size", () => sheet.Change(slice with { Width = size[0], Height = size[1] }));

        int[] border = [(int)slice.Border.X, (int)slice.Border.Y, (int)slice.Border.Z, (int)slice.Border.W];
        Field("Border");
        Held(Drags.Int4("##border", ref border[0], 0.25f, 0, 16384), "border", () => sheet.Change(slice with { Border = new Vector4(border[0], border[1], border[2], border[3]) }));
        Tooltips.ForItem("How far in from its left, top, right and bottom a Sliced sprite's corners reach, in pixels");

        string at = PivotRow.Places.FirstOrDefault(each => new Vector2((float)each.X, (float)each.Y) == slice.Pivot).Name ?? PivotRow.Custom;
        Field("Pivot");
        if (ImGui.BeginCombo("##pivot", at))
        {
            foreach ((string name, double x, double y) in PivotRow.Places)
            {
                if (Buttons.Selectable(name, name == at))
                {
                    sheet.Change(slice with { Pivot = new Vector2((float)x, (float)y) });
                }
            }

            ImGui.EndCombo();
        }

        Placed(_sheetPlaces, "field:pivot");

        Vector2 pivot = slice.Pivot;
        Field(string.Empty);
        Held(Drags.Float2("##pivot-xy", ref pivot, 0.005f, -2f, 2f, "%.3f"), "pivot-xy", () => sheet.Change(slice with { Pivot = pivot }));

        // A row's name, and the box after it as wide as is left.
        void Field(string name)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(name);
            ImGui.SameLine(label);
            ImGui.SetNextItemWidth(wide);
        }

        // A box dragged or typed: one edit from when it is taken to when it is let go of.
        void Held(bool changed, string key, Action change)
        {
            Placed(_sheetPlaces, $"field:{key}");
            if (ImGui.IsItemActivated())
            {
                sheet.Hold();
            }

            if (changed)
            {
                change();
            }

            if (ImGui.IsItemDeactivated())
            {
                sheet.Release();
            }
        }
    }

    /// <summary>Apply, Revert, and what happened, under an importer's settings.</summary>
    private static void DrawApply(IImportSettings import)
    {
        ImGui.BeginDisabled(!import.Changed);
        if (Buttons.Text("Apply"))
        {
            import.Apply.Execute();
        }

        ImGui.SameLine();
        if (Buttons.Text("Revert"))
        {
            import.Revert.Execute();
        }

        ImGui.EndDisabled();

        // Beside the buttons, so they never move: why an Apply failed, or what Extract wrote; cut
        // to the room there is, the whole of it under the pointer.
        if (import.Note.Length > 0)
        {
            ImGui.SameLine();
            float room = ImGui.GetContentRegionAvail().X;
            string shown = Fit(import.Note, room);
            Said(shown);
            if (shown != import.Note)
            {
                Tooltips.ForItem(import.Note);
            }
        }
    }

    /// <summary>A texture type by the name its list gives it.</summary>
    private static string TypeName(ImportTextureType type) => type switch
    {
        ImportTextureType.NormalMap => "Normal Map",
        ImportTextureType.Sprite => "Sprite (2D and UI)",
        ImportTextureType.SingleChannel => "Single Channel",
        ImportTextureType.Cubemap => "Cubemap",
        _ => "Default",
    };

    /// <summary>A noise kind by the name its list gives it.</summary>
    private static string NoiseKindName(NoiseTextureKind kind) => kind == NoiseTextureKind.PerlinCellular ? "Perlin-Cellular" : kind.ToString();

    /// <summary>A packed texture's layout by the name its list gives it.</summary>
    private static string PackedLayoutName(PackedTextureLayout layout) => layout switch
    {
        PackedTextureLayout.MetallicRoughness => "Metallic-Roughness",
        PackedTextureLayout.Orm => "Occlusion-Roughness-Metallic",
        _ => "Custom",
    };

    /// <summary>A way of adding a noise's octaves up by the name its list gives it.</summary>
    private static string NoiseFractalName(NoiseTextureFractal fractal) => fractal == NoiseTextureFractal.Fbm ? "fBm" : fractal.ToString();

    /// <summary>A texture shape by the name its list gives it.</summary>
    private static string ShapeName(ImportShape shape) => shape == ImportShape.Volume ? "3D" : "2D";

    /// <summary>A compression by the name its list gives it.</summary>
    private static string CompressionName(ImportCompression compression) => compression switch
    {
        ImportCompression.Uncompressed => "None",
        ImportCompression.LowQuality => "Low Quality",
        ImportCompression.HighQuality => "High Quality",
        _ => "Normal Quality",
    };

    /// <summary>A filter by the name its list gives it.</summary>
    private static string FilterName(ImportFilter filter) => filter switch
    {
        ImportFilter.Point => "Point (no filter)",
        _ => filter.ToString(),
    };

    /// <summary>A Wrap Mode by the name its list gives it.</summary>
    private static string WrapModeName(TextureWrapMode mode) => mode switch
    {
        TextureWrapMode.PerAxis => "Per Axis",
        _ => mode.ToString(),
    };

    /// <summary>
    /// Something turning, a quarter of a turn a little under every quarter second: a texture
    /// importing, on its tile, in its inspector and in the status bar.
    /// </summary>
    private static void Turning(ImDrawListPtr draw, Vector2 center, float radius)
    {
        float start = (float)(ImGui.GetTime() * 6.0 % (Math.PI * 2.0));
        draw.PathArcTo(center, radius, start, start + (MathF.PI * 1.5f), 16);
        draw.PathStroke(ImGui.GetColorU32(TurningColor), MathF.Max(1.5f, radius * 0.3f), ImDrawFlags.None);
    }
}
