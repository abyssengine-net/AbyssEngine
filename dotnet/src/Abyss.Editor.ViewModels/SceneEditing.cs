using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A component's handles on one picked entity, as its plugin says them, and where the entity is in the world.</summary>
/// <param name="Entity">The entity.</param>
/// <param name="World">Where it is: its handles are on its XY plane, in its own units.</param>
/// <param name="Handles">The dots, the lines a dot can be added on, and their color.</param>
public sealed record SceneEditShape(ulong Entity, Affine World, SceneEditHandles Handles);

/// <summary>What of a component's handles is under the pointer: a dot, or a place on a line where a dot would be added.</summary>
/// <param name="Entity">The entity whose handles they are.</param>
/// <param name="Line">Whether it is a place on a line, where a press adds a dot; a dot otherwise.</param>
/// <param name="Index">The dot, or the line.</param>
/// <param name="At">Where, in the entity's own units.</param>
/// <param name="Deletes">Whether a press deletes it: a dot, with Ctrl held, that can be.</param>
public readonly record struct SceneEditSpot(ulong Entity, bool Line, int Index, Vector2 At, bool Deletes)
{
    /// <summary>The part of a point's handle it is, an arrow or a square, <see cref="Index"/> the point; none for a dot or a line.</summary>
    public HandlePart Part { get; init; }

    /// <summary>Whether it is a point that slides along its line, drawn as a dot, <see cref="Index"/> the point.</summary>
    public bool Slides { get; init; }

    /// <summary>Whether it is a point picked one at a time, drawn as a dot, which a press picks - or deletes, with <see cref="Deletes"/>; <see cref="Index"/> the point.</summary>
    public bool Picks { get; init; }

    /// <summary>Whether it is a place on a line in 3D, where a press adds a point, <see cref="Index"/> the line and <see cref="Place"/> where.</summary>
    public bool Span { get; init; }

    /// <summary>Where on a line in 3D a point would be added, in the entity's own units.</summary>
    public Vector3 Place { get; init; }
}

/// <summary>
/// A component edited in the Scene view by the handles its plugin declares
/// (<see cref="Schedule.EditInScene{T}"/>), such as a 2D collider with its Inspector button on. Its
/// dots are drawn on each selected entity that has it; they are dragged, added on a line and deleted
/// with Ctrl, each one undo step.
/// </summary>
/// <remarks>
/// <para>
/// It stays on until its button is pressed again, Escape, a tool is chosen or the selection changes.
/// While it is on, the Move, Rotate, Scale and Rect tools draw no handle, so a box fitted to its
/// sprite has its side dots where the Rect tool's would be.
/// </para>
/// <para>
/// A dragged dot follows the pointer on the entity's XY plane, keeping the offset it was pressed at,
/// and the plugin gets each step from the component as the drag found it. Pressing on a line adds a
/// dot there and drags it; Ctrl+press deletes a dot. A dot is hit within five pixels of its square
/// and a line within five pixels; dots take precedence.
/// </para>
/// <para>
/// Points selected one at a time (a 3D Line's) are dots until a press selects one, and only that one
/// gets a handle; pressing on a line between two adds a point and selects it, and Ctrl+press deletes
/// one. A component edited as a choice (a Line's points) changes as a whole, its JSON written, each
/// change one undo step like a byte edit.
/// </para>
/// <para>
/// A point gets its own Move handle, oriented by <see cref="Space"/>: its arrows and squares, and its
/// middle with Shift, move it as they move a selection, with the same snapping, and the plugin gets
/// its position in the entity's own units at each step. Points take precedence over dots, and Ctrl
/// deletes no point. A point that slides along a line is drawn and grabbed as a dot and moves along
/// its line only, the pointer projected onto it as for the Scale tool's cubes, snapped to the move
/// step in the entity's own units.
/// </para>
/// </remarks>
public sealed class SceneEditing
{
    /// <summary>The red a dot is drawn in with Ctrl held, as a click deletes it.</summary>
    public static readonly Vector4 DeleteColor = new(239f / 255f, 106f / 255f, 95f / 255f, 1f);

    /// <summary>How much of its own alpha the place a dot would be added at is drawn with.</summary>
    public const float GhostAlpha = 0.4f;

    private readonly Dictionary<(ulong Entity, int Point), SceneHandles> _movers = [];
    private Drag? _drag;
    private ulong[] _picked = [];
    private (ulong Entity, int Point)? _chosen;

    /// <summary>How a point's handle is turned: as its entity is, or as the world is; the Scene row's Local or Global.</summary>
    public PivotRotation Space { get; set; } = PivotRotation.Global;

    /// <summary>Whether the Scene view is 2D, as its camera is: what each component's handles are said for (<see cref="SceneEditHandles.TwoD"/>).</summary>
    public bool TwoD { get; set; }

    /// <summary>What is edited, or none.</summary>
    public SceneEditable? Editing { get; private set; }

    /// <summary>What the component is called on its section's header: what an undo names it by.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>What is under the pointer, which a press takes; none while a dot is held.</summary>
    public SceneEditSpot? Hover { get; private set; }

    /// <summary>The dot held, or the point, or none.</summary>
    public SceneEditSpot? Held => _drag is { } drag ? new SceneEditSpot(drag.Entity, false, drag.Dot, default, false) { Part = drag.Mover?.Held ?? HandlePart.None, Slides = drag.Way != Vector3.Zero } : null;

    /// <summary>Whether a dot is held.</summary>
    public bool Dragging => _drag is not null;

    /// <summary>The point picked of those picked one at a time, which has the Move tool's handle; none with none picked.</summary>
    public (ulong Entity, int Point)? Chosen => _chosen;

    /// <summary>What a drag going on started from: the change that puts the component back, or null with none.</summary>
    public Change? Before => _drag is { } drag ? Changed(drag.Entity, drag.Component, drag.Choice, drag.Original, drag.Original, drag.Name) : null;

    /// <summary>Whether <paramref name="component"/> is what is edited.</summary>
    public bool IsEditing(ComponentId component) => Editing is { } editing && editing.Component == component;

    /// <summary>Starts editing <paramref name="editable"/>, called <paramref name="title"/>, on what <paramref name="picked"/> is.</summary>
    public void Start(SceneEditable editable, string title, IReadOnlyList<ulong> picked)
    {
        ArgumentNullException.ThrowIfNull(picked);
        _drag = null;
        _movers.Clear();
        _chosen = null;
        Hover = null;
        Editing = editable;
        Title = title;
        _picked = [.. picked];
    }

    /// <summary>Stops editing, letting go of a dot held.</summary>
    public void Stop()
    {
        _drag = null;
        _movers.Clear();
        _chosen = null;
        Hover = null;
        Editing = null;
        Title = string.Empty;
        _picked = [];
    }

    /// <summary>Starts editing <paramref name="editable"/>, or stops if it is what is edited: what its button does.</summary>
    public void Toggle(SceneEditable editable, string title, IReadOnlyList<ulong> picked)
    {
        if (IsEditing(editable.Component))
        {
            Stop();
        }
        else
        {
            Start(editable, title, picked);
        }
    }

    /// <summary>Stops where something other than what it started on is picked: whether it is still on.</summary>
    public bool Keep(IReadOnlyList<ulong> picked)
    {
        ArgumentNullException.ThrowIfNull(picked);
        if (Editing is not null && !_picked.SequenceEqual(picked))
        {
            Stop();
        }

        return Editing is not null;
    }

    /// <summary>
    /// The handles of what is edited on each of <paramref name="placements"/> carrying it, as its
    /// plugin says them: of the one a dot of is held, as the drag has made it, not as the world was a
    /// frame ago. None while nothing is edited.
    /// </summary>
    public IReadOnlyList<SceneEditShape> Shapes(ISceneOverlay overlay, IReadOnlyList<HandlePlacement> placements)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(placements);
        if (Editing is not { } editing)
        {
            return [];
        }

        var shapes = new List<SceneEditShape>(placements.Count);
        foreach (HandlePlacement placed in placements)
        {
            byte[]? bytes = _drag is { } drag && drag.Entity == placed.Entity ? drag.Now : overlay.SceneEditBytes(placed.Entity, editing.Component);
            if (bytes is not null && overlay.SceneHandles(placed.Entity, editing.Component, bytes, TwoD) is { } handles)
            {
                shapes.Add(new SceneEditShape(placed.Entity, handles.InWorld ? Affine.Identity : placed.World, handles));
            }
        }

        return shapes;
    }

    /// <summary>
    /// Finds what of <paramref name="shapes"/> is under <paramref name="at"/>, which a press takes:
    /// the nearest dot within five pixels of its square, or with none the nearest line within five
    /// pixels and the place on it under the pointer. With <paramref name="ctrl"/> held, only a dot that
    /// can be deleted (<see cref="SceneEditHandles.DeletesDot"/>), and no line. None while a dot is held.
    /// </summary>
    public SceneEditSpot? Point(IReadOnlyList<SceneEditShape> shapes, FlyCamera camera, Vector2 size, Vector2 at, bool ctrl, bool shift = false)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(camera);

        Hover = null;
        if (_drag is not null)
        {
            return null;
        }

        // A point's handle, the one nearest the camera where two are under the pointer.
        float nearer = float.PositiveInfinity;
        foreach (SceneEditShape shape in shapes)
        {
            for (int point = 0; point < shape.Handles.Points.Count; point++)
            {
                if (Slides(shape, point) || !Handled(shape, point))
                {
                    continue;
                }

                SceneHandles mover = MoverOf(shape.Entity, point);
                HandleFrame frame = FrameOf(shape, point);
                HandlePart part = ctrl ? HandlePart.None : mover.Point(frame, camera, size, at, shift);
                float depth = Vector3.Distance(frame.Position, camera.Position);
                if (part != HandlePart.None && depth < nearer)
                {
                    nearer = depth;
                    Hover = new SceneEditSpot(shape.Entity, false, point, default, false) { Part = part };
                }
            }
        }

        if (Hover is not null)
        {
            foreach (((ulong entity, int point), SceneHandles mover) in _movers)
            {
                if (entity != Hover.Value.Entity || point != Hover.Value.Index)
                {
                    mover.PointNowhere();
                }
            }

            return Hover;
        }

        float nearest = float.PositiveInfinity;

        // A point that slides, taken as a dot is: not with Ctrl.
        foreach (SceneEditShape shape in shapes)
        {
            for (int point = 0; !ctrl && point < shape.Handles.Points.Count; point++)
            {
                if (!Slides(shape, point) || Square(shape.World.Point(shape.Handles.Points[point]), camera, size) is not { } square)
                {
                    continue;
                }

                float distance = ScreenShapes.ToShape(at, square);
                if (distance <= SceneHandles.PickDistance && distance <= nearest)
                {
                    nearest = distance;
                    Hover = new SceneEditSpot(shape.Entity, false, point, default, false) { Slides = true };
                }
            }
        }

        if (Hover is not null)
        {
            return Hover;
        }

        // A point picked one at a time, not picked now, taken as a dot is; with Ctrl, deleted.
        foreach (SceneEditShape shape in shapes)
        {
            for (int point = 0; shape.Handles.PickOne && (!ctrl || shape.Handles.Deletable) && point < shape.Handles.Points.Count; point++)
            {
                if ((ctrl ? !shape.Handles.DeletesPoint(point) : Handled(shape, point))
                    || Square(shape.World.Point(shape.Handles.Points[point]), camera, size) is not { } square)
                {
                    continue;
                }

                float distance = ScreenShapes.ToShape(at, square);
                if (distance <= SceneHandles.PickDistance && distance <= nearest)
                {
                    nearest = distance;
                    Hover = new SceneEditSpot(shape.Entity, false, point, default, ctrl) { Picks = true };
                }
            }
        }

        if (Hover is not null)
        {
            return Hover;
        }

        foreach (SceneEditShape shape in shapes)
        {
            if (ctrl && !shape.Handles.Deletable)
            {
                continue;
            }

            for (int dot = 0; dot < shape.Handles.Dots.Count; dot++)
            {
                Vector2 local = shape.Handles.Dots[dot];
                if ((ctrl && !shape.Handles.DeletesDot(dot)) || Square(shape.World.Point(new Vector3(local, 0f)), camera, size) is not { } square)
                {
                    continue;
                }

                float distance = ScreenShapes.ToShape(at, square);
                if (distance <= SceneHandles.PickDistance && distance <= nearest)
                {
                    nearest = distance;
                    Hover = new SceneEditSpot(shape.Entity, false, dot, local, ctrl);
                }
            }
        }

        if (Hover is not null || ctrl)
        {
            return Hover;
        }

        foreach (SceneEditShape shape in shapes)
        {
            for (int line = 0; line < shape.Handles.Lines.Count; line++)
            {
                (Vector2 from, Vector2 to) = shape.Handles.Lines[line];
                if (SceneLens.Segment(camera, shape.World.Point(new Vector3(from, 0f)), shape.World.Point(new Vector3(to, 0f)), size) is not { } seen)
                {
                    continue;
                }

                float distance = ScreenShapes.ToSegment(at, seen.From, seen.To);
                if (distance <= SceneHandles.PickDistance && distance <= nearest
                    && PointerOn(shape.World, at, camera, size) is { } pointer)
                {
                    nearest = distance;
                    Hover = new SceneEditSpot(shape.Entity, true, line, Nearest(pointer, from, to), false);
                }
            }

            // And a line in 3D: the place on it nearest the pointer's ray.
            for (int span = 0; span < shape.Handles.Spans.Count; span++)
            {
                (Vector3 from, Vector3 to) = shape.Handles.Spans[span];
                Vector3 start = shape.World.Point(from);
                Vector3 end = shape.World.Point(to);
                if (SceneLens.Segment(camera, start, end, size) is not { } seen
                    || !Matrix4x4.Invert(shape.World.Matrix, out Matrix4x4 toOwn))
                {
                    continue;
                }

                float distance = ScreenShapes.ToSegment(at, seen.From, seen.To);
                if (distance <= SceneHandles.PickDistance && distance <= nearest)
                {
                    (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, size);
                    nearest = distance;
                    Hover = new SceneEditSpot(shape.Entity, true, span, default, false)
                    {
                        Span = true,
                        Place = Vector3.Transform(NearestToRay(origin, direction, start, end), toOwn),
                    };
                }
            }
        }

        return Hover;
    }

    /// <summary>Forgets what is under the pointer.</summary>
    public void PointNowhere()
    {
        Hover = null;
        foreach (SceneHandles mover in _movers.Values)
        {
            mover.PointNowhere();
        }
    }

    /// <summary>
    /// What the handle of each point of <paramref name="shapes"/> is drawn as, the Move tool's, lit
    /// under the pointer and yellow held: none while nothing is edited.
    /// </summary>
    public IReadOnlyList<HandleStroke> PointStrokes(IReadOnlyList<SceneEditShape> shapes, FlyCamera camera, Vector2 size, bool shift)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(camera);

        var strokes = new List<HandleStroke>();
        foreach (SceneEditShape shape in shapes)
        {
            for (int point = 0; point < shape.Handles.Points.Count; point++)
            {
                if (!Slides(shape, point) && Handled(shape, point))
                {
                    strokes.AddRange(MoverOf(shape.Entity, point).Draw(FrameOf(shape, point), camera, size, shift));
                }
            }
        }

        return strokes;
    }

    /// <summary>
    /// Presses <paramref name="spot"/>, at <paramref name="at"/>: a dot taken to drag; a place on a
    /// line, a dot added there and taken; a dot with Ctrl held, deleted. The change a press makes -
    /// the dot added, the dot deleted - or null for one that makes none yet.
    /// </summary>
    /// <param name="spot">What was pressed: <see cref="Hover"/>.</param>
    /// <param name="overlay">The world, for what the component holds now and what its plugin makes of it.</param>
    /// <param name="shapes">The handles as they were drawn.</param>
    /// <param name="at">Where the pointer is.</param>
    /// <param name="camera">The Scene panel's camera.</param>
    /// <param name="size">The view's size.</param>
    /// <param name="shift">Whether Shift is held.</param>
    /// <param name="alt">Whether Alt is held.</param>
    public Change? Press(SceneEditSpot spot, ISceneOverlay overlay, IReadOnlyList<SceneEditShape> shapes, Vector2 at, FlyCamera camera, Vector2 size, bool shift, bool alt)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(camera);

        if (_drag is not null || Editing is not { } editing
            || shapes.FirstOrDefault(each => each.Entity == spot.Entity) is not { } shape
            || overlay.SceneEditBytes(spot.Entity, editing.Component) is not { } bytes)
        {
            return null;
        }

        string name = $"edit {Title}";
        string? choice = editing.Choice;
        Hover = null;

        // A point picked one at a time: picked, its handle drawn on it; with Ctrl, deleted.
        if (spot.Picks)
        {
            if (spot.Index >= shape.Handles.Points.Count)
            {
                return null;
            }

            if (!spot.Deletes)
            {
                _chosen = (spot.Entity, spot.Index);
                return null;
            }

            _chosen = null;
            return overlay.SceneEdited(spot.Entity, editing.Component, bytes, new SceneEdit(SceneEditKind.PointDeleted, spot.Index, default, shift, alt)) is { } gone
                ? Changed(spot.Entity, editing.Component, choice, bytes, gone, name)
                : null;
        }

        // A place on a line in 3D: a point added there, and picked - whichever of the plugin's points is
        // nearest the place now, as a line may be one of many pieces between two points.
        if (spot.Span)
        {
            if (overlay.SceneEdited(spot.Entity, editing.Component, bytes, new SceneEdit(SceneEditKind.PointAdded, spot.Index, default, shift, alt) { Point = spot.Place }) is not { } grown)
            {
                return null;
            }

            _chosen = overlay.SceneHandles(spot.Entity, editing.Component, grown, TwoD) is { Points.Count: > 0 } now
                ? (spot.Entity, Enumerable.Range(0, now.Points.Count).MinBy(point => Vector3.DistanceSquared(now.Points[point], spot.Place)))
                : null;
            return Changed(spot.Entity, editing.Component, choice, bytes, grown, name);
        }

        // A point that slides taken: dragged along its line, from where the pointer took it on the line.
        if (spot.Slides)
        {
            if (spot.Index >= shape.Handles.Points.Count || !Slides(shape, spot.Index))
            {
                return null;
            }

            Vector3 origin = shape.World.Point(shape.Handles.Points[spot.Index]);
            Vector3 way = Vector3.Normalize(shape.World.Direction(shape.Handles.Ways[spot.Index]));
            Vector3 taken = SceneHandles.OnLine(at, origin, way, camera, size) ?? origin;
            _drag = new Drag(spot.Entity, editing.Component, name, spot.Index, shape.World, Vector2.Zero, bytes, bytes)
            {
                Now = bytes,
                Choice = choice,
                Way = way,
                Origin = origin,
                Taken = origin - taken,
                Along = shape.Handles.Ways[spot.Index],
                Start = shape.Handles.Points[spot.Index],
            };
            return null;
        }

        // A point's handle taken: the Move tool's drag of a point that is where the point is.
        if (spot.Part != HandlePart.None)
        {
            if (spot.Index >= shape.Handles.Points.Count)
            {
                return null;
            }

            SceneHandles mover = MoverOf(spot.Entity, spot.Index);
            HandleFrame frame = FrameOf(shape, spot.Index);
            var placed = new HandlePlacement
            {
                Entity = spot.Entity,
                Translation = frame.Position,
                Rotation = Quaternion.Identity,
                Scale = Vector3.One,
                World = new Affine(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, frame.Position),
                Parent = Affine.Identity,
            };

            if (!mover.Begin(spot.Part, at, frame, [placed], camera, size, shift))
            {
                return null;
            }

            _drag = new Drag(spot.Entity, editing.Component, name, spot.Index, shape.World, Vector2.Zero, bytes, bytes) { Now = bytes, Choice = choice, Mover = mover };
            return null;
        }

        if (spot.Deletes)
        {
            return overlay.SceneEdited(spot.Entity, editing.Component, bytes, new SceneEdit(SceneEditKind.Deleted, spot.Index, spot.At, shift, alt)) is { } deleted
                ? Changed(spot.Entity, editing.Component, choice, bytes, deleted, name)
                : null;
        }

        if (!spot.Line)
        {
            Vector2 grab = PointerOn(shape.World, at, camera, size) is { } pointer ? spot.At - pointer : Vector2.Zero;
            _drag = new Drag(spot.Entity, editing.Component, name, spot.Index, shape.World, grab, bytes, bytes) { Now = bytes, Choice = choice };
            return null;
        }

        // A dot added on the line, dragged on from where it was added: whichever of the plugin's dots
        // is nearest the place now.
        if (overlay.SceneEdited(spot.Entity, editing.Component, bytes, new SceneEdit(SceneEditKind.Added, spot.Index, spot.At, shift, alt)) is not { } added
            || overlay.SceneHandles(spot.Entity, editing.Component, added, TwoD) is not { Dots.Count: > 0 } handles)
        {
            return null;
        }

        int dot = 0;
        for (int each = 1; each < handles.Dots.Count; each++)
        {
            if (Vector2.DistanceSquared(handles.Dots[each], spot.At) < Vector2.DistanceSquared(handles.Dots[dot], spot.At))
            {
                dot = each;
            }
        }

        _drag = new Drag(spot.Entity, editing.Component, name, dot, shape.World, Vector2.Zero, bytes, added) { Now = added, Choice = choice };
        return Changed(spot.Entity, editing.Component, choice, bytes, added, name);
    }

    /// <summary>
    /// Takes the dot held to <paramref name="at"/>, and gives the change that makes the component as
    /// the dot has taken it, from before the press; null when nothing is held, or the pointer is on no
    /// place of the entity's plane.
    /// </summary>
    public Change? DragTo(ISceneOverlay overlay, Vector2 at, FlyCamera camera, Vector2 size, bool shift, bool alt, SnapSteps? snap = null)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(camera);

        // A point that slides: where the pointer is on its line, as far from it as it was taken, in the
        // entity's own units, landed on the move step along it where it snaps.
        if (_drag is { Way: var way } sliding && way != Vector3.Zero)
        {
            if (!Matrix4x4.Invert(sliding.World.Matrix, out Matrix4x4 toOwn))
            {
                return null;
            }

            Vector3 world = SceneHandles.OnLine(at, sliding.Origin, way, camera, size) is { } on ? on + sliding.Taken : sliding.Origin;
            // Along its own line from where it was, the rest of it as it was, exactly.
            Vector3 unit = Vector3.Normalize(sliding.Along);
            Vector3 own = sliding.Start + (unit * Vector3.Dot(Vector3.Transform(world, toOwn) - sliding.Start, unit));
            if (snap is { } steps)
            {
                // Along one of its own axes, exactly the step's multiple there; along any other way, the
                // multiple of the step along it nearest.
                int lies = MathF.Abs(unit.X) > 0.9999f ? 0 : MathF.Abs(unit.Y) > 0.9999f ? 1 : MathF.Abs(unit.Z) > 0.9999f ? 2 : -1;
                if (lies >= 0)
                {
                    own[lies] = SnapSteps.Land(own[lies], steps.Move);
                }
                else
                {
                    float along = Vector3.Dot(own, unit);
                    own += unit * (SnapSteps.Land(along, steps.Move) - along);
                }
            }

            var slid = new SceneEdit(SceneEditKind.PointMoved, sliding.Dot, default, shift, alt) { Point = own };
            if (overlay.SceneEdited(sliding.Entity, sliding.Component, sliding.Base, slid) is not { } edited)
            {
                return null;
            }

            sliding.Now = edited;
            return Changed(sliding.Entity, sliding.Component, sliding.Choice, sliding.Original, edited, sliding.Name);
        }

        // A point: where its handle has taken it, in the entity's own units.
        if (_drag is { Mover: { } mover } moving)
        {
            if (mover.DragTo(at, camera, size, snap) is not [var placed, ..]
                || !Matrix4x4.Invert(moving.World.Matrix, out Matrix4x4 inverse))
            {
                return null;
            }

            var moved = new SceneEdit(SceneEditKind.PointMoved, moving.Dot, default, shift, alt) { Point = Vector3.Transform(placed.Translation, inverse) };
            if (overlay.SceneEdited(moving.Entity, moving.Component, moving.Base, moved) is not { } shifted)
            {
                return null;
            }

            moving.Now = shifted;
            return Changed(moving.Entity, moving.Component, moving.Choice, moving.Original, shifted, moving.Name);
        }

        if (_drag is not { } drag || PointerOn(drag.World, at, camera, size) is not { } pointer)
        {
            return null;
        }

        var edit = new SceneEdit(SceneEditKind.Moved, drag.Dot, pointer + drag.Grab, shift, alt);
        if (overlay.SceneEdited(drag.Entity, drag.Component, drag.Base, edit) is not { } after)
        {
            return null;
        }

        drag.Now = after;
        return Changed(drag.Entity, drag.Component, drag.Choice, drag.Original, after, drag.Name);
    }

    /// <summary>
    /// The change that makes <paramref name="component"/> on <paramref name="entity"/> what
    /// <paramref name="after"/> holds, from <paramref name="before"/>: its bytes written, or, for one
    /// edited as a choice, the choice at <paramref name="choice"/> written as the JSON they hold.
    /// </summary>
    private static Change Changed(ulong entity, ComponentId component, string? choice, byte[] before, byte[] after, string name) =>
        choice is null
            ? new SceneEditChange(entity, component, before, after, name)
            : new ChoiceChange(entity, component, choice, System.Text.Encoding.UTF8.GetString(before), System.Text.Encoding.UTF8.GetString(after), name);

    /// <summary>Whether a point has its Move handle drawn: every point, but of those picked one at a time only the one picked.</summary>
    private bool Handled(SceneEditShape shape, int point) =>
        !shape.Handles.PickOne || _chosen == (shape.Entity, point);

    /// <summary>The place on the line from <paramref name="start"/> to <paramref name="end"/> nearest the ray from <paramref name="origin"/> going <paramref name="direction"/>.</summary>
    private static Vector3 NearestToRay(Vector3 origin, Vector3 direction, Vector3 start, Vector3 end)
    {
        Vector3 along = end - start;
        Vector3 between = start - origin;
        float aa = Vector3.Dot(along, along);
        float ad = Vector3.Dot(along, direction);
        float dd = Vector3.Dot(direction, direction);
        float ab = Vector3.Dot(along, between);
        float db = Vector3.Dot(direction, between);
        float across = (aa * dd) - (ad * ad);
        float share = across > 1e-12f ? Math.Clamp(((ad * db) - (dd * ab)) / across, 0f, 1f) : 0.5f;
        return start + (along * share);
    }

    /// <summary>Lets go of the dot or the point held.</summary>
    public void End()
    {
        _drag?.Mover?.End();
        _drag = null;
    }

    /// <summary>Whether a point of a shape slides along a line, rather than being moved anywhere by a Move handle.</summary>
    private static bool Slides(SceneEditShape shape, int point) =>
        point < shape.Handles.Ways.Count && shape.Handles.Ways[point].LengthSquared() > 1e-12f;

    /// <summary>The handle of one point of an entity's, made the first time it is asked for: the Move tool's.</summary>
    private SceneHandles MoverOf(ulong entity, int point)
    {
        if (!_movers.TryGetValue((entity, point), out SceneHandles? mover))
        {
            mover = new SceneHandles { Pivot = PivotMode.Pivot };
            _movers[(entity, point)] = mover;
        }

        mover.Space = Space;
        return mover;
    }

    /// <summary>Where a point's handle is, and how it is turned: as its entity is, or as the world is.</summary>
    private HandleFrame FrameOf(SceneEditShape shape, int point) =>
        new(shape.World.Point(shape.Handles.Points[point]), Space == PivotRotation.Local ? SceneHandles.RotationOf(shape.World) : Quaternion.Identity);

    /// <summary>
    /// The square a dot at <paramref name="at"/> in the world is drawn as: a light's dot's, facing the
    /// camera; null where it is not in front of the near plane.
    /// </summary>
    public static IReadOnlyList<Vector2>? Square(Vector3 at, FlyCamera camera, Vector2 size) =>
        SceneShapeHandles.Square(new ShapeDot(0, ShapeDotKind.Reach, 0, at, Vector3.UnitX, Vector4.One), camera, size);

    /// <summary>
    /// Where the pointer at <paramref name="at"/> is on the XY plane of an entity at
    /// <paramref name="world"/>, in its own units: null where the plane is seen edge on, or behind the camera.
    /// </summary>
    public static Vector2? PointerOn(Affine world, Vector2 at, FlyCamera camera, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(camera);

        (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, size);
        Vector3 x = world.X;
        Vector3 y = world.Y;
        Vector3 normal = Vector3.Cross(x, y);
        float facing = Vector3.Dot(direction, normal);
        if (MathF.Abs(facing) <= 1e-8f * direction.Length() * normal.Length())
        {
            return null;
        }

        float along = Vector3.Dot(world.Translation - origin, normal) / facing;
        if (!(along >= 0f) || !float.IsFinite(along))
        {
            return null;
        }

        // Its own X and Y, which a scale or a skew may leave neither a unit long nor square.
        Vector3 off = origin + (direction * along) - world.Translation;
        float xx = Vector3.Dot(x, x);
        float xy = Vector3.Dot(x, y);
        float yy = Vector3.Dot(y, y);
        float across = (xx * yy) - (xy * xy);
        if (MathF.Abs(across) <= 1e-12f)
        {
            return null;
        }

        float onX = Vector3.Dot(off, x);
        float onY = Vector3.Dot(off, y);
        return new Vector2(((onX * yy) - (onY * xy)) / across, ((onY * xx) - (onX * xy)) / across);
    }

    /// <summary>The place on the line from <paramref name="from"/> to <paramref name="to"/> nearest <paramref name="point"/>.</summary>
    private static Vector2 Nearest(Vector2 point, Vector2 from, Vector2 to)
    {
        Vector2 along = to - from;
        float length2 = along.LengthSquared();
        float share = length2 > 0f ? Math.Clamp(Vector2.Dot(point - from, along) / length2, 0f, 1f) : 0f;
        return from + (along * share);
    }

    /// <summary>
    /// A dot held: the component as the press found it, which an undo puts back; as the dots are
    /// dragged from, a dot added on a line among them; and as the drag has made it.
    /// </summary>
    private sealed record Drag(ulong Entity, ComponentId Component, string Name, int Dot, Affine World, Vector2 Grab, byte[] Original, byte[] Base)
    {
        public required byte[] Now { get; set; }

        /// <summary>The choice the component is edited as, its bytes the JSON's UTF-8; none for one edited as its bytes.</summary>
        public string? Choice { get; init; }

        /// <summary>The handle of the point held, <see cref="Dot"/> its index; none for a dot.</summary>
        public SceneHandles? Mover { get; init; }

        /// <summary>The way a point that slides is dragged along, in the world, a unit long; none for any other.</summary>
        public Vector3 Way { get; init; }

        /// <summary>Where a point that slides was as it was taken, in the world.</summary>
        public Vector3 Origin { get; init; }

        /// <summary>How far from where the pointer took it on its line a point that slides was.</summary>
        public Vector3 Taken { get; init; }

        /// <summary>The way a point that slides goes, in its entity's own units, which it snaps along.</summary>
        public Vector3 Along { get; init; }

        /// <summary>Where a point that slides was as it was taken, in its entity's own units.</summary>
        public Vector3 Start { get; init; }
    }
}
