using System.Numerics;

namespace Abyss.Editor.ViewModels;

/// <summary>A part of the Scene panel's orientation gizmo: a cone for each side, the cube, the word under them, or the lock.</summary>
/// <remarks>The six sides in the order of the axes their cones sit on: +X, +Y, +Z, then −X, −Y, −Z.</remarks>
public enum OrientationPart
{
    /// <summary>Nothing of it.</summary>
    None = -1,

    /// <summary>The cone on +X: the view from the right, looking along −X.</summary>
    Right = 0,

    /// <summary>The cone on +Y: the view from above, looking down.</summary>
    Top = 1,

    /// <summary>The cone on +Z: the view from the front, looking along −Z.</summary>
    Front = 2,

    /// <summary>The cone on −X: the view from the left, looking along +X.</summary>
    Left = 3,

    /// <summary>The cone on −Y: the view from below, looking up.</summary>
    Bottom = 4,

    /// <summary>The cone on −Z: the view from the back, looking along +Z.</summary>
    Back = 5,

    /// <summary>The cube in the middle, which switches perspective and orthographic.</summary>
    Cube = 6,

    /// <summary>The word under it, Persp, Iso or the side looked from, which switches them too.</summary>
    Label = 7,

    /// <summary>The lock in its top right corner, which keeps the view from turning.</summary>
    Lock = 8,
}

/// <summary>One cone of the gizmo on the screen: the shape it makes, its base where that faces the person, its color and how much it shows.</summary>
/// <param name="Part">Which side it is.</param>
/// <param name="Outline">The shape it makes, round it, from the gizmo's corner.</param>
/// <param name="Base">Its base, round it, where it faces the person; empty where it does not.</param>
/// <param name="Color">Its color, before how much it shows.</param>
/// <param name="Shown">How much it shows, from 0 to 1: less as the view looks along its axis, and less with the view's turning locked.</param>
/// <param name="Depth">How far toward the person its base is: the cones are drawn far ones first.</param>
public readonly record struct OrientationCone(OrientationPart Part, Vector2[] Outline, Vector2[] Base, Vector4 Color, float Shown, float Depth);

/// <summary>One face of the gizmo's cube on the screen: its corners and how lit it is.</summary>
public readonly record struct OrientationFace(Vector2[] Corners, float Light);

/// <summary>An axis's letter beside its cone: where its middle is and how much it shows.</summary>
public readonly record struct OrientationLetter(string Letter, Vector2 At, float Shown);

/// <summary>
/// The gizmo as it is drawn this frame, from its corner: the cones behind the cube, the cube's
/// faces, the cones in front of it, the letters, the word under it and the lock.
/// </summary>
/// <param name="Behind">The cones further from the person than the cube's middle, far ones first.</param>
/// <param name="Cube">The cube's faces that face the person.</param>
/// <param name="InFront">The cones nearer the person, far ones first.</param>
/// <param name="Letters">The letters x, y and z beside the colored cones.</param>
/// <param name="Name">The word under it.</param>
/// <param name="Fan">How far the three lines beside the word fan out: 1 in perspective, 0 orthographic.</param>
/// <param name="Shown">How much of the whole shows, from 0 to 1.</param>
public sealed record OrientationLayout(
    IReadOnlyList<OrientationCone> Behind,
    IReadOnlyList<OrientationFace> Cube,
    IReadOnlyList<OrientationCone> InFront,
    IReadOnlyList<OrientationLetter> Letters,
    string Name,
    float Fan,
    float Shown);

/// <summary>
/// The Scene panel's orientation gizmo, in the view's top-right corner: a cone on each side of a
/// cube, the three on the positive axes in the handles' colors and lettered, the three opposite
/// gray; a click on one turns the camera round its pivot to look from that side.
/// </summary>
/// <remarks>
/// <para>
/// <b>A cone keeps the projection</b>: the view from that side in perspective stays in perspective,
/// unless Shift is held or the middle button clicks it, which make it orthographic; the move is
/// eased as every move to a place is. The two cones of the axis the view looks along fade out,
/// within about twenty-six degrees of it, and cannot be clicked while they show a tenth or less.
/// </para>
/// <para>
/// <b>The cube and the word under it switch</b> perspective and orthographic; Shift or the middle
/// button on the cube turns to a view from a little above, in perspective; a double-click on it
/// frames what is picked. The word says the side looked from where the view looks straight along
/// an axis, and Persp or Iso otherwise. A right-click anywhere on it lists the views.
/// </para>
/// <para>
/// <b>The lock</b> keeps the view from turning: the gizmo dims to four tenths and does nothing, and
/// the right button and Alt with the left pan the view rather than turning it.
/// </para>
/// <para>
/// It is laid out a hundred pixels square, with the word over its foot, from where the Scene panel
/// puts its corner; nothing here draws, and nothing touches the engine.
/// </para>
/// </remarks>
public sealed class SceneOrientation
{
    /// <summary>How wide and tall the gizmo is, in pixels, without the word under it.</summary>
    public const float Size = 100f;

    /// <summary>How tall the gizmo is with the word, in pixels.</summary>
    public const float Height = 116f;

    /// <summary>How far in from the view's top and right edges its corner is, in pixels.</summary>
    public const float Margin = 6f;

    /// <summary>How large a unit of the gizmo is, in pixels: the cones and the cube are measured in it.</summary>
    public const float Unit = 21f;

    /// <summary>How much the gizmo shows with the view's turning locked.</summary>
    public const float LockedShown = 0.4f;

    /// <summary>The gray of the cones opposite the axes, and of the cube.</summary>
    public static readonly Vector4 Neutral = new(0.8f, 0.8f, 0.8f, 0.93f);

    /// <summary>The light the cube's faces are lit by, from above, a little right and in front.</summary>
    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(0.45f, 0.85f, 0.3f));

    // How much each axis's two cones show, fading out as the view looks along it.
    private readonly float[] _shown = [1f, 1f, 1f];

    /// <summary>The part the pointer is over, which is drawn lighter.</summary>
    public OrientationPart Hover { get; set; } = OrientationPart.None;

    /// <summary>Where the gizmo's corner is in a view <paramref name="size"/> big, from the view's own corner.</summary>
    public static Vector2 Corner(Vector2 size) => new(size.X - Size - Margin, Margin);

    /// <summary>Whether a point of the view, from its corner, is on the gizmo: it takes what the pointer does there from the scene under it.</summary>
    public static bool Covers(Vector2 at, Vector2 size)
    {
        Vector2 corner = Corner(size);
        return at.X >= corner.X && at.X <= corner.X + Size && at.Y >= corner.Y && at.Y <= corner.Y + Height;
    }

    /// <summary>Which way the camera looks from <paramref name="side"/>: the identity looks along −Z from the front, +Y up, the top looking down with −Z up.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Not one of the six sides.</exception>
    public static Quaternion ViewFrom(OrientationPart side) => side switch
    {
        OrientationPart.Right => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f),
        OrientationPart.Top => Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f),
        OrientationPart.Front => Quaternion.Identity,
        OrientationPart.Left => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2f),
        OrientationPart.Bottom => Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f),
        OrientationPart.Back => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI),
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "not a side"),
    };

    /// <summary>
    /// The word under the gizmo: the side the camera looks from where it is turning to look
    /// straight along an axis, and otherwise Iso orthographic and Persp in perspective.
    /// </summary>
    public static string NameOf(FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        Vector3 forward = Vector3.Transform(-Vector3.UnitZ, camera.TargetRotation);

        // Straight along an axis: no two of its parts both more than nothing.
        bool aligned = Math.Abs(forward.X * forward.Y) < 1e-4f
            && Math.Abs(forward.Y * forward.Z) < 1e-4f
            && Math.Abs(forward.X * forward.Z) < 1e-4f;
        if (aligned)
        {
            foreach (OrientationPart side in Sides)
            {
                if (Vector3.Dot(forward, -Axis(side)) > 0.9f)
                {
                    return side.ToString();
                }
            }
        }

        return camera.Orthographic ? "Iso" : "Persp";
    }

    /// <summary>The six sides, in the order of their axes.</summary>
    public static IReadOnlyList<OrientationPart> Sides { get; } =
        [OrientationPart.Right, OrientationPart.Top, OrientationPart.Front, OrientationPart.Left, OrientationPart.Bottom, OrientationPart.Back];

    /// <summary>
    /// A frame of the cones fading: each axis's toward showing where the view looks within about
    /// sixty-four degrees of square to it, and toward nothing where it looks within about
    /// twenty-six degrees of along it, over about half a second.
    /// </summary>
    public void Animate(FlyCamera camera, float seconds)
    {
        ArgumentNullException.ThrowIfNull(camera);
        Vector3 forward = camera.Forward;
        float step = Math.Clamp(seconds / FlyCamera.MoveSeconds * 4f, 0f, 1f);

        for (int axis = 0; axis < 3; axis++)
        {
            float along = Math.Abs(Vector3.Dot(forward, Axis((OrientationPart)axis)));
            float wanted = along < 0.9f ? 1f : 0f;
            _shown[axis] += (wanted - _shown[axis]) * step;
        }
    }

    /// <summary>Has each cone show as the view now wants it at once, as a gizmo first drawn does.</summary>
    public void Settle(FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        for (int axis = 0; axis < 3; axis++)
        {
            _shown[axis] = Math.Abs(Vector3.Dot(camera.Forward, Axis((OrientationPart)axis))) < 0.9f ? 1f : 0f;
        }
    }

    /// <summary>
    /// The gizmo as <paramref name="camera"/> turns it, from its corner: each cone round a cube, as
    /// the camera sees them from in front of the gizmo, a little in perspective as the camera is.
    /// </summary>
    public OrientationLayout Lay(FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        Quaternion undo = Quaternion.Inverse(camera.Rotation);
        float perspective = camera.FieldOfView / SceneLens.FieldOfView;
        float whole = camera.TwoD ? 0f : camera.RotationLocked ? LockedShown : 1f;
        var middle = new Vector2(Size / 2f, Size / 2f);

        // A point of the gizmo, in units, on the screen and how far toward the person it is: seen
        // from five units in front, as much in perspective as the camera is.
        (Vector2 At, float Depth) Place(Vector3 point)
        {
            Vector3 seen = Vector3.Transform(point, undo);
            float scale = 1f + (perspective * ((5f / (5f - seen.Z)) - 1f) * 0.6f);
            return (middle + (new Vector2(seen.X, -seen.Y) * Unit * scale), seen.Z);
        }

        var behind = new List<OrientationCone>();
        var inFront = new List<OrientationCone>();
        foreach (OrientationPart side in Sides)
        {
            Vector3 axis = Axis(side);
            Vector3 helper = Math.Abs(axis.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 across = Vector3.Normalize(Vector3.Cross(axis, helper));
            Vector3 over = Vector3.Cross(axis, across);

            // From a tip near the cube to a base out along its axis.
            Vector2 tip = Place(axis * 0.62f).At;
            Vector3 baseMiddle = axis * 1.6f;
            var ring = new Vector2[18];
            for (int i = 0; i < ring.Length; i++)
            {
                float angle = i / (float)ring.Length * MathF.Tau;
                ring[i] = Place(baseMiddle + (across * (MathF.Cos(angle) * 0.46f)) + (over * (MathF.Sin(angle) * 0.46f))).At;
            }

            bool facing = Vector3.Transform(axis, undo).Z > 0.15f;
            int index = (int)side % 3;
            Vector4 color = index == (int)side ? SceneHandles.AxisColor(index) with { W = Neutral.W } : Neutral;
            var cone = new OrientationCone(side, Hull([tip, .. ring]), facing ? ring : [], color, _shown[index] * whole, Place(baseMiddle).Depth);
            (cone.Depth < 0f ? behind : inFront).Add(cone);
        }

        behind.Sort((a, b) => a.Depth.CompareTo(b.Depth));
        inFront.Sort((a, b) => a.Depth.CompareTo(b.Depth));

        // The cube's faces that face the person, each lit by how it faces the light.
        var cube = new List<OrientationFace>();
        const float Half = 0.36f;
        foreach (Vector3 normal in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            if (Vector3.Transform(normal, undo).Z <= 0f)
            {
                continue;
            }

            Vector3 a = Math.Abs(normal.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 b = Vector3.Cross(normal, a);
            Vector2[] corners =
            [
                Place((normal - a - b) * Half).At,
                Place((normal + a - b) * Half).At,
                Place((normal + a + b) * Half).At,
                Place((normal - a + b) * Half).At,
            ];
            cube.Add(new OrientationFace(corners, 0.62f + (0.38f * Math.Max(0f, Vector3.Dot(normal, Light)))));
        }

        var letters = new List<OrientationLetter>();
        foreach ((OrientationPart side, string letter) in new[] { (OrientationPart.Right, "x"), (OrientationPart.Top, "y"), (OrientationPart.Front, "z") })
        {
            Vector2 at = Vector2.Clamp(Place(Axis(side) * 2.25f).At, new Vector2(4f), new Vector2(Size - 4f));
            letters.Add(new OrientationLetter(letter, at, _shown[(int)side] * whole));
        }

        return new OrientationLayout(behind, cube, inFront, letters, NameOf(camera), perspective, whole);
    }

    /// <summary>
    /// The part of the gizmo at a point, from its corner: the lock, the word, a cone that shows more
    /// than a tenth, nearest first, or the cube; nothing elsewhere, and nothing but the lock with
    /// the view's turning locked.
    /// </summary>
    public static OrientationPart At(OrientationLayout layout, Vector2 point, bool locked)
    {
        ArgumentNullException.ThrowIfNull(layout);

        var lockCenter = new Vector2(Size - 16f, 17f);
        if (Math.Abs(point.X - lockCenter.X) <= 12f && Math.Abs(point.Y - lockCenter.Y) <= 12f)
        {
            return OrientationPart.Lock;
        }

        if (locked)
        {
            return OrientationPart.None;
        }

        if (point.X >= 17f && point.X <= Size - 17f && point.Y >= Size - 8f && point.Y <= Height)
        {
            return OrientationPart.Label;
        }

        for (int i = layout.InFront.Count - 1; i >= 0; i--)
        {
            if (layout.InFront[i].Shown > 0.1f && Inside(point, layout.InFront[i].Outline))
            {
                return layout.InFront[i].Part;
            }
        }

        var middle = new Vector2(Size / 2f);
        if (Math.Abs(point.X - middle.X) <= Unit * 0.5f && Math.Abs(point.Y - middle.Y) <= Unit * 0.5f)
        {
            return OrientationPart.Cube;
        }

        for (int i = layout.Behind.Count - 1; i >= 0; i--)
        {
            if (layout.Behind[i].Shown > 0.1f && Inside(point, layout.Behind[i].Outline))
            {
                return layout.Behind[i].Part;
            }
        }

        return OrientationPart.None;
    }

    /// <summary>
    /// A part of the gizmo clicked: a cone turns the camera to look from its side, orthographic as
    /// it is or with <paramref name="flat"/>; the cube or the word switch perspective and
    /// orthographic, the cube with <paramref name="flat"/> turning to a view from a little above in
    /// perspective; the lock locks or unlocks the view's turning. Nothing turns while it is locked.
    /// </summary>
    /// <param name="camera">The Scene panel's camera.</param>
    /// <param name="part">What was clicked.</param>
    /// <param name="flat">Whether Shift was held, or the middle button clicked.</param>
    public static void Click(FlyCamera camera, OrientationPart part, bool flat)
    {
        ArgumentNullException.ThrowIfNull(camera);

        if (part == OrientationPart.Lock)
        {
            camera.RotationLocked = !camera.RotationLocked;
            return;
        }

        if (camera.RotationLocked || camera.TwoD)
        {
            return;
        }

        switch (part)
        {
            case OrientationPart.Cube when flat:
                FromAbove(camera, perspective: true);
                break;
            case OrientationPart.Cube or OrientationPart.Label:
                camera.ToggleOrthographic();
                break;
            case >= OrientationPart.Right and <= OrientationPart.Back:
                TurnTo(camera, part, camera.Orthographic || flat);
                break;
        }
    }

    /// <summary>The views a right-click on the gizmo lists, and whether each is ticked: Free, the six sides, then Perspective.</summary>
    public static IReadOnlyList<(string Name, bool Ticked)> Menu(FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        string name = NameOf(camera);
        var items = new List<(string Name, bool Ticked)> { ("Free", name is "Iso" or "Persp") };
        items.AddRange(Sides.Select(side => (side.ToString(), side.ToString() == name)));
        items.Add(("Perspective", !camera.Orthographic));
        return items;
    }

    /// <summary>
    /// A view chosen from the gizmo's menu: Free a view from a little above, a side the view from
    /// it, and Perspective switches perspective and orthographic; each keeping the projection
    /// otherwise. Nothing while the view's turning is locked.
    /// </summary>
    /// <exception cref="ArgumentException">Not one the menu lists.</exception>
    public static void Choose(FlyCamera camera, string item)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (camera.RotationLocked || camera.TwoD)
        {
            return;
        }

        if (item == "Free")
        {
            FromAbove(camera, perspective: false);
        }
        else if (item == "Perspective")
        {
            camera.ToggleOrthographic();
        }
        else if (Enum.TryParse(item, out OrientationPart side) && side is >= OrientationPart.Right and <= OrientationPart.Back)
        {
            TurnTo(camera, side, camera.Orthographic);
        }
        else
        {
            throw new ArgumentException($"the gizmo's menu lists no {item}", nameof(item));
        }
    }

    /// <summary>The axis a side's cone sits on, of length one.</summary>
    private static Vector3 Axis(OrientationPart side) => side switch
    {
        OrientationPart.Right => Vector3.UnitX,
        OrientationPart.Top => Vector3.UnitY,
        OrientationPart.Front => Vector3.UnitZ,
        OrientationPart.Left => -Vector3.UnitX,
        OrientationPart.Bottom => -Vector3.UnitY,
        _ => -Vector3.UnitZ,
    };

    /// <summary>The camera turned round its pivot to look from a side, eased.</summary>
    private static void TurnTo(FlyCamera camera, OrientationPart side, bool orthographic) =>
        camera.LookAt(camera.TargetPivot, ViewFrom(side), camera.TargetSize, orthographic: orthographic);

    /// <summary>
    /// The camera turned to look the way it looks across the ground, from half as high as it is
    /// far: the way it heads kept, and from the front where it looks straight down or up.
    /// </summary>
    private static void FromAbove(FlyCamera camera, bool perspective)
    {
        Vector3 forward = Vector3.Transform(-Vector3.UnitZ, camera.TargetRotation);
        var heading = new Vector3(forward.X, 0f, forward.Z);
        heading = heading.LengthSquared() < 1e-4f ? -Vector3.UnitZ : Vector3.Normalize(heading);

        Quaternion turn = FlyCamera.Looking(heading + new Vector3(0f, -0.5f, 0f));
        camera.LookAt(camera.TargetPivot, turn, camera.TargetSize, orthographic: perspective ? false : null);
    }

    /// <summary>The points round <paramref name="points"/>, by Andrew's monotone chain.</summary>
    private static Vector2[] Hull(Vector2[] points)
    {
        Vector2[] sorted = [.. points.OrderBy(point => point.X).ThenBy(point => point.Y)];
        static float Turn(Vector2 o, Vector2 a, Vector2 b) => ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));

        var lower = new List<Vector2>();
        foreach (Vector2 point in sorted)
        {
            while (lower.Count >= 2 && Turn(lower[^2], lower[^1], point) <= 0f)
            {
                lower.RemoveAt(lower.Count - 1);
            }

            lower.Add(point);
        }

        var upper = new List<Vector2>();
        for (int i = sorted.Length - 1; i >= 0; i--)
        {
            while (upper.Count >= 2 && Turn(upper[^2], upper[^1], sorted[i]) <= 0f)
            {
                upper.RemoveAt(upper.Count - 1);
            }

            upper.Add(sorted[i]);
        }

        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        return [.. lower, .. upper];
    }

    /// <summary>Whether a point is inside a shape, by how many of its sides a line to its right crosses.</summary>
    private static bool Inside(Vector2 point, Vector2[] shape)
    {
        bool inside = false;
        for (int i = 0, j = shape.Length - 1; i < shape.Length; j = i++)
        {
            if ((shape[i].Y > point.Y) != (shape[j].Y > point.Y)
                && point.X < ((shape[j].X - shape[i].X) * (point.Y - shape[i].Y) / (shape[j].Y - shape[i].Y)) + shape[i].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
