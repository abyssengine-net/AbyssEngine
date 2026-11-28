using System.Numerics;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Scene panel's camera in its 2D view: looking along -Z at the XY plane, orthographic and
/// kept so; focusing first on what is ahead going in from perspective; turning back to the view
/// it left coming out; and the orientation gizmo hidden and still meanwhile.
/// </summary>
public sealed class FlyCameraTwoDTests
{
    private const float Close = 1e-3f;

    private static void Near(Vector3 expected, Vector3 actual, float within = Close) =>
        Assert.True(Vector3.Distance(expected, actual) <= within, $"{actual} is not {expected}");

    private static void SameTurn(Quaternion expected, Quaternion actual) =>
        Assert.True(Math.Abs(Quaternion.Dot(expected, actual)) > 0.99999f, $"{actual} is not {expected}");

    private static FlyCamera Askew(bool orthographic = false)
    {
        var camera = new FlyCamera();
        camera.LookAt(new Vector3(1f, 0f, -4f), Quaternion.CreateFromYawPitchRoll(0.6f, -0.5f, 0f), 3f, instant: true, orthographic: orthographic);
        return camera;
    }

    /// <summary>
    /// Going into 2D turns the camera round its pivot to look along -Z, +Y up, orthographic, eased;
    /// asking for perspective there does nothing; coming out turns it back to how it looked, in
    /// perspective as it was, or orthographic as it was.
    /// </summary>
    [Fact]
    public void TwoDLooksAlongMinusZAndTurnsBack()
    {
        FlyCamera camera = Askew();
        Quaternion before = camera.Rotation;

        camera.SetTwoD(true);
        Assert.True(camera.TwoD);
        Assert.True(camera.Orthographic);
        SameTurn(Quaternion.Identity, camera.TargetRotation);
        Near(new Vector3(1f, 0f, -4f), camera.TargetPivot);
        camera.Animate(FlyCamera.MoveSeconds);
        Assert.True(camera.Flat);
        Near(-Vector3.UnitZ, camera.Forward);

        camera.SetOrthographic(false);
        Assert.True(camera.Orthographic, "2D is orthographic, whatever is asked");
        camera.ToggleOrthographic();
        Assert.True(camera.Orthographic, "2D is orthographic, whatever is asked");

        camera.SetTwoD(false);
        Assert.False(camera.TwoD);
        Assert.False(camera.Orthographic);
        SameTurn(before, camera.TargetRotation);

        FlyCamera flat = Askew(orthographic: true);
        flat.SetTwoD(true, instant: true);
        flat.SetTwoD(false, instant: true);
        Assert.True(flat.Orthographic, "orthographic going in, orthographic coming out");
    }

    /// <summary>
    /// Going into 2D from perspective focuses first on what the middle of the view shows, as going
    /// orthographic does, and turns round that; orthographic already, it does not.
    /// </summary>
    [Fact]
    public void TwoDFocusesOnWhatIsAheadFromPerspective()
    {
        var camera = new FlyCamera();
        camera.LookAt(new Vector3(0f, 0f, -10f), Quaternion.Identity, 4f, instant: true);
        Vector3 at = camera.Position;
        camera.Ahead = () => new Vector3(0f, 0f, at.Z - 40f);

        camera.SetTwoD(true);
        Near(new Vector3(0f, 0f, at.Z - 40f), camera.TargetPivot);
        Assert.InRange(camera.TargetSize, (40f * MathF.Sin(SceneLens.FieldOfView / 2f)) - Close, (40f * MathF.Sin(SceneLens.FieldOfView / 2f)) + Close);

        FlyCamera flat = Askew(orthographic: true);
        flat.Ahead = () => new Vector3(50f, 50f, 50f);
        flat.SetTwoD(true);
        Near(new Vector3(1f, 0f, -4f), flat.TargetPivot);
    }

    /// <summary>A camera opened in 2D, as a layout opens one, comes out to a view from in front, to the right and above, in perspective.</summary>
    [Fact]
    public void ACameraOpenedInTwoDComesOutFromFrontRight()
    {
        var camera = new FlyCamera();
        camera.OpenInTwoD();
        Assert.True(camera.TwoD);
        Assert.True(camera.Flat);
        camera.SetTwoD(false, instant: true);
        SameTurn(FlyCamera.FromFrontRight, camera.Rotation);
        Assert.False(camera.Orthographic);
        Near(Vector3.Normalize(new Vector3(-1f, -0.7f, -1f)), camera.Forward);
        Assert.True(Math.Abs(Vector3.Transform(Vector3.UnitX, camera.Rotation).Y) < Close, "its sides level");
    }

    /// <summary>In 2D the orientation gizmo shows nothing, and nothing clicked on it or chosen from its menu turns the camera.</summary>
    [Fact]
    public void TheGizmoIsHiddenAndStillInTwoD()
    {
        FlyCamera camera = Askew();
        camera.SetTwoD(true, instant: true);
        var orientation = new SceneOrientation();

        Assert.Equal(0f, orientation.Lay(camera).Shown);
        SceneOrientation.Click(camera, OrientationPart.Top, flat: false);
        SceneOrientation.Click(camera, OrientationPart.Cube, flat: false);
        SceneOrientation.Choose(camera, "Right");
        SameTurn(Quaternion.Identity, camera.TargetRotation);
        Assert.True(camera.Orthographic);
    }
}
