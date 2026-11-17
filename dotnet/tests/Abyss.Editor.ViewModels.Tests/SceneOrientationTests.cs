using System.Numerics;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Scene panel's orientation gizmo: the view from each side, the word under it, where its
/// cones, cube, word and lock are and which shows, what a click on each does, its menu, and its
/// lock.
/// </summary>
public sealed class SceneOrientationTests
{
    private const float Close = 1e-3f;

    private static void Near(Vector3 expected, Vector3 actual, float within = Close) =>
        Assert.True(Vector3.Distance(expected, actual) <= within, $"{actual} is not {expected}");

    /// <summary>A camera looking at the origin turned as <paramref name="rotation"/> is.</summary>
    private static FlyCamera Looking(Quaternion rotation)
    {
        var camera = new FlyCamera();
        camera.LookAt(Vector3.Zero, rotation, 4f, instant: true);
        return camera;
    }

    /// <summary>A camera looking down at the origin from above, in front and to the right, as a view of a scene starts.</summary>
    private static FlyCamera Askew() =>
        Looking(Quaternion.CreateFromYawPitchRoll(0.6f, -0.5f, 0f));

    private static Vector2 Middle(Vector2[] shape) => shape.Aggregate(Vector2.Zero, (sum, point) => sum + point) / shape.Length;

    private static OrientationCone Cone(OrientationLayout layout, OrientationPart side) =>
        layout.Behind.Concat(layout.InFront).Single(cone => cone.Part == side);

    private static Vector3 Forward(Quaternion rotation) => Vector3.Transform(-Vector3.UnitZ, rotation);

    private static void SameTurn(Quaternion expected, Quaternion actual) =>
        Assert.True(Math.Abs(Quaternion.Dot(expected, actual)) > 0.99999f, $"{actual} is not {expected}");

    /// <summary>
    /// Each side's view looks at the pivot from that side: from the right along −X, from the top
    /// down with −Z up, from the front along −Z, and so on; the front's is the camera unturned.
    /// </summary>
    [Fact]
    public void EachSidesViewLooksFromIt()
    {
        Near(-Vector3.UnitX, Forward(SceneOrientation.ViewFrom(OrientationPart.Right)));
        Near(-Vector3.UnitY, Forward(SceneOrientation.ViewFrom(OrientationPart.Top)));
        Near(-Vector3.UnitZ, Vector3.Transform(Vector3.UnitY, SceneOrientation.ViewFrom(OrientationPart.Top)));
        Assert.Equal(Quaternion.Identity, SceneOrientation.ViewFrom(OrientationPart.Front));
        Near(Vector3.UnitX, Forward(SceneOrientation.ViewFrom(OrientationPart.Left)));
        Near(Vector3.UnitY, Forward(SceneOrientation.ViewFrom(OrientationPart.Bottom)));
        Near(Vector3.UnitZ, Forward(SceneOrientation.ViewFrom(OrientationPart.Back)));
        Assert.Throws<ArgumentOutOfRangeException>(() => SceneOrientation.ViewFrom(OrientationPart.Cube));
    }

    /// <summary>
    /// The word under the gizmo is the side the camera looks from, where it looks straight along an
    /// axis, perspective or not; otherwise Persp, or Iso orthographic; and where the camera is
    /// turning to.
    /// </summary>
    [Fact]
    public void TheWordSaysTheSideOrTheProjection()
    {
        foreach (OrientationPart side in SceneOrientation.Sides)
        {
            Assert.Equal(side.ToString(), SceneOrientation.NameOf(Looking(SceneOrientation.ViewFrom(side))));
        }

        FlyCamera camera = Askew();
        Assert.Equal("Persp", SceneOrientation.NameOf(camera));
        camera.SetOrthographic(true, instant: true);
        Assert.Equal("Iso", SceneOrientation.NameOf(camera));

        camera.LookAt(Vector3.Zero, SceneOrientation.ViewFrom(OrientationPart.Top), 4f);
        Assert.Equal("Top", SceneOrientation.NameOf(camera));
    }

    /// <summary>
    /// Seen from the front, the red cone of X is right of the cube, lettered x, the green of Y
    /// above it, and the gray of −X left of it; the two of Z, which the view looks along, show
    /// nothing once settled, and the cube shows only its front face. From askew, every cone shows
    /// and three faces.
    /// </summary>
    [Fact]
    public void TheConesAreWhereTheirAxesAreSeen()
    {
        var orientation = new SceneOrientation();
        FlyCamera camera = Looking(Quaternion.Identity);
        orientation.Settle(camera);
        OrientationLayout layout = orientation.Lay(camera);
        var middle = new Vector2(SceneOrientation.Size / 2f);

        OrientationCone right = Cone(layout, OrientationPart.Right);
        Assert.True(Middle(right.Outline).X > middle.X + 20f, $"{Middle(right.Outline)}");
        Assert.Equal(SceneHandles.AxisColor(0) with { W = SceneOrientation.Neutral.W }, right.Color);
        Assert.True(Middle(Cone(layout, OrientationPart.Top).Outline).Y < middle.Y - 20f);
        OrientationCone left = Cone(layout, OrientationPart.Left);
        Assert.True(Middle(left.Outline).X < middle.X - 20f);
        Assert.Equal(SceneOrientation.Neutral, left.Color);

        Assert.Equal(0f, Cone(layout, OrientationPart.Front).Shown);
        Assert.Equal(0f, Cone(layout, OrientationPart.Back).Shown);
        Assert.Empty(right.Base);
        Assert.Equal(1f, right.Shown);
        Assert.Single(layout.Cube);
        Assert.Equal("Front", layout.Name);

        OrientationLetter x = layout.Letters.Single(letter => letter.Letter == "x");
        Assert.True(x.At.X > Middle(right.Outline).X, $"{x.At}");

        FlyCamera askew = Askew();
        orientation.Settle(askew);
        OrientationLayout seen = orientation.Lay(askew);
        Assert.All(seen.Behind.Concat(seen.InFront), cone => Assert.Equal(1f, cone.Shown));
        Assert.Contains(seen.InFront, cone => cone.Base.Length > 0);
        Assert.Equal(3, seen.Cube.Count);
        Assert.Equal(1f, seen.Fan);
    }

    /// <summary>
    /// What is under a point of the gizmo: a cone that shows, the cube in the middle, the word
    /// under it and the lock in its corner; not a cone that shows nothing, nor anything but the
    /// lock with the view's turning locked, which dims it.
    /// </summary>
    [Fact]
    public void APointOfTheGizmoIsAPartOfIt()
    {
        var orientation = new SceneOrientation();
        FlyCamera camera = Askew();
        orientation.Settle(camera);
        OrientationLayout layout = orientation.Lay(camera);

        foreach (OrientationCone cone in layout.InFront)
        {
            Assert.Equal(cone.Part, SceneOrientation.At(layout, Middle(cone.Outline), locked: false));
        }

        Assert.Equal(OrientationPart.Cube, SceneOrientation.At(layout, new Vector2(SceneOrientation.Size / 2f), locked: false));
        Assert.Equal(OrientationPart.Label, SceneOrientation.At(layout, new Vector2(50f, 104f), locked: false));
        Assert.Equal(OrientationPart.Lock, SceneOrientation.At(layout, new Vector2(84f, 17f), locked: false));
        Assert.Equal(OrientationPart.None, SceneOrientation.At(layout, new Vector2(2f, 98f), locked: false));
        Assert.Equal(OrientationPart.Lock, SceneOrientation.At(layout, new Vector2(84f, 17f), locked: true));
        Assert.Equal(OrientationPart.None, SceneOrientation.At(layout, new Vector2(SceneOrientation.Size / 2f), locked: true));

        FlyCamera front = Looking(Quaternion.Identity);
        orientation.Settle(front);
        OrientationLayout facing = orientation.Lay(front);
        Assert.Equal(OrientationPart.Cube, SceneOrientation.At(facing, new Vector2(SceneOrientation.Size / 2f), locked: false));
        Assert.DoesNotContain(
            SceneOrientation.Sides.Where(side => side is OrientationPart.Front or OrientationPart.Back),
            side => Cone(facing, side).Outline.Any(_ => SceneOrientation.At(facing, Middle(Cone(facing, side).Outline), locked: false) == side));

        front.RotationLocked = true;
        Assert.Equal(SceneOrientation.LockedShown, orientation.Lay(front).Shown);
    }

    /// <summary>
    /// A cone turns the camera round its pivot to look from its side, eased, keeping the
    /// projection; with Shift, or orthographic already, it goes orthographic. The cube and the word
    /// switch the projection; the cube with Shift turns to a view from a little above, in
    /// perspective. The lock locks the view's turning, after which nothing else does anything.
    /// </summary>
    [Fact]
    public void AClickTurnsSwitchesOrLocks()
    {
        FlyCamera camera = Askew();
        camera.LookAt(new Vector3(1f, 2f, 3f), camera.Rotation, 4f, instant: true);

        SceneOrientation.Click(camera, OrientationPart.Top, flat: false);
        Assert.True(camera.Moving);
        SameTurn(SceneOrientation.ViewFrom(OrientationPart.Top), camera.TargetRotation);
        Assert.False(camera.Orthographic);
        camera.Animate(FlyCamera.MoveSeconds);
        Near(new Vector3(1f, 2f, 3f), camera.Pivot);

        SceneOrientation.Click(camera, OrientationPart.Right, flat: true);
        Assert.True(camera.Orthographic);
        SceneOrientation.Click(camera, OrientationPart.Front, flat: false);
        Assert.True(camera.Orthographic, "orthographic already, it stays so");

        SceneOrientation.Click(camera, OrientationPart.Cube, flat: false);
        Assert.False(camera.Orthographic);
        SceneOrientation.Click(camera, OrientationPart.Label, flat: false);
        Assert.True(camera.Orthographic);

        SceneOrientation.Click(camera, OrientationPart.Cube, flat: true);
        Assert.False(camera.Orthographic);
        Vector3 looking = Forward(camera.TargetRotation);
        Near(Vector3.Normalize(new Vector3(0f, -0.5f, -1f)), looking);
        Near(Vector3.UnitX, Vector3.Transform(Vector3.UnitX, camera.TargetRotation));

        SceneOrientation.Click(camera, OrientationPart.Lock, flat: false);
        Assert.True(camera.RotationLocked);
        Quaternion locked = camera.TargetRotation;
        SceneOrientation.Click(camera, OrientationPart.Top, flat: false);
        SceneOrientation.Click(camera, OrientationPart.Cube, flat: false);
        Assert.Equal(locked, camera.TargetRotation);
        Assert.False(camera.Orthographic);
        SceneOrientation.Click(camera, OrientationPart.Lock, flat: false);
        Assert.False(camera.RotationLocked);
    }

    /// <summary>
    /// The menu lists Free, the six sides and Perspective, the side looked from or Free ticked and
    /// Perspective ticked in perspective; a side chosen turns to it, Free to a view from a little
    /// above keeping the projection, and Perspective switches it. Nothing while locked.
    /// </summary>
    [Fact]
    public void TheMenuListsTheViews()
    {
        FlyCamera camera = Looking(SceneOrientation.ViewFrom(OrientationPart.Front));
        IReadOnlyList<(string Name, bool Ticked)> menu = SceneOrientation.Menu(camera);
        Assert.Equal(["Free", "Right", "Top", "Front", "Left", "Bottom", "Back", "Perspective"], menu.Select(item => item.Name));
        Assert.Equal(["Front", "Perspective"], menu.Where(item => item.Ticked).Select(item => item.Name));

        SceneOrientation.Choose(camera, "Bottom");
        SameTurn(SceneOrientation.ViewFrom(OrientationPart.Bottom), camera.TargetRotation);

        SceneOrientation.Choose(camera, "Perspective");
        Assert.True(camera.Orthographic);
        SceneOrientation.Choose(camera, "Free");
        Assert.True(camera.Orthographic, "Free keeps the projection");
        Near(Vector3.Normalize(new Vector3(0f, -0.5f, -1f)), Forward(camera.TargetRotation));
        Assert.Equal(["Free"], SceneOrientation.Menu(camera).Where(item => item.Ticked).Select(item => item.Name));

        camera.RotationLocked = true;
        Quaternion before = camera.TargetRotation;
        SceneOrientation.Choose(camera, "Top");
        Assert.Equal(before, camera.TargetRotation);
        Assert.Throws<ArgumentException>(() => SceneOrientation.Choose(new FlyCamera(), "Sideways"));
    }

    /// <summary>
    /// An axis's cones show where the view looks more than about twenty-six degrees off it, and
    /// not within that: twenty degrees off Y hides Top and Bottom, thirty shows them.
    /// </summary>
    [Fact]
    public void ConesHideWithinAboutTwentySixDegreesOfTheirAxis()
    {
        var orientation = new SceneOrientation();

        FlyCamera near = Looking(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -(MathF.PI / 2f) + (20f * MathF.PI / 180f)));
        orientation.Settle(near);
        Assert.Equal(0f, Cone(orientation.Lay(near), OrientationPart.Top).Shown);
        orientation.Animate(near, 1f);
        Assert.Equal(0f, Cone(orientation.Lay(near), OrientationPart.Bottom).Shown);

        FlyCamera off = Looking(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -(MathF.PI / 2f) + (30f * MathF.PI / 180f)));
        orientation.Settle(off);
        Assert.Equal(1f, Cone(orientation.Lay(off), OrientationPart.Top).Shown);
        orientation.Animate(near, 1f);
        orientation.Animate(off, 1f);
        Assert.Equal(1f, Cone(orientation.Lay(off), OrientationPart.Bottom).Shown);
    }

    /// <summary>
    /// As the view turns to look along an axis, its two cones fade out over about half a second,
    /// and back in as it turns away.
    /// </summary>
    [Fact]
    public void ConesFadeAsTheViewLooksAlongThem()
    {
        var orientation = new SceneOrientation();
        FlyCamera camera = Askew();
        orientation.Settle(camera);

        camera.LookAt(Vector3.Zero, SceneOrientation.ViewFrom(OrientationPart.Top), 4f, instant: true);
        orientation.Animate(camera, 1f / 60f);
        float early = Cone(orientation.Lay(camera), OrientationPart.Top).Shown;
        Assert.InRange(early, 0.5f, 0.99f);

        for (int frame = 0; frame < 30; frame++)
        {
            orientation.Animate(camera, 1f / 60f);
        }

        Assert.True(Cone(orientation.Lay(camera), OrientationPart.Bottom).Shown < 0.05f);
        Assert.Equal(1f, Cone(orientation.Lay(camera), OrientationPart.Right).Shown);
    }
}
