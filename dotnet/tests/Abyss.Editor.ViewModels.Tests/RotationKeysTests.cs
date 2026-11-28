using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A 3D object's turn keyed as whole rotations in the dopesheet: its Rotation row and the angles
/// under it, what picking, moving, copying, pasting, keying and taking out its keys does; and its
/// keys made over from angles to orientations and back.
/// </summary>
public sealed class RotationKeysTests
{
    private static readonly HashSet<string> Nothing = [];

    /// <summary>The rotation of <paramref name="degrees"/> about Y.</summary>
    private static Quaternion AboutY(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);

    /// <summary>
    /// A clip at 12 a second: the Lid's position along X, and its turn as orientations, 0 then 90
    /// about Y, the second held.
    /// </summary>
    private static AnimationClipDocument Clip()
    {
        var clip = new AnimationClipDocument { Samples = 12f };
        clip.Curves.Add(new ClipCurve("Transform.translation.x", false, [new CurveKey(0f, 0f), new CurveKey(6f / 12f, 2f)]) { Path = "Lid" });
        clip.Orientations.Add(new ClipOrientation(true, [new OrientationKey(0f, Quaternion.Identity), new OrientationKey(6f / 12f, AboutY(90f)) { Ease = KeyEase.Constant }]) { Path = "Lid" });
        return clip;
    }

    private static void AssertSame(Quaternion expected, Quaternion actual) =>
        Assert.True(EulerAngles.Same((expected.X, expected.Y, expected.Z, expected.W), (actual.X, actual.Y, actual.Z, actual.W)), $"{expected} is not {actual}");

    /// <summary>
    /// A turn keyed as orientations is its object's Rotation row, where the turn's angles would be,
    /// its diamonds the track's keys, folded over its angles about X, Y and Z; the object's row and
    /// every key's have them too.
    /// </summary>
    [Fact]
    public void ATurnOfOrientationsIsARotationRowOverItsAngles()
    {
        AnimationClipDocument clip = Clip();
        IReadOnlyList<SheetRow> rows = AnimationSheet.Rows(clip, "Box", sprite: false, Nothing);
        Assert.Equal(["summary", "events-lane", "markers-lane", "el:Lid", "curve:0", "orient:0"], rows.Select(row => row.Key));
        SheetRow turn = rows[5];
        Assert.Equal(("Rotation", 1, true, true, false), (turn.Label, turn.Depth, turn.Foldable, turn.Folded, turn.IsAngle));
        Assert.Equal(SceneAnimation.Rotation, turn.Property);
        Assert.Empty(turn.Curves);
        Assert.True(turn.Keyable);
        SheetMark[] keys = [new(MarkKind.Orientation, 0, 0f), new(MarkKind.Orientation, 0, 6f / 12f)];
        Assert.Equal(keys, AnimationSheet.MarksOf(clip, turn));
        Assert.Equal(4, AnimationSheet.MarksOf(clip, rows[3]).Count);
        Assert.Equal(4, AnimationSheet.MarksOf(clip, rows[0]).Count);
        Assert.Equal(4, AnimationSheet.Everything(clip).Count);

        IReadOnlyList<SheetRow> open = AnimationSheet.Rows(clip, "Box", sprite: false, new HashSet<string> { "orient:0" });
        Assert.Equal(["orient:0:0", "orient:0:1", "orient:0:2"], open.Skip(6).Select(row => row.Key));
        Assert.Equal(["x", "y", "z"], open.Skip(6).Select(row => row.Label));
        Assert.All(open.Skip(6), row => Assert.True(row.IsAngle));
        Assert.Equal([0, 1, 2], open.Skip(6).Select(row => row.Axis));
        Assert.Equal(keys, AnimationSheet.MarksOf(clip, open[7]));
    }

    /// <summary>
    /// An orientation moves along by samples, replacing what it lands on of its track; a copy lands
    /// there too and the one copied stays; taken off, a track with none left goes; copied and pasted
    /// it lands on its track, or one made for its object; keyed, it is the rotation there; and it
    /// goes on as it is told.
    /// </summary>
    [Fact]
    public void AnOrientationIsMovedTakenOffCopiedPastedKeyedAndEased()
    {
        AnimationClipDocument clip = Clip();
        var last = new SheetMark(MarkKind.Orientation, 0, 6f / 12f);
        Assert.Equal([new SheetMark(MarkKind.Orientation, 0, 0f)], AnimationSheet.Replaced(clip, [last], -6, copy: false));
        Assert.Equal([new SheetMark(MarkKind.Orientation, 0, 3f / 12f)], AnimationSheet.Move(clip, [last], -3, copy: false));
        Assert.Equal([0f, 3f / 12f], clip.Orientations[0].Keys.Select(key => key.Time));
        Assert.Equal(KeyEase.Constant, clip.Orientations[0].Keys[1].Ease);
        AnimationSheet.Move(clip, [new SheetMark(MarkKind.Orientation, 0, 3f / 12f)], 3, copy: true);
        Assert.Equal([0f, 3f / 12f, 6f / 12f], clip.Orientations[0].Keys.Select(key => key.Time));

        AnimationSheet.SetEase(clip, [new SheetMark(MarkKind.Orientation, 0, 0f)], KeyEase.Linear);
        Assert.Equal(KeyEase.Linear, AnimationSheet.EaseOf(clip, [new SheetMark(MarkKind.Orientation, 0, 0f)]));
        Assert.Null(AnimationSheet.EaseOf(clip, [new SheetMark(MarkKind.Orientation, 0, 0f), new SheetMark(MarkKind.Orientation, 0, 3f / 12f)]));
        Assert.Equal(KeyEase.Linear, AnimationSheet.EaseOf(clip, [new SheetMark(MarkKind.Key, 0, 0f)]));

        // Keyed between two, it is the rotation the track has there, so nothing moves.
        AnimationSheet.SetEase(clip, [new SheetMark(MarkKind.Orientation, 0, 0f)], KeyEase.Curve);
        Quaternion between = clip.Orientations[0].Sample(1f / 12f);
        Assert.Equal([new SheetMark(MarkKind.Orientation, 0, 1f / 12f)], AnimationSheet.Key(clip, [], 1f / 12f, [0]));
        Assert.Equal(between, clip.Orientations[0].Keys[1].Rotation);

        SheetClipboard copied = AnimationSheet.Copy(clip, [new SheetMark(MarkKind.Orientation, 0, 6f / 12f)]);
        Assert.Equal([new SheetMark(MarkKind.Orientation, 0, 9f / 12f)], AnimationSheet.Paste(clip, copied, 9f / 12f));
        Assert.Equal([0f, 1f / 12f, 3f / 12f, 6f / 12f, 9f / 12f], clip.Orientations[0].Keys.Select(key => key.Time));
        Assert.Equal((KeyEase.Constant, AboutY(90f)), (clip.Orientations[0].Keys[^1].Ease, clip.Orientations[0].Keys[^1].Rotation));

        AnimationSheet.Remove(clip, [.. AnimationSheet.MarksOf(clip, AnimationSheet.Rows(clip, "Box", false, Nothing)[5])]);
        Assert.Empty(clip.Orientations);
        Assert.Single(clip.Curves);
        Assert.Equal([new SheetMark(MarkKind.Orientation, 0, 0f)], AnimationSheet.Paste(clip, copied, 0f));
        Assert.Equal("Lid", Assert.Single(clip.Orientations).Path);
        Assert.True(clip.Orientations[0].Smooth);
    }

    /// <summary>
    /// Angles made orientations: a key on each sample any angle is keyed on, the rotation they make
    /// there, an angle not keyed the object's own; going on as the first angle keyed there does; the
    /// angles' curves gone. Made angles again, each key goes on as it did, and the angles are the
    /// ones nearest the key before, so a turn past 180 goes on rather than jumping back.
    /// </summary>
    [Fact]
    public void AnglesAreMadeOrientationsAndBack()
    {
        var clip = new AnimationClipDocument { Samples = 12f };
        clip.Curves.Add(new ClipCurve("Transform.translation.x", false, [new CurveKey(0f, 0f)]) { Path = "Lid" });
        clip.Curves.Add(new ClipCurve("Transform.rotation.y", false, [new CurveKey(0f, 0f), new CurveKey(4f / 12f, 170f), new CurveKey(8f / 12f, 340f) { Ease = KeyEase.Constant }]) { Path = "Lid" });
        clip.Curves.Add(new ClipCurve("Transform.rotation.x", false, [new CurveKey(4f / 12f, 10f)]) { Path = "Lid" });
        Assert.Equal(RotationKeying.EulerAngles, RotationKeys.Of(clip, "Lid"));
        Assert.Equal([true, true, false], RotationKeys.AnglesKeyed(clip, "Lid"));

        Assert.Equal(0, RotationKeys.ToOrientations(clip, "Lid", new Vector3(0f, 0f, 30f)));
        Assert.Equal(RotationKeying.Quaternion, RotationKeys.Of(clip, "Lid"));
        Assert.Equal("Transform.translation.x", Assert.Single(clip.Curves).Field);
        ClipOrientation track = Assert.Single(clip.Orientations);
        Assert.Equal(("Lid", false), (track.Path, track.Smooth));
        Assert.Equal([0f, 4f / 12f, 8f / 12f], track.Keys.Select(key => key.Time));
        Assert.Equal([KeyEase.Curve, KeyEase.Curve, KeyEase.Constant], track.Keys.Select(key => key.Ease));
        Quaternion Made(double x, double y, double z)
        {
            (double qx, double qy, double qz, double qw) = EulerAngles.ToQuaternion([x, y, z]);
            return new Quaternion((float)qx, (float)qy, (float)qz, (float)qw);
        }

        AssertSame(Made(10, 0, 30), track.Keys[0].Rotation);
        AssertSame(Made(10, 170, 30), track.Keys[1].Rotation);
        AssertSame(Made(10, 340, 30), track.Keys[2].Rotation);
        Assert.True(Quaternion.Dot(track.Keys[1].Rotation, track.Keys[2].Rotation) >= 0f, "each key on the side of the one before");
        Assert.Equal(-1, RotationKeys.ToOrientations(clip, "Lid", Vector3.Zero));

        Assert.True(RotationKeys.ToAngles(clip, "Lid"));
        Assert.Empty(clip.Orientations);
        ClipCurve[] angles = [.. new[] { "x", "y", "z" }.Select(axis => clip.Curves.Single(curve => curve.Field == $"Transform.rotation.{axis}"))];
        Assert.All(angles, curve => Assert.Equal(("Lid", false), (curve.Path, curve.Smooth)));
        Assert.Equal([0f, 170f, 340f], angles[1].Keys.Select(key => MathF.Round(key.Value, 3)));
        Assert.Equal([10f, 10f, 10f], angles[0].Keys.Select(key => MathF.Round(key.Value, 3)));
        Assert.Equal([30f, 30f, 30f], angles[2].Keys.Select(key => MathF.Round(key.Value, 3)));
        Assert.Equal([KeyEase.Curve, KeyEase.Curve, KeyEase.Constant], angles[1].Keys.Select(key => key.Ease));
        Assert.False(RotationKeys.ToAngles(clip, "Lid"));
    }

    /// <summary>
    /// Of a rotation's two sets of angles, the one nearest the last is taken - past 90 about X, the
    /// set the angles were going on to, not its twin about Y and Z - each angle wound whole turns
    /// toward the last's; both sets are the same rotation.
    /// </summary>
    [Theory]
    [InlineData(100d, 0d, 0d, 60d, 0d, 0d)]
    [InlineData(20d, 190d, -30d, 10d, 170d, -20d)]
    [InlineData(5d, 725d, 0d, 0d, 715d, 0d)]
    public void TheAnglesNearestTheLastAreTaken(double x, double y, double z, double lastX, double lastY, double lastZ)
    {
        (double X, double Y, double Z) read = EulerAngles.FromQuaternion(Turn(x, y, z).X, Turn(x, y, z).Y, Turn(x, y, z).Z, Turn(x, y, z).W);
        (double X, double Y, double Z) nearest = RotationKeys.Nearest(read, (lastX, lastY, lastZ));
        Assert.Equal((x, y, z), (Math.Round(nearest.X, 3), Math.Round(nearest.Y, 3), Math.Round(nearest.Z, 3)));
        (double X, double Y, double Z) twin = (180d - read.X, read.Y + 180d, read.Z + 180d);
        Quaternion a = Turn(read.X, read.Y, read.Z);
        Quaternion b = Turn(twin.X, twin.Y, twin.Z);
        Assert.True(EulerAngles.Same((a.X, a.Y, a.Z, a.W), (b.X, b.Y, b.Z, b.W)));
        Assert.Equal(read, RotationKeys.Nearest(read, null));

        static Quaternion Turn(double x, double y, double z)
        {
            (double qx, double qy, double qz, double qw) = EulerAngles.ToQuaternion([x, y, z]);
            return new Quaternion((float)qx, (float)qy, (float)qz, (float)qw);
        }
    }
}
