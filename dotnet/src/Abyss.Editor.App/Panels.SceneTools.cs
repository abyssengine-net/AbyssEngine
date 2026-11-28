using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The Scene panel's tools: the camera flown, the orientation gizmo, the handles that move, turn,
/// size and shape what is picked, the toolbar, gizmos and what a click picks.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The keys that move a flying camera, and where.</summary>
    /// <remarks>
    /// Read by where they are on the keyboard, as the engine reads every key, so they are the same
    /// four and two whatever layout is typing.
    /// </remarks>
    private static readonly (ImGuiKey Key, FlyAxis Axis)[] FlyKeys =
    [
        (ImGuiKey.W, FlyAxis.Forward),
        (ImGuiKey.S, FlyAxis.Backward),
        (ImGuiKey.A, FlyAxis.Left),
        (ImGuiKey.D, FlyAxis.Right),
        (ImGuiKey.E, FlyAxis.Up),
        (ImGuiKey.Q, FlyAxis.Down),
    ];

    /// <summary>The arrow keys and which way each moves the Scene panel's camera while the panel has the keyboard.</summary>
    private static readonly (ImGuiKey Key, FlyAxis Axis)[] ArrowKeys =
    [
        (ImGuiKey.UpArrow, FlyAxis.Forward),
        (ImGuiKey.DownArrow, FlyAxis.Backward),
        (ImGuiKey.LeftArrow, FlyAxis.Left),
        (ImGuiKey.RightArrow, FlyAxis.Right),
    ];

    /// <summary>A move of the Scene panel's camera the mouse makes by dragging, other than flying.</summary>
    private enum ViewMove
    {
        /// <summary>None.</summary>
        None,

        /// <summary>Alt and the left button: round the pivot.</summary>
        Orbit,

        /// <summary>The middle button: the pivot across the view.</summary>
        Pan,

        /// <summary>Alt and the right button: in toward the pivot and out.</summary>
        Zoom,
    }

    /// <summary>How long the speed is said in full after the wheel changes it: half a second.</summary>
    private const double SpeedHeld = 0.5;

    /// <summary>How long it then takes to fade: a second.</summary>
    private const double SpeedFade = 1.0;

    /// <summary>
    /// Flying the camera in the Scene panel's view: the right button held down in it turns the camera
    /// with the mouse, and W, A, S, D, Q and E move it, faster with Shift; the wheel changes how fast.
    /// See <see cref="FlyCamera"/>.
    /// </summary>
    /// <param name="size">The view's size, from the cursor, which is its corner.</param>
    /// <remarks>
    /// <para>
    /// <b>An invisible button the size of the view</b>, pressed with the right button, is what holds
    /// the camera; pressed with the left, it clicks, which picks; see <see cref="Click"/>. With Alt,
    /// the left button orbits the camera round its pivot and the right zooms it; the middle button
    /// pans it; the wheel zooms it when it is not flying, toward the pointer with Alt; and the arrow
    /// keys move it while the panel has the keyboard. See <see cref="FlyCamera"/>. While it
    /// is held nothing else in the interface is hovered or typed into, and the pointer can leave the
    /// panel, and the window, without letting go. It holds the wheel too, so a panel the pointer
    /// strays over is not scrolled by it.
    /// </para>
    /// <para>
    /// <b>The mouse turns the camera by the engine's raw motion</b>, which goes on when the pointer
    /// has stopped at the edge of the screen; the pointer stays where it stopped.
    /// </para>
    /// <para>
    /// Escape lets go of the camera with the button still down.
    /// </para>
    /// </remarks>
    private void Fly(Vector2 size)
    {
        FlyCamera camera = _editor.Scene.Camera;
        SceneHandles handles = _editor.Scene.Handles;
        Vector2 min = ImGui.GetCursorScreenPos();
        ImGuiIOPtr io = ImGui.GetIO();
        Vector2 at = io.MousePos - min;

        // A window of its own over the view, so before the view: the cursor it puts back is where the
        // view goes next.
        DrawParticleOverlay(min, size);
        ImGui.InvisibleButton("##view", size, ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonMiddle);
        _viewDrawn = true;
        _viewSize = size;
        ViewPlace = (min, min + size);

        // A material file from the Project panel let go of over the view: what is drawn under the
        // pointer is drawn with it.
        if (DraggedMaterial is { } dropping && ImGui.BeginDragDropTarget())
        {
            unsafe
            {
                if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
                {
                    _editor.AssignInScene(at, size, dropping);
                }
            }

            ImGui.EndDragDropTarget();
        }

        // An image let go of over the view: a sprite drawing it, where it was let go of.
        if (DraggedImageOrLocalized is { } image && ImGui.BeginDragDropTarget())
        {
            unsafe
            {
                if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
                {
                    _editor.DrawInScene(at, size, image);
                }
            }

            ImGui.EndDragDropTarget();
        }

        // A slice let go of over the view: a sprite drawing it, named after it.
        if (DraggedSlice is var (sliced, slice) && ImGui.BeginDragDropTarget())
        {
            unsafe
            {
                if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
                {
                    _editor.DrawInScene(at, size, sliced, slice);
                }
            }

            ImGui.EndDragDropTarget();
        }

        // Images or slices together, let go of over the view: a sprite playing them, where they were
        // let go of.
        if (DraggedFrames is { } frames && ImGui.BeginDragDropTarget())
        {
            unsafe
            {
                if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
                {
                    _editor.AnimateInScene(at, size, frames);
                }
            }

            ImGui.EndDragDropTarget();
        }

        // A prefab or a model let go of over the view: an instance of it on what is drawn under the
        // pointer, or the ground where nothing is; on the plane in the 2D view.
        if (DraggedPrefab is { } prefab && ImGui.BeginDragDropTarget())
        {
            if (WhyNotInstanced(prefab) is { } why)
            {
                _assetRefusing = why;
            }
            else
            {
                unsafe
                {
                    if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
                    {
                        _editor.InstanceInScene(at, size, prefab);
                    }
                }
            }

            ImGui.EndDragDropTarget();
        }

        // Where the handle is, and the part of it under the pointer, before a press: a press takes
        // the part under the pointer as the button goes down.
        HandleFrame? frame = PlaceHandle();
        SceneShapeHandles shapes = _editor.Scene.Shapes;

        // The orientation gizmo in the corner takes what the pointer does over it from the scene.
        SceneOrientation orientation = _editor.Scene.Orientation;
        Vector2 gizmoCorner = SceneOrientation.Corner(size);
        bool onGizmo = !camera.TwoD && SceneOrientation.Covers(at, size) && !camera.Flying && _viewMove == ViewMove.None
            && !handles.Dragging && !shapes.Dragging && _viewBox is null && _viewPress is null;
        OrientationPart gizmoPart = onGizmo
            ? SceneOrientation.At(orientation.Lay(camera), at - gizmoCorner, camera.RotationLocked)
            : OrientationPart.None;
        orientation.Hover = _gizmoPress is { } holding ? holding.Part
            : ImGui.IsItemHovered() ? gizmoPart
            : OrientationPart.None;

        SceneEditing editing = _editor.Scene.Editing;
        bool pointing = ImGui.IsItemHovered() && !camera.Flying && _viewMove == ViewMove.None && !handles.Dragging && !shapes.Dragging
            && !editing.Dragging && _viewBox is null && !onGizmo;

        // The cell of a picked Tilemap under the pointer, for a tool that paints it.
        PointTiles(at, size, pointing);

        // F, or a row double-clicked, now that where what is picked is has been read.
        if (_frameAsked)
        {
            _frameAsked = false;
            camera.Frame(_placements);
        }

        // A prefab or a model just opened on its own, its top entity picked: framed once the engine
        // has said where it is.
        if (_editor.FrameWanted && _placements.Count > 0)
        {
            _editor.FrameWanted = false;
            camera.Frame(_placements);
        }

        if (frame is { } pointed && pointing)
        {
            handles.Point(pointed, camera, size, at, io.KeyShift);
        }
        else if (!handles.Dragging)
        {
            handles.PointNowhere();
        }

        // A dot on a picked light's or camera's shape, where no part of the handle is under the pointer,
        // or only the inside of the Rect tool's rectangle.
        if (pointing && handles.Hover is HandlePart.None or HandlePart.RectInside)
        {
            shapes.Point(Shaped(), camera, size, at);
        }
        else if (!shapes.Dragging)
        {
            shapes.PointNowhere();
        }

        // A dot of the component edited in the Scene view, or a place on one of its lines; with Ctrl,
        // a dot to delete.
        if (pointing && editing.Editing is not null)
        {
            editing.Point(_edits, camera, size, at, io.KeyCtrl, io.KeyShift);
        }
        else if (!editing.Dragging)
        {
            editing.PointNowhere();
        }

        // A bone, where neither the handle nor a dot on a shape is, nor an icon drawn over it.
        _boneHover = _bones.Count > 0 && pointing && handles.Hover == HandlePart.None && shapes.Hover is null
            && SceneGizmos.Under(_markers, camera, size, at, IconSize).Count == 0
                ? SceneBones.Under(_bones, camera, size, at)
                : 0;

        if (ImGui.IsItemActivated())
        {
            if (onGizmo)
            {
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                {
                    if (!camera.RotationLocked)
                    {
                        ImGui.OpenPopup(OrientationMenu);
                    }
                }
                else
                {
                    _gizmoPress = (
                        gizmoPart,
                        io.KeyShift || ImGui.IsMouseClicked(ImGuiMouseButton.Middle),
                        ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left));
                }
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Middle))
            {
                _viewMove = ViewMove.Pan;
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && io.KeyAlt)
            {
                _viewMove = ViewMove.Zoom;
                camera.BeginZoom();
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && (camera.RotationLocked || camera.TwoD))
            {
                // The view's turning locked, or in 2D, the right button pans it rather than turning it.
                _viewMove = ViewMove.Pan;
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && camera.Orthographic)
            {
                // Orthographic, the right button orbits: flying through a view without depth goes nowhere.
                _viewMove = ViewMove.Orbit;
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            {
                camera.Begin();
            }
            else if (io.KeyAlt)
            {
                _viewMove = camera.RotationLocked || camera.TwoD ? ViewMove.Pan : ViewMove.Orbit;
            }
            else if (PressTiles())
            {
                // A tool painting a Tilemap: a stroke begun, which nothing else takes.
            }
            else if (editing.Hover is { } spot && Overlay is { } edited)
            {
                // A dot taken, one added on a line, or one deleted with Ctrl: the two last a change at once.
                // A dot only taken has made nothing yet, which a frame that moves it nowhere is the same as.
                if (editing.Press(spot, edited, _edits, at, camera, size, io.KeyShift, io.KeyAlt) is { } pressed)
                {
                    _editor.Do(pressed);
                    _editedLast = pressed;
                }
                else
                {
                    _editedLast = editing.Before;
                }
            }
            else if (frame is { } taken && handles.Hover != HandlePart.None
                && !(handles.Hover == HandlePart.RectInside && (io.KeyShift || io.KeyCtrl || shapes.Hover is not null))
                && handles.Begin(handles.Hover, at, taken, _placements, camera, size, io.KeyShift))
            {
                // The inside of the Rect tool's rectangle with Shift or Ctrl is a click, which adds
                // to what is picked or takes away from it, as anywhere else.
                _handled = null;
                _rectHandled = null;
                _rectPressed = at;
            }
            else if (shapes.Hover is { } dot && Overlay is { } overlay
                && Shaped().FirstOrDefault(marker => marker.Entity == dot.Entity && SceneShapeHandles.IsOn(marker.Kind, dot.Kind)) is { Entity: not 0 } marker
                && shapes.Begin(dot, at, marker, overlay, camera, size))
            {
                _shapedLast = shapes.Before;
            }
            else
            {
                _viewPress = (at, io.KeyShift, io.KeyCtrl);
                _viewDragged = false;
                _viewBefore = [.. _editor.Hierarchy.PickedIds];
            }
        }

        if (!ImGui.IsItemActive() || ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            camera.End();
            _viewMove = ViewMove.None;

            // A part of the gizmo let go of where it was pressed is clicked; a double-click on the
            // cube frames what is picked. Escape lets go of it unclicked.
            if (_gizmoPress is { } pressed)
            {
                _gizmoPress = null;
                bool clicked = !ImGui.IsItemActive() && pressed.Part != OrientationPart.None && pressed.Part == gizmoPart;
                if (clicked && pressed.Twice && pressed.Part == OrientationPart.Cube)
                {
                    _frameAsked = !camera.RotationLocked;
                }
                else if (clicked)
                {
                    SceneOrientation.Click(camera, pressed.Part, pressed.Flat);
                }
            }
        }

        DrawOrientationMenu(camera);

        // By how far the pointer moved, in the view's own pixels.
        switch (_viewMove)
        {
            case ViewMove.Orbit:
                camera.Orbit(io.MouseDelta.X, io.MouseDelta.Y);
                break;
            case ViewMove.Pan:
                camera.Pan(io.MouseDelta.X, io.MouseDelta.Y, size, io.KeyShift);
                break;
            case ViewMove.Zoom:
                camera.ZoomBy(io.MouseDelta.X, io.MouseDelta.Y, io.KeyShift);
                break;
        }

        if (!camera.Flying && ImGui.IsItemHovered() && io.MouseWheel != 0f)
        {
            ImGui.SetItemKeyOwner(ImGuiKey.MouseWheelY);

            // Toward the pointer with Alt, or in 2D without it; toward the pivot otherwise.
            if (io.KeyAlt != camera.TwoD)
            {
                camera.Zoom(io.MouseWheel, at, size);
            }
            else
            {
                camera.Zoom(io.MouseWheel);
            }
        }

        // The arrow keys move the camera while the panel has the keyboard and nothing is typed into;
        // orthographic, up and down move it up and down, as forward and back go nowhere to be seen.
        if (ImGui.IsWindowFocused() && !io.WantTextInput && !camera.Flying)
        {
            foreach ((ImGuiKey key, FlyAxis arrow) in ArrowKeys)
            {
                FlyAxis axis = !camera.Orthographic ? arrow
                    : arrow == FlyAxis.Forward ? FlyAxis.Up
                    : arrow == FlyAxis.Backward ? FlyAxis.Down
                    : arrow;

                if (ImGui.IsKeyPressed(key, false))
                {
                    camera.Arrow(axis, true);
                }
                else if (ImGui.IsKeyReleased(key))
                {
                    camera.Arrow(axis, false);
                }
            }
        }
        else
        {
            camera.LetGoOfArrows();
        }

        // Escape with no dot held stops editing in the Scene view; with one held, it puts the dot back.
        if (editing.Editing is not null && !editing.Dragging && ImGui.IsWindowFocused() && ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            editing.Stop();
        }

        DragHandle(size, at);
        DragShape(size, at);
        DragEdited(size, at);
        DragTiles(at, size);
        Click(size, min);

        if (camera.Flying)
        {
            ImGui.SetItemKeyOwner(ImGuiKey.MouseWheelY);

            foreach ((ImGuiKey key, FlyAxis axis) in FlyKeys)
            {
                if (ImGui.IsKeyPressed(key, false))
                {
                    camera.Key(axis, true);
                }
                else if (ImGui.IsKeyReleased(key))
                {
                    camera.Key(axis, false);
                }
            }

            camera.Turn(_motion.X, _motion.Y);

            if (camera.Scroll(io.MouseWheel))
            {
                _speedChanged = ImGui.GetTime();
            }
        }

        camera.Fly(io.DeltaTime, io.KeyShift);
        camera.Animate(io.DeltaTime);
        orientation.Animate(camera, io.DeltaTime);

        // Where the camera now is, which is where this frame draws the scene from; and only inside
        // the view, as the scene is, so a line or a handle going off its top is cut at its edge
        // rather than drawn over the row of tools above it.
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, min + size, true);
        DrawOverlay(min, size);
        DrawDots(min, size);
        DrawEdits(min, size);
        DrawTilePreview(min, size);
        DrawHandle(min, size);
        if (pointing || handles.Dragging)
        {
            RectCursor(size);
        }

        DrawBox(min);
        SaySpeed(min, size);
        DrawOrientation(min + gizmoCorner, orientation.Lay(camera));
        draw.PopClipRect();

        if (orientation.Hover == OrientationPart.Lock && _gizmoPress is null && ImGui.IsItemHovered())
        {
            Tooltips.Show(camera.RotationLocked
                ? "Unlock the view's turning"
                : "Lock the view's turning: the right button and Alt pan it");
        }
    }

    /// <summary>How big the Scene panel's view was when it was last drawn.</summary>
    private Vector2 _viewSize;

    /// <summary>Where the Scene panel's view was last drawn, for the tests.</summary>
    internal (Vector2 Min, Vector2 Max) ViewPlace { get; private set; }

    /// <summary>
    /// What the Scene panel's view shows nearest its middle: what is drawn over the rest under its
    /// middle; or, where nothing is, of what is seen across the middle four fifths of the view, the
    /// one whose middle is seen nearest the view's, where its surface is under that - so something
    /// small that flying has left beside the middle is found, however small. What its camera
    /// focuses on going orthographic; nothing where nothing is seen, or no world is asked.
    /// </summary>
    private Vector3? AheadInView()
    {
        if (Overlay is not { } overlay || _viewSize.X <= 0f || _viewSize.Y <= 0f)
        {
            return null;
        }

        FlyCamera camera = _editor.Scene.Camera;
        Vector2 middle = _viewSize / 2f;
        Vector3? Under(Vector2 at)
        {
            (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, _viewSize);
            return overlay.Nearest(origin, direction) is { } distance ? origin + (direction * distance) : null;
        }

        if (Under(middle) is { } ahead)
        {
            return ahead;
        }

        Vector2 reach = _viewSize * 0.4f;
        IReadOnlyList<ulong> seen = overlay.Seen(SceneLens.Of(camera, _viewSize), middle - reach, middle + reach);
        Vector3? nearest = null;
        float best = float.MaxValue;
        foreach (HandlePlacement placement in seen.Count == 0 ? [] : overlay.Placements(seen))
        {
            Vector3 center = (placement.Low + placement.High) / 2f;
            if (!placement.Bounded || SceneLens.ToScreen(camera, center, _viewSize) is not { } at)
            {
                continue;
            }

            float apart = Vector2.DistanceSquared(at, middle);
            if (apart < best)
            {
                best = apart;
                nearest = Under(at) ?? center;
            }
        }

        return nearest;
    }

    /// <summary>The name the orientation gizmo's menu opens under.</summary>
    private const string OrientationMenu = "##orientation";

    /// <summary>Where each item of the orientation gizmo's menu was drawn last, by its name.</summary>
    internal Dictionary<string, (Vector2 Min, Vector2 Max)> OrientationItems { get; } = [];

    /// <summary>
    /// The orientation gizmo's menu, a right-click on it opens: Free, the six sides, then
    /// Perspective, the view looked from and the projection ticked. See <see cref="SceneOrientation.Menu"/>.
    /// </summary>
    private void DrawOrientationMenu(FlyCamera camera)
    {
        if (!ImGui.BeginPopup(OrientationMenu))
        {
            return;
        }

        IReadOnlyList<(string Name, bool Ticked)> items = SceneOrientation.Menu(camera);
        for (int i = 0; i < items.Count; i++)
        {
            if (i == items.Count - 1)
            {
                ImGui.Separator();
            }

            if (Buttons.MenuItem(items[i].Name, string.Empty, items[i].Ticked))
            {
                SceneOrientation.Choose(camera, items[i].Name);
            }

            Placed(OrientationItems, items[i].Name);
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// The orientation gizmo, from its corner on the screen: the cones behind the cube, the cube,
    /// the cones in front, the letters beside the colored ones, the lock, and the word under it
    /// with the three lines beside it fanned in perspective and parallel orthographic. The part
    /// under the pointer drawn lighter. See <see cref="SceneOrientation"/>.
    /// </summary>
    private void DrawOrientation(Vector2 corner, OrientationLayout layout)
    {
        if (layout.Shown < 0.02f)
        {
            return;
        }

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        OrientationPart hover = _editor.Scene.Orientation.Hover;
        Vector4 text = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];

        uint Color(Vector4 color, float shown, bool lit) =>
            ImGui.ColorConvertFloat4ToU32(new Vector4(
                Math.Min(1f, color.X * (lit ? 1.18f : 1f)),
                Math.Min(1f, color.Y * (lit ? 1.18f : 1f)),
                Math.Min(1f, color.Z * (lit ? 1.18f : 1f)),
                color.W * shown));

        void Fill(Vector2[] shape, uint color)
        {
            if (shape.Length < 3)
            {
                return;
            }

            Vector2[] points = Clockwise([.. shape.Select(point => corner + point)]);
            draw.AddConvexPolyFilled(ref points[0], points.Length, color);
        }

        void Cone(OrientationCone cone)
        {
            if (cone.Shown < 0.02f)
            {
                return;
            }

            bool lit = hover == cone.Part;
            Fill(cone.Outline, Color(cone.Color, cone.Shown, lit));
            Fill(cone.Base, Color(cone.Color * new Vector4(0.8f, 0.8f, 0.8f, 1f), cone.Shown, lit));
        }

        foreach (OrientationCone cone in layout.Behind)
        {
            Cone(cone);
        }

        foreach (OrientationFace face in layout.Cube)
        {
            Fill(face.Corners, Color(SceneOrientation.Neutral * new Vector4(face.Light, face.Light, face.Light, 1f), layout.Shown, hover == OrientationPart.Cube));
        }

        foreach (OrientationCone cone in layout.InFront)
        {
            Cone(cone);
        }

        ImFontPtr font = ImGui.GetFont();
        float small = ImGui.GetFontSize() * 0.85f;
        foreach (OrientationLetter letter in layout.Letters)
        {
            if (letter.Shown < 0.02f)
            {
                continue;
            }

            Vector2 extent = font.CalcTextSizeA(small, float.MaxValue, 0f, letter.Letter);
            draw.AddText(font, small, corner + letter.At - (extent / 2f), Color(text, letter.Shown, false), letter.Letter);
        }

        // The lock, in the top right corner, shut while the view's turning is locked.
        string padlock = _editor.Scene.Camera.RotationLocked ? Icons.LockSimple : Icons.LockSimpleOpen;
        Vector2 lockSize = ImGui.CalcTextSize(padlock);
        Vector2 lockAt = corner + new Vector2(SceneOrientation.Size - 16f, 17f) - (lockSize / 2f);
        draw.AddText(lockAt, Color(SceneOrientation.Neutral, 1f, hover == OrientationPart.Lock), padlock);

        // The word under it, after three lines that fan out as far as the view is in perspective.
        Vector2 nameSize = ImGui.CalcTextSize(layout.Name);
        float across = 14f + nameSize.X;
        var start = new Vector2(corner.X + ((SceneOrientation.Size - across) / 2f), corner.Y + SceneOrientation.Size - 8f + ((16f - nameSize.Y) / 2f));
        uint word = Color(text, layout.Shown, hover == OrientationPart.Label);
        float middle = start.Y + (nameSize.Y / 2f);
        for (int line = -1; line <= 1; line++)
        {
            float far = middle + (line * 3.5f) - (line * 2f * layout.Fan);
            draw.AddLine(new Vector2(start.X, far), new Vector2(start.X + 9f, middle + (line * 3.5f)), word, 1.3f);
        }

        draw.AddText(start + new Vector2(14f, 0f), word, layout.Name);
    }

    /// <summary>A shape's points in the order the library fills one smoothly in: clockwise on the screen.</summary>
    private static Vector2[] Clockwise(Vector2[] points)
    {
        float area = 0f;
        for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
        {
            area += (points[j].X * points[i].Y) - (points[i].X * points[j].Y);
        }

        if (area < 0f)
        {
            Array.Reverse(points);
        }

        return points;
    }

    /// <summary>
    /// Asks the engine where what is picked is, for the handle, and says where the handle goes: null
    /// with nothing picked a handle can move.
    /// </summary>
    private HandleFrame? PlaceHandle()
    {
        IReadOnlyList<ulong> picked = _editor.Hierarchy.PickedIds;
        _placements = Overlay is { } overlay && picked.Count > 0 ? _editor.AsDrawn(overlay.Placements(picked)) : [];

        // A component edited in the Scene view has its handles on what is picked, and no tool has any:
        // until something else is picked, no plugin edits it any more, or none of what is picked has it.
        SceneEditing editing = _editor.Scene.Editing;
        _editables = Overlay?.EditableInScene() ?? [];
        _edits = [];
        if (editing.Keep(picked) && editing.Editing is { } edited && Overlay is { } world
            && _editables.Any(editable => editable.Component == edited.Component))
        {
            editing.Space = _editor.Scene.Handles.Space;
            _edits = editing.Shapes(world, _placements);
        }

        if (editing.Editing is not null && _edits.Count == 0)
        {
            editing.Stop();
        }

        // Nor while a tool paints a Tilemap.
        return editing.Editing is null && !_editor.TilePainting.Active && _editor.WhyNotTransformed is null ? _editor.Scene.Handles.Frame(_placements, _editor.Hierarchy.SelectedId) : null;
    }

    /// <summary>
    /// The handle held: what it moves taken to where the pointer has taken it, written at once and
    /// remembered as one change from the press to the release; Escape puts it all back, and leaves
    /// nothing to undo.
    /// </summary>
    /// <remarks>
    /// Before the overlay is drawn, so the outline of what moves is drawn where the scene will be. See
    /// <see cref="EditorViewModel.Handled"/>.
    /// </remarks>
    private void DragHandle(Vector2 size, Vector2 at)
    {
        SceneHandles handles = _editor.Scene.Handles;
        if (!handles.Dragging)
        {
            return;
        }

        if (Overlay is not { } overlay)
        {
            handles.End();
            return;
        }

        if (handles.Tool == SceneTool.Rect)
        {
            DragRect(overlay, size, at);
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            if (_handled is not null)
            {
                _editor.Handled(overlay, handles.Tool, handles.Before, handles.Before);
            }

            handles.End();
            _handled = null;
            return;
        }

        if (!ImGui.IsItemActive())
        {
            handles.End();
            _handled = null;
            return;
        }

        IReadOnlyList<Placed> placed = handles.DragTo(at, _editor.Scene.Camera, size, _editor.Scene.SnapsTo(ImGui.GetIO().KeyCtrl));
        if (placed.Count == 0 || (_handled ?? handles.Before).SequenceEqual(placed))
        {
            return;
        }

        if (_editor.Handled(overlay, handles.Tool, handles.Before, placed))
        {
            _handled = placed;
        }
        else
        {
            // What it was moving has gone, a game's system taking it away while it was held.
            handles.End();
            _handled = null;
        }
    }

    /// <summary>
    /// The Rect tool held, as <see cref="DragHandle"/> has the others: what it moves taken to where the
    /// pointer has taken it, with the sprites' sizes and pivots, written at once and remembered as one
    /// change from the press to the release; Escape puts it all back. Its inside let go of before the
    /// pointer moved is a click, which picks what is under it. See <see cref="SceneRect"/>.
    /// </summary>
    private void DragRect(ISceneOverlay overlay, Vector2 size, Vector2 at)
    {
        SceneHandles handles = _editor.Scene.Handles;
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            if (_rectHandled is not null)
            {
                _editor.Rected(overlay, handles.RectBefore, handles.RectBefore, handles.RectDone);
            }

            handles.Cancel();
            _rectHandled = null;
            return;
        }

        if (!ImGui.IsItemActive())
        {
            if (handles.Held == HandlePart.RectInside && !handles.RectMoving)
            {
                PickAt(_rectPressed, size, shift: false, ctrl: false);
            }

            handles.End();
            _rectHandled = null;
            return;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        RectState done = handles.DragRectTo(at, _editor.Scene.Camera, size, io.KeyShift, io.KeyAlt, ImGui.IsKeyDown(ImGuiKey.Space), _editor.Scene.SnapsTo(io.KeyCtrl));
        if (done.Placed.Count == 0 || (_rectHandled ?? handles.RectBefore).Same(done))
        {
            return;
        }

        if (_editor.Rected(overlay, handles.RectBefore, done, handles.RectDone))
        {
            _rectHandled = done;
        }
        else
        {
            // What it was moving has gone, a game's system taking it away while it was held.
            handles.End();
            _rectHandled = null;
        }
    }

    /// <summary>
    /// The cursor over the Rect tool's rectangle: a corner or a side resizes the way it makes it
    /// bigger on the screen, the inside moves, and the pivot is taken in hand.
    /// </summary>
    private void RectCursor(Vector2 size)
    {
        SceneHandles handles = _editor.Scene.Handles;
        HandlePart part = handles.Held != HandlePart.None ? handles.Held : handles.Hover;
        if (handles.Tool != SceneTool.Rect || part == HandlePart.None || (part == HandlePart.RectInside && _editor.Scene.Shapes.Hover is not null))
        {
            return;
        }

        if (handles.Resizes(_editor.Scene.Camera, size) is { } way)
        {
            // Folded to half a turn, down being down: across, then down to the right, up and down, down to the left.
            float angle = ((MathF.Atan2(way.Y, way.X) * 180f / MathF.PI % 180f) + 180f) % 180f;
            ImGui.SetMouseCursor(angle < 22.5f || angle >= 157.5f ? ImGuiMouseCursor.ResizeEW
                : angle < 67.5f ? ImGuiMouseCursor.ResizeNWSE
                : angle < 112.5f ? ImGuiMouseCursor.ResizeNS
                : ImGuiMouseCursor.ResizeNESW);
        }
        else if (part is HandlePart.RectInside or HandlePart.RectPivot)
        {
            ImGui.SetMouseCursor(part == HandlePart.RectPivot ? ImGuiMouseCursor.Hand : ImGuiMouseCursor.ResizeAll);
        }
    }

    /// <summary>The lights and cameras picked, as the view was last drawn: those whose shapes have dots.</summary>
    private List<SceneMarker> Shaped()
    {
        IReadOnlyList<ulong> picked = _editor.Hierarchy.PickedIds;
        return [.. _markers.Where(marker => picked.Contains(marker.Entity))];
    }

    /// <summary>
    /// A dot on a light's or camera's shape held: its light or camera changed as the dot is dragged,
    /// posted and remembered as one change from the press to the release, as the inspector's are;
    /// Escape puts it back and leaves nothing to undo. See <see cref="SceneShapeHandles"/>.
    /// </summary>
    private void DragShape(Vector2 size, Vector2 at)
    {
        SceneShapeHandles shapes = _editor.Scene.Shapes;
        if (!shapes.Dragging)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            if (shapes.Before is { } undo && !SameChange(_shapedLast, undo))
            {
                _editor.Do(undo);
            }

            shapes.End();
            _shapedLast = null;
            return;
        }

        if (!ImGui.IsItemActive())
        {
            shapes.End();
            _shapedLast = null;
            return;
        }

        if (shapes.DragTo(at, _editor.Scene.Camera, size) is { } change && !SameChange(_shapedLast, change))
        {
            _editor.Do(change);
            _shapedLast = change;
        }
    }

    /// <summary>Whether two changes write the same, so a frame that moves nothing writes nothing.</summary>
    private static bool SameChange(Change? last, Change now) => (last, now) switch
    {
        (FieldsChange before, FieldsChange after) => before.After.SequenceEqual(after.After),
        (ChoiceChange before, ChoiceChange after) => before.After == after.After,
        (SceneEditChange before, SceneEditChange after) => before.After.AsSpan().SequenceEqual(after.After),
        _ => Equals(last, now),
    };

    /// <summary>
    /// A dot of a component edited in the Scene view held: the component changed as its plugin says as
    /// the dot is dragged, posted and remembered as one change from the press to the release; Escape
    /// puts it back, a dot added by the press among it, and leaves nothing to undo. See
    /// <see cref="SceneEditing"/>.
    /// </summary>
    private void DragEdited(Vector2 size, Vector2 at)
    {
        SceneEditing editing = _editor.Scene.Editing;
        if (!editing.Dragging)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            if (editing.Before is { } undo && _editedLast is { } last && !SameChange(last, undo))
            {
                _editor.Do(undo);
            }

            editing.End();
            _editedLast = null;
            return;
        }

        if (!ImGui.IsItemActive())
        {
            editing.End();
            _editedLast = null;
            return;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        if (Overlay is { } overlay && editing.DragTo(overlay, at, _editor.Scene.Camera, size, io.KeyShift, io.KeyAlt, _editor.Scene.SnapsTo(io.KeyCtrl)) is { } change
            && !SameChange(_editedLast, change))
        {
            _editor.Do(change);
            _editedLast = change;
        }
    }

    /// <summary>
    /// The dots of the component edited in the Scene view on what is picked: a light's squares, in the
    /// color its plugin says, lit under the pointer and yellow held; red with Ctrl held where one can be
    /// deleted; and a faint one where a press on a line would add one. See <see cref="SceneEditing"/>.
    /// </summary>
    private void DrawEdits(Vector2 min, Vector2 size)
    {
        SceneEditing editing = _editor.Scene.Editing;
        FlyCamera camera = _editor.Scene.Camera;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        bool deleting = ImGui.GetIO().KeyCtrl && !editing.Dragging;
        int drawn = 0;

        foreach (SceneEditShape shape in _edits)
        {
            SceneEditHandles handles = shape.Handles;
            for (int dot = 0; dot < handles.Dots.Count; dot++)
            {
                bool over = editing.Hover is { Line: false } hover && hover.Entity == shape.Entity && hover.Index == dot;
                Vector4 color = editing.Held is { } held && held.Entity == shape.Entity && held.Index == dot ? SceneHandles.SelectedColor
                    : deleting && handles.Deletable ? (over ? SceneEditing.DeleteColor : SceneEditing.DeleteColor with { W = 0.55f })
                    : over ? Vector4.Clamp(handles.Color * new Vector4(1f, 1f, 1f, 1.33f), Vector4.Zero, Vector4.One)
                    : handles.Color;

                if (EditDot(draw, min, shape.World.Point(new Vector3(handles.Dots[dot], 0f)), camera, size, color))
                {
                    drawn++;
                }
            }

            // And each point that slides along its line, drawn as a dot is; and each point picked one at
            // a time but the one picked, which has its handle - every one, red, with Ctrl held.
            for (int point = 0; point < handles.Points.Count; point++)
            {
                bool slides = point < handles.Ways.Count && handles.Ways[point] != Vector3.Zero;
                bool picks = handles.PickOne && (deleting || editing.Chosen != (shape.Entity, point));
                if (!slides && !picks)
                {
                    continue;
                }

                bool over = editing.Hover is { } hover && (hover.Slides || hover.Picks) && hover.Entity == shape.Entity && hover.Index == point;
                Vector4 color = editing.Held is { Slides: true } held && held.Entity == shape.Entity && held.Index == point ? SceneHandles.SelectedColor
                    : picks && deleting && handles.Deletable ? (over ? SceneEditing.DeleteColor : SceneEditing.DeleteColor with { W = 0.55f })
                    : over ? Vector4.Clamp(handles.Color * new Vector4(1f, 1f, 1f, 1.33f), Vector4.Zero, Vector4.One)
                    : handles.Color;

                if (EditDot(draw, min, shape.World.Point(handles.Points[point]), camera, size, color))
                {
                    drawn++;
                }
            }
        }

        if (editing.Hover is { Line: true } ghost && _edits.FirstOrDefault(shape => shape.Entity == ghost.Entity) is { } on)
        {
            Vector4 faint = on.Handles.Color with { W = on.Handles.Color.W * SceneEditing.GhostAlpha };
            EditDot(draw, min, on.World.Point(ghost.Span ? ghost.Place : new Vector3(ghost.At, 0f)), camera, size, faint);
        }

        EditDotsDrawn = drawn;

        // Each point's handle, the Move tool's, over the dots.
        IReadOnlyList<HandleStroke> moving = editing.PointStrokes(_edits, camera, size, ImGui.GetIO().KeyShift);
        DrawStrokes(draw, min, moving);
        EditPointStrokes = moving.Count;
    }

    /// <summary>One dot of an edited component, at <paramref name="at"/> in the world: false where it is behind the camera.</summary>
    private static bool EditDot(ImDrawListPtr draw, Vector2 min, Vector3 at, FlyCamera camera, Vector2 size, Vector4 color)
    {
        if (SceneEditing.Square(at, camera, size) is not { } square)
        {
            return false;
        }

        Vector2[] points = [.. square.Select(point => min + point)];
        draw.AddConvexPolyFilled(ref points[0], points.Length, ImGui.ColorConvertFloat4ToU32(color));
        return true;
    }

    /// <summary>How many dots of a component edited in the Scene view the Scene panel drew at the last frame.</summary>
    internal int EditDotsDrawn { get; private set; }

    /// <summary>How many strokes the handles of a component's points edited in the Scene view were drawn with at the last frame.</summary>
    internal int EditPointStrokes { get; private set; }

    /// <summary>
    /// The dots on the shapes of what is picked of the lights and cameras: a square facing the
    /// camera, in the shape's color, lit under the pointer and yellow held. See
    /// <see cref="SceneShapeHandles"/>.
    /// </summary>
    private void DrawDots(Vector2 min, Vector2 size)
    {
        SceneShapeHandles shapes = _editor.Scene.Shapes;
        FlyCamera camera = _editor.Scene.Camera;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        int drawn = 0;

        foreach (SceneMarker marker in Shaped())
        {
            foreach (ShapeDot dot in SceneShapeHandles.Dots(shapes.Shaped(marker), camera))
            {
                if (SceneShapeHandles.Square(dot, camera, size) is not { } square)
                {
                    continue;
                }

                Vector4 color = SameDot(shapes.Held, dot) ? SceneHandles.SelectedColor
                    : SameDot(shapes.Hover, dot) ? Vector4.Clamp(dot.Color * new Vector4(1f, 1f, 1f, 1.33f), Vector4.Zero, Vector4.One)
                    : dot.Color;

                Vector2[] points = [.. square.Select(point => min + point)];
                draw.AddConvexPolyFilled(ref points[0], points.Length, ImGui.ColorConvertFloat4ToU32(color));
                drawn++;
            }
        }

        DotsDrawn = drawn;
    }

    /// <summary>Whether two dots are the same dot of the same shape, wherever it has been dragged.</summary>
    private static bool SameDot(ShapeDot? one, ShapeDot other) =>
        one is { } dot && dot.Entity == other.Entity && dot.Kind == other.Kind && dot.Index == other.Index;

    /// <summary>
    /// The handle over what is picked, as the Move, Rotate or Scale tool draws it: over the outline
    /// and the icons, drawn after them so that none of them hides it. See <see cref="SceneHandles"/>.
    /// </summary>
    private void DrawHandle(Vector2 min, Vector2 size)
    {
        // While a component is edited in the Scene view, its handles are the only ones; while a tool
        // paints a Tilemap, there are none.
        SceneHandles handles = _editor.Scene.Handles;
        if (_editor.Scene.Editing.Editing is not null || _editor.TilePainting.Active || _editor.WhyNotTransformed is not null
            || handles.Frame(_placements, _editor.Hierarchy.SelectedId) is not { } frame)
        {
            return;
        }

        IReadOnlyList<HandleStroke> strokes = handles.Draw(frame, _editor.Scene.Camera, size, ImGui.GetIO().KeyShift);
        DrawStrokes(ImGui.GetWindowDrawList(), min, strokes);
        HandleDrawn = (frame, handles.Tool, strokes, handles.Hover);
    }

    /// <summary>A handle's strokes, each where it is in the view at <paramref name="min"/>: lines, and filled shapes.</summary>
    private static void DrawStrokes(ImDrawListPtr draw, Vector2 min, IReadOnlyList<HandleStroke> strokes)
    {
        foreach (HandleStroke stroke in strokes)
        {
            uint color = ImGui.ColorConvertFloat4ToU32(stroke.Color);
            Vector2[] points = [.. stroke.Points.Select(point => min + point)];

            switch (stroke.Kind)
            {
                case StrokeKind.Line when points.Length == 2:
                    draw.AddLine(points[0], points[1], color, stroke.Width);
                    break;
                case StrokeKind.Line when points.Length > 2:
                    draw.AddPolyline(ref points[0], points.Length, color, ImDrawFlags.None, stroke.Width);
                    break;
                case StrokeKind.Fill when points.Length >= 3:
                    draw.AddConvexPolyFilled(ref points[0], points.Length, color);
                    break;
                case StrokeKind.Fan:
                    for (int i = 2; i < points.Length; i++)
                    {
                        draw.AddTriangleFilled(points[0], points[i - 1], points[i], color);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// The Scene panel's tools, a row along its top above the view: Move, Rotate and Scale, the one
    /// in use lit, a line, then where the handle is and how it is turned, Center or Pivot and Local
    /// or Global, whether the handles snap without Ctrl and the steps they snap to (see
    /// <see cref="SnapStepsMenu"/>), and at its right end whether the skins' bones are drawn, the 2D view, and how the
    /// scene is drawn (see <see cref="DrawModes"/>). W, E, R, Z and X do the same as the first five,
    /// and 2 as the 2D button. The row is where what else the view is switched by will go, rather
    /// than over the scene.
    /// </summary>
    private void DrawToolbar()
    {
        SceneHandles handles = _editor.Scene.Handles;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 min = ImGui.GetCursorScreenPos();
        float width = ImGui.GetContentRegionAvail().X;
        const float side = 6f;
        const float gap = 2f;
        const float apart = 6f;

        // The panel has no background of its own, for the view under it; the row has one, from edge
        // to edge. Dear ImGui keeps what a panel draws a pixel in from each side, for a border, but a
        // panel with no background has none, and the view showed through that pixel as a line.
        Vector2 panel = ImGui.GetWindowPos();
        ImGui.PushClipRect(panel, panel + ImGui.GetWindowSize(), false);
        draw.AddRectFilled(min, min + new Vector2(width, ToolbarHeight), ImGui.GetColorU32(ImGuiCol.WindowBg));
        draw.AddLine(min + new Vector2(0f, ToolbarHeight - 0.5f), min + new Vector2(width, ToolbarHeight - 0.5f), ImGui.GetColorU32(ImGuiCol.Border));
        ImGui.PopClipRect();

        (SceneTool Tool, string Icon, string Name)[] tools =
        [
            (SceneTool.Move, Icons.ArrowsOutCardinal, "Move"),
            (SceneTool.Rotate, Icons.ArrowsClockwise, "Rotate"),
            (SceneTool.Scale, Icons.ArrowsOutSimple, "Scale"),
            (SceneTool.Rect, Icons.FrameCorners, "Rect"),
        ];

        string[] keys = ["W", "E", "R", "T"];
        var at = new Vector2(min.X + side, min.Y + ((ToolbarHeight - ToolButton) / 2f));
        for (int i = 0; i < tools.Length; i++)
        {
            (SceneTool tool, string icon, string name) = tools[i];
            if (ToolButtonAt(at, icon, null, new Vector2(ToolButton), handles.Tool == tool && !_editor.TilePainting.Active, $"{name} ({keys[i]})", name))
            {
                ChooseTool(tool);
            }

            at.X += ToolButton + gap;
        }

        // Then, while a Tilemap is picked, the tools that paint it.
        at.X -= gap;
        DrawTileTools(ref at, draw, min, gap, apart);
        at.X += gap;

        at.X += apart - gap;
        float inset = ToolbarHeight / 2f - 9f;
        draw.AddLine(new Vector2(at.X + 0.5f, min.Y + inset), new Vector2(at.X + 0.5f, min.Y + ToolbarHeight - inset), ImGui.GetColorU32(ImGuiCol.Separator));
        at.X += 1f + apart;

        bool center = handles.Pivot == PivotMode.Center;
        bool local = handles.Space == PivotRotation.Local;
        string place = center ? $"{Icons.BoundingBox} Center" : $"{Icons.CrosshairSimple} Pivot";
        string turn = local ? $"{Icons.Cube} Local" : $"{Icons.Globe} Global";
        Vector2 placeSize = new(ImGui.CalcTextSize(place).X + 18f, ToolButton);
        Vector2 turnSize = new(ImGui.CalcTextSize(turn).X + 18f, ToolButton);

        string placeTip = center
            ? "Center: the handle at the middle of what is picked (Z)"
            : "Pivot: the handle where what was picked last is (Z)";
        if (ToolButtonAt(at, null, place, placeSize, false, placeTip, "Pivot"))
        {
            handles.TogglePivot();
        }

        at.X += placeSize.X + gap;
        string turnTip = local
            ? "Local: the handle turned as what was picked last is (X)"
            : "Global: the handle turned as the world is (X)";
        if (ToolButtonAt(at, null, turn, turnSize, false, turnTip, "Space"))
        {
            handles.ToggleSpace();
        }

        // Then whether the handles snap without Ctrl, and under the arrow beside it the steps they land on.
        at.X += turnSize.X + apart;
        SceneViewModel scene = _editor.Scene;
        string snapTip = scene.Snap
            ? "Snap: let the handles go free, snapping them with Ctrl held"
            : "Snap: land the handles on their steps without Ctrl, which then lets a drag go free";
        if (ToolButtonAt(at, Icons.Magnet, null, new Vector2(ToolButton), scene.Snap, snapTip, "Snap"))
        {
            scene.Snap = !scene.Snap;
            Layout.Changed();
        }

        float caret = MathF.Round(ToolButton * 0.6f);
        if (ToolButtonAt(at with { X = at.X + ToolButton }, Icons.CaretDown, null, new Vector2(caret, ToolButton), false, "The steps the handles land on", "SnapSteps"))
        {
            ImGui.OpenPopup("##snap-steps");
            ImGui.SetNextWindowPos(new Vector2(at.X, min.Y + ToolbarHeight));
        }

        SnapStepsMenu();

        // Then the grid, beside the snapping that lands on its steps.
        float gridAt = at.X + ToolButton + caret + apart;
        string gridTip = _editor.Scene.Grid
            ? "Grid: hide the world's grid"
            : "Grid: draw the world's grid, on the ground, or on the XY plane in 2D";
        if (ToolButtonAt(at with { X = gridAt }, Icons.GridFour, null, new Vector2(ToolButton), _editor.Scene.Grid, gridTip, "Grid"))
        {
            _editor.Scene.Grid = !_editor.Scene.Grid;
            Layout.Changed();
        }

        float leftEnd = gridAt + ToolButton;

        // At the row's other end, the sky, the lighting, the gizmos, the bones, 2D, a line, then how
        // the scene is drawn; never over the grid, however narrow the panel.
        FlyCamera camera = _editor.Scene.Camera;
        float ways = (DrawWays.Length * ToolButton) + ((DrawWays.Length - 1) * gap);
        var twoDSize = new Vector2(ImGui.CalcTextSize("2D").X + 18f, ToolButton);
        float drawFrom = MathF.Max(leftEnd + apart + ((ToolButton + gap) * 4f) + twoDSize.X + apart + 1f + apart, min.X + width - side - ways);
        float twoDFrom = drawFrom - apart - 1f - apart - twoDSize.X;
        string bonesTip = _editor.Scene.Bones
            ? "Bones: hide the skins' bones"
            : "Bones: draw every skin's bones over the scene, a click on one picking its joint";
        if (ToolButtonAt(at with { X = twoDFrom - gap - ToolButton }, Icons.Bone, null, new Vector2(ToolButton), _editor.Scene.Bones, bonesTip, "Bones"))
        {
            _editor.Scene.Bones = !_editor.Scene.Bones;
            Layout.Changed();
        }

        string gizmosTip = _editor.Scene.Gizmos
            ? "Gizmos: hide the icons, the shapes and the game's gizmo lines"
            : "Gizmos: draw the icons of lights and cameras, the shapes of what is picked, and the game's gizmo lines";
        if (ToolButtonAt(at with { X = twoDFrom - ((gap + ToolButton) * 2f) }, Icons.Shapes, null, new Vector2(ToolButton), _editor.Scene.Gizmos, gizmosTip, "Gizmos"))
        {
            _editor.Scene.Gizmos = !_editor.Scene.Gizmos;
            Layout.Changed();
        }

        string lightsTip = _editor.Scene.Lighting
            ? "Lighting: light the scene by the editor's own lights instead, its 2D art unlit"
            : "Lighting: light the scene by its own lights, as the game does";
        if (ToolButtonAt(at with { X = twoDFrom - ((gap + ToolButton) * 3f) }, Icons.Lightbulb, null, new Vector2(ToolButton), _editor.Scene.Lighting, lightsTip, "Lighting"))
        {
            _editor.Scene.Lighting = !_editor.Scene.Lighting;
            Layout.Changed();
        }

        string skyTip = _editor.Scene.Sky
            ? "Sky: show the clear color behind the scene"
            : "Sky: draw the sky the game's camera draws behind the scene, a Skybox in a perspective view";
        if (ToolButtonAt(at with { X = twoDFrom - ((gap + ToolButton) * 4f) }, Icons.CloudSun, null, new Vector2(ToolButton), _editor.Scene.Sky, skyTip, "Sky"))
        {
            _editor.Scene.Sky = !_editor.Scene.Sky;
            Layout.Changed();
        }

        string twoDTip = camera.TwoD
            ? "2D: back to the 3D view it left (2)"
            : "2D: look at the XY plane from the front, orthographic and without turning (2)";
        if (ToolButtonAt(at with { X = twoDFrom }, null, "2D", twoDSize, camera.TwoD, twoDTip, "2D"))
        {
            camera.SetTwoD(!camera.TwoD);
            Layout.Changed();
        }

        float parting = drawFrom - apart - 0.5f;
        draw.AddLine(new Vector2(parting, min.Y + inset), new Vector2(parting, min.Y + ToolbarHeight - inset), ImGui.GetColorU32(ImGuiCol.Separator));
        DrawModes(at with { X = drawFrom });

        // The row taken from the panel, so the view starts under it.
        ImGui.SetCursorScreenPos(min);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        ImGui.Dummy(new Vector2(width, ToolbarHeight));
        ImGui.PopStyleVar();
    }

    /// <summary>
    /// The steps the Scene panel's handles land on, a menu under the arrow beside its magnet: Move in
    /// meters, Rotate in degrees and Scale, each dragged or typed, and the project's
    /// <c>settings/snapping.json</c> written as each is let go of. See <see cref="SceneSnapping"/>.
    /// </summary>
    private void SnapStepsMenu()
    {
        if (!ImGui.BeginPopup("##snap-steps"))
        {
            return;
        }

        SceneSnapping snapping = _editor.Scene.Snapping;
        SnapSteps steps = snapping.Steps;
        Dim("Ctrl or the magnet lands a drag on");
        float label = ImGui.CalcTextSize("Rotate").X + 16f;

        float? Step(string name, float value, float speed, float least, float most, string format)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(name);
            ImGui.SameLine(label);
            ImGui.SetNextItemWidth(120f);
            float? given = HeldNumber($"##snap-{name}", "snap", value, speed, least, most, format, ImGuiSliderFlags.AlwaysClamp);
            Placed(ToolButtons, $"Snap{name}");
            return given;
        }

        float? move = Step("Move", steps.Move, 0.01f, SnapSteps.Least, SnapSteps.MostMove, "%g m");
        float? rotate = Step("Rotate", steps.Rotate, 0.5f, SnapSteps.LeastRotate, SnapSteps.MostRotate, "%g°");
        float? scale = Step("Scale", steps.Scale, 0.01f, SnapSteps.Least, SnapSteps.MostScale, "%g");
        var now = new SnapSteps(move ?? steps.Move, rotate ?? steps.Rotate, scale ?? steps.Scale);
        if (now != steps)
        {
            try
            {
                snapping.Set(now);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Warning, "editor", $"{SceneSnapping.PathName} could not be written, so the steps are this session's alone: {refused.Message}");
            }
        }

        if (snapping.Problem is { } problem)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 280f);
            Said(problem, WarningColor);
            ImGui.PopTextWrapPos();
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// How the Scene panel draws the scene, three buttons at the right end of its row, from
    /// <paramref name="at"/>: Wireframe, Shaded Wireframe and Shaded, the way it is drawn lit. Where the GPU draws no lines
    /// the two wireframes are grayed, and say so; what was asked for is kept with the layout all the
    /// same, for a GPU that does. Asked of the world as the row is drawn; see
    /// <see cref="SceneViewModel.Apply"/>.
    /// </summary>
    private void DrawModes(Vector2 at)
    {
        SceneViewModel view = _editor.Scene;
        if (Overlay is { } overlay)
        {
            view.Apply(overlay);
        }

        bool refused = view.LinesRefused;
        foreach ((SceneDraw way, string icon, string name, string key) in DrawWays)
        {
            bool off = refused && way != SceneDraw.Shaded;
            ImGui.BeginDisabled(off);

            string tip = off ? $"{name}: the GPU draws no lines, so the scene is drawn shaded" : name;
            if (ToolButtonAt(at, icon, null, new Vector2(ToolButton), view.Drawn == way, tip, key) && view.Draw != way)
            {
                view.Draw = way;
                Layout.Changed();
            }

            ImGui.EndDisabled();
            at.X += ToolButton + 2f;
        }
    }

    /// <summary>The ways the Scene panel draws, in its row's order: each one's icon, its name, and its button's key.</summary>
    private static readonly (SceneDraw Way, string Icon, string Name, string Key)[] DrawWays =
    [
        (SceneDraw.Wireframe, Icons.CubeTransparent, "Wireframe", "Wireframe"),
        (SceneDraw.ShadedWireframe, Icons.CircleHalf, "Shaded Wireframe", "ShadedWireframe"),
        (SceneDraw.Shaded, Icons.Cube, "Shaded", "Shaded"),
    ];

    /// <summary>One button of the Scene panel's tools, at a place on the screen; lit when it is the one in use.</summary>
    /// <param name="icon">The icon it is, drawn in its middle; or null, for one with <paramref name="label"/>.</param>
    /// <param name="label">What it says, an icon and a word.</param>
    /// <summary>A tool chosen, as W, E, R, T and the Scene row's buttons choose one: what was edited in the Scene view is no longer.</summary>
    private void ChooseTool(SceneTool tool)
    {
        _editor.Scene.Handles.Choose(tool);
        _editor.TilePainting.Choose(TileTool.None);
        if (!_editor.Scene.Editing.Dragging)
        {
            _editor.Scene.Editing.Stop();
        }
    }

    private bool ToolButtonAt(Vector2 at, string? icon, string? label, Vector2 size, bool lit, string tip, string name)
    {
        bool pressed = ToolButtonAt(at, icon, label, size, lit, name);
        Tooltips.ForItem(tip);
        return pressed;
    }

    /// <summary>A row's button whose tooltip's words are made only while the pointer rests on it: words that read the disk, drawn every frame.</summary>
    private bool ToolButtonAt(Vector2 at, string? icon, string? label, Vector2 size, bool lit, Func<string?> tip, string name)
    {
        bool pressed = ToolButtonAt(at, icon, label, size, lit, name);
        Tooltips.ForItem(tip);
        return pressed;
    }

    private bool ToolButtonAt(Vector2 at, string? icon, string? label, Vector2 size, bool lit, string name)
    {
        ImGui.SetCursorScreenPos(at);
        ImGui.PushStyleColor(ImGuiCol.Button, lit ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        bool pressed = icon is not null ? IconButton(name, icon, size) : Buttons.Text($"{label}##{name}", size);
        ImGui.PopStyleColor();

        Placed(ToolButtons, name);
        return pressed;
    }

    /// <summary>
    /// The lines a game's gizmos drew, under everything the editor draws over the scene, so the
    /// editor's own stays on top: each where it is in the world, cut where it passes behind the
    /// camera, in its own width and colors, a line whose ends differ in two halves. See
    /// <see cref="ISceneOverlay.GameGizmos"/>.
    /// </summary>
    /// <returns>How many were drawn.</returns>
    private int DrawGameGizmos(ReadOnlySpan<GizmoSegment> lines, ImDrawListPtr draw, Vector2 min, Vector2 size)
    {
        FlyCamera camera = _editor.Scene.Camera;
        int drawn = 0;

        foreach (GizmoSegment line in lines)
        {
            if (SceneLens.Segment(camera, line.From, line.To, size) is not { } seen)
            {
                continue;
            }

            uint from = ImGui.ColorConvertFloat4ToU32(line.FromColor);
            uint to = ImGui.ColorConvertFloat4ToU32(line.ToColor);
            if (from == to)
            {
                draw.AddLine(min + seen.From, min + seen.To, from, line.Width);
            }
            else
            {
                Vector2 middle = (seen.From + seen.To) / 2f;
                draw.AddLine(min + seen.From, min + middle, from, line.Width);
                draw.AddLine(min + middle, min + seen.To, to, line.Width);
            }

            drawn++;
        }

        return drawn;
    }

    /// <summary>
    /// What is drawn over the Scene panel's view: the outline of what is picked, the skins' bones
    /// while they are asked for, the shape of what is picked of its lights and cameras, and an icon
    /// where each light and camera is, the nearest the camera on top. See <see cref="Overlay"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The outline</b> is the engine's, round the shape what is picked makes on the screen, in
    /// orange, and round what is under it in a blue-gray; see <see cref="World.Outline"/>. It is
    /// drawn just outside that shape, and through whatever is in front of it.
    /// </para>
    /// <para>
    /// <b>The shapes and the icons</b> are <see cref="SceneGizmos"/>'. An icon is drawn the same size
    /// however far away what it marks is, so a light at the far side of a scene is as easy to find
    /// as one in front; with a shadow under it, so it shows on a light background too.
    /// </para>
    /// </remarks>
    /// <param name="min">The view's top-left corner, on the screen.</param>
    /// <param name="size">The view's size.</param>
    private void DrawOverlay(Vector2 min, Vector2 size)
    {
        if (Overlay is not { } overlay)
        {
            _markers = [];
            _bones = [];
            return;
        }

        FlyCamera camera = _editor.Scene.Camera;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        IReadOnlyList<ulong> picked = _editor.Hierarchy.PickedIds;
        bool gizmos = _editor.Scene.Gizmos;

        GameGizmosDrawn = gizmos ? DrawGameGizmos(overlay.GameGizmos(picked), draw, min, size) : 0;

        int outlined = 0;
        int under = 0;
        if (picked.Count > 0)
        {
            uint orange = ImGui.ColorConvertFloat4ToU32(SceneGizmos.PickedOutline);
            uint blueGray = ImGui.ColorConvertFloat4ToU32(SceneGizmos.ChildOutline);

            foreach (OutlineEdge edge in overlay.Outline(picked, SceneLens.Of(camera, size)))
            {
                // Half its width outside the edge, so all of it is outside the shape, and half its
                // width longer at each end, so two edges meeting at a corner meet there.
                Vector2 along = edge.To - edge.From;
                if (along.LengthSquared() < 1e-6f)
                {
                    continue;
                }

                along = Vector2.Normalize(along) * (OutlineWidth / 2f);
                Vector2 outward = edge.Outward * (OutlineWidth / 2f);
                draw.AddLine(
                    min + edge.From + outward - along,
                    min + edge.To + outward + along,
                    edge.Child ? blueGray : orange,
                    OutlineWidth);

                if (edge.Child)
                {
                    under++;
                }
                else
                {
                    outlined++;
                }
            }
        }

        _bones = _editor.Scene.Bones ? overlay.Bones() : [];
        BonesDrawn = DrawBones(draw, min, size, picked);

        // With the gizmos switched off, no icon or shape is drawn, nor found under the pointer, so a click
        // there picks what the scene draws.
        _markers = gizmos ? overlay.Markers() : [];

        int shapes = 0;
        var shaped = picked.ToHashSet();
        foreach (SceneMarker marker in _markers)
        {
            if (!shaped.Contains(marker.Entity))
            {
                continue;
            }

            foreach (GizmoLine line in SceneGizmos.Shape(_editor.Scene.Shapes.Shaped(marker), camera, size))
            {
                if (SceneLens.Segment(camera, line.From, line.To, size) is { } seen)
                {
                    draw.AddLine(min + seen.From, min + seen.To, ImGui.ColorConvertFloat4ToU32(line.Color), ShapeWidth);
                    shapes++;
                }
            }
        }

        // The furthest first, so the nearest is drawn over it, as it is in front of it.
        uint shadow = ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0f, 0f, 0.55f));
        var icons = new List<(ulong Entity, Vector2 At, Vector4 Color)>();

        foreach (SceneMarker marker in _markers.Where(marker => SceneGizmos.HasIcon(marker.Kind)).OrderBy(marker => SceneLens.ToView(camera, marker.Position).Z))
        {
            if (SceneLens.ToScreen(camera, marker.Position, size) is not { } at)
            {
                continue;
            }

            string icon = MarkOf(marker.Kind);

            Vector4 color = SceneGizmos.IconColor(marker);
            GuiRuntime.DrawMarkIcon(draw, icon, min + at + new Vector2(0f, 1f), shadow);
            GuiRuntime.DrawMarkIcon(draw, icon, min + at, ImGui.ColorConvertFloat4ToU32(color));
            icons.Add((marker.Entity, at, color));
        }

        Overlaid = (outlined, under, shapes, icons);
    }

    /// <summary>
    /// The icon the Scene panel marks one of <paramref name="kind"/> with: the sun, lightbulb and
    /// flashlight its Light menu makes each light with - a Point Light 2D the lightbulb, a Global
    /// Light 2D the globe - a video camera for a camera, the speaker
    /// its Audio menu makes an Audio Source with, and the rectangle, the sparkle, the shooting star and
    /// the line segments its Effects menu makes a Particle Plane, a Particle Emitter, a Trail and a Line
    /// with, and a bounding box for a Camera Bounds 2D.
    /// </summary>
    internal static string MarkOf(MarkerKind kind) => kind switch
    {
        MarkerKind.DirectionalLight => Icons.Sun,
        MarkerKind.PointLight or MarkerKind.PointLight2D => Icons.Lightbulb,
        MarkerKind.GlobalLight2D => Icons.Globe,
        MarkerKind.SpotLight => Icons.Flashlight,
        MarkerKind.AudioSource => Icons.SpeakerHigh,
        MarkerKind.ParticlePlane => Icons.Rectangle,
        MarkerKind.ParticleEmitter => Icons.Sparkle,
        MarkerKind.Trail => Icons.ShootingStar,
        MarkerKind.Line => Icons.LineSegments,
        MarkerKind.ParticleForceField => Icons.Hurricane,
        MarkerKind.CameraBounds2D => Icons.BoundingBox,
        MarkerKind.FogVolume => Icons.CloudFog,
        _ => Icons.VideoCamera,
    };

    /// <summary>
    /// The skins' bones, over the outline of what is picked and under the lights' and cameras'
    /// shapes and icons: each an octahedron outlined, and a dot at each joint, in the color
    /// <see cref="SceneBones.ColorOf"/> gives its joint. See <see cref="SceneBones"/>.
    /// </summary>
    /// <returns>How many lines were drawn, and each dot.</returns>
    private (int Lines, IReadOnlyList<(ulong Joint, Vector2 At, Vector4 Color)> Dots) DrawBones(
        ImDrawListPtr draw, Vector2 min, Vector2 size, IReadOnlyList<ulong> picked)
    {
        if (_bones.Count == 0)
        {
            return (0, []);
        }

        FlyCamera camera = _editor.Scene.Camera;
        var pickedSet = picked.ToHashSet();
        Span<Vector3> corners = stackalloc Vector3[SceneBones.Corners];
        ReadOnlySpan<int> edges = SceneBones.Edges;
        int lines = 0;

        foreach ((SceneBone from, SceneBone to) in SceneBones.Bones(_bones))
        {
            if (!SceneBones.Octahedron(from.Position, to.Position, from.Rotation, corners))
            {
                continue;
            }

            uint color = ImGui.ColorConvertFloat4ToU32(SceneBones.ColorOf(from.Entity, pickedSet, _boneHover));
            for (int i = 0; i < edges.Length; i += 2)
            {
                if (SceneLens.Segment(camera, corners[edges[i]], corners[edges[i + 1]], size) is { } seen)
                {
                    draw.AddLine(min + seen.From, min + seen.To, color, BoneWidth);
                    lines++;
                }
            }
        }

        var dots = new List<(ulong, Vector2, Vector4)>(_bones.Count);
        foreach (SceneBone joint in _bones)
        {
            if (SceneLens.ToScreen(camera, joint.Position, size) is { } at)
            {
                Vector4 color = SceneBones.ColorOf(joint.Entity, pickedSet, _boneHover);
                draw.AddCircleFilled(min + at, SceneBones.DotSize / 2f, ImGui.ColorConvertFloat4ToU32(color));
                dots.Add((joint.Entity, at, color));
            }
        }

        return (lines, dots);
    }

    /// <summary>
    /// A click of the left button in the Scene panel's view picks what is under the pointer: on the
    /// button's release, where it went down, with Shift and Ctrl as they were then. A light's or a
    /// camera's icon under it, as the view was last drawn, is under it before anything drawn in the
    /// scene. See <see cref="EditorViewModel.PickInScene"/>. Where the pointer goes further than a
    /// click allows, it drags out a rectangle instead; see <see cref="Box"/>.
    /// </summary>
    /// <remarks>
    /// A click is let go of within <see cref="ClickSlack"/> pixels of where it went down, and picks
    /// at that point.
    /// </remarks>
    /// <param name="size">The view's size.</param>
    /// <param name="min">Its top-left corner, on the screen.</param>
    private void Click(Vector2 size, Vector2 min)
    {
        if (_viewPress is not { } press)
        {
            return;
        }

        Vector2 at = ImGui.GetIO().MousePos - min;
        if (Vector2.Distance(at, press.At) > ClickSlack)
        {
            _viewDragged = true;
        }

        // Where it is let go of too, which it may have moved to since the last frame.
        if (_viewDragged && !_viewBoxEscaped)
        {
            Box(press, Vector2.Clamp(at, Vector2.Zero, size), size);
        }

        if (ImGui.IsItemActive())
        {
            return;
        }

        _viewPress = null;
        _viewBox = null;
        _viewBoxEscaped = false;
        if (!_viewDragged)
        {
            PickAt(press.At, size, press.Shift, press.Ctrl);
        }
    }

    /// <summary>Picks what is under <paramref name="at"/>, as a click does: an icon over a bone, and a bone over the scene.</summary>
    private void PickAt(Vector2 at, Vector2 size, bool shift, bool ctrl)
    {
        IReadOnlyList<ulong> icons = SceneGizmos.Under(_markers, _editor.Scene.Camera, size, at, IconSize);
        ulong joint = icons.Count == 0 ? SceneBones.Under(_bones, _editor.Scene.Camera, size, at) : 0;
        if (joint != 0)
        {
            _editor.Hierarchy.PickJoint(joint, shift, ctrl);
        }
        else
        {
            _editor.PickInScene(at, size, shift, ctrl, icons);
        }
    }

    /// <summary>
    /// A rectangle dragged out in the Scene panel's view, from where the left button went down on
    /// nothing to <paramref name="to"/>, where the pointer is, kept inside the view: what is seen in
    /// it is picked, alone, or added with Shift, or taken away with Ctrl, as they were at the press;
    /// and picked again whenever it changes, from what was picked at the press. The icons it touches
    /// are seen in it whatever is behind them. Escape puts back what was picked at the press, and
    /// the rectangle does nothing more until the button is let go of.
    /// </summary>
    /// <remarks>
    /// The engine says what is seen, the frame after it is asked, so what is picked follows the
    /// rectangle a frame behind; the last asked is what stays. See
    /// <see cref="EditorViewModel.PickInBox"/>.
    /// </remarks>
    private void Box((Vector2 At, bool Shift, bool Ctrl) press, Vector2 to, Vector2 size)
    {
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            _editor.CancelBox(_viewBefore);
            _viewBox = null;
            _viewBoxEscaped = true;
            return;
        }

        if (_viewBox is { } asked && asked.To == to)
        {
            return;
        }

        _viewBox = (press.At, to);
        BoxPick how = press.Ctrl ? BoxPick.TakeAway : press.Shift ? BoxPick.Add : BoxPick.Alone;
        IReadOnlyList<ulong> icons = SceneGizmos.Within(_markers, _editor.Scene.Camera, size, press.At, to, IconSize);
        _editor.PickInBox(press.At, to, size, how, _viewBefore, icons);
    }

    /// <summary>The rectangle being dragged out in the Scene panel's view, if one is; see <see cref="Box"/>.</summary>
    /// <param name="min">The view's top-left corner, on the screen.</param>
    private void DrawBox(Vector2 min)
    {
        if (_viewBox is { } box)
        {
            DrawPickBox(ImGui.GetWindowDrawList(), min + box.From, min + box.To);
        }
    }

    /// <summary>
    /// A rectangle dragged out to pick, from one corner to the other, on the screen: faint inside,
    /// with an edge a pixel wide on whole pixels, so it is as sharp as the interface's own lines.
    /// See <see cref="BoxFill"/>.
    /// </summary>
    private static void DrawPickBox(ImDrawListPtr draw, Vector2 from, Vector2 to)
    {
        Vector2 low = Vector2.Min(from, to);
        Vector2 high = Vector2.Max(from, to);
        low = new Vector2(MathF.Floor(low.X), MathF.Floor(low.Y));
        high = new Vector2(MathF.Floor(high.X), MathF.Floor(high.Y)) + Vector2.One;

        // The library draws a line of one pixel along the pixels inside the corners it is given.
        draw.AddRectFilled(low + Vector2.One, high - Vector2.One, ImGui.ColorConvertFloat4ToU32(BoxFill));
        draw.AddRect(low, high, ImGui.ColorConvertFloat4ToU32(BoxEdge), 0f, ImDrawFlags.None, 1f);
    }

    /// <summary>
    /// The camera's speed, said over the view for a moment after the wheel changed it: across the
    /// middle, seven tenths of the way down below a 20-pixel margin, held for half a second and
    /// faded over one.
    /// </summary>
    /// <remarks>
    /// In the interface's own text, on a popup's background.
    /// </remarks>
    private void SaySpeed(Vector2 min, Vector2 size)
    {
        double since = ImGui.GetTime() - _speedChanged;
        if (since >= SpeedHeld + SpeedFade)
        {
            return;
        }

        float alpha = since <= SpeedHeld ? 1f : 1f - (float)((since - SpeedHeld) / SpeedFade);
        string text = _editor.Scene.Camera.SpeedText;

        Vector2 padding = ImGui.GetStyle().WindowPadding;
        Vector2 box = ImGui.CalcTextSize(text) + (padding * 2f);
        Vector2 at = new(
            MathF.Floor(min.X + ((size.X - box.X) * 0.5f)),
            MathF.Floor(min.Y + 20f + ((size.Y - 20f - box.Y) * 0.7f)));

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(at, at + box, ImGui.GetColorU32(ImGuiCol.PopupBg, alpha), ImGui.GetStyle().PopupRounding);
        draw.AddText(at + padding, ImGui.GetColorU32(ImGuiCol.Text, alpha), text);

        SpeedSaid = (at, at + box, text, alpha);
    }

    // -------------------------------------------------------------------------------------------
    // Small things
    // -------------------------------------------------------------------------------------------

    /// <summary>
    /// A combo box over a list of values named by what they are called, after its name; a dash, and
    /// none of the list marked, where what is edited differs (<paramref name="mixed"/>).
    /// </summary>
    private static void Choose<T>(string label, IReadOnlyList<T> options, T current, Action<T> chosen, Func<T, string>? name = null, bool mixed = false)
        where T : notnull
    {
        name ??= option => option.ToString() ?? string.Empty;

        ImGui.SetNextItemWidth(Named(label, null));
        if (!ImGui.BeginCombo($"##{label}", mixed ? Mixed : name(current)))
        {
            return;
        }

        foreach (T option in options)
        {
            if (Buttons.Selectable(name(option), !mixed && option.Equals(current)))
            {
                chosen(option);
            }
        }

        ImGui.EndCombo();
    }
}
