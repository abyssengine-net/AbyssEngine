using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The Scene panel: the world drawn as the editor's camera sees it, and a UI document's canvas
/// edited in it.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// The window the game is drawn in.
    /// </summary>
    /// <remarks>
    /// It draws over the scene only the outline of what is picked, the lights' and cameras' icons
    /// and shapes (see <see cref="DrawOverlay"/>), and the camera's speed for a moment when the wheel
    /// changes it. What it is for is its rectangle: the camera is confined to it, so the scene
    /// appears inside the panel rather than across the whole window with the interface on top, and
    /// the right button held down in it flies the camera; see <see cref="Fly"/>.
    /// <c>NoBackground</c> is what lets the frame that is already there show through.
    /// </remarks>
    private void DrawScene()
    {
        // Closed, nothing shows the game, and the editor switches its camera off; see Program.
        if (!IsOpen(Viewport))
        {
            Scene = null;
            CanvasView = null;
            return;
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);

        Action? edit = null;
        bool open = BeginPanel(
            Viewport,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.NoScrollWithMouse);

        ImGui.PopStyleVar();

        if (open && _editor.Stage is { IsUi: true } stage)
        {
            // A UI document open on its own is what the panel shows: its canvas, in place of the
            // scene, whose camera is off meanwhile.
            Scene = null;
            DrawCanvasRow();
            DrawCanvas(stage);

            if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
            {
                _filesLast = false;
                _tilesLast = false;
                edit = _canvasPress is not null || ImGui.GetIO().WantTextInput ? null : EntityChord(_editor.Hierarchy);
            }
        }
        else if (open)
        {
            CanvasView = null;
            _canvasText = null;
            DrawToolbar();

            // From the corner of whichever viewport the panel is in. With panels in windows of
            // their own every screen position is measured from the desktop's corner, and the
            // camera wants one measured from its window's.
            ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
            Vector2 corner = ImGui.GetCursorScreenPos() - viewport.Pos;
            Vector2 size = ImGui.GetContentRegionAvail();

            Scene = size is { X: >= 1f, Y: >= 1f }
                ? (viewport.ID, corner.X, corner.Y, size.X, size.Y)
                : null;

            if (Scene is not null)
            {
                Fly(size);
            }

            // What is picked is deleted, duplicated, cut, copied and pasted from here too while the
            // panel has the keyboard, as from the hierarchy, and the Edit menu edits it; not while a
            // press in the view, a handle or the camera holds it.
            if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
            {
                _filesLast = false;
                _tilesLast = true;
                SceneViewModel view = _editor.Scene;
                bool held = _viewPress is not null || view.Camera.Flying || view.Handles.Dragging || view.Shapes.Dragging;
                edit = held || ImGui.GetIO().WantTextInput ? null : TileSelectionChord() ?? EntityChord(_editor.Hierarchy);
            }
        }
        else
        {
            Scene = null;
            CanvasView = null;
        }

        ImGui.End();

        // After the panel, as the hierarchy's keys act after its rows.
        edit?.Invoke();
    }

    /// <summary>The screens a canvas is laid out as, the one chosen by <see cref="_canvasScreen"/>; see <see cref="CanvasScreens"/>.</summary>
    private int _canvasScreen;

    /// <summary>The screen typed in, which the list's last item lays a canvas out as.</summary>
    private Vector2 _canvasTyped = new(1920f, 1080f);

    /// <summary>How far the canvas is zoomed: screen pixels to the panel's; zero while it is framed.</summary>
    private float _canvasZoom;

    /// <summary>The point of the screen at the middle of the view, in the screen's pixels; what a drag moves.</summary>
    private Vector2 _canvasPan;

    /// <summary>Where a press on the canvas began, and with which button; null while none is held.</summary>
    private (Vector2 At, ImGuiMouseButton Button)? _canvasPress;

    /// <summary>
    /// What a left press on the canvas takes once it goes three pixels: the element under it, or the
    /// edges of the one picked that a dot or an edge sizes; null for nothing.
    /// </summary>
    private (ulong Element, CanvasEdges Edges)? _canvasGrab;

    /// <summary>The drag on the canvas moving elements by their insets, or sizing one; null while none does.</summary>
    private UiCanvasDrag? _canvasDrag;

    /// <summary>What a drag on the canvas carries in its parent's flow, and where letting go puts it; null while nothing is.</summary>
    private (IReadOnlyList<EntityViewModel> Rows, CanvasDrop? Drop)? _canvasFlow;

    /// <summary>Whether Escape has put back what the press held: nothing more is done until it is let go of.</summary>
    private bool _canvasEscaped;

    /// <summary>Text typed on the canvas, where it is drawn; null while none is.</summary>
    private UiCanvasText? _canvasText;

    /// <summary>Whether the box text is typed into on the canvas has been given the keyboard.</summary>
    private bool _canvasTextFocused;

    /// <summary>
    /// Where the canvas's controls were drawn this frame, for a test to find: <c>canvas</c>,
    /// <c>screen</c>, <c>frame</c>, <c>grips</c> round what is picked and <c>text</c> typed.
    /// </summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _canvasPlaces = [];

    /// <summary>Where one of the canvas's controls was drawn this frame; see <see cref="_canvasPlaces"/>.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOnCanvas(string name) =>
        _canvasPlaces.TryGetValue(name, out (Vector2 Min, Vector2 Max) place) ? place : null;

    /// <summary>
    /// Every screen a canvas can be laid out as, by name and size: the reference resolution Project
    /// Settings lays the game's interface out for first, then the Game panel's, then screens a game
    /// is often played on, and last one typed in.
    /// </summary>
    private (string Name, Vector2 Size)[] CanvasScreens()
    {
        UiSettingsViewModel ui = _editor.Ui;
        Vector2 game = GameView is { } shown ? new Vector2(MathF.Round(shown.Width), MathF.Round(shown.Height)) : new Vector2(1280f, 720f);
        return
        [
            ($"Reference · {ui.ReferenceWidth:0}×{ui.ReferenceHeight:0}", new Vector2(ui.ReferenceWidth, ui.ReferenceHeight)),
            ($"Game panel · {game.X:0}×{game.Y:0}", game),
            ("Full HD · 1920×1080", new Vector2(1920f, 1080f)),
            ("HD · 1280×720", new Vector2(1280f, 720f)),
            ("QHD · 2560×1440", new Vector2(2560f, 1440f)),
            ("4K · 3840×2160", new Vector2(3840f, 2160f)),
            ("Phone upright · 1080×1920", new Vector2(1080f, 1920f)),
            ("Phone on its side · 2400×1080", new Vector2(2400f, 1080f)),
            ("Tablet · 2048×1536", new Vector2(2048f, 1536f)),
            ($"Typed · {_canvasTyped.X:0}×{_canvasTyped.Y:0}", _canvasTyped),
        ];
    }

    /// <summary>The screen the canvas is laid out as now, never smaller than a pixel each way.</summary>
    private Vector2 CanvasScreen()
    {
        (string Name, Vector2 Size)[] screens = CanvasScreens();
        Vector2 size = screens[Math.Clamp(_canvasScreen, 0, screens.Length - 1)].Size;
        return Vector2.Max(size, Vector2.One);
    }

    /// <summary>
    /// The Scene panel's row while a UI document is open on its own: the screen its canvas is laid
    /// out as, from a list, with a width and a height to type for the last; and a button framing the
    /// screen in the view again.
    /// </summary>
    private void DrawCanvasRow()
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 min = ImGui.GetCursorScreenPos();
        float width = ImGui.GetContentRegionAvail().X;
        const float side = 6f;
        const float gap = 4f;

        // As the scene's row: a background of its own, from edge to edge.
        Vector2 panel = ImGui.GetWindowPos();
        ImGui.PushClipRect(panel, panel + ImGui.GetWindowSize(), false);
        draw.AddRectFilled(min, min + new Vector2(width, ToolbarHeight), ImGui.GetColorU32(ImGuiCol.WindowBg));
        draw.AddLine(min + new Vector2(0f, ToolbarHeight - 0.5f), min + new Vector2(width, ToolbarHeight - 0.5f), ImGui.GetColorU32(ImGuiCol.Border));
        ImGui.PopClipRect();

        (string Name, Vector2 Size)[] screens = CanvasScreens();
        _canvasScreen = Math.Clamp(_canvasScreen, 0, screens.Length - 1);
        float frameHeight = ImGui.GetFrameHeight();
        ImGui.SetCursorScreenPos(new Vector2(min.X + side, min.Y + ((ToolbarHeight - frameHeight) / 2f)));
        ImGui.SetNextItemWidth(MathF.Min(240f, MathF.Max(120f, width * 0.4f)));
        if (ImGui.BeginCombo("##screen", $"{Icons.Monitor} {screens[_canvasScreen].Name}"))
        {
            for (int i = 0; i < screens.Length; i++)
            {
                if (Buttons.Selectable(screens[i].Name, i == _canvasScreen))
                {
                    _canvasScreen = i;
                    _canvasZoom = 0f;
                }
            }

            ImGui.EndCombo();
        }

        _canvasPlaces["screen"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("The screen the document is laid out as, at the scale Project Settings gives it; nothing in the document changes");

        if (_canvasScreen == screens.Length - 1)
        {
            ImGui.SameLine(0f, gap);
            int typedWidth = (int)_canvasTyped.X;
            ImGui.SetNextItemWidth(64f);
            if (ImGui.InputInt("##typed-width", ref typedWidth, 0, 0))
            {
                _canvasTyped.X = Math.Clamp(typedWidth, 1, 16384);
            }

            ImGui.SameLine(0f, gap);
            ImGui.TextUnformatted("×");
            ImGui.SameLine(0f, gap);
            int typedHeight = (int)_canvasTyped.Y;
            ImGui.SetNextItemWidth(64f);
            if (ImGui.InputInt("##typed-height", ref typedHeight, 0, 0))
            {
                _canvasTyped.Y = Math.Clamp(typedHeight, 1, 16384);
            }
        }

        var at = new Vector2(min.X + width - side - ToolButton, min.Y + ((ToolbarHeight - ToolButton) / 2f));
        DrawHeldStates(at.X - gap, at.Y, ImGui.GetItemRectMax().X + gap);
        if (ToolButtonAt(at, Icons.FrameCorners, null, new Vector2(ToolButton), false, "Frame: the whole screen in the view again (F)", "Frame"))
        {
            _canvasZoom = 0f;
        }

        _canvasPlaces["frame"] = (at, at + new Vector2(ToolButton));

        ImGui.SetCursorScreenPos(min);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        ImGui.Dummy(new Vector2(width, ToolbarHeight));
        ImGui.PopStyleVar();
    }

    /// <summary>The states the canvas's row holds what is picked in, each with what its button says and its tooltip.</summary>
    private static readonly (UiStates State, string Label, string Tip)[] HeldStates =
    [
        (UiStates.Hover, ":hover", "Holds what is picked as the pointer being over it would: what its sheets' :hover rules say is drawn"),
        (UiStates.Focus, ":focus", "Holds what is picked as the keyboard or a gamepad having it would: its :focus and :focus-visible rules"),
        (UiStates.Active, ":active", "Holds what is picked as its being pressed would: its :active rules"),
        (UiStates.Checked, ":checked", "Holds what is picked as its being on would: its :checked rules"),
        (UiStates.Open, ".open", "Holds the dropdown picked open: its list drawn where it opens, with its .open, .under and .centered rules"),
    ];

    /// <summary>
    /// The buttons along the canvas's row holding the one element picked in a state, as a browser's
    /// tools hold one, so what its sheets say for each is drawn and marked in the inspector: right to
    /// left from <paramref name="right"/>, as far as <paramref name="leftmost"/>. Each element keeps
    /// what it is held in while the document is open; grayed with none picked, or several.
    /// </summary>
    private void DrawHeldStates(float right, float y, float leftmost)
    {
        DocumentStage? stage = _editor.Stage;
        ulong? picked = stage is not null && _editor.Hierarchy.PickedIds is [ulong one] ? one : null;
        UiStates held = picked is { } element && stage!.Held.TryGetValue(element, out UiStates states) ? states : UiStates.None;
        float x = right;

        ImGui.BeginDisabled(picked is null);
        for (int i = HeldStates.Length - 1; i >= 0; i--)
        {
            (UiStates state, string label, string tip) = HeldStates[i];
            var size = new Vector2(ImGui.CalcTextSize(label).X + (2f * ImGui.GetStyle().FramePadding.X), ToolButton);
            x -= size.X;
            if (x < leftmost)
            {
                break;
            }

            string name = label[1..];
            if (ToolButtonAt(new Vector2(x, y), null, label, size, (held & state) != 0, tip, $"state-{name}") && stage is not null && picked is { } holding)
            {
                UiStates now = held ^ state;
                if (now == UiStates.None)
                {
                    stage.Held.Remove(holding);
                }
                else
                {
                    stage.Held[holding] = now;
                }

                Overlay?.CanvasHold(holding, now);
            }

            _canvasPlaces[$"state:{name}"] = (new Vector2(x, y), new Vector2(x, y) + size);
            x -= 2f;
        }

        ImGui.EndDisabled();

        // The whole document as on a phone, held on its top: no element picked for it.
        ulong? top = stage is not null ? _editor.Hierarchy.Top : null;
        UiStates topHeld = top is { } shown && stage!.Held.TryGetValue(shown, out UiStates its) ? its : UiStates.None;
        var phone = new Vector2(x - ToolButton - 4f, y);
        if (phone.X >= leftmost)
        {
            ImGui.BeginDisabled(top is null);
            if (ToolButtonAt(phone, Icons.DeviceMobile, null, new Vector2(ToolButton), (topHeld & UiStates.Phone) != 0, "Phone: the document as on a phone or a tablet, its top given .touch and a dropdown that opens as the screen suits opening in the middle", "state-phone")
                && stage is not null && top is { } holding)
            {
                UiStates now = topHeld ^ UiStates.Phone;
                if (now == UiStates.None)
                {
                    stage.Held.Remove(holding);
                }
                else
                {
                    stage.Held[holding] = now;
                }

                Overlay?.CanvasHold(holding, now);
            }

            ImGui.EndDisabled();
            _canvasPlaces["state:phone"] = (phone, phone + new Vector2(ToolButton));
        }
    }

    /// <summary>
    /// The canvas of the UI document open on its own: the screen chosen, drawn as the game would draw
    /// the document on it, framed in the view; what is picked outlined in orange and what the pointer
    /// is over in a fainter line. A click picks what is drawn there — again at one spot, what is
    /// beneath it; with Shift or Ctrl, adding and taking away — and nothing, off the screen. The
    /// wheel zooms about the pointer, the middle or right button (or Alt with the left) drags it,
    /// and F frames it again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>What is drawn is dragged.</b> Pressed on an element and moved three pixels, it is picked and
    /// dragged: one its sheets place by its insets moved by them, with the rest of what is picked
    /// that is; one in its parent's flow carried, with the rest of what is picked that is, to where
    /// a line — or an outline round an element it would go into — says letting go puts it (see
    /// <see cref="UiCanvasFlow"/>). Escape puts it back. The one element picked is sized by the dots
    /// round it, and by its edges: an absolute element's every edge, one in the flow's right and
    /// bottom (see <see cref="UiCanvasDrag"/>).
    /// </para>
    /// <para>
    /// <b>Text is typed where it is drawn.</b> A double click on text opens a box over it, which Enter
    /// or a click elsewhere gives it, and Escape leaves as it was.
    /// </para>
    /// </remarks>
    private void DrawCanvas(DocumentStage stage)
    {
        _ = stage;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGuiIOPtr io = ImGui.GetIO();
        Vector2 min = ImGui.GetCursorScreenPos();
        Vector2 size = ImGui.GetContentRegionAvail();
        if (size.X < 1f || size.Y < 1f)
        {
            CanvasView = null;
            return;
        }

        // Overlapped by the box text is typed into, which has the pointer while it is over it.
        ImGui.SetNextItemAllowOverlap();
        ImGui.InvisibleButton("##canvas", size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonMiddle | ImGuiButtonFlags.MouseButtonRight);
        _canvasPlaces["canvas"] = (min, min + size);
        bool hovered = ImGui.IsItemHovered();
        bool active = ImGui.IsItemActive();
        string? dropped = ImageDropped();
        string? materialDropped = MaterialDropped();
        string? templateDropped = UiDocumentDropped();

        Vector2 screen = CanvasScreen();
        Vector2 middle = min + (size / 2f);
        const float Margin = 24f;
        float framed = MathF.Max(0.01f, MathF.Min((size.X - (2f * Margin)) / screen.X, (size.Y - (2f * Margin)) / screen.Y));
        if (_canvasZoom <= 0f)
        {
            _canvasPan = screen / 2f;
        }

        float zoom = _canvasZoom > 0f ? _canvasZoom : framed;

        // The wheel zooms about the pointer, and F frames the screen again.
        if (hovered && io.MouseWheel != 0f)
        {
            Vector2 under = _canvasPan + ((io.MousePos - middle) / zoom);
            zoom = Math.Clamp(zoom * MathF.Pow(1.2f, io.MouseWheel), 0.02f, 32f);
            _canvasPan = under - ((io.MousePos - middle) / zoom);
            _canvasZoom = zoom;
        }

        if ((hovered || ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) && !io.WantTextInput && ImGui.IsKeyPressed(ImGuiKey.F, false))
        {
            _canvasZoom = 0f;
            _canvasPan = screen / 2f;
            zoom = framed;
        }

        Vector2 pan = _canvasPan;
        Vector2 from = middle + ((Vector2.Zero - pan) * zoom);
        Vector2 to = middle + ((screen - pan) * zoom);
        Vector2 Share(Vector2 point) => (point - from) / (to - from);
        Vector2 OnScreen(Vector2 share) => from + (share * (to - from));

        // The one element picked is sized by the dots round it, while nothing is carried or typed.
        HierarchyViewModel tree = _editor.Hierarchy;
        ISceneOverlay? overlay = Overlay;
        (ulong Element, (Vector2 Min, Vector2 Max) Box, CanvasEdges Offered)? sized = null;
        if (overlay is not null && tree.PickedIds is [ulong one] && _canvasText is null && _canvasFlow is null && _canvasDrag is not { Edges: CanvasEdges.None }
            && overlay.CanvasCorners(one) is { Length: > 0 } around)
        {
            sized = (one, (OnScreen(around.Aggregate(Vector2.Min)), OnScreen(around.Aggregate(Vector2.Max))), UiCanvasDrag.EdgesOf(UiCanvasDrag.IsPlaced(overlay, one)));
        }

        CanvasEdges grip = hovered && _canvasPress is null && sized is { } grips ? CanvasGripAt(grips.Box, io.MousePos) & grips.Offered : CanvasEdges.None;

        // Dragged by the middle or the right button, or by the left with Alt; by the left alone, what
        // is drawn there is dragged, or the edges of what is picked, or its text typed.
        if (ImGui.IsItemActivated())
        {
            ImGuiMouseButton button = ImGui.IsMouseClicked(ImGuiMouseButton.Middle) ? ImGuiMouseButton.Middle
                : ImGui.IsMouseClicked(ImGuiMouseButton.Right) ? ImGuiMouseButton.Right
                : ImGuiMouseButton.Left;
            _canvasPress = (io.MousePos, io.KeyAlt && button == ImGuiMouseButton.Left ? ImGuiMouseButton.Middle : button);
            _canvasGrab = null;
            _canvasEscaped = false;
            if (button == ImGuiMouseButton.Left && !io.KeyAlt && overlay is not null)
            {
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && TextUnder(overlay, Share(io.MousePos)) is { } typing)
                {
                    // Picked and typed; the press is no click, which would pick what is beneath it.
                    tree.PickInScene([typing.Element]);
                    _canvasText = typing;
                    _canvasTextFocused = false;
                    _canvasPress = null;
                }
                else if (grip != CanvasEdges.None)
                {
                    _canvasGrab = (sized!.Value.Element, grip);
                }
                else if (Grabbed(overlay, Share(io.MousePos)) is { } element)
                {
                    _canvasGrab = (element, CanvasEdges.None);
                }
            }
        }

        if (_canvasPress is { } press)
        {
            if (press.Button != ImGuiMouseButton.Left && active)
            {
                _canvasPan -= io.MouseDelta / zoom;
                _canvasZoom = zoom;
            }
            else if (active && !_canvasEscaped && overlay is not null)
            {
                if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
                {
                    // Put back as it was, and nothing more done until it is let go of.
                    if (_canvasDrag?.Back() is { } back)
                    {
                        _editor.Do(back);
                    }

                    _canvasDrag = null;
                    _canvasFlow = null;
                    _canvasEscaped = true;
                }
                else
                {
                    if (_canvasDrag is null && _canvasFlow is null && _canvasGrab is { } grab && Vector2.Distance(press.At, io.MousePos) > 3f)
                    {
                        BeginCanvasDrag(overlay, grab, screen);
                    }

                    if (_canvasDrag?.To((io.MousePos - press.At) / zoom) is { } change)
                    {
                        _editor.Do(change);
                    }

                    if (_canvasFlow is { } flow)
                    {
                        _canvasFlow = (flow.Rows, UiCanvasFlow.At(tree, overlay, flow.Rows, Share(io.MousePos), screen));
                    }
                }
            }
            else if (!active)
            {
                // Let go where it was pressed, with nothing dragged: a click, which picks.
                bool dragged = _canvasDrag is not null || _canvasFlow is not null || _canvasEscaped;
                if (!dragged && press.Button == ImGuiMouseButton.Left && Vector2.Distance(press.At, io.MousePos) <= 3f && overlay is not null)
                {
                    // Ctrl, which is Cmd on a Mac as Dear ImGui swaps the two there, adds to what is picked or takes away.
                    tree.PickInScene(overlay.CanvasPick(Share(io.MousePos)), io.KeyShift, io.KeyCtrl);
                }

                if (!_canvasEscaped && _canvasFlow is { Drop: { Drop.CanDrop: true } drop })
                {
                    tree.Drop(drop.Drop);
                }

                _canvasPress = null;
                _canvasGrab = null;
                _canvasDrag = null;
                _canvasFlow = null;
                _canvasEscaped = false;
            }
        }

        // An image dropped makes an element drawing it, in what is drawn where it was dropped that
        // holds more than text, or under the document's top element.
        if (dropped is not null && overlay is not null)
        {
            EntityViewModel? into = overlay.CanvasPick(Share(io.MousePos))
                .Select(tree.RowOf)
                .FirstOrDefault(row => row is not null && tree.WhyNotMadeUnder(row) is null);
            tree.Create(NewEntity.Drawing(dropped), into);
        }

        // A UI document dropped is placed in what is drawn where it was dropped that holds more than
        // text, or under the document's top element.
        if (templateDropped is not null && overlay is not null)
        {
            EntityViewModel? into = overlay.CanvasPick(Share(io.MousePos))
                .Select(tree.RowOf)
                .FirstOrDefault(row => row is not null && tree.WhyNotMadeUnder(row) is null);
            _editor.Place(templateDropped, into);
        }

        // A material file dropped draws what is drawn where it was dropped with it, the one on top.
        if (materialDropped is not null && overlay?.CanvasPick(Share(io.MousePos)) is [ulong drawn, ..])
        {
            _editor.Assign([drawn], materialDropped);
        }

        // What the camera draws into: the screen at the size it is shown, but never more than twice
        // its own pixels, past which it is stretched rather than drawn bigger.
        Vector2 shown = Vector2.Abs(to - from);
        float most = MathF.Min(1f, 2f * screen.X / MathF.Max(shown.X, 1f));
        CanvasView = (MathF.Max(1f, shown.X * most), MathF.Max(1f, shown.Y * most), screen);

        draw.PushClipRect(min, min + size, true);
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(SheetBackground));
        if (CanvasShown)
        {
            draw.AddImage((IntPtr)CanvasTexture, from, to);
        }

        draw.AddRect(from - Vector2.One, to + Vector2.One, ImGui.GetColorU32(ImGuiCol.Border));

        if (overlay is not null)
        {
            // What the pointer is over, faintly, while nothing is held; then what is picked.
            uint faint = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.35f));
            if (hovered && _canvasPress is null && overlay.CanvasPick(Share(io.MousePos)) is [ulong over, ..]
                && !tree.PickedIds.Contains(over) && overlay.CanvasCorners(over) is { } overCorners)
            {
                DrawCorners(draw, overCorners, OnScreen, faint, 1f);
            }

            // What the rule picked in the Style Sheets panel applies to, in the violet rules are marked in.
            uint violet = ImGui.ColorConvertFloat4ToU32(RuleColor);
            _canvasMatched.Clear();
            foreach (ulong matched in _editor.StyleSheets.PickedMatches)
            {
                if (overlay.CanvasCorners(matched) is { } corners)
                {
                    DrawCorners(draw, corners, OnScreen, violet, OutlineWidth);
                    _canvasMatched.Add(matched);
                }
            }

            uint orange = ImGui.ColorConvertFloat4ToU32(SceneGizmos.PickedOutline);
            foreach (ulong picked in tree.PickedIds)
            {
                if (overlay.CanvasCorners(picked) is { } corners)
                {
                    DrawCorners(draw, corners, OnScreen, orange, OutlineWidth);
                }
            }

            _canvasPlaces.Remove("grips");
            if (sized is { } handles)
            {
                foreach (Vector2 dot in CanvasGrips(handles.Box, handles.Offered))
                {
                    draw.AddRectFilled(dot - new Vector2(3f), dot + new Vector2(3f), orange);
                }

                _canvasPlaces["grips"] = handles.Box;
            }

            // What is carried, faintly where the pointer has taken it, and where letting go puts it.
            if (_canvasFlow is { } carried && _canvasPress is { } carrying)
            {
                Vector2 moved = io.MousePos - carrying.At;
                foreach (EntityViewModel row in carried.Rows)
                {
                    if (overlay.CanvasCorners(row.Id) is { } corners)
                    {
                        DrawCorners(draw, corners, share => OnScreen(share) + moved, faint, 1f);
                    }
                }

                if (carried.Drop is { Drop.CanDrop: true } mark)
                {
                    uint target = ImGui.GetColorU32(ImGuiCol.DragDropTarget);
                    if (mark.Into is { } into)
                    {
                        DrawCorners(draw, into, OnScreen, target, 2f);
                    }
                    else
                    {
                        draw.AddLine(OnScreen(mark.From), OnScreen(mark.To), target, 2f);
                    }
                }
            }
        }

        string said = $"{screen.X:0}×{screen.Y:0}";
        Vector2 saidSize = ImGui.CalcTextSize(said);
        draw.AddText(new Vector2(to.X - saidSize.X, to.Y + 4f), ImGui.GetColorU32(ImGuiCol.TextDisabled), said);
        draw.PopClipRect();

        // Over an edge of what is picked, the way it sizes it; carrying something, the way it moves.
        if (hovered || _canvasPress is not null)
        {
            CanvasEdges edges = _canvasDrag?.Edges ?? grip;
            ImGui.SetMouseCursor(edges switch
            {
                CanvasEdges.Left or CanvasEdges.Right => ImGuiMouseCursor.ResizeEW,
                CanvasEdges.Top or CanvasEdges.Bottom => ImGuiMouseCursor.ResizeNS,
                CanvasEdges.Left | CanvasEdges.Top or CanvasEdges.Right | CanvasEdges.Bottom => ImGuiMouseCursor.ResizeNWSE,
                CanvasEdges.Right | CanvasEdges.Top or CanvasEdges.Left | CanvasEdges.Bottom => ImGuiMouseCursor.ResizeNESW,
                _ when _canvasDrag is not null || _canvasFlow is not null => ImGuiMouseCursor.ResizeAll,
                _ => ImGuiMouseCursor.Arrow,
            });
        }

        if (_canvasText is { } text)
        {
            DrawCanvasText(text, overlay, OnScreen);
        }
    }

    /// <summary>
    /// What a press at <paramref name="at"/>, a share of the canvas, drags: of what is drawn there
    /// that can be dragged, the first that is picked, or else the one on top; never the document's
    /// top element, which the layout of a screen places.
    /// </summary>
    private ulong? Grabbed(ISceneOverlay overlay, Vector2 at)
    {
        HierarchyViewModel tree = _editor.Hierarchy;
        List<EntityViewModel> draggable = [.. overlay.CanvasPick(at).Select(tree.RowOf).OfType<EntityViewModel>().Where(row => row.Parent != 0 && tree.WhyNotDragged(row) is null)];
        return (draggable.FirstOrDefault(row => row.IsPicked) ?? draggable.FirstOrDefault())?.Id;
    }

    /// <summary>The text drawn at <paramref name="at"/>, a share of the canvas, the one on top first, to type over; null for none.</summary>
    private UiCanvasText? TextUnder(ISceneOverlay overlay, Vector2 at) =>
        overlay.CanvasPick(at).Select(_editor.Hierarchy.RowOf).OfType<EntityViewModel>()
            .FirstOrDefault(row => row.Carries.Contains("Text", StringComparer.Ordinal)) is { } row
            ? UiCanvasText.Of(overlay, row.Id)
            : null;

    /// <summary>
    /// Begins what a press on the canvas does once it has gone three pixels: the edges of the element
    /// picked sized; or the element pressed picked — if it was not — and moved by its insets, or
    /// carried in its parent's flow, with the rest of what is picked that is.
    /// </summary>
    private void BeginCanvasDrag(ISceneOverlay overlay, (ulong Element, CanvasEdges Edges) grab, Vector2 screen)
    {
        HierarchyViewModel tree = _editor.Hierarchy;
        if (grab.Edges != CanvasEdges.None)
        {
            _canvasDrag = UiCanvasDrag.Resize(overlay, grab.Element, grab.Edges, screen);
            return;
        }

        if (!tree.PickedIds.Contains(grab.Element))
        {
            tree.PickInScene([grab.Element]);
        }

        if (UiCanvasDrag.IsPlaced(overlay, grab.Element))
        {
            _canvasDrag = UiCanvasDrag.Move(overlay, tree.PickedIds, screen);
        }
        else if (tree.RowOf(grab.Element) is { } row)
        {
            _canvasFlow = ([.. tree.Dragged(row).Where(each => each.Parent != 0 && tree.WhyNotDragged(each) is null && !UiCanvasDrag.IsPlaced(overlay, each.Id))], null);
        }
    }

    /// <summary>
    /// The box an element's text is typed into, over where it is drawn: Enter gives it, and so does a
    /// click elsewhere; Escape leaves it as it was.
    /// </summary>
    private void DrawCanvasText(UiCanvasText typing, ISceneOverlay? overlay, Func<Vector2, Vector2> onScreen)
    {
        if (overlay?.CanvasCorners(typing.Element) is not { Length: > 0 } corners)
        {
            _canvasText = null;
            return;
        }

        Vector2 a = onScreen(corners.Aggregate(Vector2.Min));
        Vector2 b = onScreen(corners.Aggregate(Vector2.Max));
        ImGui.SetCursorScreenPos(new Vector2(a.X, ((a.Y + b.Y) / 2f) - (ImGui.GetFrameHeight() / 2f)));
        ImGui.SetNextItemWidth(MathF.Max(b.X - a.X, 120f));

        // The keyboard the first frame the box is drawn, as the Project panel's name box takes it.
        bool starting = !_canvasTextFocused;
        if (starting)
        {
            _canvasTextFocused = true;
            ImGui.SetKeyboardFocusHere();
        }

        string typed = typing.Typed;
        bool enter = ImGui.InputText("##canvas-text", ref typed, ChoiceTextLimit, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        typing.Typed = typed;
        _canvasPlaces["text"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        bool kept = true;
        bool done = enter;
        if (!enter && ImGui.IsItemDeactivated())
        {
            // The library has put the text back on Escape already; see RenameBox.
            done = true;
            kept = !ImGui.IsKeyPressed(ImGuiKey.Escape, false);
        }
        else if (!enter && !starting && ClickedAway())
        {
            done = true;
        }

        if (done)
        {
            _canvasText = null;
            _canvasPlaces.Remove("text");
            if (kept && typing.Done() is { } change)
            {
                _editor.Do(change);
            }
        }
    }

    /// <summary>
    /// The edges of an element drawn over <paramref name="box"/> that the pointer at <paramref name="at"/>
    /// is on, as near as the Sprite Editor's grips reach: one, two at a corner, or none.
    /// </summary>
    private static CanvasEdges CanvasGripAt((Vector2 Min, Vector2 Max) box, Vector2 at)
    {
        if (at.X < box.Min.X - SheetGripReach || at.X > box.Max.X + SheetGripReach || at.Y < box.Min.Y - SheetGripReach || at.Y > box.Max.Y + SheetGripReach)
        {
            return CanvasEdges.None;
        }

        CanvasEdges edges = MathF.Abs(at.X - box.Min.X) <= SheetGripReach ? CanvasEdges.Left
            : MathF.Abs(at.X - box.Max.X) <= SheetGripReach ? CanvasEdges.Right
            : CanvasEdges.None;
        return edges | (MathF.Abs(at.Y - box.Min.Y) <= SheetGripReach ? CanvasEdges.Top
            : MathF.Abs(at.Y - box.Max.Y) <= SheetGripReach ? CanvasEdges.Bottom
            : CanvasEdges.None);
    }

    /// <summary>The dots round <paramref name="box"/> for the edges an element is sized by: at its corners and the middles of its sides.</summary>
    private static IEnumerable<Vector2> CanvasGrips((Vector2 Min, Vector2 Max) box, CanvasEdges offered)
    {
        (Vector2 a, Vector2 b) = box;
        Vector2 m = (a + b) / 2f;
        (CanvasEdges Edges, Vector2 At)[] dots =
        [
            (CanvasEdges.Left | CanvasEdges.Top, a),
            (CanvasEdges.Top, new Vector2(m.X, a.Y)),
            (CanvasEdges.Right | CanvasEdges.Top, new Vector2(b.X, a.Y)),
            (CanvasEdges.Right, new Vector2(b.X, m.Y)),
            (CanvasEdges.Right | CanvasEdges.Bottom, b),
            (CanvasEdges.Bottom, new Vector2(m.X, b.Y)),
            (CanvasEdges.Left | CanvasEdges.Bottom, new Vector2(a.X, b.Y)),
            (CanvasEdges.Left, new Vector2(a.X, m.Y)),
        ];
        return dots.Where(dot => (dot.Edges & ~offered) == 0).Select(dot => dot.At);
    }

    /// <summary>Draws round an element's corners, as shares of the canvas, in a color and a width.</summary>
    private static void DrawCorners(ImDrawListPtr draw, Vector2[] corners, Func<Vector2, Vector2> onScreen, uint color, float width)
    {
        for (int i = 0; i < corners.Length; i++)
        {
            draw.AddLine(onScreen(corners[i]), onScreen(corners[(i + 1) % corners.Length]), color, width);
        }
    }
}
