using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>How a clip keys an object's turn in 3D.</summary>
public enum RotationKeying
{
    /// <summary>As its three angles in degrees, a curve each: the Inspector's numbers, so keys of 0 and 720 spin twice.</summary>
    EulerAngles,

    /// <summary>As whole rotations, each key going to the next the shortest way.</summary>
    Quaternion,
}

/// <summary>
/// A clip's keys of an object's turn in 3D, made one way from the other: three curves of its angles
/// (<see cref="SceneAnimation.Rotation"/>), or one track of its orientations (<see cref="ClipOrientation"/>).
/// </summary>
/// <remarks>
/// <b>Angles to orientations</b> key a rotation at each sample any angle is keyed on, the one the
/// angles make there, so a turn of more than half a circle between two keys goes the short way.
/// <b>Orientations to angles</b> read each key as the set of angles nearest the key before's, so the
/// turn goes on as it did rather than jumping a whole circle where an angle passes 180.
/// </remarks>
public static class RotationKeys
{
    /// <summary>The fields a turn's angles are keyed in: about X, Y and Z.</summary>
    private static IReadOnlyList<string> Fields => SceneAnimation.Rotation.Fields;

    /// <summary>How <paramref name="document"/> keys the turn of what <paramref name="path"/> names: as orientations where it has a track of them, which the engine plays over any angles; as angles otherwise.</summary>
    public static RotationKeying Of(AnimationClipDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Orientations.Exists(track => track.Path == path) ? RotationKeying.Quaternion : RotationKeying.EulerAngles;
    }

    /// <summary>Whether <paramref name="document"/> keys each of the angles of <paramref name="path"/>'s turn, about X, Y and Z.</summary>
    public static IReadOnlyList<bool> AnglesKeyed(AnimationClipDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        return [.. Fields.Select(field => document.Curves.Exists(curve => curve.Path == path && curve.Field == field))];
    }

    /// <summary>
    /// Makes the angles <paramref name="document"/> keys of <paramref name="path"/>'s turn one track of
    /// orientations in their place: a key on each sample any of them is keyed on, the rotation the
    /// angles make there, an angle no curve keys taken from <paramref name="under"/>; going on as the
    /// first angle keyed there does. Returns the track's place among the clip's; -1 where no angle is keyed.
    /// </summary>
    /// <param name="document">The clip.</param>
    /// <param name="path">What turns, as a curve names it.</param>
    /// <param name="under">The object's own angles about X, Y and Z, in degrees.</param>
    public static int ToOrientations(AnimationClipDocument document, string path, Vector3 under)
    {
        ArgumentNullException.ThrowIfNull(document);
        int[] curves = [.. Fields.Select(field => document.Curves.FindIndex(curve => curve.Path == path && curve.Field == field))];
        if (curves.All(at => at < 0))
        {
            return -1;
        }

        float rate = document.Samples;
        bool smooth = document.Curves[curves.First(at => at >= 0)].Smooth;
        KeyEase plain = smooth ? KeyEase.Smooth : KeyEase.Linear;
        List<OrientationKey> keys = [];
        Quaternion? last = null;
        var samples = curves.Where(at => at >= 0)
            .SelectMany(at => document.Curves[at].Keys.Select(key => (Curve: document.Curves[at], Key: key)))
            .GroupBy(each => AnimationSheet.Sample(each.Key.Time, rate))
            .OrderBy(group => group.Key);
        foreach (var keyed in samples)
        {
            (ClipCurve curve, CurveKey key) = keyed.First();
            float time = key.Time;
            double[] angles = [.. curves.Select((at, axis) => at >= 0 ? document.Curves[at].Sample(time) : under[axis])];
            (double x, double y, double z, double w) = EulerAngles.ToQuaternion(angles);
            var rotation = Quaternion.Normalize(new Quaternion((float)x, (float)y, (float)z, (float)w));

            // On the side of the key before, as a file of orientations a person reads expects; the engine goes the shortest way either way.
            if (last is { } before && Quaternion.Dot(before, rotation) < 0f)
            {
                rotation = -rotation;
            }

            last = rotation;
            KeyEase ease = curve.EaseOf(key);
            keys.Add(new OrientationKey(time, rotation) { Ease = ease == plain ? KeyEase.Curve : ease });
        }

        foreach (int at in curves.Where(at => at >= 0).OrderDescending())
        {
            document.Curves.RemoveAt(at);
        }

        document.Orientations.RemoveAll(track => track.Path == path);
        document.Orientations.Add(new ClipOrientation(smooth, keys) { Path = path });
        return document.Orientations.Count - 1;
    }

    /// <summary>
    /// Makes <paramref name="document"/>'s orientations of <paramref name="path"/>'s turn three curves
    /// of its angles in their place, keyed where the orientations were and going on as they did, each
    /// key's angles the set nearest the key before's (<see cref="Nearest"/>). False where it has no
    /// orientations of it.
    /// </summary>
    public static bool ToAngles(AnimationClipDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Orientations.Find(each => each.Path == path) is not { } track)
        {
            return false;
        }

        KeyEase plain = track.Smooth ? KeyEase.Smooth : KeyEase.Linear;
        List<CurveKey>[] axes = [[], [], []];
        (double X, double Y, double Z)? last = null;
        foreach (OrientationKey key in track.Keys)
        {
            (double X, double Y, double Z) angles = Nearest(EulerAngles.FromQuaternion(key.Rotation.X, key.Rotation.Y, key.Rotation.Z, key.Rotation.W), last);
            last = angles;
            KeyEase ease = track.EaseOf(key);
            KeyEase said = ease == plain ? KeyEase.Curve : ease;
            axes[0].Add(new CurveKey(key.Time, (float)angles.X) { Ease = said });
            axes[1].Add(new CurveKey(key.Time, (float)angles.Y) { Ease = said });
            axes[2].Add(new CurveKey(key.Time, (float)angles.Z) { Ease = said });
        }

        document.Orientations.RemoveAll(each => each.Path == path);
        document.Curves.RemoveAll(curve => curve.Path == path && Fields.Contains(curve.Field));
        for (int axis = 0; axis < 3; axis++)
        {
            document.Curves.Add(new ClipCurve(Fields[axis], track.Smooth, axes[axis]) { Path = path });
        }

        return true;
    }

    /// <summary>
    /// Of the angles that make the same rotation as <paramref name="angles"/>, the set nearest
    /// <paramref name="last"/>: <paramref name="angles"/> or the other set every rotation has —
    /// 180 − x about X and half a turn more about Y and Z — each angle a whole number of turns from
    /// where it is put nearest the last's. <paramref name="angles"/> where there is no last.
    /// </summary>
    public static (double X, double Y, double Z) Nearest((double X, double Y, double Z) angles, (double X, double Y, double Z)? last)
    {
        if (last is not { } before)
        {
            return angles;
        }

        static double Toward(double angle, double near) => angle + (360d * Math.Round((near - angle) / 360d));
        (double X, double Y, double Z) Wound((double X, double Y, double Z) set) => (Toward(set.X, before.X), Toward(set.Y, before.Y), Toward(set.Z, before.Z));
        double Far((double X, double Y, double Z) set) => Math.Abs(set.X - before.X) + Math.Abs(set.Y - before.Y) + Math.Abs(set.Z - before.Z);
        (double X, double Y, double Z) own = Wound(angles);
        (double X, double Y, double Z) other = Wound((180d - angles.X, angles.Y + 180d, angles.Z + 180d));
        return Far(other) < Far(own) - 1e-6 ? other : own;
    }
}
