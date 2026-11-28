using System.Globalization;
using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Which way a key moves the camera: six ways, in this order.</summary>
/// <remarks>
/// The three positive directions, then their opposites in the same order, so that one is the other
/// three along.
/// </remarks>
public enum FlyAxis
{
    /// <summary>D.</summary>
    Right = 0,

    /// <summary>E.</summary>
    Up = 1,

    /// <summary>W.</summary>
    Forward = 2,

    /// <summary>A.</summary>
    Left = 3,

    /// <summary>Q.</summary>
    Down = 4,

    /// <summary>S.</summary>
    Backward = 5,
}

/// <summary>
/// The Scene panel's camera: where it is, which way it looks, the point it looks at, and the moves
/// that move it.
/// </summary>
/// <remarks>
/// <para>
/// <b>A pivot and a size</b>: the camera looks at a point, its <see cref="Pivot"/>, from far enough
/// back that a sphere <see cref="Size"/> across round it fills its view, top to bottom
/// (<see cref="Distance"/>). Orbiting turns it round the pivot, panning slides the pivot across the
/// view, the wheel and a zoom drag change the size, and framing takes the pivot to what is picked
/// and the size to its sphere. Where the camera is, <see cref="Position"/>, is what is kept: the
/// pivot is the point that far in front of it, so flying, which moves the camera, carries the pivot
/// with it.
/// </para>
/// <para>
/// <b>The fly mode</b>: while the right mouse button is held over the view, the mouse turns the
/// view, W and S move the camera forward and back, A and D left and right, Q and E down and up,
/// Shift moves it faster, and the wheel changes the speed it moves at. The arrow keys move it
/// forward, back and to the sides as W, S, A and D do, without the button.
/// </para>
/// <para>
/// <b>A move is along the camera's own axes</b>, Q and E included: the keys' direction is turned by
/// the view's rotation. This engine's camera looks along its -Z, so Forward is -Z here.
/// </para>
/// <para>
/// <b>Acceleration</b>: a move starts at 9 meters a second and grows 1.8 times over every second it
/// goes on, until every key is let go. Nothing eases a move in or out: it starts and stops at once.
/// </para>
/// <para>
/// <b>A move to a place is eased</b> - framing, turning to a view, and going orthographic or back -
/// over half a second, fast at first and slowing to a stop, the pivot and the size along a line and
/// the turn the short way round; see <see cref="Animate"/>. Any move made by hand stops it where it
/// has got to.
/// </para>
/// <para>
/// <b>Orthographic</b>: going there, the field of view narrows to nothing as the camera backs away,
/// so the pivot's sphere still fills the view, and below three degrees it is drawn without
/// perspective (see <see cref="SceneLens"/>); coming back, the other way. Drawn so, it sits twice
/// its size back from the pivot, and the right button orbits it rather than flying it.
/// </para>
/// <para>
/// Nothing here touches the engine: the Scene panel feeds it input, and the editor puts the
/// engine's camera where it says every frame.
/// </para>
/// </remarks>
public sealed class FlyCamera
{
    /// <summary>How far the view turns, in radians, for each unit the mouse moves.</summary>
    public const float TurnPerUnit = 0.003f;

    /// <summary>How fast a move starts, in meters a second, before the speed setting.</summary>
    public const float StartingSpeed = 9f;

    /// <summary>How many times faster a move goes after each second of going.</summary>
    public const float Acceleration = 1.8f;

    /// <summary>How many times faster Shift makes a move.</summary>
    public const float ShiftFactor = 5f;

    /// <summary>The slowest the speed setting goes.</summary>
    public const float SlowestSpeed = 0.01f;

    /// <summary>The fastest the speed setting goes.</summary>
    public const float FastestSpeed = 2f;

    /// <summary>How much of the way from slowest to fastest one notch of the wheel moves the speed.</summary>
    /// <remarks>
    /// Three hundredths is about seventeen notches from the speed a camera starts at to either end.
    /// </remarks>
    public const float NotchStep = 0.03f;

    /// <summary>How large the sphere the view takes in starts, and how large it is framing what has no size.</summary>
    public const float DefaultSize = 10f;

    /// <summary>The smallest the size goes.</summary>
    public const float SmallestSize = 0.0001f;

    /// <summary>The largest the size goes.</summary>
    public const float LargestSize = 3.2e34f;

    /// <summary>How long a move to a place takes, in seconds.</summary>
    public const float MoveSeconds = 0.5f;

    /// <summary>How far an orbit turns the view, in radians, for each pixel the pointer moves.</summary>
    public const float OrbitPerPixel = 0.003f;

    /// <summary>How many times further Shift pans.</summary>
    public const float PanShiftFactor = 4f;

    /// <summary>How much of the size one notch of the wheel takes away rolled forward, or adds rolled back.</summary>
    /// <remarks>
    /// One and a half hundredths of the size for each of the three units a notch is: about fifteen
    /// notches to halve it.
    /// </remarks>
    public const float WheelPerNotch = 0.045f;

    // Which of the six keys are down, and the direction they make: the key pressed last on an axis
    // wins, and letting it go hands the axis back to its opposite if that is still held. The arrow
    // keys the same, held apart, as they move the camera when it is not flying.
    private readonly bool[] _held = new bool[6];
    private Vector3 _keys;
    private readonly bool[] _arrowsHeld = new bool[6];
    private Vector3 _arrows;

    // How fast a move is going: zero while nothing moves, then 9 and growing.
    private float _flySpeed;

    // A move to a place under way, and a zoom drag's start; see Animate and Zoom.
    private Move? _move;

    // How far the field of view has narrowed toward orthographic, from 0 to 1.
    private float _flat;
    private float _zoomStart;
    private float _zoomSpeed;
    private float _zoomTotal;
    private bool _zoomAlongDown = true;

    /// <summary>Where the camera is, in the world.</summary>
    public Vector3 Position { get; private set; }

    /// <summary>Which way the camera looks: the identity looks along -Z with +Y up.</summary>
    public Quaternion Rotation { get; private set; } = Quaternion.Identity;

    /// <summary>How large the sphere round the pivot is that fills the view from its top to its bottom, in world units.</summary>
    public float Size { get; private set; } = DefaultSize;

    /// <summary>
    /// How far in front of the camera its pivot is: as far as a sphere of <see cref="Size"/> just
    /// fills its field of view, as it is now; twice the size drawn orthographic.
    /// </summary>
    public float Distance => Flat ? 2f * Size : Size / MathF.Sin(FieldOfView / 2f);

    /// <summary>Whether the camera is orthographic, or on its way there: what it shows as Iso rather than Persp.</summary>
    public bool Orthographic { get; private set; }

    /// <summary>The field of view now, from the view's top to its bottom, in radians: narrowing to nothing on the way to orthographic.</summary>
    public float FieldOfView => SceneLens.FieldOfView * (1f - _flat);

    /// <summary>Whether the camera is drawn orthographic now: its field of view narrowed below three degrees.</summary>
    public bool Flat => FieldOfView <= SceneLens.OrthographicBelow;

    /// <summary>The point the camera looks at, which an orbit turns round and a pan slides.</summary>
    public Vector3 Pivot => Position + (Forward * Distance);

    /// <summary>Which way the camera looks, of length one.</summary>
    public Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, Rotation);

    /// <summary>Whether a move to a place is under way.</summary>
    public bool Moving => _move is not null;

    /// <summary>Where the pivot is going, or is, where no move is under way.</summary>
    public Vector3 TargetPivot => _move?.ToPivot ?? Pivot;

    /// <summary>Which way the camera is turning to look, or looks, where no move is under way.</summary>
    public Quaternion TargetRotation => _move?.ToRotation ?? Rotation;

    /// <summary>What size the camera is going to, or is, where no move is under way.</summary>
    public float TargetSize => _move?.ToSize ?? Size;

    /// <summary>
    /// Whether the view's turning is locked, from the orientation gizmo's lock: the Scene panel then
    /// pans where it would orbit or fly, and the gizmo turns nothing.
    /// </summary>
    public bool RotationLocked { get; set; }

    /// <summary>
    /// Whether the camera is in its 2D view: looking along -Z at the XY plane, +Y up, as Bevy's 2D
    /// draws, orthographic and kept from turning; the Scene panel pans where it would orbit or
    /// fly, and hides the orientation gizmo. See <see cref="SetTwoD"/>.
    /// </summary>
    public bool TwoD { get; private set; }

    // The way the camera looked and whether it was orthographic as it went into 2D, which leaving
    // 2D turns back to.
    private (Quaternion Rotation, bool Orthographic)? _before2D;

    /// <summary>
    /// A view from in front, to the right and above, looking down a little: where a camera opened in
    /// 2D turns to leaving it (see <see cref="OpenInTwoD"/>).
    /// </summary>
    public static Quaternion FromFrontRight { get; } = Looking(new Vector3(-1f, -0.7f, -1f));

    /// <summary>The turn that has a camera look along <paramref name="forward"/>, its top as near the world's up as it can be.</summary>
    public static Quaternion Looking(Vector3 forward)
    {
        Vector3 looking = Vector3.Normalize(forward);
        Vector3 side = Vector3.Normalize(Vector3.Cross(looking, Vector3.UnitY));
        Vector3 up = Vector3.Cross(side, looking);
        var turn = new Matrix4x4(
            side.X, side.Y, side.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            -looking.X, -looking.Y, -looking.Z, 0f,
            0f, 0f, 0f, 1f);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(turn));
    }

    /// <summary>
    /// Has the camera go into its 2D view, or come back out, over <see cref="MoveSeconds"/> or at
    /// once. Going in, it turns round its pivot to look along -Z, orthographic - focusing first, from
    /// perspective, on what the middle of the view shows, as going orthographic does - and
    /// remembers how it looked; coming out, it turns back to that, orthographic or not as it was.
    /// </summary>
    public void SetTwoD(bool twoD, bool instant = false)
    {
        if (twoD == TwoD)
        {
            return;
        }

        if (twoD)
        {
            if (!Orthographic && _move is null && Ahead?.Invoke() is { } ahead)
            {
                FocusOn(ahead);
            }

            _before2D = (TargetRotation, Orthographic);
            TwoD = true;
            LookAt(TargetPivot, Quaternion.Identity, TargetSize, instant, orthographic: true);
            return;
        }

        TwoD = false;
        (Quaternion rotation, bool orthographic) = _before2D ?? (FromFrontRight, false);
        _before2D = null;
        LookAt(TargetPivot, rotation, TargetSize, instant, orthographic);
    }

    /// <summary>
    /// Has the camera open in its 2D view at once, as a layout that was left in it opens: with no
    /// 3D view of its own to turn back to, so coming out turns to <see cref="FromFrontRight"/>, in
    /// perspective.
    /// </summary>
    public void OpenInTwoD()
    {
        TwoD = true;
        _before2D = null;
        LookAt(TargetPivot, Quaternion.Identity, TargetSize, instant: true, orthographic: true);
    }

    /// <summary>
    /// Where the camera is, or is going where a move is under way, as it is kept: what
    /// <see cref="PutBack"/> puts it back to.
    /// </summary>
    public SceneCameraPlace Kept =>
        new(TargetPivot, TargetRotation, TargetSize, Orthographic, TwoD, _before2D?.Rotation, _before2D?.Orthographic ?? false);

    /// <summary>
    /// Puts the camera back where <paramref name="kept"/> says, at once: in its 2D view or out of it,
    /// with the way it looked before 2D to turn back to as it leaves.
    /// </summary>
    public void PutBack(SceneCameraPlace kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        TwoD = kept.TwoD;
        _before2D = kept.TwoD && kept.Before2D is { } before ? (before, kept.OrthographicBefore2D) : null;
        LookAt(kept.Pivot, kept.Rotation, kept.Size, instant: true, kept.Orthographic);
    }

    /// <summary>What the speed setting says, from <see cref="SlowestSpeed"/> to <see cref="FastestSpeed"/>.</summary>
    /// <remarks>
    /// It starts at 1 and at half way along, which is 1.005: the first notch lands on the line
    /// between the ends and it never comes back to exactly 1.
    /// </remarks>
    public float Speed { get; private set; } = 1f;

    /// <summary>How far along from <see cref="SlowestSpeed"/> to <see cref="FastestSpeed"/> the speed is, from 0 to 1.</summary>
    public float SpeedAlong { get; private set; } = 0.5f;

    /// <summary>Whether the right button is holding the camera, which is when the keys and the mouse move it.</summary>
    public bool Flying { get; private set; }

    /// <summary>How fast a move is going now, in meters a second, before the speed setting and Shift.</summary>
    public float FlySpeed => _flySpeed;

    /// <summary>The speed setting as the view writes it when the wheel changes it.</summary>
    /// <remarks>
    /// Two decimals, three under a tenth with the zeros at the end trimmed, writing 0.05x, and an x
    /// for "times".
    /// </remarks>
    public string SpeedText
    {
        get
        {
            string number = Speed < 0.1f
                ? Speed.ToString("F3", CultureInfo.InvariantCulture).TrimEnd('0')
                : Speed.ToString("F2", CultureInfo.InvariantCulture);

            return number + "x";
        }
    }

    /// <summary>How far back a camera is from its pivot for a sphere <paramref name="size"/> across to fill its view.</summary>
    public static float DistanceFor(float size) => size / MathF.Sin(SceneLens.FieldOfView / 2f);

    /// <summary>The size whose sphere fills the view from <paramref name="distance"/> away.</summary>
    public static float SizeFor(float distance) => distance * MathF.Sin(SceneLens.FieldOfView / 2f);

    /// <summary>Puts the camera somewhere, looking some way, without flying: its pivot as far in front of it as its size puts it.</summary>
    public void Place(Vector3 position, Quaternion rotation)
    {
        _move = null;
        Position = position;
        Rotation = Quaternion.Normalize(rotation);
    }

    /// <summary>
    /// Has the camera look at <paramref name="pivot"/>, turned as <paramref name="rotation"/> is,
    /// taking in a sphere <paramref name="size"/> across, orthographic or not as
    /// <paramref name="orthographic"/> says, or as it is going: over <see cref="MoveSeconds"/>, or at once.
    /// </summary>
    public void LookAt(Vector3 pivot, Quaternion rotation, float size, bool instant = false, bool? orthographic = null)
    {
        rotation = Quaternion.Normalize(rotation);
        size = Math.Clamp(size, SmallestSize, LargestSize);
        Orthographic = orthographic ?? Orthographic;
        float flat = Orthographic ? 1f : 0f;

        if (instant)
        {
            _move = null;
            Set(pivot, rotation, size, flat);
            return;
        }

        _move = new Move(Pivot, Rotation, Size, _flat, pivot, rotation, size, flat, 0f);
    }

    /// <summary>
    /// What the middle of the view shows, where anything is drawn there: the point going
    /// orthographic focuses on. The Scene panel says, as only the world knows.
    /// </summary>
    public Func<Vector3?>? Ahead { get; set; }

    /// <summary>
    /// Has the camera go orthographic, or back to perspective, where it is going, over
    /// <see cref="MoveSeconds"/> or at once. Going orthographic from at rest, it focuses first on
    /// what the middle of the view shows (<see cref="Ahead"/>, <see cref="FocusOn"/>), so what is
    /// looked at keeps its size as the perspective goes, wherever flying has left the pivot.
    /// </summary>
    public void SetOrthographic(bool orthographic, bool instant = false)
    {
        // 2D is orthographic, whatever is asked.
        if (TwoD)
        {
            return;
        }

        if (orthographic && !Orthographic && _move is null && Ahead?.Invoke() is { } ahead)
        {
            FocusOn(ahead);
        }

        (Vector3 pivot, Quaternion rotation, float size) = _move is { } move
            ? (move.ToPivot, move.ToRotation, move.ToSize)
            : (Pivot, Rotation, Size);
        LookAt(pivot, rotation, size, instant, orthographic);
    }

    /// <summary>
    /// Moves the pivot along where the camera looks to <paramref name="point"/>'s depth, the camera
    /// kept where it is and seeing just as it did: its size the sphere that fills its view there.
    /// Nothing for a point not in front of its near plane, drawn orthographic, or on the way to a
    /// place.
    /// </summary>
    public void FocusOn(Vector3 point)
    {
        if (_move is not null || Flat)
        {
            return;
        }

        float depth = Vector3.Dot(point - Position, Forward);
        if (!(depth > SceneLens.NearOf(this)))
        {
            return;
        }

        float size = Math.Clamp(depth * MathF.Sin(FieldOfView / 2f), SmallestSize, LargestSize);
        Set(Position + (Forward * depth), Rotation, size, _flat);
    }

    /// <summary>Has the camera go orthographic if it is not, and back to perspective if it is.</summary>
    public void ToggleOrthographic() => SetOrthographic(!Orthographic);

    /// <summary>
    /// Takes the camera to what is picked: its pivot to the middle of the box round all of it, what
    /// each draws and what is under each, and its size to the sphere round that box; the way it looks
    /// kept, and the move eased. Something that draws nothing is a point, and a point is framed at
    /// <see cref="DefaultSize"/>.
    /// </summary>
    /// <returns>Whether anything was picked to frame.</returns>
    public bool Frame(IReadOnlyList<HandlePlacement> picked)
    {
        ArgumentNullException.ThrowIfNull(picked);
        if (picked.Count == 0)
        {
            return false;
        }

        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        foreach (HandlePlacement placement in picked)
        {
            Vector3 from = placement.Bounded ? placement.Low : placement.World.Translation;
            Vector3 to = placement.Bounded ? placement.High : placement.World.Translation;
            low = Vector3.Min(low, from);
            high = Vector3.Max(high, to);
        }

        float size = ((high - low) / 2f).Length();
        if (!float.IsFinite(size))
        {
            return false;
        }

        if (size < float.Epsilon)
        {
            size = DefaultSize;
        }

        // Turned as it is turning to, if it is on its way somewhere.
        LookAt((low + high) / 2f, _move?.ToRotation ?? Rotation, size);
        return true;
    }

    /// <summary>A frame of a move to a place: the pivot, the turn and the size eased toward where they are going.</summary>
    /// <param name="seconds">How long the frame was.</param>
    /// <remarks>
    /// Fast at first and slowing to a stop, as <c>1 - (1 - t)^4</c> goes; the pivot and the size
    /// along a line, the turn the short way round.
    /// </remarks>
    public void Animate(float seconds)
    {
        if (_move is not { } move)
        {
            return;
        }

        float t = Math.Min(1f, move.Elapsed + (seconds / MoveSeconds));
        float eased = 1f - MathF.Pow(1f - t, 4f);
        Set(
            Vector3.Lerp(move.FromPivot, move.ToPivot, eased),
            Quaternion.Normalize(Quaternion.Slerp(move.FromRotation, move.ToRotation, eased)),
            move.FromSize + ((move.ToSize - move.FromSize) * eased),
            move.FromFlat + ((move.ToFlat - move.FromFlat) * eased));

        _move = t >= 1f ? null : move with { Elapsed = t };
    }

    /// <summary>Turns the view round its pivot: about the view's own right for the pointer going down, then about the world's up for it going right.</summary>
    /// <param name="right">How far the pointer moved right, in pixels.</param>
    /// <param name="down">How far it moved down.</param>
    /// <remarks>Down looks down from above, and right looks right, as the fly mode turns; nothing stops the view going over the top.</remarks>
    public void Orbit(float right, float down)
    {
        if (right == 0f && down == 0f)
        {
            return;
        }

        _move = null;
        Set(Pivot, Turned(Rotation, right, down, OrbitPerPixel), Size, _flat);
    }

    /// <summary>Slides the pivot across the view, so the point at its depth under the pointer stays under the pointer.</summary>
    /// <param name="right">How far the pointer moved right, in pixels.</param>
    /// <param name="down">How far it moved down.</param>
    /// <param name="view">How big the view is, in pixels.</param>
    /// <param name="faster">Whether Shift is down, which pans four times as far.</param>
    public void Pan(float right, float down, Vector2 view, bool faster)
    {
        if ((right == 0f && down == 0f) || view.X <= 0f || view.Y <= 0f)
        {
            return;
        }

        _move = null;

        // How wide a pixel is at the pivot's depth, or anywhere drawn orthographic.
        float tall = Flat ? 2f * SceneLens.HalfHeight(this, view) : 2f * Distance * MathF.Tan(FieldOfView / 2f);
        float pixel = tall / view.Y * (faster ? PanShiftFactor : 1f);
        Vector3 side = Vector3.Transform(Vector3.UnitX, Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, Rotation);
        Position += ((side * -right) + (up * down)) * pixel;
    }

    /// <summary>The wheel turned while not flying: the size grows rolled back and shrinks rolled forward, about the pivot.</summary>
    /// <param name="notches">Notches rolled away from the person; negative towards them.</param>
    public void Zoom(float notches)
    {
        if (notches == 0f)
        {
            return;
        }

        _move = null;
        Set(Pivot, Rotation, Zoomed(notches), _flat);
    }

    /// <summary>
    /// The wheel turned while not flying, toward the point under the pointer: it moves as much of
    /// the way to the pivot's depth along the ray under it as the camera moves toward the pivot, so
    /// what is under the pointer stays under it.
    /// </summary>
    /// <param name="notches">Notches rolled away from the person; negative towards them.</param>
    /// <param name="at">Where the pointer is, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    public void Zoom(float notches, Vector2 at, Vector2 size)
    {
        if (notches == 0f || size.X <= 0f || size.Y <= 0f)
        {
            return;
        }

        _move = null;
        (Vector3 origin, Vector3 direction) = SceneLens.Ray(this, at, size);
        Vector3 pivot = Pivot;

        // Where the ray reaches the pivot's depth: from the near plane, as far as the pivot is.
        Vector3 under = origin + (direction * ((Distance - SceneLens.NearOf(this)) / Vector3.Dot(direction, Forward)));

        // The camera moves toward the pivot as the size shrinks, in perspective and orthographic alike.
        float zoomed = Zoomed(notches);
        float along = 1f - (zoomed / Size);
        Set(pivot + ((under - pivot) * along), Rotation, zoomed, _flat);
    }

    /// <summary>A zoom drag begins, with Alt and the right button: it zooms from the size it starts at.</summary>
    public void BeginZoom()
    {
        _move = null;
        _zoomStart = Size;
        _zoomSpeed = Math.Max(Math.Abs(Size), 0.3f);
        _zoomTotal = 0f;
    }

    /// <summary>
    /// The pointer moved during a zoom drag: down or right zooms in, up or left out, by how far it
    /// moved along whichever way it moves most.
    /// </summary>
    /// <param name="right">How far the pointer moved right, in pixels.</param>
    /// <param name="down">How far it moved down.</param>
    /// <param name="faster">Whether Shift is down, which zooms twelve times as fast.</param>
    /// <remarks>
    /// <para>
    /// Which of the two ways is read is kept until the other is clearly more, a tenth of the larger,
    /// so a drag that goes both ways at once does not jitter in and out.
    /// </para>
    /// <para>
    /// In, it shrinks the size it began at by a thousandth for each unit dragged in all, so it slows
    /// as it nears the pivot and never reaches it; out, it grows by three thousandths of the larger
    /// of that size and 0.3 for each unit dragged.
    /// </para>
    /// </remarks>
    public void ZoomBy(float right, float down, bool faster)
    {
        var moved = new Vector2(-right, -down);
        float larger = Math.Max(Math.Abs(moved.X), Math.Abs(moved.Y));
        if (larger == 0f)
        {
            return;
        }

        if (Math.Abs(Math.Abs(moved.X) - Math.Abs(moved.Y)) / larger > 0.1f)
        {
            _zoomAlongDown = Math.Abs(moved.Y) >= Math.Abs(moved.X);
        }

        // A quarter for each unit with Alt held, as the zoom is dragged with it; four times with
        // Shift, and three times again, nine with Shift.
        float sign = MathF.Sign(_zoomAlongDown ? moved.Y : moved.X);
        float zoom = sign * moved.Length() * 0.25f * (faster ? 4f : 1f) * (faster ? 9f : 3f);
        _zoomTotal += zoom;

        // Orthographic, a share of the size for each unit dragged.
        float size = Orthographic
            ? Size * (1f + (zoom * 0.001f))
            : _zoomTotal < 0f
                ? _zoomStart * (1f + (_zoomTotal * 0.001f))
                : Size + (zoom * _zoomSpeed * 0.003f);

        _move = null;
        Set(Pivot, Rotation, Math.Clamp(size, SmallestSize, LargestSize), _flat);
    }

    /// <summary>The right button went down over the view: the keys and the mouse move the camera until <see cref="End"/>.</summary>
    public void Begin()
    {
        _move = null;
        Flying = true;
    }

    /// <summary>The right button came up, or Escape was pressed, or the view went away: the camera stops.</summary>
    /// <remarks>
    /// Keys held stay held on the keyboard, and are forgotten here: a key has to go down again while
    /// flying to move the camera, as the keys move it only while it flies.
    /// </remarks>
    public void End()
    {
        Flying = false;
        Array.Clear(_held);
        _keys = Vector3.Zero;
        _flySpeed = 0f;
    }

    /// <summary>A key went down or came up while flying.</summary>
    public void Key(FlyAxis axis, bool down)
    {
        if (!Flying)
        {
            return;
        }

        _keys = Pressed(_held, _keys, axis, down);
    }

    /// <summary>An arrow key went down or came up while the Scene panel has the keyboard: up and down move forward and back, left and right to the sides.</summary>
    public void Arrow(FlyAxis axis, bool down)
    {
        _arrows = Pressed(_arrowsHeld, _arrows, axis, down);
    }

    /// <summary>The Scene panel lost the keyboard: the arrow keys held are let go of.</summary>
    public void LetGoOfArrows()
    {
        Array.Clear(_arrowsHeld);
        _arrows = Vector3.Zero;
    }

    /// <summary>The mouse moved while flying: the view turns about its own right and about the world's up.</summary>
    /// <param name="right">How far it moved right, in the engine's units of mouse motion.</param>
    /// <param name="down">How far it moved down.</param>
    /// <remarks>
    /// The turn about the view's right comes first, then the turn about the world's up: down looks
    /// down and right looks right, with nothing stopping the view going over the top. It turns
    /// where it is, so its pivot swings round it.
    /// </remarks>
    public void Turn(float right, float down)
    {
        if (!Flying || (right == 0f && down == 0f))
        {
            return;
        }

        Rotation = Turned(Rotation, right, down, TurnPerUnit);
    }

    /// <summary>The wheel turned while flying: the speed setting goes up rolled away and down rolled back.</summary>
    /// <param name="notches">Notches rolled away from the person; negative towards them.</param>
    /// <returns>Whether the speed changed, which is when the view says what it is now.</returns>
    public bool Scroll(float notches)
    {
        if (!Flying || notches == 0f)
        {
            return false;
        }

        // Rolled away speeds the camera up, and rolled towards the person slows it down.
        SpeedAlong = Math.Clamp(SpeedAlong + (notches * NotchStep), 0f, 1f);
        Speed = SlowestSpeed + ((FastestSpeed - SlowestSpeed) * SpeedAlong);
        return true;
    }

    /// <summary>Moves the camera for one frame of flying, or of the arrow keys held.</summary>
    /// <param name="seconds">How long the frame was.</param>
    /// <param name="faster">Whether Shift is down.</param>
    /// <remarks>Only a key that went down while flying is held here, and <see cref="End"/> lets go of them all.</remarks>
    public void Fly(float seconds, bool faster)
    {
        Vector3 keys = Flying ? _keys : _arrows;
        if (keys == Vector3.Zero)
        {
            _flySpeed = 0f;
            return;
        }

        _move = null;
        _flySpeed = _flySpeed < float.Epsilon ? StartingSpeed : _flySpeed * MathF.Pow(Acceleration, seconds);

        float speed = _flySpeed * Speed * (faster ? ShiftFactor : 1f);

        // The keys hold forward as +Z, and this engine's camera looks along -Z.
        Vector3 along = Vector3.Normalize(keys with { Z = -keys.Z });
        Position += Vector3.Transform(along, Rotation) * (speed * seconds);
    }

    /// <summary>The camera looking at <paramref name="pivot"/>, turned so, taking in a sphere <paramref name="size"/> across, <paramref name="flat"/> of the way to orthographic.</summary>
    private void Set(Vector3 pivot, Quaternion rotation, float size, float flat)
    {
        Rotation = rotation;
        Size = size;
        _flat = flat;
        Position = pivot - (Vector3.Transform(-Vector3.UnitZ, rotation) * Distance);
    }

    /// <summary>The size after <paramref name="notches"/> of the wheel: a share of itself each, never less than a ten-thousandth of a unit's change.</summary>
    private float Zoomed(float notches)
    {
        float change = Math.Abs(Size) * -notches * WheelPerNotch;
        if (change > 0f && change < SmallestSize)
        {
            change = SmallestSize;
        }
        else if (change < 0f && change > -SmallestSize)
        {
            change = -SmallestSize;
        }

        return Math.Clamp(Size + change, SmallestSize, LargestSize);
    }

    /// <summary><paramref name="rotation"/> turned about its own right for <paramref name="down"/>, then about the world's up for <paramref name="right"/>.</summary>
    private static Quaternion Turned(Quaternion rotation, float right, float down, float perUnit)
    {
        Vector3 side = Vector3.Transform(Vector3.UnitX, rotation);

        rotation = Quaternion.CreateFromAxisAngle(side, -down * perUnit) * rotation;
        rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -right * perUnit) * rotation;

        return Quaternion.Normalize(rotation);
    }

    /// <summary>One of six keys went down or came up: the direction they make now.</summary>
    private static Vector3 Pressed(bool[] held, Vector3 keys, FlyAxis axis, bool down)
    {
        int index = (int)axis;
        int along = index % 3;
        bool negative = index > 2;

        held[index] = down;

        float direction;
        if (down)
        {
            direction = negative ? -1f : 1f;
        }
        else if (held[(index + 3) % 6])
        {
            direction = negative ? 1f : -1f;
        }
        else
        {
            direction = 0f;
        }

        return along switch
        {
            0 => keys with { X = direction },
            1 => keys with { Y = direction },
            _ => keys with { Z = direction },
        };
    }

    /// <summary>A move to a place: where it starts, where it goes, and how far along it is, from 0 to 1.</summary>
    private readonly record struct Move(
        Vector3 FromPivot,
        Quaternion FromRotation,
        float FromSize,
        float FromFlat,
        Vector3 ToPivot,
        Quaternion ToRotation,
        float ToSize,
        float ToFlat,
        float Elapsed);
}
