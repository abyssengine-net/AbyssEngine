using System.Globalization;
using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Rect tool's rectangle, in the world: its middle, the two directions its sides run along, half
/// its size along each, and its pivot, all in one plane.
/// </summary>
/// <param name="Center">Its middle.</param>
/// <param name="U">The direction its bottom and top run along, one long.</param>
/// <param name="V">The direction its sides run along, square to <paramref name="U"/>, one long.</param>
/// <param name="Half">Half its size along each, in world units.</param>
/// <param name="Pivot">Where it turns and is resized about, in its plane.</param>
/// <param name="Shown">How much it shows, from zero seen edge on to one seen square on.</param>
public readonly record struct RectShape(Vector3 Center, Vector3 U, Vector3 V, Vector2 Half, Vector3 Pivot, float Shown)
{
    /// <summary>The way its front faces: square to its plane.</summary>
    public Vector3 Normal => Vector3.Normalize(Vector3.Cross(U, V));

    /// <summary>Where a point of its plane, from its middle along <see cref="U"/> and <see cref="V"/>, is in the world.</summary>
    public Vector3 At(Vector2 plane) => Center + (U * plane.X) + (V * plane.Y);

    /// <summary>Where a point of the world is in its plane, from its middle along <see cref="U"/> and <see cref="V"/>.</summary>
    public Vector2 In(Vector3 world)
    {
        Vector3 from = world - Center;
        return new Vector2(Vector3.Dot(from, U), Vector3.Dot(from, V));
    }

    /// <summary>A corner, in its plane: bottom left, bottom right, top right, top left by number.</summary>
    public Vector2 Corner(int corner) => corner switch
    {
        0 => -Half,
        1 => new Vector2(Half.X, -Half.Y),
        2 => Half,
        _ => new Vector2(-Half.X, Half.Y),
    };

    /// <summary>The middle of a side, in its plane: bottom, right, top, left by number.</summary>
    public Vector2 Side(int side) => side switch
    {
        0 => new Vector2(0f, -Half.Y),
        1 => new Vector2(Half.X, 0f),
        2 => new Vector2(0f, Half.Y),
        _ => new Vector2(-Half.X, 0f),
    };
}

/// <summary>A sprite the Rect tool changes more of than its transform: its size, given or not, and its pivot.</summary>
/// <param name="Entity">The entity.</param>
/// <param name="Size">The size it is given; null where it is drawn at its image's.</param>
/// <param name="Anchor">Its pivot, Bevy's <c>Anchor</c>.</param>
public readonly record struct RectSprite(ulong Entity, Vector2? Size, Vector2 Anchor);

/// <summary>What a drag of the Rect tool has done: each entity's transform, and each sprite's size and pivot it changes.</summary>
/// <param name="Placed">The transforms.</param>
/// <param name="Sprites">The sprites whose size or pivot the drag changes.</param>
/// <param name="Sized">Whether the drag gives the sprites a size: a resize of sprites, which a sprite takes as its Size.</param>
/// <param name="Pivoted">Whether it moves a sprite's pivot.</param>
public sealed record RectState(IReadOnlyList<Placed> Placed, IReadOnlyList<RectSprite> Sprites, bool Sized = false, bool Pivoted = false)
{
    /// <summary>Nothing done.</summary>
    public static RectState None { get; } = new([], []);

    /// <summary>Whether two say the same of every entity.</summary>
    public bool Same(RectState other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Placed.SequenceEqual(other.Placed) && Sprites.SequenceEqual(other.Sprites);
    }
}

/// <summary>
/// The Rect tool: the rectangle round what is picked, in the plane it lies in, and what a drag of its
/// corners, its sides, its inside, the corners' outsides and its pivot does.
/// </summary>
/// <remarks>
/// <para>
/// <b>Its plane</b> is a sprite's own, the X and Y it is drawn across, however the camera looks; and
/// for anything else the plane of two of its own axes, the two the camera sees most of. What is
/// picked last decides it for all that is picked.
/// </para>
/// <para>
/// <b>Its size</b> is the box round what each picked draws itself, in that plane — a sprite's
/// rectangle, a mesh's box — or round what is under it where it draws nothing itself, or where it is
/// where nothing is drawn; together, one rectangle round them all.
/// </para>
/// <para>
/// <b>A resize</b> moves the side or the corner held, the opposite one staying, or the pivot with
/// Alt; Shift keeps the proportions. Each entity moves within the rectangle as its sides do, and is
/// stretched: a sprite by its size, whatever it is drawn as, its scale left as it is and what
/// follows its size on it — a 2D collider — following; everything else by its scale, and with Space
/// held a sprite too, its size left as the drag found it. <b>A turn</b>,
/// just outside a corner, turns about the pivot in the plane, Shift in steps of fifteen degrees.
/// <b>The inside</b> moves everything in the plane.
/// <b>The pivot</b> of one sprite picked moves its <c>Anchor</c>, the image staying where it is and
/// the sprite's position moving under it, and keeps to the nine named places when it comes near
/// one; of anything else, it moves where the tool turns and resizes about, until what is picked
/// changes.
/// </para>
/// <para>
/// The rectangle fades out as its plane turns edge on, and shows nothing and cannot be held past
/// a tenth of the way to square on.
/// </para>
/// </remarks>
public static class SceneRect
{
    /// <summary>How far from a dot at a corner or a side the pointer may be to hold it, in pixels.</summary>
    public const float DotPick = 7f;

    /// <summary>Half the size of a dot, in pixels.</summary>
    public const float DotHalf = 3.5f;

    /// <summary>How far beyond a corner, outside the rectangle, the pointer turns it, in pixels.</summary>
    public const float TurnReach = 20f;

    /// <summary>How big the pivot's circle is, in pixels, and how near it the pointer holds it.</summary>
    public const float PivotRadius = 7f;

    /// <summary>The least a drag scales a side by, so nothing is turned inside out or made nothing.</summary>
    public const float LeastScale = 0.01f;

    /// <summary>
    /// How far the pointer goes from where its inside was pressed, in pixels, before what is picked
    /// moves: a press let go of nearer is a click, which picks what is under it.
    /// </summary>
    public const float MoveSlack = 3f;

    /// <summary>How square on the plane must be seen, as a cosine, to show at all, and to show whole.</summary>
    private const float FadeFrom = 0.1f;

    private const float FadeTo = 0.25f;

    /// <summary>The rectangle's color, a blue.</summary>
    public static readonly Vector4 RectColor = new(0.48f, 0.73f, 1f, 0.95f);

    private static readonly Vector2[] Named =
    [
        new(-0.5f, -0.5f), new(0f, -0.5f), new(0.5f, -0.5f),
        new(-0.5f, 0f), new(0f, 0f), new(0.5f, 0f),
        new(-0.5f, 0.5f), new(0f, 0.5f), new(0.5f, 0.5f),
    ];

    /// <summary>
    /// The rectangle round <paramref name="placements"/>, seen by <paramref name="camera"/>: see the
    /// class's notes. Null with nothing to move, or with nothing of any size.
    /// </summary>
    /// <param name="placements">What is picked, as the engine placed it.</param>
    /// <param name="active">The entity picked last, whose plane it is.</param>
    /// <param name="pivot">Where the pivot is: where the entity picked last is, or the rectangle's middle.</param>
    /// <param name="held">
    /// A pivot moved by hand, where it was put within the rectangle: from its middle, minus one at its
    /// left or bottom side to one at its right or top, so it goes where the rectangle goes. Null for none.
    /// </param>
    /// <param name="camera">The Scene panel's camera.</param>
    public static RectShape? Of(IReadOnlyList<HandlePlacement> placements, ulong active, PivotMode pivot, Vector2? held, FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(camera);

        HandlePlacement[] moved = [.. placements.Where(placement => !placement.UnderPicked)];
        if (moved.Length == 0)
        {
            return null;
        }

        HandlePlacement lead = moved[^1];
        foreach (HandlePlacement placement in moved)
        {
            if (placement.Entity == active)
            {
                lead = placement;
            }
        }

        if (PlaneOf(lead, camera.Forward) is not (Vector3 u, Vector3 v))
        {
            return null;
        }

        Vector3 origin = lead.World.Translation;
        var low = new Vector2(float.PositiveInfinity);
        var high = new Vector2(float.NegativeInfinity);
        foreach (HandlePlacement placement in moved)
        {
            foreach (Vector3 point in Points(placement))
            {
                var along = new Vector2(Vector3.Dot(point - origin, u), Vector3.Dot(point - origin, v));
                low = Vector2.Min(low, along);
                high = Vector2.Max(high, along);
            }
        }

        Vector2 half = (high - low) / 2f;
        if (!(half.X > 1e-6f && half.Y > 1e-6f))
        {
            return null;
        }

        Vector2 middle = (low + high) / 2f;
        Vector3 center = origin + (u * middle.X) + (v * middle.Y);
        Vector3 normal = Vector3.Normalize(Vector3.Cross(u, v));

        // One sprite's pivot is where it is, which a drag of the circle moves; anything else's is
        // where the pivot mode puts it, or where it was put by hand.
        bool sprite = moved.Length == 1 && OwnPivot(lead);
        Vector3 at = sprite ? lead.World.Translation
            : held is { } within ? center + (u * within.X * half.X) + (v * within.Y * half.Y)
            : pivot == PivotMode.Pivot ? lead.World.Translation
            : center;
        at -= normal * Vector3.Dot(at - center, normal);

        Vector3 toward = camera.Flat ? camera.Forward : center - camera.Position;
        float facing = toward.LengthSquared() > 0f ? MathF.Abs(Vector3.Dot(Vector3.Normalize(toward), normal)) : 0f;
        float shown = Math.Clamp((facing - FadeFrom) / (FadeTo - FadeFrom), 0f, 1f);

        return new RectShape(center, u, v, half, at, shown);
    }

    /// <summary>
    /// The plane the rectangle of <paramref name="placement"/> lies in, as its two directions: a
    /// sprite's X and Y, or the two of its axes the camera, looking along <paramref name="forward"/>,
    /// sees most of. Null where it has no size along them.
    /// </summary>
    private static (Vector3 U, Vector3 V)? PlaneOf(HandlePlacement placement, Vector3 forward)
    {
        Vector3 x = placement.World.X;
        Vector3 y = placement.World.Y;
        Vector3 z = placement.World.Z;

        (Vector3 first, Vector3 second) = (x, y);
        if (!placement.Sprite.HasFlag(PlacedSprite.Sprite))
        {
            // The axis the camera looks along most is square to the plane.
            float[] along = [Facing(x, forward), Facing(y, forward), Facing(z, forward)];
            int normal = along[0] >= along[1] && along[0] >= along[2] ? 0 : along[1] >= along[2] ? 1 : 2;
            (first, second) = normal switch
            {
                0 => (y, z),
                1 => (z, x),
                _ => (x, y),
            };
        }

        if (!(first.LengthSquared() > 1e-12f && second.LengthSquared() > 1e-12f))
        {
            return null;
        }

        Vector3 u = Vector3.Normalize(first);
        Vector3 v = second - (u * Vector3.Dot(second, u));
        return v.LengthSquared() > 1e-12f ? (u, Vector3.Normalize(v)) : null;
    }

    /// <summary>Whether an entity is a sprite placed by a pivot of its own, which the Rect tool moves: not one drawing a slice, placed by the slice's.</summary>
    internal static bool OwnPivot(HandlePlacement placement) =>
        placement.Sprite.HasFlag(PlacedSprite.Sprite) && !placement.Sprite.HasFlag(PlacedSprite.Slice);

    private static float Facing(Vector3 axis, Vector3 forward) =>
        axis.LengthSquared() > 0f ? MathF.Abs(Vector3.Dot(Vector3.Normalize(axis), forward)) : 0f;

    /// <summary>The points of what an entity draws that bound it: its own box's corners, the box round what is under it, or where it is.</summary>
    private static IEnumerable<Vector3> Points(HandlePlacement placement)
    {
        if (placement.DrawsItself)
        {
            for (int corner = 0; corner < 8; corner++)
            {
                var sign = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                yield return placement.World.Point(placement.OwnCenter + (placement.OwnHalf * sign));
            }
        }
        else if (placement.Bounded)
        {
            for (int corner = 0; corner < 8; corner++)
            {
                yield return new Vector3(
                    (corner & 1) == 0 ? placement.Low.X : placement.High.X,
                    (corner & 2) == 0 ? placement.Low.Y : placement.High.Y,
                    (corner & 4) == 0 ? placement.Low.Z : placement.High.Z);
            }
        }
        else
        {
            yield return placement.World.Translation;
        }
    }

    /// <summary>The rectangle on the screen: its corners and the middles of its sides in order, and its pivot. Null where any is behind the camera.</summary>
    internal static (Vector2[] Corners, Vector2[] Sides, Vector2 Pivot)? Screen(RectShape rect, FlyCamera camera, Vector2 size)
    {
        var corners = new Vector2[4];
        var sides = new Vector2[4];
        for (int i = 0; i < 4; i++)
        {
            if (SceneLens.ToScreen(camera, rect.At(rect.Corner(i)), size) is not { } corner
                || SceneLens.ToScreen(camera, rect.At(rect.Side(i)), size) is not { } side)
            {
                return null;
            }

            corners[i] = corner;
            sides[i] = side;
        }

        return SceneLens.ToScreen(camera, rect.Pivot, size) is { } pivot ? (corners, sides, pivot) : null;
    }

    /// <summary>
    /// The part of the rectangle under <paramref name="at"/>: the pivot, a corner, a side, just
    /// outside a corner, or its inside, in that order; and which corner is nearest, for a turn.
    /// </summary>
    internal static (HandlePart Part, int Corner) Pick(RectShape rect, FlyCamera camera, Vector2 size, Vector2 at)
    {
        if (rect.Shown <= 0f || Screen(rect, camera, size) is not { } screen)
        {
            return (HandlePart.None, 0);
        }

        if (Vector2.Distance(at, screen.Pivot) <= PivotRadius)
        {
            return (HandlePart.RectPivot, 0);
        }

        int nearest = 0;
        for (int i = 1; i < 4; i++)
        {
            if (Vector2.DistanceSquared(at, screen.Corners[i]) < Vector2.DistanceSquared(at, screen.Corners[nearest]))
            {
                nearest = i;
            }
        }

        if (Vector2.Distance(at, screen.Corners[nearest]) <= DotPick)
        {
            return (CornerPart(nearest), nearest);
        }

        for (int side = 0; side < 4; side++)
        {
            if (ScreenShapes.ToSegment(at, screen.Corners[side], screen.Corners[(side + 1) % 4]) <= SceneHandles.PickDistance)
            {
                return (SidePart(side), nearest);
            }
        }

        float outside = ScreenShapes.ToShape(at, screen.Corners);
        if (outside > 0f && Vector2.Distance(at, screen.Corners[nearest]) <= TurnReach)
        {
            return (HandlePart.RectTurn, nearest);
        }

        return outside <= 0f ? (HandlePart.RectInside, nearest) : (HandlePart.None, nearest);
    }

    /// <summary>
    /// What is drawn of the rectangle: its outline, a dot at each corner and each side, its pivot, and
    /// an arc outside the corner a turn is under the pointer at; the part held or under the pointer
    /// lit.
    /// </summary>
    internal static void Draw(RectShape rect, FlyCamera camera, Vector2 size, HandlePart lit, int turnCorner, List<HandleStroke> strokes)
    {
        if (rect.Shown <= 0f || Screen(rect, camera, size) is not { } screen)
        {
            return;
        }

        Vector4 Faded(Vector4 color) => color with { W = color.W * rect.Shown };
        Vector4 line = Faded(RectColor);
        strokes.Add(new HandleStroke(StrokeKind.Line, [.. screen.Corners, screen.Corners[0]], line, 1.5f));

        for (int i = 0; i < 4; i++)
        {
            strokes.Add(Dot(screen.Corners[i], Faded(lit == CornerPart(i) ? SceneHandles.SelectedColor : RectColor)));
            strokes.Add(Dot(screen.Sides[i], Faded(lit == SidePart(i) ? SceneHandles.SelectedColor : RectColor)));
        }

        Vector4 pivot = Faded(lit == HandlePart.RectPivot ? SceneHandles.SelectedColor : RectColor);
        var ring = new Vector2[25];
        for (int step = 0; step < ring.Length; step++)
        {
            float angle = step * MathF.Tau / (ring.Length - 1);
            ring[step] = screen.Pivot + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * PivotRadius);
        }

        strokes.Add(new HandleStroke(StrokeKind.Line, ring, pivot, 2f));
        strokes.Add(Dot(screen.Pivot, pivot, 1.5f));

        if (lit == HandlePart.RectTurn)
        {
            // An arc round the corner, outside it: from the way one of its sides goes on past it to
            // the way the other does.
            Vector2 corner = screen.Corners[turnCorner];
            Vector2 one = corner - screen.Corners[(turnCorner + 3) % 4];
            Vector2 other = corner - screen.Corners[(turnCorner + 1) % 4];
            if (one.LengthSquared() > 0f && other.LengthSquared() > 0f)
            {
                float from = MathF.Atan2(one.Y, one.X);
                float through = MathF.IEEERemainder(MathF.Atan2(other.Y, other.X) - from, MathF.Tau);
                var arc = new Vector2[9];
                for (int step = 0; step < arc.Length; step++)
                {
                    float angle = from + (through * step / (arc.Length - 1));
                    arc[step] = corner + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (TurnReach * 0.75f));
                }

                strokes.Add(new HandleStroke(StrokeKind.Line, arc, Faded(SceneHandles.SelectedColor), 2f));
            }
        }
    }

    private static HandleStroke Dot(Vector2 at, Vector4 color, float half = DotHalf) => new(
        StrokeKind.Fill,
        [at + new Vector2(-half, -half), at + new Vector2(half, -half), at + new Vector2(half, half), at + new Vector2(-half, half)],
        color);

    /// <summary>The part a corner is, by number.</summary>
    internal static HandlePart CornerPart(int corner) => corner switch
    {
        0 => HandlePart.RectBottomLeft,
        1 => HandlePart.RectBottomRight,
        2 => HandlePart.RectTopRight,
        _ => HandlePart.RectTopLeft,
    };

    /// <summary>The part a side is, by number.</summary>
    internal static HandlePart SidePart(int side) => side switch
    {
        0 => HandlePart.RectBottom,
        1 => HandlePart.RectRight,
        2 => HandlePart.RectTop,
        _ => HandlePart.RectLeft,
    };

    /// <summary>Whether a part is one of the Rect tool's.</summary>
    public static bool IsRect(HandlePart part) => part >= HandlePart.RectBottomLeft;

    /// <summary>
    /// Which way a corner or a side held resizes, on the screen: the way the pointer goes to make it
    /// bigger, for the cursor; null for any other part.
    /// </summary>
    public static Vector2? Resizes(RectShape rect, FlyCamera camera, Vector2 size, HandlePart part)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (Screen(rect, camera, size) is not { } screen)
        {
            return null;
        }

        Vector2 middle = (screen.Corners[0] + screen.Corners[1] + screen.Corners[2] + screen.Corners[3]) / 4f;
        for (int i = 0; i < 4; i++)
        {
            // A corner along both its sides at once, whatever the rectangle's shape: from the
            // middle, a wide one's corner would be nearly across, and say a side's cursor.
            if (part == CornerPart(i))
            {
                Vector2 along = screen.Corners[i] - screen.Corners[(i + 3) % 4];
                Vector2 up = screen.Corners[i] - screen.Corners[(i + 1) % 4];
                return along.LengthSquared() > 0f && up.LengthSquared() > 0f
                    ? Vector2.Normalize(along) + Vector2.Normalize(up)
                    : screen.Corners[i] - middle;
            }

            if (part == SidePart(i))
            {
                return screen.Sides[i] - middle;
            }
        }

        return null;
    }

    /// <summary>A drag of the Rect tool, from the press to the release.</summary>
    internal sealed class Drag
    {
        private readonly HandlePlacement[] _moved;
        private readonly Vector2 _pressed;
        private readonly int _corner = -1;
        private readonly int _side = -1;
        private Vector2 _startPlane;

        /// <summary>The axis of the rectangle a move with Shift keeps to, zero for along its bottom, one for up its side; minus one for none yet.</summary>
        private int _kept = -1;

        private Drag(HandlePart part, RectShape start, HandlePlacement[] moved, Vector2 pressed, Vector2 startPlane, RectState before)
        {
            Part = part;
            Start = start;
            Now = start;
            _moved = moved;
            _pressed = pressed;
            _startPlane = startPlane;
            Before = before;
            Moving = part != HandlePart.RectInside;
            for (int i = 0; i < 4; i++)
            {
                _corner = part == CornerPart(i) ? i : _corner;
                _side = part == SidePart(i) ? i : _side;
            }
        }

        /// <summary>The part held.</summary>
        public HandlePart Part { get; }

        /// <summary>The rectangle as the drag found it.</summary>
        public RectShape Start { get; }

        /// <summary>The rectangle as the drag has taken it.</summary>
        public RectShape Now { get; private set; }

        /// <summary>What it started from.</summary>
        public RectState Before { get; }

        /// <summary>
        /// Whether it has begun moving what it holds: at once for every part but the inside, which
        /// waits until the pointer has gone <see cref="MoveSlack"/> pixels, as a click does not.
        /// </summary>
        public bool Moving { get; private set; }

        /// <summary>
        /// Where the pivot of what is not one sprite was moved to by a drag of it, within the
        /// rectangle, as <see cref="Of"/> takes it; null for none.
        /// </summary>
        public Vector2? MovedPivot { get; private set; }

        /// <summary>Whether this drag moves one sprite's pivot.</summary>
        private bool SpritePivot => Part == HandlePart.RectPivot && _moved.Length == 1 && OwnPivot(_moved[0]);

        /// <summary>Whether this drag resizes.</summary>
        private bool Resize => _corner >= 0 || _side >= 0;

        /// <summary>
        /// Takes <paramref name="part"/> of <paramref name="rect"/> at <paramref name="at"/>; null where
        /// the pointer's ray does not meet its plane, or nothing is moved.
        /// </summary>
        public static Drag? Take(HandlePart part, RectShape rect, IReadOnlyList<HandlePlacement> placements, Vector2 at, FlyCamera camera, Vector2 size)
        {
            HandlePlacement[] moved = [.. placements.Where(placement => !placement.UnderPicked)];
            if (moved.Length == 0 || !IsRect(part) || rect.Shown <= 0f || OnPlane(rect, camera, size, at) is not { } plane)
            {
                return null;
            }

            bool resize = part is >= HandlePart.RectBottomLeft and <= HandlePart.RectLeft;
            bool pivot = part == HandlePart.RectPivot && moved.Length == 1 && OwnPivot(moved[0]);
            RectSprite[] sprites = resize
                ? [.. moved.Where(each => each.Sprite.HasFlag(PlacedSprite.Sprite)).Select(Sprite)]
                : pivot ? [Sprite(moved[0])] : [];

            var before = new RectState(
                [.. moved.Select(each => new Placed(each.Entity, each.Translation, each.Rotation, each.Scale))],
                sprites,
                Sized: resize && sprites.Length > 0,
                Pivoted: pivot);
            return new Drag(part, rect, moved, at, plane, before);
        }

        private static RectSprite Sprite(HandlePlacement placement) =>
            new(placement.Entity, placement.Sprite.HasFlag(PlacedSprite.SizeGiven) ? placement.SpriteSize : null, placement.Anchor);

        /// <summary>Where the pointer's ray meets the rectangle's plane, in it; null where it does not.</summary>
        private static Vector2? OnPlane(RectShape rect, FlyCamera camera, Vector2 size, Vector2 at)
        {
            (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, size);
            Vector3 normal = rect.Normal;
            float across = Vector3.Dot(direction, normal);
            if (MathF.Abs(across) < 1e-6f)
            {
                return null;
            }

            float along = Vector3.Dot(rect.Center - origin, normal) / across;
            return float.IsFinite(along) ? rect.In(origin + (direction * along)) : null;
        }

        /// <summary>What the drag has done with the pointer at <paramref name="at"/>; see the class's notes.</summary>
        public RectState To(Vector2 at, FlyCamera camera, Vector2 size, bool shift, bool alt, bool scale = false, SnapSteps? snap = null)
        {
            if (OnPlane(Start, camera, size, at) is not { } plane)
            {
                return Before;
            }

            if (!Moving)
            {
                if (Vector2.Distance(at, _pressed) <= MoveSlack)
                {
                    return Before;
                }

                // From where the pointer is as it starts to move, so nothing jumps the slack.
                Moving = true;
                _startPlane = plane;
            }

            Vector2 moved = plane - _startPlane;
            if (Resize)
            {
                return Resized(moved, shift, alt, scale);
            }

            return Part switch
            {
                HandlePart.RectTurn => Turned(plane, shift, snap?.Rotate),
                HandlePart.RectInside => Moved(moved, shift, snap?.Move),
                HandlePart.RectPivot when SpritePivot => Pivoted(plane, camera, size),
                HandlePart.RectPivot => PivotOnly(plane, camera, size),
                _ => Before,
            };
        }

        private RectState Resized(Vector2 moved, bool shift, bool alt, bool byScale)
        {
            Vector2 handle = _corner >= 0 ? Start.Corner(_corner) : Start.Side(_side);
            Vector2 pivot = Start.In(Start.Pivot);
            Vector2 anchor = alt ? pivot : -handle;
            Vector2 now = handle + moved;

            Vector2 from = handle - anchor;
            Vector2 to = now - anchor;
            float Ratio(float was, float becomes) => MathF.Abs(was) > 1e-6f ? becomes / was : 1f;

            // A side stretches its way only, however the pointer goes.
            var scale = new Vector2(_side is 0 or 2 ? 1f : Ratio(from.X, to.X), _side is 1 or 3 ? 1f : Ratio(from.Y, to.Y));

            if (shift)
            {
                // Proportions kept: a corner along its diagonal, a side's stretch the other way too.
                float even = _corner >= 0 && from.LengthSquared() > 1e-12f
                    ? Vector2.Dot(to, from) / from.LengthSquared()
                    : _side is 0 or 2 ? scale.Y : scale.X;
                scale = new Vector2(even);
            }

            scale = Vector2.Max(scale, new Vector2(LeastScale));
            Vector3 anchorWorld = Start.At(anchor);
            Vector3 normal = Start.Normal;

            var placed = new List<Placed>(_moved.Length);
            var sprites = new List<RectSprite>(Before.Sprites.Count);
            foreach (HandlePlacement each in _moved)
            {
                Vector3 position = each.World.Translation;
                Vector3 offset = position - anchorWorld;
                float u = Vector3.Dot(offset, Start.U);
                float v = Vector3.Dot(offset, Start.V);
                Vector3 kept = offset - (Start.U * u) - (Start.V * v);
                Vector3 at = anchorWorld + kept + (Start.U * u * scale.X) + (Start.V * v * scale.Y);

                Vector3 factors = AlongOwnAxes(each, scale, normal);
                bool sprite = each.Sprite.HasFlag(PlacedSprite.Sprite);
                bool sized = sprite && !byScale;
                Vector3 grown = sized ? each.Scale : each.Scale * factors;
                placed.Add(new Placed(each.Entity, Local(each.Parent, at), each.Rotation, grown));

                if (sized)
                {
                    sprites.Add(new RectSprite(each.Entity, each.SpriteSize * new Vector2(factors.X, factors.Y), each.Anchor));
                }
                else if (sprite && Before.Sprites.FirstOrDefault(was => was.Entity == each.Entity) is { Entity: not 0 } was)
                {
                    // Scaled instead, with Space: its size as the drag found it, which a drag that sized
                    // it before Space was pressed gives back.
                    sprites.Add(was);
                }
            }

            // Every point of it from the point that stays, as far again as it is stretched.
            Now = Start with
            {
                Center = Start.At(anchor - (anchor * scale)),
                Half = Start.Half * scale,
                Pivot = Start.At(anchor + ((pivot - anchor) * scale)),
            };
            return Before with { Placed = placed, Sprites = sprites };
        }

        /// <summary>How much an entity's own axes are stretched by a stretch of <paramref name="scale"/> along the rectangle's directions: each axis as much as it lies along each.</summary>
        private Vector3 AlongOwnAxes(HandlePlacement each, Vector2 scale, Vector3 normal)
        {
            float Along(Vector3 axis)
            {
                if (!(axis.LengthSquared() > 1e-12f))
                {
                    return 1f;
                }

                Vector3 unit = Vector3.Normalize(axis);
                float u = Vector3.Dot(unit, Start.U);
                float v = Vector3.Dot(unit, Start.V);
                float n = Vector3.Dot(unit, normal);
                return (u * u * scale.X) + (v * v * scale.Y) + (n * n);
            }

            return new Vector3(Along(each.World.X), Along(each.World.Y), Along(each.World.Z));
        }

        private RectState Turned(Vector2 plane, bool shift, float? step)
        {
            Vector2 pivot = Start.In(Start.Pivot);
            Vector2 from = _startPlane - pivot;
            Vector2 to = plane - pivot;
            if (!(from.LengthSquared() > 1e-12f && to.LengthSquared() > 1e-12f))
            {
                return Before;
            }

            float angle = MathF.Atan2(to.Y, to.X) - MathF.Atan2(from.Y, from.X);
            if (step is { } every)
            {
                // Snapped, what was picked first lands its turn about the rectangle's normal on the step.
                angle = SceneHandles.LandTurn(_moved[0], Start.Normal, angle * 180f / MathF.PI, every) * MathF.PI / 180f;
            }
            else if (shift)
            {
                float fifteen = 15f * MathF.PI / 180f;
                angle = MathF.Round(angle / fifteen) * fifteen;
            }

            Quaternion turn = Quaternion.CreateFromAxisAngle(Start.Normal, angle);
            var placed = new List<Placed>(_moved.Length);
            foreach (HandlePlacement each in _moved)
            {
                Vector3 at = Start.Pivot + Vector3.Transform(each.World.Translation - Start.Pivot, turn);
                Quaternion parent = SceneHandles.RotationOf(each.Parent);
                Quaternion turned = Quaternion.Normalize(Quaternion.Inverse(parent) * turn * parent * each.Rotation);
                placed.Add(new Placed(each.Entity, Local(each.Parent, at), turned, each.Scale));
            }

            Now = Start with
            {
                Center = Start.Pivot + Vector3.Transform(Start.Center - Start.Pivot, turn),
                U = Vector3.Transform(Start.U, turn),
                V = Vector3.Transform(Start.V, turn),
            };
            return Before with { Placed = placed };
        }

        private RectState Moved(Vector2 moved, bool shift, float? step)
        {
            // Shift keeps to the axis it had gone furthest along when Shift went down.
            if (shift)
            {
                _kept = _kept >= 0 ? _kept : MathF.Abs(moved.X) > MathF.Abs(moved.Y) ? 0 : 1;
                moved = _kept == 0 ? moved with { Y = 0f } : moved with { X = 0f };
            }
            else
            {
                _kept = -1;
            }

            Vector3 by = (Start.U * moved.X) + (Start.V * moved.Y);
            Vector3? first = null;
            if (step is { } every)
            {
                // Snapped, what was picked first lands on the step along the rectangle's sides, or the one Shift keeps to.
                Vector3[] axes = !shift ? [Start.U, Start.V] : _kept == 0 ? [Start.U] : [Start.V];
                (Vector3 landed, by) = SceneHandles.LandMove(_moved[0], by, axes, every);
                first = landed;
            }

            var placed = new List<Placed>(_moved.Length);
            foreach (HandlePlacement each in _moved)
            {
                Vector3 to = first is { } landed && placed.Count == 0 ? landed : Local(each.Parent, each.World.Translation + by);
                placed.Add(new Placed(each.Entity, to, each.Rotation, each.Scale));
            }

            Now = Start with { Center = Start.Center + by, Pivot = Start.Pivot + by };
            return Before with { Placed = placed };
        }

        private RectState Pivoted(Vector2 plane, FlyCamera camera, Vector2 size)
        {
            HandlePlacement sprite = _moved[0];
            if (!(sprite.SpriteSize.X > 0f && sprite.SpriteSize.Y > 0f) || !Matrix4x4.Invert(sprite.World.Matrix, out Matrix4x4 toLocal))
            {
                return Before;
            }

            // Where the pointer is on the sprite, from where its pivot is; kept to one of the nine
            // named places where the pointer is near where that is on the screen.
            Vector3 local = Vector3.Transform(Start.At(plane), toLocal);
            Vector2 anchor = sprite.Anchor + (new Vector2(local.X, local.Y) / sprite.SpriteSize);
            Vector2 bottomLeft = -((sprite.Anchor + new Vector2(0.5f)) * sprite.SpriteSize);
            foreach (Vector2 named in Named)
            {
                Vector2 place = bottomLeft + ((named + new Vector2(0.5f)) * sprite.SpriteSize);
                if (SceneLens.ToScreen(camera, sprite.World.Point(new Vector3(place, 0f)), size) is { } there
                    && SceneLens.ToScreen(camera, Start.At(plane), size) is { } pointer
                    && Vector2.Distance(there, pointer) <= DotPick)
                {
                    anchor = named;
                }
            }

            Vector2 shift = (anchor - sprite.Anchor) * sprite.SpriteSize;
            Vector3 at = sprite.World.Point(new Vector3(shift, 0f));
            Now = Start with { Pivot = at };
            return Before with
            {
                Placed = [new Placed(sprite.Entity, Local(sprite.Parent, at), sprite.Rotation, sprite.Scale)],
                Sprites = [Before.Sprites[0] with { Anchor = anchor }],
            };
        }

        private RectState PivotOnly(Vector2 plane, FlyCamera camera, Vector2 size)
        {
            Vector3 at = Start.At(plane);

            // The middle of a side, a corner or the middle, where it is near one on the screen.
            Vector2[] places = [.. Enumerable.Range(0, 4).SelectMany(i => new[] { Start.Corner(i), Start.Side(i) }), Vector2.Zero];
            foreach (Vector2 place in places)
            {
                if (SceneLens.ToScreen(camera, Start.At(place), size) is { } there
                    && SceneLens.ToScreen(camera, at, size) is { } pointer
                    && Vector2.Distance(there, pointer) <= DotPick)
                {
                    at = Start.At(place);
                }
            }

            Vector2 within = Start.In(at);
            MovedPivot = new Vector2(within.X / Start.Half.X, within.Y / Start.Half.Y);
            Now = Start with { Pivot = at };
            return Before;
        }

        /// <summary>Where a point of the world is from a parent at <paramref name="parent"/>.</summary>
        private static Vector3 Local(Affine parent, Vector3 world) =>
            Matrix4x4.Invert(parent.Matrix, out Matrix4x4 inverse) ? Vector3.Transform(world, inverse) : world - parent.Translation;
    }

    /// <summary>A size as a sprite's <c>custom_size</c> is written: <c>[x, y]</c>, or <c>null</c> for none.</summary>
    public static string SizeJson(Vector2? size) => size is { } given
        ? string.Create(CultureInfo.InvariantCulture, $"[{given.X:R},{given.Y:R}]")
        : "null";
}
