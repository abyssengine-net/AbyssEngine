using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the Scene panel draws over the scene for the skins' bones while its Bones button is on: a
/// bone from each joint to each joint under it, and a dot at every joint; and the joint under a
/// point of the view, which a click there picks.
/// </summary>
/// <remarks>
/// <para>
/// <b>A bone is an octahedron, outlined</b>: from the joint it starts from to the one it ends at,
/// widest a fifth of the way along, where it is a square reaching a tenth of its length out from
/// its middle, and pointed at both joints. The square is turned as the joint it starts from is
/// turned, so a joint turned about its bone shows it. Every bone is drawn over whatever is in front
/// of it, as the outline of what is picked is.
/// </para>
/// <para>
/// <b>A bone is its joint's.</b> A click on one picks the joint it starts from, and a click on a
/// dot picks its joint, which is the only way to a joint no bone starts from: the end of a chain,
/// a hand or a head. A dot is under the pointer before any bone, being the smaller. A bone and its
/// dot are lit under the pointer, and orange while their joint is picked.
/// </para>
/// </remarks>
public static class SceneBones
{
    /// <summary>The color of a bone and its dot: a pale blue, nearly white.</summary>
    public static readonly Vector4 BoneColor = new(214f / 255f, 232f / 255f, 1f, 0.92f);

    /// <summary>The color of a bone and its dot under the pointer: a pale yellow.</summary>
    public static readonly Vector4 HoverColor = new(1f, 240f / 255f, 170f / 255f, 1f);

    /// <summary>How far along a bone it is widest: a fifth of the way.</summary>
    public const float Waist = 0.2f;

    /// <summary>How far out from its middle a bone reaches where it is widest, for its length: a tenth.</summary>
    public const float Width = 0.1f;

    /// <summary>How many pixels across a joint's dot is drawn.</summary>
    public const float DotSize = 6f;

    /// <summary>How many pixels from a joint's dot the pointer can be and be on it.</summary>
    public const float DotReach = 6f;

    /// <summary>How many pixels from a bone the pointer can be and be on it.</summary>
    public const float BoneReach = 4f;

    /// <summary>How many corners a bone has: where it starts, the four of its square, and where it ends.</summary>
    public const int Corners = 6;

    /// <summary>
    /// The twelve edges of a bone, as pairs of its corners (see <see cref="Octahedron"/>): from where
    /// it starts to each corner of its square, from each to where it ends, and round the square.
    /// </summary>
    public static ReadOnlySpan<int> Edges =>
    [
        0, 1, 0, 2, 0, 3, 0, 4,
        1, 5, 2, 5, 3, 5, 4, 5,
        1, 2, 2, 3, 3, 4, 4, 1,
    ];

    /// <summary>
    /// The bones among <paramref name="joints"/>: each joint with a joint above it, and that joint, the
    /// one it starts from first. One whose ends are in one place is no bone.
    /// </summary>
    public static IReadOnlyList<(SceneBone From, SceneBone To)> Bones(IReadOnlyList<SceneBone> joints)
    {
        ArgumentNullException.ThrowIfNull(joints);

        var known = new Dictionary<ulong, SceneBone>(joints.Count);
        foreach (SceneBone joint in joints)
        {
            known[joint.Entity] = joint;
        }

        var bones = new List<(SceneBone, SceneBone)>(joints.Count);
        foreach (SceneBone joint in joints)
        {
            if (joint.Parent != 0 && known.TryGetValue(joint.Parent, out SceneBone from)
                && Vector3.DistanceSquared(from.Position, joint.Position) > 0f)
            {
                bones.Add((from, joint));
            }
        }

        return bones;
    }

    /// <summary>
    /// The corners of the bone from <paramref name="from"/> to <paramref name="to"/>, its square
    /// turned as <paramref name="turned"/> is, in world space, written into
    /// <paramref name="corners"/>, <see cref="Corners"/> of them: where it starts, its square in
    /// order round it, and where it ends. False, and nothing written, where its ends are in one place.
    /// </summary>
    /// <remarks>
    /// The square's first corner is the way the joint's X axis points, across the bone: X less what
    /// of it is along the bone. Where X lies along the bone, its Y, then its Z.
    /// </remarks>
    public static bool Octahedron(Vector3 from, Vector3 to, Quaternion turned, Span<Vector3> corners)
    {
        float length = Vector3.Distance(from, to);
        if (length <= 0f || corners.Length < Corners)
        {
            return false;
        }

        Vector3 along = (to - from) / length;
        Vector3 first = Vector3.Zero;
        foreach (Vector3 axis in (ReadOnlySpan<Vector3>)[Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ])
        {
            Vector3 turnedAxis = Vector3.Transform(axis, turned);
            Vector3 across = turnedAxis - (along * Vector3.Dot(turnedAxis, along));
            if (across.LengthSquared() > 1e-6f)
            {
                first = Vector3.Normalize(across);
                break;
            }
        }

        Vector3 second = Vector3.Cross(along, first);
        Vector3 waist = from + (along * length * Waist);
        float reach = length * Width;

        corners[0] = from;
        corners[1] = waist + (first * reach);
        corners[2] = waist + (second * reach);
        corners[3] = waist - (first * reach);
        corners[4] = waist - (second * reach);
        corners[5] = to;
        return true;
    }

    /// <summary>
    /// The color of <paramref name="joint"/>'s bones and its dot: orange while it is among
    /// <paramref name="picked"/>, as the outline of what is picked is, lit while it is
    /// <paramref name="hover"/>, and pale otherwise.
    /// </summary>
    public static Vector4 ColorOf(ulong joint, IReadOnlyCollection<ulong> picked, ulong hover)
    {
        ArgumentNullException.ThrowIfNull(picked);

        return picked.Contains(joint) ? SceneGizmos.PickedOutline
            : joint == hover ? HoverColor
            : BoneColor;
    }

    /// <summary>
    /// The joint under <paramref name="at"/>, of the bones <paramref name="joints"/> make, seen by
    /// <paramref name="camera"/> into a view <paramref name="size"/> big; zero for none. The nearest
    /// dot within reach, before any bone; otherwise the joint the nearest bone within reach starts
    /// from, the one whose middle is nearer the pointer where it is over more than one.
    /// </summary>
    public static ulong Under(IReadOnlyList<SceneBone> joints, FlyCamera camera, Vector2 size, Vector2 at)
    {
        ArgumentNullException.ThrowIfNull(joints);
        ArgumentNullException.ThrowIfNull(camera);

        ulong dot = 0;
        float nearestDot = DotReach;
        foreach (SceneBone joint in joints)
        {
            if (SceneLens.ToScreen(camera, joint.Position, size) is { } where && Vector2.Distance(where, at) <= nearestDot)
            {
                nearestDot = Vector2.Distance(where, at);
                dot = joint.Entity;
            }
        }

        if (dot != 0)
        {
            return dot;
        }

        ulong found = 0;
        (float Shape, float Middle) nearest = (BoneReach, float.PositiveInfinity);
        Span<Vector3> corners = stackalloc Vector3[Corners];
        var seen = new Vector2[Corners];

        foreach ((SceneBone from, SceneBone to) in Bones(joints))
        {
            if (SceneLens.Segment(camera, from.Position, to.Position, size) is not { } middle)
            {
                continue;
            }

            float toMiddle = ScreenShapes.ToSegment(at, middle.From, middle.To);
            float toShape = toMiddle;
            if (Octahedron(from.Position, to.Position, from.Rotation, corners) && Projected(corners, camera, size, seen)
                && Near(seen, at, BoneReach))
            {
                toShape = MathF.Min(toShape, ScreenShapes.ToShape(at, seen));
            }

            if (toShape < nearest.Shape || (toShape == nearest.Shape && toMiddle < nearest.Middle))
            {
                nearest = (toShape, toMiddle);
                found = from.Entity;
            }
        }

        return found;
    }

    /// <summary>Every corner on the screen, written into <paramref name="seen"/>; false where any is behind the camera.</summary>
    private static bool Projected(ReadOnlySpan<Vector3> corners, FlyCamera camera, Vector2 size, Vector2[] seen)
    {
        for (int i = 0; i < corners.Length; i++)
        {
            if (SceneLens.ToScreen(camera, corners[i], size) is not { } where)
            {
                return false;
            }

            seen[i] = where;
        }

        return true;
    }

    /// <summary>Whether <paramref name="at"/> is within <paramref name="reach"/> of the box round <paramref name="points"/>.</summary>
    private static bool Near(Vector2[] points, Vector2 at, float reach)
    {
        Vector2 low = points[0];
        Vector2 high = points[0];
        foreach (Vector2 point in points)
        {
            low = Vector2.Min(low, point);
            high = Vector2.Max(high, point);
        }

        return at.X >= low.X - reach && at.X <= high.X + reach && at.Y >= low.Y - reach && at.Y <= high.Y + reach;
    }
}
