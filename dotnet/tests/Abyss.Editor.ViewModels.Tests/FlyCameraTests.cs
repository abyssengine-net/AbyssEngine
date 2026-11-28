using System.Numerics;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Scene panel's camera flying: the keys moving it along its own axes, the mouse turning it,
/// acceleration while a move goes on, and the wheel changing its speed.
/// </summary>
public sealed class FlyCameraTests
{
    private const float Close = 1e-4f;

    /// <summary>A camera at the origin looking along -Z, held by the right button.</summary>
    private static FlyCamera Flying()
    {
        var camera = new FlyCamera();
        camera.Begin();
        return camera;
    }

    private static void Near(Vector3 expected, Vector3 actual, float within = Close) =>
        Assert.True(Vector3.Distance(expected, actual) <= within, $"{actual} is not {expected}");

    private static void Near(float expected, float actual, float within = Close) =>
        Assert.InRange(actual, expected - within, expected + within);

    private static Vector3 Forward(FlyCamera camera) => Vector3.Transform(-Vector3.UnitZ, camera.Rotation);

    private static Vector3 Right(FlyCamera camera) => Vector3.Transform(Vector3.UnitX, camera.Rotation);

    /// <summary>
    /// W, S, A, D, E and Q move the camera forward, back, left, right, up and down, each at 9
    /// meters a second at a speed of 1, the first second of a move.
    /// </summary>
    [Theory]
    [InlineData(FlyAxis.Forward, 0f, 0f, -9f)]
    [InlineData(FlyAxis.Backward, 0f, 0f, 9f)]
    [InlineData(FlyAxis.Left, -9f, 0f, 0f)]
    [InlineData(FlyAxis.Right, 9f, 0f, 0f)]
    [InlineData(FlyAxis.Up, 0f, 9f, 0f)]
    [InlineData(FlyAxis.Down, 0f, -9f, 0f)]
    public void EachKeyMovesTheCameraItsWay(FlyAxis axis, float x, float y, float z)
    {
        FlyCamera camera = Flying();

        camera.Key(axis, true);
        camera.Fly(1f, false);

        Near(new Vector3(x, y, z), camera.Position);
        Assert.Equal(FlyCamera.StartingSpeed, camera.FlySpeed);
    }

    /// <summary>
    /// A move is along the camera's own axes, turned by the view's rotation: turned to look along
    /// +X, W goes along +X; looking straight down, E goes the way the top of the view points, along
    /// -Z.
    /// </summary>
    [Fact]
    public void AMoveIsAlongTheCamerasOwnAxes()
    {
        FlyCamera camera = Flying();
        camera.Place(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2f));

        camera.Key(FlyAxis.Forward, true);
        camera.Fly(1f, false);
        Near(new Vector3(9f, 0f, 0f), camera.Position);

        camera.End();
        camera.Begin();
        camera.Place(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f));

        camera.Key(FlyAxis.Up, true);
        camera.Fly(1f, false);
        Near(new Vector3(0f, 0f, -9f), camera.Position);
    }

    /// <summary>
    /// Two keys at once go their way together no faster than one, as the direction's length is
    /// taken out before the speed.
    /// </summary>
    [Fact]
    public void TwoKeysAtOnceGoNoFasterThanOne()
    {
        FlyCamera camera = Flying();

        camera.Key(FlyAxis.Forward, true);
        camera.Key(FlyAxis.Right, true);
        camera.Fly(1f, false);

        float side = 9f / MathF.Sqrt(2f);
        Near(new Vector3(side, 0f, -side), camera.Position);
    }

    /// <summary>
    /// A move starts at 9 meters a second and goes 1.8 times faster for each second it goes on;
    /// every key let go ends it, and the next starts at 9 again.
    /// </summary>
    [Fact]
    public void AMoveGoesFasterTheLongerItGoesOn()
    {
        FlyCamera camera = Flying();
        camera.Key(FlyAxis.Forward, true);

        camera.Fly(0.5f, false);
        Assert.Equal(9f, camera.FlySpeed);
        Near(-4.5f, camera.Position.Z);

        camera.Fly(1f, false);
        Near(9f * 1.8f, camera.FlySpeed);
        Near(-4.5f - (9f * 1.8f), camera.Position.Z);

        camera.Fly(2f, false);
        Near(9f * 1.8f * 1.8f * 1.8f, camera.FlySpeed, 1e-3f);

        camera.Key(FlyAxis.Forward, false);
        camera.Fly(1f, false);
        Assert.Equal(0f, camera.FlySpeed);

        camera.Key(FlyAxis.Backward, true);
        camera.Fly(0.1f, false);
        Assert.Equal(9f, camera.FlySpeed);
    }

    /// <summary>Shift makes a move five times faster, and what it multiplies is the move's speed after acceleration.</summary>
    [Fact]
    public void ShiftMakesAMoveFiveTimesFaster()
    {
        FlyCamera camera = Flying();
        camera.Key(FlyAxis.Forward, true);

        camera.Fly(1f, true);

        Near(-45f, camera.Position.Z);
        Assert.Equal(9f, camera.FlySpeed);
    }

    /// <summary>
    /// The key pressed last on an axis wins, and letting it go hands the axis to its opposite if
    /// that is still down.
    /// </summary>
    [Fact]
    public void TheKeyPressedLastOnAnAxisWins()
    {
        FlyCamera camera = Flying();

        camera.Key(FlyAxis.Left, true);
        camera.Key(FlyAxis.Right, true);
        camera.Fly(1f, false);
        Near(new Vector3(9f, 0f, 0f), camera.Position);

        camera.Key(FlyAxis.Right, false);
        camera.Fly(1f / 1.8f, false);
        Assert.True(camera.Position.X < 9f, "letting go of D while A is down goes left");

        camera.Key(FlyAxis.Left, false);
        Vector3 stopped = camera.Position;
        camera.Fly(1f, false);
        Assert.Equal(stopped, camera.Position);
        Assert.Equal(0f, camera.FlySpeed);
    }

    /// <summary>
    /// Nothing moves the camera but flying: keys, the mouse and the wheel do nothing before the
    /// right button holds it, and a key down when it lets go is forgotten.
    /// </summary>
    [Fact]
    public void OnlyAFlyingCameraMoves()
    {
        var camera = new FlyCamera();

        camera.Key(FlyAxis.Forward, true);
        camera.Turn(100f, 100f);
        Assert.False(camera.Scroll(1f));
        camera.Fly(1f, false);

        Assert.Equal(Vector3.Zero, camera.Position);
        Assert.Equal(Quaternion.Identity, camera.Rotation);
        Assert.Equal(1f, camera.Speed);

        // W went down before the button did, so it moves nothing once flying.
        camera.Begin();
        camera.Fly(1f, false);
        Assert.Equal(Vector3.Zero, camera.Position);
        camera.End();

        camera.Begin();
        camera.Key(FlyAxis.Forward, true);
        camera.Fly(1f, false);
        camera.End();
        Assert.False(camera.Flying);
        Assert.Equal(0f, camera.FlySpeed);

        Vector3 there = camera.Position;
        camera.Begin();
        camera.Fly(1f, false);
        Assert.Equal(there, camera.Position);
    }

    /// <summary>
    /// The mouse turns the view 0.003 radians a unit: right looks right, down looks down, the
    /// second about the view's own right and the first about the world's up, so the view never
    /// leans to one side.
    /// </summary>
    [Fact]
    public void TheMouseTurnsTheViewWithoutLeaningIt()
    {
        FlyCamera camera = Flying();

        camera.Turn(100f, 0f);
        const float yaw = 0.3f;
        Near(new Vector3(MathF.Sin(yaw), 0f, -MathF.Cos(yaw)), Forward(camera));

        camera.Place(Vector3.Zero, Quaternion.Identity);
        camera.Turn(0f, 100f);
        Near(new Vector3(0f, -MathF.Sin(yaw), -MathF.Cos(yaw)), Forward(camera));

        // Down, then right: the view's right stays level with the ground.
        camera.Turn(300f, 0f);
        Near(0f, Right(camera).Y);
        Assert.True(Forward(camera).Y < 0f, "it still looks down");
        Near(1f, camera.Rotation.Length());
    }

    /// <summary>
    /// The wheel rolled away speeds the camera up and rolled back slows it, three hundredths of the
    /// way from 0.01 to 2 a notch, and no further than either end; a speed of 2 moves twice as far.
    /// </summary>
    [Fact]
    public void TheWheelChangesTheSpeedBetweenSlowestAndFastest()
    {
        FlyCamera camera = Flying();
        Assert.Equal(1f, camera.Speed);

        Assert.True(camera.Scroll(1f));
        Near(0.53f, camera.SpeedAlong);
        Near(0.01f + (1.99f * 0.53f), camera.Speed);

        Assert.True(camera.Scroll(-2f));
        Near(0.47f, camera.SpeedAlong);

        Assert.False(camera.Scroll(0f));

        camera.Scroll(100f);
        Assert.Equal(1f, camera.SpeedAlong);
        Near(FlyCamera.FastestSpeed, camera.Speed);

        camera.Key(FlyAxis.Forward, true);
        camera.Fly(1f, false);
        Near(-18f, camera.Position.Z);

        camera.Scroll(-100f);
        Assert.Equal(0f, camera.SpeedAlong);
        Near(FlyCamera.SlowestSpeed, camera.Speed);
    }

    /// <summary>
    /// The speed as the view writes it when the wheel changes it: two decimals and an x, three
    /// decimals under a tenth with the zeros off the end.
    /// </summary>
    [Fact]
    public void TheSpeedIsWrittenWithTwoDecimalsAndAnX()
    {
        FlyCamera camera = Flying();
        Assert.Equal("1.00x", camera.SpeedText);

        camera.Scroll(1f);
        Assert.Equal("1.06x", camera.SpeedText);

        camera.Scroll(100f);
        Assert.Equal("2.00x", camera.SpeedText);

        camera.Scroll(-100f);
        Assert.Equal("0.01x", camera.SpeedText);

        // Sixteen notches down from half way is two hundredths along, a speed of 0.0498.
        FlyCamera fresh = Flying();
        fresh.Scroll(-16f);
        Assert.Equal("0.05x", fresh.SpeedText);

        // A trackpad scrolls in fractions of a notch, and lands where the third decimal shows.
        FlyCamera pad = Flying();
        pad.Scroll(-16.2f);
        Assert.Equal("0.038x", pad.SpeedText);
    }

    /// <summary>Placing the camera keeps its rotation a rotation, whatever it was given.</summary>
    [Fact]
    public void PlacingTheCameraKeepsItsRotationWhole()
    {
        var camera = new FlyCamera();

        camera.Place(new Vector3(1f, 2f, 3f), new Quaternion(0f, 2f, 0f, 0f));

        Assert.Equal(new Vector3(1f, 2f, 3f), camera.Position);
        Near(1f, camera.Rotation.Length());
        Assert.False(camera.Flying);
    }
}
