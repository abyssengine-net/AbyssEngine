using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Which tool the Scene panel's handle is: Move, Rotate, Scale or Rect, on W, E, R and T.</summary>
public enum SceneTool
{
    /// <summary>Arrows along the axes, squares across two of them: what is picked moves.</summary>
    Move,

    /// <summary>A circle about each axis, and one round the view: what is picked turns.</summary>
    Rotate,

    /// <summary>An axis ending in a cube each, and a cube in the middle: what is picked grows and shrinks.</summary>
    Scale,

    /// <summary>
    /// A rectangle round what is picked, in the plane it lies in: its corners and sides resize it,
    /// just outside a corner turns it, its inside moves it, and its pivot moves. See <see cref="SceneRect"/>.
    /// </summary>
    Rect,
}

/// <summary>Where the handle is: the pivot mode, on Z.</summary>
public enum PivotMode
{
    /// <summary>At the middle of everything picked draws.</summary>
    Center,

    /// <summary>Where the entity picked last is.</summary>
    Pivot,
}

/// <summary>How the handle is turned: the pivot rotation, on X.</summary>
public enum PivotRotation
{
    /// <summary>As the entity picked last is turned.</summary>
    Local,

    /// <summary>As the world is.</summary>
    Global,
}

/// <summary>A part of the handle that can be held.</summary>
public enum HandlePart
{
    /// <summary>No part.</summary>
    None,

    /// <summary>The X axis: its arrow, its circle or its cube.</summary>
    X,

    /// <summary>The Y axis.</summary>
    Y,

    /// <summary>The Z axis.</summary>
    Z,

    /// <summary>The square across X and Y, which moves along both.</summary>
    PlaneXY,

    /// <summary>The square across Y and Z.</summary>
    PlaneYZ,

    /// <summary>The square across Z and X.</summary>
    PlaneZX,

    /// <summary>The circle round the view, which turns about the way the camera looks.</summary>
    View,

    /// <summary>
    /// What moves freely: the square in the middle with Shift held, which moves across the view; the
    /// inside of the circles, which turns any way; the cube in the middle, which scales evenly.
    /// </summary>
    Free,

    /// <summary>The Rect tool's bottom left corner. The Rect tool's parts come last, in this order.</summary>
    RectBottomLeft,

    /// <summary>Its bottom right corner.</summary>
    RectBottomRight,

    /// <summary>Its top right corner.</summary>
    RectTopRight,

    /// <summary>Its top left corner.</summary>
    RectTopLeft,

    /// <summary>Its bottom side.</summary>
    RectBottom,

    /// <summary>Its right side.</summary>
    RectRight,

    /// <summary>Its top side.</summary>
    RectTop,

    /// <summary>Its left side.</summary>
    RectLeft,

    /// <summary>Just outside a corner, which turns it.</summary>
    RectTurn,

    /// <summary>Its inside, which moves it.</summary>
    RectInside,

    /// <summary>Its pivot.</summary>
    RectPivot,
}

/// <summary>What a <see cref="HandleStroke"/> is.</summary>
public enum StrokeKind
{
    /// <summary>A line through its points.</summary>
    Line,

    /// <summary>The shape with no dent its points are the corners of, filled.</summary>
    Fill,

    /// <summary>The triangles from its first point to each two after it, filled: a slice of a circle, which may be more than half of one.</summary>
    Fan,
}

/// <summary>Something of a handle drawn on the screen.</summary>
/// <param name="Kind">A line, or a shape filled.</param>
/// <param name="Points">Where, from the view's top-left corner, down being down.</param>
/// <param name="Color">Red, green, blue and alpha, each from zero to one.</param>
/// <param name="Width">How wide a line is, in pixels.</param>
public readonly record struct HandleStroke(StrokeKind Kind, IReadOnlyList<Vector2> Points, Vector4 Color, float Width = 0f);

/// <summary>Where a handle is in the world, and how it is turned.</summary>
/// <param name="Position">Where its middle is.</param>
/// <param name="Rotation">How its axes are turned from the world's.</param>
public readonly record struct HandleFrame(Vector3 Position, Quaternion Rotation);

/// <summary>
/// The handles the Scene panel's Move, Rotate and Scale tools draw over what is picked: what is
/// drawn, which part is under the pointer, and what a drag of one does to each entity picked.
/// </summary>
/// <remarks>
/// <para>
/// <b>A handle is eighty pixels</b>, wherever it is: its size in the world is what eighty pixels
/// are at its depth (see <see cref="SceneLens.Across"/>).
/// </para>
/// <para>
/// <b>The part nearest the pointer, within five pixels, is held by a press</b>, the later of two as
/// near in the order the parts are laid out: a square before an arrow, so the arrow wins; the inside
/// of the circles before anything, at five pixels however near, so any circle wins. A circle counts
/// a third as far as it is, so it is easy to take.
/// </para>
/// <para>
/// <b>What is moved is the topmost of what is picked</b>: what is under something else picked moves
/// with it already. Each is moved in the world by what the handle did and written back as its own
/// transform, from its parent.
/// </para>
/// </remarks>
public sealed class SceneHandles
{
    /// <summary>How near the pointer a part must be to be held, in pixels.</summary>
    public const float PickDistance = 5f;

    /// <summary>How wide a handle's lines are, in pixels.</summary>
    public const float LineWidth = 2f;

    /// <summary>The X axis's color, a red.</summary>
    public static readonly Vector4 XColor = new(219f / 255f, 62f / 255f, 29f / 255f, 0.93f);

    /// <summary>The Y axis's color, a green.</summary>
    public static readonly Vector4 YColor = new(154f / 255f, 243f / 255f, 72f / 255f, 0.93f);

    /// <summary>The Z axis's color, a blue.</summary>
    public static readonly Vector4 ZColor = new(58f / 255f, 122f / 255f, 248f / 255f, 0.93f);

    /// <summary>The color for what is in the middle.</summary>
    public static readonly Vector4 CenterColor = new(0.8f, 0.8f, 0.8f, 0.93f);

    /// <summary>The color for the part held, a yellow.</summary>
    public static readonly Vector4 SelectedColor = new(246f / 255f, 242f / 255f, 50f / 255f, 0.89f);

    /// <summary>The color for the parts not held while one is.</summary>
    public static readonly Vector4 DisabledColor = new(0.5f, 0.5f, 0.5f, 0.5f);

    /// <summary>How much more a part under the pointer shows: its alpha a third more.</summary>
    private static readonly Vector4 HoverIntensity = new(1f, 1f, 1f, 1.33f);

    /// <summary>How much wider a line under the pointer is.</summary>
    private const float HoverWidth = 1f;

    /// <summary>How much bigger a cone or a cube under the pointer is.</summary>
    private const float HoverScale = 1.05f;

    /// <summary>The circle inside the rotation handle.</summary>
    private static readonly Vector4 FreeRotateColor = new(0f, 0f, 0f, 0.3f);

    /// <summary>What fills it under the pointer or held.</summary>
    private static readonly Vector4 DimmingColor = new(0f, 0f, 0f, 0.078f);

    /// <summary>
    /// Where an axis pointing away starts fading, and where it has faded: 25 and 15 degrees from the
    /// way the camera looks at it; and pointing at the camera, 170 and 175.
    /// </summary>
    private static readonly float FadeAwayStart = MathF.Cos(25f * MathF.PI / 180f);

    private static readonly float FadeAwayEnd = MathF.Cos(15f * MathF.PI / 180f);

    private static readonly float FadeTowardStart = MathF.Cos(170f * MathF.PI / 180f);

    private static readonly float FadeTowardEnd = MathF.Cos(175f * MathF.PI / 180f);

    /// <summary>Past this much faded, an axis is not drawn and cannot be held.</summary>
    private const float FadeThreshold = 0.6f;

    /// <summary>How far an arrow's line goes, in handles.</summary>
    private const float ArrowLine = 0.9f;

    /// <summary>
    /// How big an arrow's cone is, in handles: its base half that size behind where it is and 0.4 of
    /// it out from the middle, its tip 0.7 of it ahead.
    /// </summary>
    private const float ConeSize = 0.2f;

    /// <summary>How big a square across two axes is, in handles.</summary>
    private const float PlaneSize = 0.25f;

    /// <summary>How big the square in the middle is, in handles, from its middle to its side.</summary>
    private const float FreeMoveSize = 0.15f;

    /// <summary>How big the circle round the view is, in handles.</summary>
    private const float ViewDiscSize = 1.1f;

    /// <summary>How far a circle counts as being from the pointer, of how far it is.</summary>
    private const float GrabZone = 0.3f;

    /// <summary>How many degrees a circle turns for a handle's length dragged along it.</summary>
    private const float DegreesPerHandle = 30f;

    /// <summary>How big the cube at the end of an axis is, in handles.</summary>
    private const float AxisCube = 0.1f;

    /// <summary>How big the cube in the middle is, in handles.</summary>
    private const float CenterCube = 0.15f;

    /// <summary>How square to its plane a ray must be to move an arrow along it.</summary>
    private const float MinRayConstraintDot = 0.05f;

    /// <summary>How many straight lines a circle is drawn with.</summary>
    private const int CircleSteps = 64;

    private static readonly Vector3[] Axes = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];

    private Drag? _drag;

    private SceneRect.Drag? _rect;

    /// <summary>What is picked, and which last, as the Rect tool was last asked where its rectangle is.</summary>
    private IReadOnlyList<HandlePlacement> _rectPlaced = [];

    private ulong _rectActive;

    /// <summary>What the Rect tool moves, which a pivot moved by hand is kept for.</summary>
    private ulong[] _rectMoved = [];

    /// <summary>Where the Rect tool's pivot was moved to by hand, as <see cref="SceneRect.Of"/> takes it; null for none.</summary>
    private Vector2? _rectPivot;

    /// <summary>The corner a turn is under the pointer at, or held at.</summary>
    private int _turnCorner;

    /// <summary>Which tool the handle is; W, E, R and T choose it. It starts at Move.</summary>
    public SceneTool Tool { get; set; } = SceneTool.Move;

    /// <summary>Where the handle is; Z changes it. It starts at Center.</summary>
    public PivotMode Pivot { get; set; } = PivotMode.Center;

    /// <summary>How the handle is turned; X changes it. It starts at Local.</summary>
    public PivotRotation Space { get; set; } = PivotRotation.Local;

    /// <summary>The part under the pointer, which a press takes; none while one is held.</summary>
    public HandlePart Hover { get; private set; }

    /// <summary>The part held, or none.</summary>
    public HandlePart Held => _drag?.Part ?? _rect?.Part ?? HandlePart.None;

    /// <summary>Whether a part is held.</summary>
    public bool Dragging => _drag is not null || _rect is not null;

    /// <summary>What a drag that is going on started from: each entity it moves, as it was. Empty with none.</summary>
    public IReadOnlyList<Placed> Before => _drag?.Before ?? _rect?.Before.Placed ?? [];

    /// <summary>What a drag of the Rect tool that is going on started from; nothing with none.</summary>
    public RectState RectBefore => _rect?.Before ?? RectState.None;

    /// <summary>Whether a drag of the Rect tool has begun moving what it holds; see <see cref="SceneRect.Drag.Moving"/>.</summary>
    public bool RectMoving => _rect?.Moving ?? false;

    /// <summary>
    /// What a drag of the Rect tool that is going on does, which names it: <c>resize</c>,
    /// <c>rotate</c>, <c>move</c>, or <c>move the pivot of</c>.
    /// </summary>
    public string RectDone => _rect?.Part switch
    {
        HandlePart.RectTurn => "rotate",
        HandlePart.RectInside => "move",
        HandlePart.RectPivot => "move the pivot of",
        _ => "resize",
    };

    /// <summary>Changes the tool, as W, E, R and T do; not while a part is held.</summary>
    public void Choose(SceneTool tool)
    {
        if (!Dragging)
        {
            Tool = tool;
        }
    }

    /// <summary>Puts the handle at the other place, as Z does; not while a part is held.</summary>
    public void TogglePivot()
    {
        if (!Dragging)
        {
            Pivot = Pivot == PivotMode.Center ? PivotMode.Pivot : PivotMode.Center;
            _rectPivot = null;
        }
    }

    /// <summary>Turns the handle the other way, as X does; not while a part is held.</summary>
    public void ToggleSpace()
    {
        if (!Dragging)
        {
            Space = Space == PivotRotation.Local ? PivotRotation.Global : PivotRotation.Local;
        }
    }

    /// <summary>
    /// Where the handle is for <paramref name="placements"/>, <paramref name="active"/> being the
    /// entity picked last; while a part is held, where the drag has taken it. Null with nothing a
    /// handle can move.
    /// </summary>
    /// <remarks>
    /// The Rect tool's rectangle depends on the camera as well, so it is found where the camera is
    /// given, from what this was given last: see <see cref="Rect"/>. A pivot it was given by hand is
    /// forgotten once something else is picked.
    /// </remarks>
    public HandleFrame? Frame(IReadOnlyList<HandlePlacement> placements, ulong active)
    {
        ArgumentNullException.ThrowIfNull(placements);

        if (_rect is null)
        {
            ulong[] moved = [.. placements.Where(placement => !placement.UnderPicked).Select(placement => placement.Entity).Order()];
            if (!moved.SequenceEqual(_rectMoved))
            {
                _rectMoved = moved;
                _rectPivot = null;
            }

            _rectPlaced = placements;
            _rectActive = active;
        }

        return _drag is { } drag ? drag.Now
            : _rect is { } rect ? new HandleFrame(rect.Now.Center, Quaternion.Identity)
            : FrameOf(Tool, Pivot, Space, placements, active);
    }

    /// <summary>
    /// The Rect tool's rectangle round what <see cref="Frame"/> was given last, seen by
    /// <paramref name="camera"/>; while it is held, where the drag has taken it. Null with nothing it
    /// can go round.
    /// </summary>
    public RectShape? Rect(FlyCamera camera) =>
        _rect is { } rect ? rect.Now : SceneRect.Of(_rectPlaced, _rectActive, Pivot, _rectPivot, camera);

    /// <summary>
    /// Which way the Rect tool's corner or side under the pointer, or held, makes it bigger on the
    /// screen, for the cursor; null for any other part, or another tool.
    /// </summary>
    public Vector2? Resizes(FlyCamera camera, Vector2 size)
    {
        HandlePart part = Held != HandlePart.None ? Held : Hover;
        return Tool == SceneTool.Rect && Rect(camera) is { } rect ? SceneRect.Resizes(rect, camera, size, part) : null;
    }

    /// <summary>
    /// Where a handle goes: at the middle of the box round everything picked draws, an entity that
    /// draws nothing counting as where it is, or at the entity picked last; turned as that is, or as
    /// the world is. A scale handle on one entity alone is turned as it is, whichever.
    /// </summary>
    public static HandleFrame? FrameOf(SceneTool tool, PivotMode pivot, PivotRotation space, IReadOnlyList<HandlePlacement> placements, ulong active)
    {
        ArgumentNullException.ThrowIfNull(placements);

        int moved = placements.Count(placement => !placement.UnderPicked);
        if (moved == 0)
        {
            return null;
        }

        HandlePlacement lead = placements[^1];
        foreach (HandlePlacement placement in placements)
        {
            if (placement.Entity == active)
            {
                lead = placement;
            }
        }

        Vector3 position = pivot == PivotMode.Pivot ? lead.World.Translation : Middle(placements);
        Quaternion rotation = space == PivotRotation.Local || (tool == SceneTool.Scale && moved == 1)
            ? RotationOf(lead.World)
            : Quaternion.Identity;

        return new HandleFrame(position, rotation);
    }

    /// <summary>
    /// The middle of the box round what <paramref name="placements"/> draw, one that draws nothing
    /// counting as where it is: where <see cref="PivotMode.Center"/> puts the handle.
    /// </summary>
    private static Vector3 Middle(IReadOnlyList<HandlePlacement> placements)
    {
        var low = new Vector3(float.PositiveInfinity);
        var high = new Vector3(float.NegativeInfinity);

        foreach (HandlePlacement placement in placements)
        {
            low = Vector3.Min(low, placement.Bounded ? placement.Low : placement.World.Translation);
            high = Vector3.Max(high, placement.Bounded ? placement.High : placement.World.Translation);
        }

        return (low + high) / 2f;
    }

    /// <summary>
    /// How something is turned, from where it is in the world: its axes, each made one long, the X
    /// axis turned round where a negative scale mirrors it, as glam takes a rotation out of one.
    /// None where an axis has no length.
    /// </summary>
    /// <remarks>glam 0.32.1, MIT OR Apache-2.0, <c>src/f32/affine3a.rs:305-328</c>, <c>to_scale_rotation_translation</c>.</remarks>
    public static Quaternion RotationOf(Affine affine)
    {
        float x = affine.X.Length();
        float y = affine.Y.Length();
        float z = affine.Z.Length();

        if (!(x > 1e-12f && y > 1e-12f && z > 1e-12f))
        {
            return Quaternion.Identity;
        }

        Vector3 right = affine.X / x;
        Vector3 up = affine.Y / y;
        Vector3 back = affine.Z / z;

        if (Vector3.Dot(Vector3.Cross(affine.X, affine.Y), affine.Z) < 0f)
        {
            right = -right;
        }

        var turned = new Matrix4x4(
            right.X, right.Y, right.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            back.X, back.Y, back.Z, 0f,
            0f, 0f, 0f, 1f);

        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(turned));
    }

    /// <summary>
    /// Finds the part under <paramref name="at"/>, which a press takes: the nearest within five
    /// pixels. None while one is held. See the class's notes.
    /// </summary>
    /// <param name="frame">Where the handle is.</param>
    /// <param name="camera">The Scene panel's camera.</param>
    /// <param name="size">The view's size.</param>
    /// <param name="at">Where the pointer is, from the view's top-left corner.</param>
    /// <param name="shift">Whether Shift is held, which puts a square that moves across the view in the middle of the move handle.</param>
    public HandlePart Point(HandleFrame frame, FlyCamera camera, Vector2 size, Vector2 at, bool shift)
    {
        if (Tool == SceneTool.Rect)
        {
            (Hover, _turnCorner) = !Dragging && Rect(camera) is { } rect ? SceneRect.Pick(rect, camera, size, at) : (HandlePart.None, _turnCorner);
            return Hover;
        }

        Hover = !Dragging ? Lay(frame, camera, size, shift, at, null) : HandlePart.None;
        return Hover;
    }

    /// <summary>Forgets the part under the pointer, as when the pointer is not over the view.</summary>
    public void PointNowhere() => Hover = HandlePart.None;

    /// <summary>What is drawn of the handle at <paramref name="frame"/>, in the order it is drawn.</summary>
    /// <param name="frame">Where the handle is.</param>
    /// <param name="camera">The Scene panel's camera.</param>
    /// <param name="size">The view's size.</param>
    /// <param name="shift">Whether Shift is held.</param>
    public IReadOnlyList<HandleStroke> Draw(HandleFrame frame, FlyCamera camera, Vector2 size, bool shift)
    {
        var strokes = new List<HandleStroke>();
        if (Tool == SceneTool.Rect)
        {
            if (Rect(camera) is { } rect)
            {
                SceneRect.Draw(rect, camera, size, Held != HandlePart.None ? Held : Hover, _turnCorner, strokes);
            }

            return strokes;
        }

        Lay(frame, camera, size, shift, null, strokes);
        return strokes;
    }

    /// <summary>
    /// Takes <paramref name="part"/> at <paramref name="at"/>, to drag what is picked by it. False,
    /// taking nothing, where it cannot be taken there: a square seen edge on, or nothing to move.
    /// </summary>
    /// <param name="part">The part pressed: <see cref="Hover"/>.</param>
    /// <param name="at">Where the pointer is.</param>
    /// <param name="frame">Where the handle is.</param>
    /// <param name="placements">What is picked, as the engine placed it; what is under something else picked is not moved.</param>
    /// <param name="camera">The Scene panel's camera.</param>
    /// <param name="size">The view's size.</param>
    /// <param name="shift">Whether Shift is held: the square in the middle, rather than the squares across two axes.</param>
    public bool Begin(HandlePart part, Vector2 at, HandleFrame frame, IReadOnlyList<HandlePlacement> placements, FlyCamera camera, Vector2 size, bool shift)
    {
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(camera);

        if (Tool == SceneTool.Rect)
        {
            if (Dragging || Rect(camera) is not { } rect || SceneRect.Drag.Take(part, rect, placements, at, camera, size) is not { } taken)
            {
                return false;
            }

            _rect = taken;
            Hover = HandlePart.None;
            return true;
        }

        HandlePlacement[] moved = [.. placements.Where(placement => !placement.UnderPicked)];
        float handle = SceneLens.Across(camera, frame.Position, size, SceneGizmos.HandlePixels);

        if (Dragging || part == HandlePart.None || moved.Length == 0 || handle <= 0f)
        {
            return false;
        }

        var drag = new Drag(Tool, part, frame, moved, at, handle, shift, Octant(frame, camera));

        if (!drag.Take(camera, size))
        {
            return false;
        }

        _drag = drag;
        Hover = HandlePart.None;
        return true;
    }

    /// <summary>
    /// Takes the drag to <paramref name="at"/>, and gives each entity it moves the transform that puts
    /// it where the handle has taken it. None when nothing is held.
    /// </summary>
    /// <param name="at">Where the pointer is.</param>
    /// <param name="camera">The Scene panel's camera.</param>
    /// <param name="size">The view's size.</param>
    /// <param name="snap">
    /// The steps the drag snaps to, or null for none — asked afresh each frame, so Ctrl let go of
    /// halfway lets it go free. Snapped, what is picked first lands on a step as the Inspector has it,
    /// the rest moved with it: its Position on a multiple of <see cref="SnapSteps.Move"/> along each
    /// axis it is moved along that lies along one of its parent's, and by whole steps along one that
    /// does not; its turn about a circle's axis on a multiple of <see cref="SnapSteps.Rotate"/>
    /// degrees; its scale along an axis on one of <see cref="SnapSteps.Scale"/>, and scaled evenly, its
    /// largest. The inside of the circles turns it free.
    /// </param>
    public IReadOnlyList<Placed> DragTo(Vector2 at, FlyCamera camera, Vector2 size, SnapSteps? snap = null)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return _drag is { } drag ? drag.To(at, camera, size, Pivot, Space, snap) : [];
    }

    /// <summary>
    /// Takes a drag of the Rect tool to <paramref name="at"/>, and gives what it does: each entity's
    /// transform, and each sprite's size and pivot it changes. Nothing done when nothing is held.
    /// </summary>
    /// <param name="at">Where the pointer is.</param>
    /// <param name="camera">The Scene panel's camera.</param>
    /// <param name="size">The view's size.</param>
    /// <param name="shift">Whether Shift is held: proportions kept, or a turn in steps of fifteen degrees.</param>
    /// <param name="alt">Whether Alt is held: resized about the pivot.</param>
    /// <param name="scale">Whether Space is held: a sprite resized by its scale, as anything else is, rather than by its size.</param>
    /// <param name="snap">
    /// The steps a move and a turn snap to, as <see cref="DragTo"/> has them, or null for none; a
    /// turn snapped lands on its step rather than Shift's fifteen degrees. A resize is not snapped.
    /// </param>
    public RectState DragRectTo(Vector2 at, FlyCamera camera, Vector2 size, bool shift, bool alt, bool scale = false, SnapSteps? snap = null)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return _rect is { } rect ? rect.To(at, camera, size, shift, alt, scale, snap) : RectState.None;
    }

    /// <summary>Lets go of the part held, keeping where the Rect tool's pivot was moved to.</summary>
    public void End()
    {
        if (_rect?.MovedPivot is { } moved)
        {
            _rectPivot = moved;
        }

        _drag = null;
        _rect = null;
    }

    /// <summary>Lets go of the part held as Escape does, leaving the Rect tool's pivot where it was.</summary>
    public void Cancel()
    {
        _drag = null;
        _rect = null;
    }

    /// <summary>The color of an axis, X, Y or Z by its number.</summary>
    public static Vector4 AxisColor(int axis) => axis switch
    {
        0 => XColor,
        1 => YColor,
        _ => ZColor,
    };

    /// <summary>Which side of each axis the camera is on, as a sign each, as the squares across two axes face it.</summary>
    private static Vector3 Octant(HandleFrame frame, FlyCamera camera)
    {
        Vector3 view = ViewIn(frame, camera);
        return new Vector3(view.X > 0.01f ? -1f : 1f, view.Y > 0.01f ? -1f : 1f, view.Z > 0.01f ? -1f : 1f);
    }

    /// <summary>The way the camera looks at the handle, in the handle's own space.</summary>
    private static Vector3 ViewIn(HandleFrame frame, FlyCamera camera)
    {
        Vector3 toward = frame.Position - camera.Position;
        if (toward.LengthSquared() <= 0f)
        {
            return Vector3.Transform(-Vector3.UnitZ, camera.Rotation);
        }

        return Vector3.Transform(Vector3.Normalize(toward), Quaternion.Inverse(frame.Rotation));
    }

    /// <summary>How far faded an axis is for the way it points from the camera.</summary>
    private static float Faded(Vector3 view, Vector3 axis)
    {
        float dot = Vector3.Dot(view, axis);
        return MathF.Max(InverseLerp(FadeAwayStart, FadeAwayEnd, dot), InverseLerp(FadeTowardStart, FadeTowardEnd, dot));
    }

    private static float InverseLerp(float from, float to, float value) =>
        from == to ? 0f : Math.Clamp((value - from) / (to - from), 0f, 1f);

    /// <summary>A color faded toward nothing by <paramref name="fade"/>.</summary>
    private static Vector4 Fade(Vector4 color, float fade) => Vector4.Lerp(color, Vector4.Zero, fade);

    /// <summary>A color as it shows under the pointer.</summary>
    private static Vector4 Lit(Vector4 color) => Vector4.Clamp(color * HoverIntensity, Vector4.Zero, Vector4.One);

    /// <summary>
    /// Lays the handle out: what it draws, into <paramref name="strokes"/> when there are any, and the
    /// part nearest <paramref name="at"/> when there is a point, the later of two as near.
    /// </summary>
    private HandlePart Lay(HandleFrame frame, FlyCamera camera, Vector2 size, bool shift, Vector2? at, List<HandleStroke>? strokes)
    {
        ArgumentNullException.ThrowIfNull(camera);

        float handle = SceneLens.Across(camera, frame.Position, size, SceneGizmos.HandlePixels);
        if (handle <= 0f || Vector3.DistanceSquared(camera.Position, frame.Position) <= 0f)
        {
            return HandlePart.None;
        }

        var layout = new Layout(this, frame, camera, size, handle, at, strokes);

        switch (Tool)
        {
            case SceneTool.Move:
                layout.Move(_drag?.Free ?? shift, _drag?.Octant ?? Octant(frame, camera));
                break;
            case SceneTool.Rotate:
                layout.Rotate();
                break;
            default:
                layout.Scale();
                break;
        }

        return layout.Nearest;
    }

    /// <summary>One laying out of the handle; see <see cref="Lay"/>.</summary>
    private sealed class Layout(
        SceneHandles handles,
        HandleFrame frame,
        FlyCamera camera,
        Vector2 size,
        float handle,
        Vector2? at,
        List<HandleStroke>? strokes)
    {
        private readonly Vector3 _view = ViewIn(frame, camera);
        private float _nearest = float.PositiveInfinity;

        /// <summary>The part nearest the point, within <see cref="PickDistance"/>, or none.</summary>
        public HandlePart Nearest { get; private set; }

        private HandlePart Held => handles.Held;

        private HandlePart Hover => handles.Hover;

        private bool IsHot => handles._drag is not null;

        private Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, camera.Rotation);

        /// <summary>The move handle: the squares, then the arrows, then the square in the middle with Shift.</summary>
        public void Move(bool free, Vector3 octant)
        {
            float[] faded = [.. Axes.Select((axis, i) => Held == AxisPart(i) ? 0f : Faded(_view, axis))];

            if (!free)
            {
                for (int i = 0; i < 3; i++)
                {
                    HandlePart part = PlanePart(i);
                    if (IsHot && Held != part)
                    {
                        continue;
                    }

                    float fade = IsHot ? 0f : MathF.Max(faded[i], faded[(i + 1) % 3]);
                    if (fade > FadeThreshold)
                    {
                        continue;
                    }

                    Plane(i, part, fade, octant);
                }
            }

            foreach (int i in BackToFront())
            {
                if (faded[i] > FadeThreshold)
                {
                    continue;
                }

                Arrow(i, faded[i]);
            }

            if (free && (Held == HandlePart.Free || !IsHot))
            {
                FreeSquare();
            }
        }

        /// <summary>The rotation handle: the inside, the three circles, and the circle round the view.</summary>
        public void Rotate()
        {
            if (!IsHot || Held == HandlePart.Free)
            {
                Vector4 color = Held == HandlePart.Free ? SelectedColor : Hover == HandlePart.Free ? Lit(FreeRotateColor) : FreeRotateColor;
                float width = LineWidth + (Hover == HandlePart.Free ? HoverWidth : 0f);
                IReadOnlyList<Vector2> circle = ScreenCircle(handle);

                if (Hover == HandlePart.Free || Held == HandlePart.Free)
                {
                    Add(StrokeKind.Fill, circle, DimmingColor);
                }

                Add(StrokeKind.Line, Closed(circle), color, width);

                if (at is { } point && SceneLens.ToScreen(camera, frame.Position, size) is { } middle && circle.Count > 0)
                {
                    float radius = Vector2.Distance(middle, circle[0]);
                    float from = Vector2.Distance(point, middle);
                    Offer(HandlePart.Free, (from < radius ? 0f : from - radius) + PickDistance);
                }
            }

            for (int i = 0; i < 3; i++)
            {
                Disc(AxisPart(i), Vector3.Transform(Axes[i], frame.Rotation), handle, AxisColor(i), true);
            }

            if (IsHot)
            {
                Add(StrokeKind.Line, Closed(ScreenCircle(handle)), DisabledColor, LineWidth);
            }

            if (!IsHot || Held == HandlePart.View)
            {
                Disc(HandlePart.View, Forward, handle * ViewDiscSize, CenterColor, false);
            }
        }

        /// <summary>The scale handle: the three axes and their cubes, then the cube in the middle.</summary>
        public void Scale()
        {
            Drag? drag = handles._drag;

            foreach (int i in BackToFront())
            {
                HandlePart part = AxisPart(i);
                float fade = IsHot ? 0f : Faded(_view, Axes[i]);
                if (fade > FadeThreshold)
                {
                    continue;
                }

                Vector4 color = Fade(AxisColor(i), Hover == part || Held == part ? 0f : fade);
                if (IsHot && Held != part)
                {
                    color = DisabledColor;
                }

                if (Held == HandlePart.Free)
                {
                    color = SelectedColor;
                }

                (color, float width) = Shown(part, color);

                // Held, the axis is as long as what it has scaled by; the cube in the middle held, all
                // of them are.
                float length = handle * (drag is null ? 1f : Held == HandlePart.Free ? drag.Scale.X : Held == part ? drag.Scale[i] : 1f);
                Vector3 direction = Vector3.Transform(Axes[i], frame.Rotation);
                Vector3 cube = frame.Position + (direction * length);
                float side = handle * AxisCube * (Hover == part ? HoverScale : 1f);

                Line(part, frame.Position, frame.Position + (direction * (length - (side / 2f))), color, width);
                Cube(part, cube, side, color);
            }

            if (!IsHot || Held == HandlePart.Free)
            {
                (Vector4 color, _) = Shown(HandlePart.Free, CenterColor);
                Cube(HandlePart.Free, frame.Position, handle * CenterCube * (Hover == HandlePart.Free ? HoverScale : 1f), color);
            }
        }

        /// <summary>The axes, back to front as the camera sees them, so the nearest is drawn last.</summary>
        private IEnumerable<int> BackToFront() => new[] { 0, 1, 2 }.OrderByDescending(i => _view[i]);

        /// <summary>One square across two axes, in the side of each the camera is on.</summary>
        private void Plane(int i, HandlePart part, float fade, Vector3 octant)
        {
            int first = i;
            int second = (i + 1) % 3;
            int normal = (i + 2) % 3;

            Vector4 color = Fade(AxisColor(normal), Hover == part || Held == part ? 0f : fade);
            float face = Held == part ? 0.8f : Hover == part ? 0.4f : 0.1f;
            if (Held == part)
            {
                color = SelectedColor;
            }

            Vector3 along = Vector3.Transform(Axes[first] * octant[first], frame.Rotation) * (handle * PlaneSize);
            Vector3 across = Vector3.Transform(Axes[second] * octant[second], frame.Rotation) * (handle * PlaneSize);
            Vector3 corner = frame.Position;

            if (Project([corner, corner + along, corner + along + across, corner + across]) is not { } square)
            {
                return;
            }

            Add(StrokeKind.Fill, square, color with { W = color.W * face });

            (Vector4 edge, float width) = Shown(part, color);
            Add(StrokeKind.Line, Closed(square), edge, width);

            if (at is { } point)
            {
                Offer(part, ScreenShapes.ToShape(point, square));
            }
        }

        /// <summary>One arrow: a line out to nine tenths of a handle, and a cone past it.</summary>
        private void Arrow(int i, float fade)
        {
            HandlePart part = AxisPart(i);
            Vector4 color = Fade(AxisColor(i), Hover == part || Held == part ? 0f : fade);

            if (IsHot && Held != part)
            {
                color = DisabledColor;
            }

            if (Held == PlanePart(i) || Held == PlanePart((i + 2) % 3))
            {
                color = SelectedColor;
            }

            (color, float width) = Shown(part, color);

            Vector3 direction = Vector3.Transform(Axes[i], frame.Rotation);
            Line(part, frame.Position, frame.Position + (direction * (handle * ArrowLine)), color, width);

            float cone = handle * ConeSize * (Hover == part ? HoverScale : 1f);
            Cone(part, frame.Position + (direction * handle), direction, cone, color);
        }

        /// <summary>The square in the middle, which Shift puts there: it faces the camera.</summary>
        private void FreeSquare()
        {
            (Vector4 color, float width) = Shown(HandlePart.Free, CenterColor);
            Vector3 right = Vector3.Transform(Vector3.UnitX, camera.Rotation) * (handle * FreeMoveSize);
            Vector3 up = Vector3.Transform(Vector3.UnitY, camera.Rotation) * (handle * FreeMoveSize);
            Vector3 middle = frame.Position;

            if (Project([middle - right - up, middle + right - up, middle + right + up, middle - right + up]) is not { } square)
            {
                return;
            }

            Add(StrokeKind.Line, Closed(square), color, width);

            if (at is { } point)
            {
                Offer(HandlePart.Free, ScreenShapes.ToShape(point, square));
            }
        }

        /// <summary>
        /// One circle of the rotation handle: about an axis, the half toward the camera unless it is
        /// held or faces the camera; held, with the turn so far as a slice of it.
        /// </summary>
        private void Disc(HandlePart part, Vector3 normal, float radius, Vector4 baseColor, bool frontHalf)
        {
            bool cut = frontHalf && MathF.Abs(Vector3.Dot(Forward, normal)) <= 0.999f;
            (Vector4 color, float width) = Shown(part, baseColor);

            if (Held == part && handles._drag is { } drag)
            {
                Pie(drag, normal, radius);
            }

            IReadOnlyList<IReadOnlyList<Vector2>> runs;
            if (Held == part || !cut)
            {
                runs = Circle(normal, radius, Vector3.Zero, 360f);
            }
            else
            {
                Vector3 from = Vector3.Normalize(Vector3.Cross(normal, Forward));
                runs = Circle(normal, radius, from, 180f);
            }

            foreach (IReadOnlyList<Vector2> run in runs)
            {
                Add(StrokeKind.Line, run, color, width);
            }

            if (at is { } point && !IsHot)
            {
                float nearest = runs.Count == 0 ? float.PositiveInfinity : runs.Min(run => ScreenShapes.ToRun(point, run));
                Offer(part, nearest * GrabZone);
            }
        }

        /// <summary>The turn a held circle has made: a line to where it was taken and to where it is now, and the slice between, faint.</summary>
        private void Pie(Drag drag, Vector3 normal, float radius)
        {
            Vector3 from = drag.Grab - frame.Position;
            if (from.LengthSquared() <= 0f)
            {
                return;
            }

            from = Vector3.Normalize(from);
            float turned = -MathF.Sign(drag.Turned) * Repeat(MathF.Abs(drag.Turned), 360f);
            Vector3 to = Vector3.Transform(from, Quaternion.CreateFromAxisAngle(normal, turned * MathF.PI / 180f));
            Vector4 fill = SelectedColor with { W = SelectedColor.W * 0.2f };

            for (int revolution = 0; revolution < (int)(MathF.Abs(drag.Turned) / 360f); revolution++)
            {
                foreach (IReadOnlyList<Vector2> whole in Circle(normal, radius, from, 360f))
                {
                    if (whole.Count > 2)
                    {
                        Add(StrokeKind.Fan, [Middle(), .. whole], fill);
                    }
                }
            }

            foreach (IReadOnlyList<Vector2> slice in Circle(normal, radius, from, turned))
            {
                if (slice.Count > 1)
                {
                    Add(StrokeKind.Fan, [Middle(), .. slice], fill);
                }
            }

            Line(HandlePart.None, frame.Position, frame.Position + (from * radius), SelectedColor, LineWidth);
            Line(HandlePart.None, frame.Position, frame.Position + (to * radius), SelectedColor, LineWidth);
        }

        private Vector2 Middle() => SceneLens.ToScreen(camera, frame.Position, size) ?? Vector2.Zero;

        /// <summary>A part's color and line width: held, the selected yellow; under the pointer, lit and a pixel wider.</summary>
        private (Vector4 Color, float Width) Shown(HandlePart part, Vector4 color)
        {
            if (Held == part)
            {
                return (SelectedColor, LineWidth);
            }

            return Hover == part ? (Lit(color), LineWidth + HoverWidth) : (color, LineWidth);
        }

        /// <summary>A line of the handle, offered for the part it belongs to.</summary>
        private void Line(HandlePart part, Vector3 from, Vector3 to, Vector4 color, float width)
        {
            if (SceneLens.Segment(camera, from, to, size) is not { } seen)
            {
                return;
            }

            Add(StrokeKind.Line, [seen.From, seen.To], color, width);

            if (at is { } point && part != HandlePart.None)
            {
                Offer(part, ScreenShapes.ToSegment(point, seen.From, seen.To));
            }
        }

        /// <summary>An arrow's cone: its base half its size behind where it is and 0.4 of it out from the middle, its tip 0.7 of it ahead.</summary>
        private void Cone(HandlePart part, Vector3 middle, Vector3 direction, float cone, Vector4 color)
        {
            (Vector3 across, Vector3 other) = Across(direction);
            var corners = new List<Vector3> { middle + (direction * (0.7f * cone)) };
            Vector3 baseMiddle = middle - (direction * (0.5f * cone));

            for (int k = 0; k < 16; k++)
            {
                float angle = k * MathF.PI / 8f;
                corners.Add(baseMiddle + (((across * MathF.Cos(angle)) + (other * MathF.Sin(angle))) * (0.4f * cone)));
            }

            if (Project(corners) is not { } seen)
            {
                return;
            }

            IReadOnlyList<Vector2> hull = ScreenShapes.Hull(seen);
            Add(StrokeKind.Fill, hull, color);

            if (at is { } point)
            {
                Offer(part, ScreenShapes.ToShape(point, hull));
            }
        }

        /// <summary>A cube turned as the handle is, <paramref name="side"/> across.</summary>
        private void Cube(HandlePart part, Vector3 middle, float side, Vector4 color)
        {
            var corners = new List<Vector3>(8);
            for (int k = 0; k < 8; k++)
            {
                var corner = new Vector3((k & 1) == 0 ? -0.5f : 0.5f, (k & 2) == 0 ? -0.5f : 0.5f, (k & 4) == 0 ? -0.5f : 0.5f);
                corners.Add(middle + Vector3.Transform(corner * side, frame.Rotation));
            }

            if (Project(corners) is not { } seen)
            {
                return;
            }

            IReadOnlyList<Vector2> hull = ScreenShapes.Hull(seen);
            Add(StrokeKind.Fill, hull, color);

            if (at is { } point)
            {
                Offer(part, ScreenShapes.ToShape(point, hull));
            }
        }

        /// <summary>
        /// A circle about <paramref name="normal"/>, from <paramref name="from"/> round through
        /// <paramref name="degrees"/>, as the runs of it in front of the near plane.
        /// </summary>
        private List<IReadOnlyList<Vector2>> Circle(Vector3 normal, float radius, Vector3 from, float degrees)
        {
            if (from.LengthSquared() <= 0f)
            {
                from = Across(normal).Across;
            }

            var runs = new List<IReadOnlyList<Vector2>>();
            var run = new List<Vector2>();
            int steps = Math.Max(2, (int)MathF.Ceiling(CircleSteps * MathF.Abs(degrees) / 360f));

            for (int k = 0; k <= steps; k++)
            {
                float angle = degrees * k / steps * MathF.PI / 180f;
                Vector3 point = frame.Position + (Vector3.Transform(from, Quaternion.CreateFromAxisAngle(normal, angle)) * radius);

                if (SceneLens.ToScreen(camera, point, size) is { } seen)
                {
                    run.Add(seen);
                }
                else if (run.Count > 0)
                {
                    runs.Add(run);
                    run = [];
                }
            }

            if (run.Count > 0)
            {
                runs.Add(run);
            }

            return runs;
        }

        /// <summary>A circle facing the camera, <paramref name="radius"/> across in the world where the handle is, on the screen.</summary>
        private IReadOnlyList<Vector2> ScreenCircle(float radius)
        {
            if (SceneLens.ToScreen(camera, frame.Position, size) is not { } middle
                || SceneLens.ToScreen(camera, frame.Position + (Vector3.Transform(Vector3.UnitX, camera.Rotation) * radius), size) is not { } edge)
            {
                return [];
            }

            float pixels = Vector2.Distance(middle, edge);
            var points = new List<Vector2>(CircleSteps);
            for (int k = 0; k < CircleSteps; k++)
            {
                float angle = k * MathF.PI * 2f / CircleSteps;
                points.Add(middle + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * pixels));
            }

            return points;
        }

        private static IReadOnlyList<Vector2> Closed(IReadOnlyList<Vector2> points) => points.Count == 0 ? points : [.. points, points[0]];

        /// <summary>Every point on the screen, or null where any is not in front of the near plane.</summary>
        private List<Vector2>? Project(IReadOnlyList<Vector3> points)
        {
            var seen = new List<Vector2>(points.Count);
            foreach (Vector3 point in points)
            {
                if (SceneLens.ToScreen(camera, point, size) is not { } at)
                {
                    return null;
                }

                seen.Add(at);
            }

            return seen;
        }

        private void Add(StrokeKind kind, IReadOnlyList<Vector2> points, Vector4 color, float width = 0f)
        {
            if (points.Count > 0)
            {
                strokes?.Add(new HandleStroke(kind, points, color, width));
            }
        }

        /// <summary>Offers a part at a distance from the point: the nearest within five pixels, the later of two as near.</summary>
        private void Offer(HandlePart part, float distance)
        {
            if (distance <= PickDistance && distance <= _nearest)
            {
                _nearest = distance;
                Nearest = part;
            }
        }
    }

    /// <summary>The part for an axis by its number.</summary>
    private static HandlePart AxisPart(int axis) => axis switch
    {
        0 => HandlePart.X,
        1 => HandlePart.Y,
        _ => HandlePart.Z,
    };

    /// <summary>The square that starts at an axis, by its number: X's across X and Y, Y's across Y and Z, Z's across Z and X.</summary>
    private static HandlePart PlanePart(int axis) => axis switch
    {
        0 => HandlePart.PlaneXY,
        1 => HandlePart.PlaneYZ,
        _ => HandlePart.PlaneZX,
    };

    /// <summary>Two directions square to each other and to <paramref name="direction"/>.</summary>
    private static (Vector3 Across, Vector3 Other) Across(Vector3 direction)
    {
        Vector3 helper = MathF.Abs(direction.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 across = Vector3.Normalize(Vector3.Cross(direction, helper));
        return (across, Vector3.Cross(direction, across));
    }

    private static float Repeat(float value, float length) => value - (MathF.Floor(value / length) * length);

    /// <summary>
    /// How far along <paramref name="direction"/> from <paramref name="origin"/> the pointer has gone
    /// from <paramref name="from"/> to <paramref name="to"/>, as the line looks on the screen, in
    /// lengths of the direction.
    /// </summary>
    internal static float LineTranslation(Vector2 from, Vector2 to, Vector3 origin, Vector3 direction, FlyCamera camera, Vector2 size)
    {
        // Toward the camera, the far end is taken the other way, so it is not behind it.
        float invert = Vector3.Dot(direction, Vector3.Transform(-Vector3.UnitZ, camera.Rotation)) < 0f ? -1f : 1f;

        if (SceneLens.ToScreen(camera, origin, size) is not { } start
            || SceneLens.ToScreen(camera, origin + (direction * invert), size) is not { } end
            || start == end)
        {
            return 0f;
        }

        return (Parameter(to, start, end) - Parameter(from, start, end)) * invert;
    }

    /// <summary>Where <paramref name="point"/> falls along the line from <paramref name="start"/> to <paramref name="end"/>, in its lengths.</summary>
    private static float Parameter(Vector2 point, Vector2 start, Vector2 end) =>
        -(Vector2.Dot(start - point, end - start) / (end - start).LengthSquared());

    /// <summary>
    /// Where the pointer's ray meets the line through <paramref name="origin"/> along
    /// <paramref name="direction"/>, by a plane through the line facing the camera; null where the
    /// ray runs nearly along that plane.
    /// </summary>
    internal static Vector3? OnLine(Vector2 at, Vector3 origin, Vector3 direction, FlyCamera camera, Vector2 size)
    {
        Vector3 tangent = Vector3.Cross(direction, camera.Position - origin);
        Vector3 normal = Vector3.Cross(direction, tangent);
        if (normal.LengthSquared() <= 0f)
        {
            return null;
        }

        normal = Vector3.Normalize(normal);
        (Vector3 Origin, Vector3 Direction) ray = SceneLens.Ray(camera, at, size);

        if (!(Vector3.Dot(ray.Direction, normal) > MinRayConstraintDot) || Meet(ray, normal, origin) is not { } point)
        {
            return null;
        }

        float along = Vector3.Dot(direction, point - origin) / direction.LengthSquared();
        return float.IsFinite(along) ? origin + (direction * along) : null;
    }

    /// <summary>Where a ray first meets the plane through <paramref name="point"/> square to <paramref name="normal"/>, ahead of where it starts.</summary>
    private static Vector3? Meet((Vector3 Origin, Vector3 Direction) ray, Vector3 normal, Vector3 point)
    {
        normal = Vector3.Normalize(normal);
        float facing = Vector3.Dot(ray.Direction, normal);
        if (MathF.Abs(facing) < 1e-6f)
        {
            return null;
        }

        float along = Vector3.Dot(point - ray.Origin, normal) / facing;
        return along > 0f ? ray.Origin + (ray.Direction * along) : null;
    }

    /// <summary>A drag of one part, from where it was taken.</summary>
    private sealed class Drag
    {
        private readonly SceneTool _tool;
        private readonly HandleFrame _start;
        private readonly HandlePlacement[] _moved;
        private readonly Vector2 _startMouse;
        private readonly float _startHandle;

        // An arrow: the line it moves along, and where on it the pointer took it.
        private Vector3 _direction;
        private Vector3 _offset;
        private float _offsetHandle;
        private Vector3 _lastPosition;
        private Vector2 _lastMouse;

        // A square across two axes.
        private Vector3 _normal;
        private Vector3 _first;
        private Vector3 _second;
        private Vector2 _taken;

        // A circle: what it turns about, and how big it is.
        private Vector3 _axis;
        private float _radius;

        // The inside of the circles: where the pointer was last.
        private Vector2 _mouse;

        // A scale snapped: the step the first's own axes landed on, and which of them did.
        private float? _landStep;
        private bool[] _landed = [false, false, false];

        public Drag(SceneTool tool, HandlePart part, HandleFrame start, HandlePlacement[] moved, Vector2 at, float handle, bool free, Vector3 octant)
        {
            _tool = tool;
            Part = part;
            _start = start;
            Now = start;
            _moved = moved;
            _startMouse = at;
            _lastMouse = at;
            _mouse = at;
            _startHandle = handle;
            _lastPosition = start.Position;
            Free = free;
            Octant = octant;
            Before = [.. moved.Select(placement => new Placed(placement.Entity, placement.Translation, placement.Rotation, placement.Scale))];
        }

        public HandlePart Part { get; }

        /// <summary>Whether the move handle's middle square was there when it was taken.</summary>
        public bool Free { get; }

        /// <summary>Which side of each axis the squares were on when it was taken: they stay there while it is held.</summary>
        public Vector3 Octant { get; }

        /// <summary>Where the handle has been taken.</summary>
        public HandleFrame Now { get; private set; }

        /// <summary>Each entity moved, as it was.</summary>
        public Placed[] Before { get; }

        /// <summary>Where on a circle it was taken.</summary>
        public Vector3 Grab { get; private set; }

        /// <summary>How far a circle has been turned, in degrees.</summary>
        public float Turned { get; private set; }

        /// <summary>How much the scale handle has scaled along each of its axes.</summary>
        public Vector3 Scale { get; private set; } = Vector3.One;

        /// <summary>Takes the part where the pointer is; false where it cannot be.</summary>
        public bool Take(FlyCamera camera, Vector2 size)
        {
            return _tool switch
            {
                SceneTool.Move => TakeMove(camera, size),
                SceneTool.Rotate => TakeTurn(camera, size),
                _ => true,
            };
        }

        /// <summary>Moves the part to <paramref name="at"/>, snapped to <paramref name="snap"/>, and gives each entity its transform.</summary>
        public IReadOnlyList<Placed> To(Vector2 at, FlyCamera camera, Vector2 size, PivotMode pivot, PivotRotation space, SnapSteps? snap)
        {
            switch (_tool)
            {
                case SceneTool.Move:
                    Now = Now with { Position = MoveTo(at, camera, size) };
                    return snap is { } steps ? Landed(camera, steps.Move) : Moved(camera, size);
                case SceneTool.Rotate:
                    Now = Now with { Rotation = TurnTo(at, camera, size, snap?.Rotate) };
                    return Turn(pivot, space);
                default:
                    Scale = ScaleTo(at, camera, size);
                    _landStep = null;
                    if (snap is { } scaled)
                    {
                        Scale = ScaleLanded(Scale, scaled.Scale, pivot, space);
                    }

                    return Scaled(pivot, space);
            }
        }

        private bool TakeMove(FlyCamera camera, Vector2 size)
        {
            switch (Part)
            {
                case HandlePart.X or HandlePart.Y or HandlePart.Z:
                    _direction = Vector3.Transform(Axes[(int)Part - (int)HandlePart.X], _start.Rotation);
                    if (OnLine(_startMouse, _start.Position, _direction, camera, size) is { } point)
                    {
                        _offset = _start.Position - point;
                        _offsetHandle = SceneLens.Across(camera, point, size, SceneGizmos.HandlePixels);
                    }

                    return true;

                case HandlePart.PlaneXY or HandlePart.PlaneYZ or HandlePart.PlaneZX:
                    int first = (int)Part - (int)HandlePart.PlaneXY;
                    _first = Vector3.Transform(Axes[first], _start.Rotation);
                    _second = Vector3.Transform(Axes[(first + 1) % 3], _start.Rotation);
                    _normal = Vector3.Transform(Axes[(first + 2) % 3], _start.Rotation);

                    if (Meet(SceneLens.Ray(camera, _startMouse, size), _normal, _start.Position) is not { } hit)
                    {
                        return false;
                    }

                    _taken = new Vector2(Vector3.Dot(hit - _start.Position, _first), Vector3.Dot(hit - _start.Position, _second));
                    return true;

                default:
                    return true;
            }
        }

        /// <summary>Where the handle is moved to: along an arrow, across a square, or across the view.</summary>
        private Vector3 MoveTo(Vector2 at, FlyCamera camera, Vector2 size)
        {
            switch (Part)
            {
                case HandlePart.X or HandlePart.Y or HandlePart.Z:
                    if (OnLine(at, _start.Position, _direction, camera, size) is { } point)
                    {
                        float scaled = _offsetHandle > 0f ? SceneLens.Across(camera, point, size, SceneGizmos.HandlePixels) / _offsetHandle : 1f;
                        _lastPosition = point + (_offset * scaled);
                        _lastMouse = at;
                        return _lastPosition;
                    }

                    // The ray along the line, where a plane through it cannot be met: the pointer's
                    // way along it on the screen instead, from where it last was.
                    return _lastPosition + (_direction * LineTranslation(_lastMouse, at, _lastPosition, _direction, camera, size));

                case HandlePart.PlaneXY or HandlePart.PlaneYZ or HandlePart.PlaneZX:
                    if (Meet(SceneLens.Ray(camera, at, size), _normal, _start.Position) is not { } hit)
                    {
                        return Now.Position;
                    }

                    Vector2 moved = new Vector2(Vector3.Dot(hit - _start.Position, _first), Vector3.Dot(hit - _start.Position, _second)) - _taken;
                    return _start.Position + (_first * moved.X) + (_second * moved.Y);

                default:
                    // Across the view, at the depth it was taken at.
                    if (SceneLens.ToScreen(camera, _start.Position, size) is not { } screen)
                    {
                        return Now.Position;
                    }

                    Vector3 forward = Vector3.Transform(-Vector3.UnitZ, camera.Rotation);
                    return Meet(SceneLens.Ray(camera, screen + (at - _startMouse), size), forward, _start.Position) ?? Now.Position;
            }
        }

        /// <summary>
        /// Each entity moved by what the handle has moved, in the world: the first rounded to the
        /// decimals a pixel's worth of the drag has where the handle is, and the rest moved as far as
        /// it was.
        /// </summary>
        private Placed[] Moved(FlyCamera camera, Vector2 size)
        {
            Vector3 delta = Now.Position - _start.Position;
            float pixel = SceneLens.Across(camera, Now.Position, size, SceneGizmos.HandlePixels) / SceneGizmos.HandlePixels;
            var placed = new Placed[_moved.Length];

            for (int i = 0; i < _moved.Length; i++)
            {
                HandlePlacement each = _moved[i];
                Vector3 local = Local(each.Parent, delta);

                if (i == 0)
                {
                    local = Rounded(each, local, pixel);
                    delta = each.Parent.Direction(local);
                }

                placed[i] = Before[i] with { Translation = each.Translation + local };
            }

            return placed;
        }

        /// <summary>A move from a parent's space rounded to a pixel's worth there, each part that moved; one that did not is left as it was.</summary>
        private static Vector3 Rounded(HandlePlacement each, Vector3 local, float pixel)
        {
            Vector3 moved = each.Translation + local;
            float[] scale = [each.Parent.X.Length(), each.Parent.Y.Length(), each.Parent.Z.Length()];
            float[] parts = [moved.X, moved.Y, moved.Z];

            for (int k = 0; k < 3; k++)
            {
                if (MathF.Abs(local[k]) > 1e-6f && scale[k] > 0f)
                {
                    parts[k] = (float)Steps.Round(parts[k], pixel / scale[k]);
                }
                else
                {
                    parts[k] = each.Translation[k];
                }
            }

            return new Vector3(parts[0], parts[1], parts[2]) - each.Translation;
        }

        /// <summary>
        /// Each entity moved by what the handle has moved, snapped to <paramref name="step"/>: the first
        /// to where <see cref="LandMove"/> puts it, along each of the handle's axes it is moved along —
        /// across the view, each that lies across it — and the rest as far; the handle with them.
        /// </summary>
        private Placed[] Landed(FlyCamera camera, float step)
        {
            Vector3 forward = Vector3.Transform(-Vector3.UnitZ, camera.Rotation);
            Vector3[] axes = Part switch
            {
                HandlePart.X or HandlePart.Y or HandlePart.Z => [_direction],
                HandlePart.PlaneXY or HandlePart.PlaneYZ or HandlePart.PlaneZX => [_first, _second],

                // Across the view: an axis the view looks straight along is not moved along, and stays.
                _ => [.. Axes.Select(axis => Vector3.Transform(axis, _start.Rotation)).Where(axis => MathF.Abs(Vector3.Dot(axis, forward)) < 0.999f)],
            };

            (Vector3 first, Vector3 by) = LandMove(_moved[0], Now.Position - _start.Position, axes, step);
            Now = Now with { Position = _start.Position + by };
            var placed = new Placed[_moved.Length];
            placed[0] = Before[0] with { Translation = first };
            for (int i = 1; i < _moved.Length; i++)
            {
                placed[i] = Before[i] with { Translation = _moved[i].Translation + Local(_moved[i].Parent, by) };
            }

            return placed;
        }

        private bool TakeTurn(FlyCamera camera, Vector2 size)
        {
            if (Part is HandlePart.X or HandlePart.Y or HandlePart.Z or HandlePart.View)
            {
                Vector3 forward = Vector3.Transform(-Vector3.UnitZ, camera.Rotation);
                _axis = Part == HandlePart.View ? forward : Vector3.Transform(Axes[(int)Part - (int)HandlePart.X], _start.Rotation);
                _radius = _startHandle * (Part == HandlePart.View ? ViewDiscSize : 1f);
                bool cut = Part != HandlePart.View && MathF.Abs(Vector3.Dot(forward, _axis)) <= 0.999f;
                Grab = Nearest(_startMouse, _axis, _radius, cut, forward, camera, size);
            }

            return true;
        }

        /// <summary>The point of a circle nearest the pointer on the screen: of its half toward the camera where only that is shown.</summary>
        private Vector3 Nearest(Vector2 at, Vector3 normal, float radius, bool cut, Vector3 forward, FlyCamera camera, Vector2 size)
        {
            Vector3 from = cut ? Vector3.Normalize(Vector3.Cross(normal, forward)) : Across(normal).Across;
            float degrees = cut ? 180f : 360f;
            Vector3 best = _start.Position + (from * radius);
            float nearest = float.PositiveInfinity;

            for (int k = 0; k <= CircleSteps * 2; k++)
            {
                float angle = degrees * k / (CircleSteps * 2) * MathF.PI / 180f;
                Vector3 point = _start.Position + (Vector3.Transform(from, Quaternion.CreateFromAxisAngle(normal, angle)) * radius);

                if (SceneLens.ToScreen(camera, point, size) is { } seen && Vector2.Distance(seen, at) < nearest)
                {
                    nearest = Vector2.Distance(seen, at);
                    best = point;
                }
            }

            return best;
        }

        /// <summary>
        /// How the handle is turned: a circle by thirty degrees for each length of its radius the
        /// pointer goes along it where it was taken; the inside by a degree for each pixel the
        /// pointer goes, about the line across the way it went.
        /// </summary>
        private Quaternion TurnTo(Vector2 at, FlyCamera camera, Vector2 size, float? step)
        {
            if (Part == HandlePart.Free)
            {
                Vector2 moved = at - _mouse;
                _mouse = at;

                if (moved.LengthSquared() <= 0f)
                {
                    return Now.Rotation;
                }

                // The camera looks along its -Z: the line is across the way the pointer went, taken
                // this way round so the side toward the camera follows it.
                Vector3 axis = (Vector3.Transform(Vector3.UnitX, camera.Rotation) * moved.Y) + (Vector3.Transform(Vector3.UnitY, camera.Rotation) * moved.X);
                Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), moved.Length() * MathF.PI / 180f);
                return Quaternion.Normalize(turn * Now.Rotation);
            }

            Vector3 along = Vector3.Cross(_axis, _start.Position - Grab);
            if (along.LengthSquared() <= 0f)
            {
                return Now.Rotation;
            }

            Turned = LineTranslation(_startMouse, at, Grab, Vector3.Normalize(along), camera, size) / _radius * DegreesPerHandle;
            if (step is { } every)
            {
                // Turned the other way round the axis to the one it turns by.
                Turned = -LandTurn(_moved[0], _axis, -Turned, every);
            }

            return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(_axis, -Turned * MathF.PI / 180f) * _start.Rotation);
        }

        /// <summary>
        /// Each entity turned by what the handle has turned: about the handle's middle at the middle of
        /// what is picked, and each about itself at a pivot, about its own axes when the handle is
        /// turned as what is picked.
        /// </summary>
        private Placed[] Turn(PivotMode pivot, PivotRotation space)
        {
            Quaternion world = Now.Rotation * Quaternion.Inverse(_start.Rotation);
            Quaternion own = Quaternion.Inverse(_start.Rotation) * Now.Rotation;
            var placed = new Placed[_moved.Length];

            for (int i = 0; i < _moved.Length; i++)
            {
                HandlePlacement each = _moved[i];
                Quaternion was = RotationOf(each.World);
                Vector3 at = each.World.Translation;
                Quaternion turned;

                if (pivot == PivotMode.Center)
                {
                    at = _start.Position + Vector3.Transform(at - _start.Position, world);
                    turned = world * was;
                }
                else
                {
                    turned = space == PivotRotation.Local ? was * own : world * was;
                }

                Quaternion parent = RotationOf(each.Parent);
                placed[i] = Before[i] with
                {
                    Translation = pivot == PivotMode.Center ? Local(each.Parent, at - each.Parent.Translation) : each.Translation,
                    Rotation = Quaternion.Normalize(Quaternion.Inverse(parent) * Quaternion.Normalize(turned)),
                };
            }

            return placed;
        }

        /// <summary>
        /// How much the scale handle has scaled: an axis by its handle's length dragged along it, plus
        /// one; the cube in the middle evenly, by the pointer's way up and to the right.
        /// </summary>
        private Vector3 ScaleTo(Vector2 at, FlyCamera camera, Vector2 size)
        {
            if (Part == HandlePart.Free)
            {
                Vector3 diagonal = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, camera.Rotation) + Vector3.Transform(Vector3.UnitY, camera.Rotation));
                float even = (LineTranslation(_startMouse, at, _start.Position, diagonal, camera, size) / _startHandle) + 1f;
                return new Vector3(even);
            }

            int axis = (int)Part - (int)HandlePart.X;
            if (axis is < 0 or > 2)
            {
                return Scale;
            }

            Vector3 direction = Vector3.Transform(Axes[axis], _start.Rotation);
            Vector3 scaled = Vector3.One;
            scaled[axis] = 1f + (LineTranslation(_startMouse, at, _start.Position, direction, camera, size) / _startHandle);
            return scaled;
        }

        /// <summary>
        /// What the scale handle has scaled snapped to <paramref name="step"/>, for the first entity's
        /// scale to land on a multiple of it: along an axis, that of its own axes the axis scales; evenly,
        /// its largest, and each as large. One of nothing, which no scale lands, by whole steps.
        /// </summary>
        private Vector3 ScaleLanded(Vector3 by, float step, PivotMode pivot, PivotRotation space)
        {
            HandlePlacement first = _moved[0];
            Quaternion was = RotationOf(first.World);
            int[] order = Alignment(pivot == PivotMode.Pivot && space == PivotRotation.Local ? was : _start.Rotation, was);
            _landStep = step;
            _landed = [false, false, false];

            if (Part == HandlePart.Free)
            {
                int largest = 0;
                for (int k = 1; k < 3; k++)
                {
                    largest = MathF.Abs(first.Scale[k]) > MathF.Abs(first.Scale[largest]) ? k : largest;
                }

                float own = first.Scale[largest];
                if (!(MathF.Abs(own) > 1e-6f))
                {
                    _landStep = null;
                    return new Vector3(SnapSteps.Land(by.X, step));
                }

                for (int k = 0; k < 3; k++)
                {
                    _landed[k] = first.Scale[k] == own;
                }

                return new Vector3(SnapSteps.Land(own * by.X, step) / own);
            }

            int axis = (int)Part - (int)HandlePart.X;
            if (axis is < 0 or > 2)
            {
                _landStep = null;
                return by;
            }

            float scale = first.Scale[order[axis]];
            if (!(MathF.Abs(scale) > 1e-6f))
            {
                _landStep = null;
                by[axis] = SnapSteps.Land(by[axis], step);
                return by;
            }

            _landed[order[axis]] = true;
            by[axis] = SnapSteps.Land(scale * by[axis], step) / scale;
            return by;
        }

        /// <summary>
        /// Each entity scaled by what the handle has scaled: about the handle's middle, or each about
        /// itself at a pivot; along its own axes nearest the handle's.
        /// </summary>
        private Placed[] Scaled(PivotMode pivot, PivotRotation space)
        {
            var placed = new Placed[_moved.Length];

            for (int i = 0; i < _moved.Length; i++)
            {
                HandlePlacement each = _moved[i];
                Quaternion was = RotationOf(each.World);
                Vector3 point = pivot == PivotMode.Pivot ? each.World.Translation : _start.Position;
                Quaternion turned = pivot == PivotMode.Pivot && space == PivotRotation.Local ? was : _start.Rotation;

                Vector3 from = Vector3.Transform(each.World.Translation - point, Quaternion.Inverse(turned));
                Vector3 at = point + Vector3.Transform(from * Scale, turned);

                Vector3 scale = each.Scale;
                int[] order = Alignment(turned, was);
                for (int k = 0; k < 3; k++)
                {
                    scale[order[k]] *= Scale[k];
                }

                // Landed, the first's scale is the step's multiple exactly, as a factor of it leaves it near.
                for (int k = 0; i == 0 && _landStep is { } step && k < 3; k++)
                {
                    scale[k] = _landed[k] ? SnapSteps.Land(scale[k], step) : scale[k];
                }

                placed[i] = Before[i] with
                {
                    Translation = Local(each.Parent, at - each.Parent.Translation),
                    Scale = scale,
                };
            }

            return placed;
        }
    }

    /// <summary>
    /// Where a move by <paramref name="by"/> in the world, snapped to <paramref name="step"/>, puts
    /// <paramref name="first"/> in its parent's space, as the Inspector's Position has it: along each of
    /// <paramref name="axes"/> that lies along one of the parent's, on the multiple of the step nearest,
    /// at once; along one that does not, by the whole steps nearest. With the move in the world that
    /// takes it there.
    /// </summary>
    internal static (Vector3 Translation, Vector3 By) LandMove(HandlePlacement first, Vector3 by, IReadOnlyList<Vector3> axes, float step)
    {
        Vector3 local = Local(first.Parent, by);
        Vector3 landed = first.Translation;
        Vector3 across = Vector3.Zero;
        foreach (Vector3 axis in axes)
        {
            Vector3 along = Local(first.Parent, axis);
            if (!(along.LengthSquared() > 1e-12f))
            {
                continue;
            }

            along = Vector3.Normalize(along);
            float moved = Vector3.Dot(local, along);
            int lies = Lies(along);
            if (lies >= 0)
            {
                landed[lies] = SnapSteps.Land(first.Translation[lies] + (moved * along[lies]), step);
            }
            else
            {
                across += along * SnapSteps.Land(moved, step);
            }
        }

        Vector3 to = landed + across;
        return (to, first.Parent.Direction(to - first.Translation));
    }

    /// <summary>Which of the three axes a way of length one lies along; −1 for none.</summary>
    private static int Lies(Vector3 unit)
    {
        for (int k = 0; k < 3; k++)
        {
            if (MathF.Abs(unit[k]) > 0.9999f)
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>
    /// How far, in degrees, to turn <paramref name="first"/> about <paramref name="axis"/> in the
    /// world for about <paramref name="turn"/> degrees snapped to <paramref name="step"/>: so its own
    /// turn about the axis, as its parent has it, lands on a multiple of the step — for one turned about
    /// that axis alone, or about the world's up first, the Inspector's angle about it. One turned so
    /// that it has no turn about the axis to speak of turns by whole steps.
    /// </summary>
    internal static float LandTurn(HandlePlacement first, Vector3 axis, float turn, float step)
    {
        Vector3 own = Vector3.Transform(axis, Quaternion.Inverse(RotationOf(first.Parent)));
        Quaternion rotation = first.Rotation;
        float along = own.LengthSquared() > 1e-12f ? Vector3.Dot(new Vector3(rotation.X, rotation.Y, rotation.Z), Vector3.Normalize(own)) : 0f;
        if (!(own.LengthSquared() > 1e-12f) || (along * along) + (rotation.W * rotation.W) < 1e-8f)
        {
            return SnapSteps.Land(turn, step);
        }

        // Its turn about the axis — the twist of it, which a turn about the axis adds to — in (−180, 180].
        float twist = 2f * MathF.Atan2(along, rotation.W) * 180f / MathF.PI;
        twist = twist > 180f ? twist - 360f : twist <= -180f ? twist + 360f : twist;
        return SnapSteps.Land(twist + turn, step) - twist;
    }

    /// <summary>
    /// Which of its own axes each of the handle's is nearest: the order of three that keeps the
    /// least aligned pair best aligned.
    /// </summary>
    private static int[] Alignment(Quaternion handle, Quaternion own)
    {
        int[][] orders = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
        int[] best = orders[0];
        float bestScore = float.NegativeInfinity;

        foreach (int[] order in orders)
        {
            float score = float.PositiveInfinity;
            for (int k = 0; k < 3; k++)
            {
                float dot = MathF.Abs(Vector3.Dot(Vector3.Transform(Axes[k], handle), Vector3.Transform(Axes[order[k]], own)));
                score = MathF.Min(score, dot);
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = order;
            }
        }

        return best;
    }

    /// <summary>A way, or a point from the parent's origin, in the world, in the parent's own space.</summary>
    internal static Vector3 Local(Affine parent, Vector3 world)
    {
        Matrix4x4 linear = parent.Matrix with { M41 = 0f, M42 = 0f, M43 = 0f };
        return Matrix4x4.Invert(linear, out Matrix4x4 inverse) ? Vector3.TransformNormal(world, inverse) : world;
    }
}
