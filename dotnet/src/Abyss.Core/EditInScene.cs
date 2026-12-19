using System.Numerics;
using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A component's handles in the editor's Scene view while it is edited there, as an editor-only
/// plugin says they are (<see cref="Schedule.EditInScene{T}"/>): the dots a person drags, the lines a
/// dot can be added on, and whether a dot can be deleted, each in the entity's own units on its XY
/// plane, where its Transform puts it; and the points a person moves anywhere, in its own units, by
/// the Move tool's arrows and squares.
/// </summary>
/// <remarks>
/// Given afresh, empty, each time the editor asks: a frame drawn, a press, a step of a drag.
/// </remarks>
public sealed class SceneEditHandles
{
    private readonly List<Vector2> _dots = [];
    private readonly List<(Vector2 From, Vector2 To)> _lines = [];
    private readonly List<Vector3> _points = [];
    private readonly List<Vector3> _ways = [];
    private readonly List<(Vector3 From, Vector3 To)> _spans = [];
    private readonly HashSet<int> _keptDots = [];
    private readonly HashSet<int> _keptPoints = [];

    /// <summary>The dots, in the order they were said: a dot's index is its place here.</summary>
    public IReadOnlyList<Vector2> Dots => _dots;

    /// <summary>The points, those that slide among them, in the order they were said: a point's index is its place here.</summary>
    public IReadOnlyList<Vector3> Points => _points;

    /// <summary>The line each of <see cref="Points"/> slides along, in the entity's own units; none for one a Move handle moves anywhere.</summary>
    public IReadOnlyList<Vector3> Ways => _ways;

    /// <summary>The lines a dot can be added on, in the order they were said: a line's index is its place here.</summary>
    public IReadOnlyList<(Vector2 From, Vector2 To)> Lines => _lines;

    /// <summary>The lines a point can be added on, in 3D, in the order they were said: a line's index is its place here.</summary>
    public IReadOnlyList<(Vector3 From, Vector3 To)> Spans => _spans;

    /// <summary>
    /// Whether its points are picked one at a time: each drawn as a dot, a click on which picks it, and
    /// the one picked moved by the Move tool's handle; with Ctrl held a click on a dot deletes it,
    /// where <see cref="Deletable"/> says one can be. A Line's points in 3D.
    /// </summary>
    public bool PickOne { get; set; }

    /// <summary>Whether its dots, lines and points are in the world's units, rather than its entity's own: a Line's in World Space.</summary>
    public bool InWorld { get; set; }

    /// <summary>Whether a click on a dot with Ctrl held deletes it: false where there are as few as there may be.</summary>
    public bool Deletable { get; set; }

    /// <summary>
    /// Whether the Scene view is 2D, seen straight along the world's Z, as the editor says before it asks:
    /// a plugin may give dots on the entity's XY plane, dragged at once, where in 3D it gives points
    /// picked one at a time, as a Spline's knots are. Kept as the editor said it when emptied.
    /// </summary>
    public bool TwoD { get; set; }

    /// <summary>What the dots and lines are drawn in, red, green, blue and alpha from 0 to 1.</summary>
    public Vector4 Color { get; set; } = new(1f, 1f, 1f, 0.9f);

    /// <summary>A dot at <paramref name="at"/>, in the entity's own units.</summary>
    public void Dot(Vector2 at) => _dots.Add(at);

    /// <summary>
    /// A dot at <paramref name="at"/>, in the entity's own units, which a click with Ctrl held deletes only
    /// where <paramref name="deletable"/> says it can be, and <see cref="Deletable"/> does: a spline's
    /// handle, which is no knot.
    /// </summary>
    public void Dot(Vector2 at, bool deletable)
    {
        if (!deletable)
        {
            _keptDots.Add(_dots.Count);
        }

        _dots.Add(at);
    }

    /// <summary>Whether a click with Ctrl held deletes dot <paramref name="dot"/>: where <see cref="Deletable"/> says one can be, and it was not said to be kept.</summary>
    public bool DeletesDot(int dot) => Deletable && !_keptDots.Contains(dot);

    /// <summary>Whether a click with Ctrl held deletes point <paramref name="point"/>, of those picked one at a time: as <see cref="DeletesDot"/> says of a dot.</summary>
    public bool DeletesPoint(int point) => Deletable && !_keptPoints.Contains(point);

    /// <summary>A line from <paramref name="from"/> to <paramref name="to"/>, a dot added on which the plugin is told of.</summary>
    public void Line(Vector2 from, Vector2 to) => _lines.Add((from, to));

    /// <summary>A line in 3D from <paramref name="from"/> to <paramref name="to"/>, a point added on which is told of as <see cref="SceneEditKind.PointAdded"/>.</summary>
    public void Span(Vector3 from, Vector3 to) => _spans.Add((from, to));

    /// <summary>
    /// A point at <paramref name="at"/>, in the entity's own units, moved anywhere by a handle of the
    /// Move tool's - its arrows, its squares, and with Shift its middle - turned as the Scene row's
    /// Local or Global says, and snapped as the Move tool is: a joint's anchor.
    /// </summary>
    public void Point(Vector3 at)
    {
        _points.Add(at);
        _ways.Add(Vector3.Zero);
    }

    /// <summary>
    /// A point at <paramref name="at"/>, as <see cref="Point(Vector3)"/> says, which a click with Ctrl held
    /// deletes, where its points are picked one at a time, only where <paramref name="deletable"/> says it
    /// can be: a spline's handle, which is no knot.
    /// </summary>
    public void Point(Vector3 at, bool deletable)
    {
        if (!deletable)
        {
            _keptPoints.Add(_points.Count);
        }

        Point(at);
    }

    /// <summary>
    /// A point at <paramref name="at"/>, in the entity's own units, drawn as a dot and dragged along the
    /// line through it the way <paramref name="along"/> goes alone, the pointer's place taken on that
    /// line, and snapped to the Move tool's step along it: a box collider's face. One that goes no way
    /// is a point a Move handle moves.
    /// </summary>
    public void Slide(Vector3 at, Vector3 along)
    {
        _points.Add(at);
        _ways.Add(along);
    }

    /// <summary>Empty again, for the next time it is asked; <see cref="TwoD"/> as the editor said it.</summary>
    internal void Clear()
    {
        _keptDots.Clear();
        _keptPoints.Clear();
        _dots.Clear();
        _lines.Clear();
        _points.Clear();
        _ways.Clear();
        _spans.Clear();
        PickOne = false;
        InWorld = false;
        Deletable = false;
        Color = new Vector4(1f, 1f, 1f, 0.9f);
    }
}

/// <summary>What a person did to a component's handles in the Scene view.</summary>
public enum SceneEditKind
{
    /// <summary>A dot dragged: <see cref="SceneEdit.Index"/> to <see cref="SceneEdit.At"/>.</summary>
    Moved,

    /// <summary>A dot added on line <see cref="SceneEdit.Index"/>, at <see cref="SceneEdit.At"/>; dragged on from there.</summary>
    Added,

    /// <summary>Dot <see cref="SceneEdit.Index"/> deleted.</summary>
    Deleted,

    /// <summary>Point <see cref="SceneEdit.Index"/> moved to <see cref="SceneEdit.Point"/>.</summary>
    PointMoved,

    /// <summary>A point added on 3D line <see cref="SceneEdit.Index"/>, at <see cref="SceneEdit.Point"/>.</summary>
    PointAdded,

    /// <summary>Point <see cref="SceneEdit.Index"/> deleted, of those picked one at a time.</summary>
    PointDeleted,
}

/// <summary>One thing a person did to a component's handles in the Scene view, for its plugin to make of it.</summary>
/// <param name="Kind">A dot dragged, added or deleted, or a point moved.</param>
/// <param name="Index">The dot dragged or deleted, the line a dot is added on, or the point moved.</param>
/// <param name="At">Where the dot is to be, dragged or added, in the entity's own units on its XY plane.</param>
/// <param name="Shift">Whether Shift is held: by the Rect tool's rule, the shape kept as it grows.</param>
/// <param name="Alt">Whether Alt is held: by the Rect tool's rule, the far side moved with it, the middle staying.</param>
public readonly record struct SceneEdit(SceneEditKind Kind, int Index, Vector2 At, bool Shift, bool Alt)
{
    /// <summary>Where a point moved or added is to be, in the entity's own units; nothing for a dot.</summary>
    public Vector3 Point { get; init; }
}

/// <summary>What a component is edited by in the Scene view: one the editor offers to edit there; see <see cref="World.EditableInScene"/>.</summary>
/// <param name="Component">The component.</param>
/// <param name="Button">What the Inspector's button that starts editing it is called: <c>Edit Collider</c>.</param>
public readonly record struct SceneEditable(ComponentId Component, string Button)
{
    /// <summary>
    /// The choice the component's handles edit, its value written as JSON, whose UTF-8 the editor's
    /// bytes are, and which an undo writes as a choice: a Line's <c>points</c>. Null for a plugin's
    /// component, edited as its bytes.
    /// </summary>
    public string? Choice { get; init; }
}

/// <summary>
/// Says the handles of <paramref name="component"/>, on <paramref name="entity"/>, into
/// <paramref name="handles"/>, in the entity's own units: a box collider's dot in the middle of
/// each side.
/// </summary>
public delegate void SceneHandlesOf<T>(World world, ulong entity, in T component, SceneEditHandles handles)
    where T : unmanaged;

/// <summary>
/// Changes <paramref name="component"/> as <paramref name="edit"/> says: a box collider's side moved
/// to where its dot is dragged. A dot dragged is told of each step of the drag, with the component as
/// it was as the drag began, so where the dot is now is all a change needs.
/// </summary>
public delegate void SceneEdited<T>(World world, ulong entity, ref T component, in SceneEdit edit)
    where T : unmanaged;

/// <remarks>What components the editor edits in its Scene view, and how; see <see cref="EditInScene{T}"/>.</remarks>
public sealed partial class Schedule
{
    private readonly List<ComponentId> _editInScene = [];

    /// <summary>
    /// Has the editor edit a <typeparamref name="T"/> in its Scene view: a button named
    /// <paramref name="button"/> in its Inspector section which, when on, draws the handles
    /// <paramref name="handles"/> describes on each selected entity that has one, and changes it as
    /// <paramref name="edited"/> says when they are dragged, added or deleted, each drag one undo step.
    /// For an <see cref="EditorOnlyAttribute"/> plugin's <see cref="IPlugin.Build"/>; released with this
    /// schedule.
    /// </summary>
    /// <remarks>
    /// The component stays plain data, and the plugin defines what its handles are and do. Handles are on
    /// the entity's XY plane, in its own units, placed by its GlobalTransform, so they rotate and scale
    /// with the entity. If either delegate throws, the exception is logged and the component left as it
    /// was.
    /// </remarks>
    /// <param name="button">The Inspector button's label.</param>
    /// <param name="handles">Where the handles are.</param>
    /// <param name="edited">What dragging, adding or deleting a handle does.</param>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule EditInScene<T>(string button, SceneHandlesOf<T> handles, SceneEdited<T> edited)
        where T : unmanaged
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(button);
        ArgumentNullException.ThrowIfNull(handles);
        ArgumentNullException.ThrowIfNull(edited);
        ComponentType<T> type = World.Component<T>();

        void Said(World world, ulong entity, ReadOnlySpan<byte> bytes, SceneEditHandles into)
        {
            T held = MemoryMarshal.Read<T>(bytes);
            handles(world, entity, in held, into);
        }

        byte[] Edited(World world, ulong entity, ReadOnlySpan<byte> from, SceneEdit edit)
        {
            T held = MemoryMarshal.Read<T>(from);
            edited(world, entity, ref held, in edit);
            var after = new byte[from.Length];
            MemoryMarshal.Write(after, in held);
            return after;
        }

        _editInScene.Add(type.Id);
        World.EditsInScene(new World.SceneEditing(type.Id, button, ComponentType<T>.Size, Said, Edited));
        return this;
    }

    /// <summary>Lets go of what this schedule asked the editor to edit in its Scene view.</summary>
    private void ForgetEditInScene()
    {
        foreach (ComponentId component in _editInScene)
        {
            World.ForgetEditInScene(component);
        }

        _editInScene.Clear();
    }
}

/// <remarks>What the editor edits in its Scene view; see <see cref="Schedule.EditInScene{T}"/>.</remarks>
public sealed partial class World
{
    private readonly Dictionary<uint, SceneEditing> _editsInScene = [];

    /// <summary>
    /// Every component the editor can edit in its Scene view, and what its button reads: each a plugin
    /// said, a Line's points (<see cref="LinePoints"/>) and a Spline's knots (<see cref="SplineKnots"/>).
    /// Engine thread.
    /// </summary>
    public IReadOnlyList<SceneEditable> EditableInScene =>
    [
        .. _editsInScene.Values.Select(editing => new SceneEditable(editing.Component, editing.Button)),
        .. LineEditable() is { } line ? [line] : Array.Empty<SceneEditable>(),
        .. SplineEditable() is { } spline ? [spline] : Array.Empty<SceneEditable>(),
    ];

    /// <summary>
    /// The bytes of <paramref name="component"/> on <paramref name="entity"/> as they are now, for the
    /// editor to edit in its Scene view: null where it edits no such component there, or the entity
    /// carries none. Engine thread.
    /// </summary>
    public byte[]? SceneEditBytes(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();
        if (IsLine(component))
        {
            return LineEditBytes(entity, component);
        }

        if (IsSpline(component))
        {
            return SplineEditBytes(entity, component);
        }

        if (!_editsInScene.TryGetValue(component.Value, out SceneEditing? editing) || !ComponentsOf(entity).Contains(component))
        {
            return null;
        }

        var bytes = new byte[editing.Size];
        ReadComponent(entity, component, bytes);
        return bytes;
    }

    /// <summary>
    /// Says the handles of <paramref name="component"/>, as <paramref name="bytes"/> hold it, into
    /// <paramref name="handles"/>, emptied first, as its plugin says
    /// (<see cref="Schedule.EditInScene{T}"/>): false where none says, or it threw, which is logged.
    /// Engine thread.
    /// </summary>
    public bool SceneHandles(ulong entity, ComponentId component, ReadOnlySpan<byte> bytes, SceneEditHandles handles)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(handles);
        handles.Clear();
        if (IsLine(component))
        {
            return LineHandles(entity, component, bytes, handles);
        }

        if (IsSpline(component))
        {
            return SplineHandles(entity, component, bytes, handles);
        }

        if (!_editsInScene.TryGetValue(component.Value, out SceneEditing? editing) || bytes.Length != editing.Size)
        {
            return false;
        }

        try
        {
            editing.Handles(this, entity, bytes, handles);
            return true;
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            handles.Clear();
            Log.Write(LogSeverity.Warning, "editor", $"{NameOf(component)}'s handles could not be said: {failed.Message}");
            return false;
        }
    }

    /// <summary>
    /// <paramref name="component"/> as <paramref name="from"/> holds it, changed as its plugin says
    /// <paramref name="edit"/> changes it (<see cref="Schedule.EditInScene{T}"/>), and nothing
    /// written: null where none says, or it threw, which is logged. Engine thread.
    /// </summary>
    public byte[]? SceneEdited(ulong entity, ComponentId component, ReadOnlySpan<byte> from, in SceneEdit edit)
    {
        ThrowIfDisposed();
        if (IsLine(component))
        {
            return LineEdited(from, edit);
        }

        if (IsSpline(component))
        {
            return SplineEdited(entity, component, from, edit);
        }

        if (!_editsInScene.TryGetValue(component.Value, out SceneEditing? editing) || from.Length != editing.Size)
        {
            return null;
        }

        try
        {
            return editing.Edited(this, entity, from, edit);
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            Log.Write(LogSeverity.Warning, "editor", $"{NameOf(component)} could not be edited in the Scene view: {failed.Message}");
            return null;
        }
    }

    internal void EditsInScene(SceneEditing editing) => _editsInScene[editing.Component.Value] = editing;

    internal void ForgetEditInScene(ComponentId component) => _editsInScene.Remove(component.Value);

    /// <summary>What a plugin said a component is edited by: its button, its size, and its two delegates over its bytes.</summary>
    internal sealed record SceneEditing(
        ComponentId Component,
        string Button,
        int Size,
        SceneEditingHandles Handles,
        SceneEditingEdited Edited);

    /// <summary>A component's handles, said of its bytes.</summary>
    internal delegate void SceneEditingHandles(World world, ulong entity, ReadOnlySpan<byte> bytes, SceneEditHandles into);

    /// <summary>A component's bytes, changed by one edit.</summary>
    internal delegate byte[] SceneEditingEdited(World world, ulong entity, ReadOnlySpan<byte> from, SceneEdit edit);
}
