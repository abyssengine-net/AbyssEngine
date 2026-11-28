using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Scene panel's camera about its pivot: looking at a point from as far back as its size
/// says, moves to a place eased over half a second, framing what is picked, orbiting round the
/// pivot, panning it across the view, zooming with the wheel and with a drag, the arrow keys, and
/// flying carrying the pivot along.
/// </summary>
public sealed class FlyCameraPivotTests
{
    private const float Close = 1e-3f;

    private static readonly Vector2 View = new(800f, 600f);

    private static void Near(Vector3 expected, Vector3 actual, float within = Close) =>
        Assert.True(Vector3.Distance(expected, actual) <= within, $"{actual} is not {expected}");

    private static void Near(Vector2 expected, Vector2 actual, float within) =>
        Assert.True(Vector2.Distance(expected, actual) <= within, $"{actual} is not {expected}");

    private static void Near(float expected, float actual, float within = Close) =>
        Assert.InRange(actual, expected - within, expected + within);

    /// <summary>A camera looking at <paramref name="pivot"/> along -Z, taking in a sphere <paramref name="size"/> across.</summary>
    private static FlyCamera Looking(Vector3 pivot, float size = 4f)
    {
        var camera = new FlyCamera();
        camera.LookAt(pivot, Quaternion.Identity, size, instant: true);
        return camera;
    }

    private static HandlePlacement Box(Vector3 low, Vector3 high) =>
        new() { Entity = 1, Bounded = true, Low = low, High = high, World = Affine.Identity with { Translation = (low + high) / 2f } };

    /// <summary>
    /// The pivot is as far ahead as a sphere of the size just fills the view, top to bottom: the
    /// size over the sine of half the field of view; and the camera is that far back from it.
    /// </summary>
    [Fact]
    public void ThePivotIsAsFarAheadAsItsSphereFillsTheView()
    {
        FlyCamera camera = Looking(new Vector3(1f, 2f, 3f), 2f);

        float distance = 2f / MathF.Sin(MathF.PI / 8f);
        Near(distance, camera.Distance);
        Near(new Vector3(1f, 2f, 3f), camera.Pivot);
        Near(new Vector3(1f, 2f, 3f + distance), camera.Position);
        Near(2f, FlyCamera.SizeFor(FlyCamera.DistanceFor(2f)));
    }

    /// <summary>
    /// A move to a place takes half a second, fast at first and slowing to a stop: a quarter of a
    /// second in it is fifteen sixteenths of the way, a second quarter there, and then it is done.
    /// </summary>
    [Fact]
    public void AMoveToAPlaceIsEasedOverHalfASecond()
    {
        FlyCamera camera = Looking(Vector3.Zero, 4f);
        Quaternion turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);

        camera.LookAt(new Vector3(16f, 0f, 0f), turned, 8f);
        Assert.True(camera.Moving);
        Near(Vector3.Zero, camera.Pivot);

        camera.Animate(0.25f);
        Near(new Vector3(15f, 0f, 0f), camera.Pivot, 1e-2f);
        Near(7.75f, camera.Size, 1e-3f);
        Assert.True(camera.Moving);
        Near(Vector3.Transform(-Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f * 15f / 16f)), camera.Forward);

        camera.Animate(0.25f);
        Assert.False(camera.Moving);
        Near(new Vector3(16f, 0f, 0f), camera.Pivot);
        Near(8f, camera.Size);
        Assert.True(Math.Abs(Quaternion.Dot(turned, camera.Rotation)) > 0.99999f);
    }

    /// <summary>
    /// Framing takes the pivot to the middle of the box round all that is picked, and the size to
    /// the sphere round that box, the way the camera looks kept; something that draws nothing is a
    /// point, framed at the size a camera starts at; nothing picked frames nothing.
    /// </summary>
    [Fact]
    public void FramingTakesThePivotToTheMiddleOfWhatIsPicked()
    {
        FlyCamera camera = Looking(Vector3.Zero, 4f);
        camera.Orbit(50f, 30f);
        Quaternion looking = camera.Rotation;

        Assert.True(camera.Frame([Box(new Vector3(2f, 0f, 0f), new Vector3(4f, 2f, 2f)), Box(new Vector3(6f, 0f, 0f), new Vector3(8f, 2f, 2f))]));
        camera.Animate(FlyCamera.MoveSeconds);

        Near(new Vector3(5f, 1f, 1f), camera.Pivot);
        Near(new Vector3(3f, 1f, 1f).Length(), camera.Size);
        Assert.True(Math.Abs(Quaternion.Dot(looking, camera.Rotation)) > 0.99999f);

        var light = new HandlePlacement { Entity = 2, World = Affine.Identity with { Translation = new Vector3(-3f, 4f, 0f) } };
        Assert.True(camera.Frame([light]));
        camera.Animate(FlyCamera.MoveSeconds);
        Near(new Vector3(-3f, 4f, 0f), camera.Pivot);
        Near(FlyCamera.DefaultSize, camera.Size);

        Assert.False(camera.Frame([]));
    }

    /// <summary>
    /// An orbit turns the camera round its pivot, which stays where it is, as far away as it was:
    /// right turns the view right, and down looks down on the pivot from above.
    /// </summary>
    [Fact]
    public void AnOrbitTurnsRoundThePivot()
    {
        FlyCamera camera = Looking(new Vector3(1f, 0f, -2f), 3f);
        float distance = camera.Distance;

        camera.Orbit(100f, 0f);
        Near(new Vector3(1f, 0f, -2f), camera.Pivot);
        Near(distance, Vector3.Distance(camera.Position, camera.Pivot));
        Vector3 turned = Vector3.Transform(-Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -100f * FlyCamera.OrbitPerPixel));
        Near(turned, camera.Forward);

        camera.Orbit(0f, 200f);
        Near(new Vector3(1f, 0f, -2f), camera.Pivot);
        Assert.True(camera.Forward.Y < -0.5f, $"{camera.Forward} does not look down");
        Assert.True(camera.Position.Y > camera.Pivot.Y, "not above the pivot");
    }

    /// <summary>
    /// A pan slides the pivot across the view so a point at its depth stays under the pointer: the
    /// pointer moved some pixels moves that point the same pixels on the screen. Shift pans four
    /// times as far.
    /// </summary>
    [Fact]
    public void APanKeepsWhatIsUnderThePointerUnderIt()
    {
        FlyCamera camera = Looking(new Vector3(0f, 0f, -5f), 2f);
        camera.Orbit(40f, 25f);
        Vector3 held = camera.Pivot + (Vector3.Transform(Vector3.UnitX, camera.Rotation) * 0.5f);
        Vector2 before = Assert.IsType<Vector2>(SceneLens.ToScreen(camera, held, View));
        Quaternion looking = camera.Rotation;

        camera.Pan(30f, -20f, View, faster: false);

        Near(before + new Vector2(30f, -20f), Assert.IsType<Vector2>(SceneLens.ToScreen(camera, held, View)), 0.05f);
        Assert.Equal(looking, camera.Rotation);

        Vector3 pivot = camera.Pivot;
        camera.Pan(10f, 0f, View, faster: true);
        float pixel = 2f * camera.Distance * MathF.Tan(MathF.PI / 8f) / View.Y;
        Near(40f * pixel, Vector3.Distance(pivot, camera.Pivot));
    }

    /// <summary>
    /// The wheel zooms about the pivot, by four and a half hundredths of the size a notch, in
    /// rolled forward and out rolled back; toward the pointer, the point at the pivot's depth under
    /// it stays under it.
    /// </summary>
    [Fact]
    public void TheWheelZoomsAboutThePivotOrTowardThePointer()
    {
        FlyCamera camera = Looking(new Vector3(0f, 1f, -5f), 4f);

        camera.Zoom(1f);
        Near(4f * (1f - FlyCamera.WheelPerNotch), camera.Size);
        Near(new Vector3(0f, 1f, -5f), camera.Pivot);

        camera.Zoom(-2f);
        Near(4f * (1f - FlyCamera.WheelPerNotch) * (1f + FlyCamera.WheelPerNotch) * (1f + FlyCamera.WheelPerNotch), camera.Size, 1e-2f);

        // Toward a point a quarter of the way across from the middle, at the pivot's depth.
        var at = new Vector2(600f, 300f);
        (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, View);
        Vector3 under = origin + (direction * (camera.Distance / Vector3.Dot(direction, camera.Forward)));
        float size = camera.Size;

        camera.Zoom(3f, at, View);

        Assert.True(camera.Size < size, "it did not zoom in");
        Near(at, Assert.IsType<Vector2>(SceneLens.ToScreen(camera, under, View)), 2f);
    }

    /// <summary>
    /// A zoom drag zooms in going down or right and out going up or left, from the size it began
    /// at: in by a thousandth of that size for each unit dragged in all, three quarters of a unit
    /// to a pixel with Alt held, and twelve times as fast with Shift.
    /// </summary>
    [Fact]
    public void AZoomDragZoomsInDownAndOutUp()
    {
        FlyCamera camera = Looking(Vector3.Zero, 10f);

        camera.BeginZoom();
        camera.ZoomBy(0f, 40f, faster: false);
        Near(10f * (1f - (40f * 0.75f * 0.001f)), camera.Size);
        Near(Vector3.Zero, camera.Pivot);

        camera.ZoomBy(40f, -2f, faster: false);
        Near(10f * (1f - (80f * 0.75f * 0.001f)), camera.Size, 2e-2f);

        camera.BeginZoom();
        float size = camera.Size;
        camera.ZoomBy(0f, -40f, faster: false);
        Assert.True(camera.Size > size, "up did not zoom out");

        camera.BeginZoom();
        size = camera.Size;
        camera.ZoomBy(0f, 10f, faster: true);
        Near(size * (1f - (10f * 9f * 0.001f)), camera.Size);
    }

    /// <summary>
    /// The arrow keys move the camera without flying, as W, S, A and D do, until they are let go of
    /// or the panel loses the keyboard; flying, only the keys pressed while flying move it.
    /// </summary>
    [Fact]
    public void TheArrowKeysMoveTheCameraWithoutFlying()
    {
        FlyCamera camera = Looking(Vector3.Zero, FlyCamera.SizeFor(10f));

        camera.Arrow(FlyAxis.Forward, true);
        camera.Fly(1f, false);
        Near(new Vector3(0f, 0f, 1f), camera.Position);

        camera.Arrow(FlyAxis.Left, true);
        camera.LetGoOfArrows();
        camera.Fly(1f, false);
        Near(new Vector3(0f, 0f, 1f), camera.Position);

        // Up let go of with the panel, Down pressed and let go after: nothing is held.
        camera.Arrow(FlyAxis.Backward, true);
        camera.Arrow(FlyAxis.Backward, false);
        camera.Fly(1f, false);
        Near(new Vector3(0f, 0f, 1f), camera.Position);

        camera.Arrow(FlyAxis.Right, true);
        camera.Begin();
        camera.Fly(1f, false);
        Near(new Vector3(0f, 0f, 1f), camera.Position);
    }

    /// <summary>
    /// Flying carries the pivot with the camera, as far ahead as it was; turning while flying turns
    /// the camera where it is, its pivot swinging round it.
    /// </summary>
    [Fact]
    public void FlyingCarriesThePivot()
    {
        FlyCamera camera = Looking(new Vector3(0f, 0f, -4f), 2f);
        Vector3 from = camera.Position;

        camera.Begin();
        camera.Key(FlyAxis.Right, true);
        camera.Fly(1f, false);
        Near(new Vector3(-0f + 9f, 0f, -4f), camera.Pivot);

        camera.Key(FlyAxis.Right, false);
        Vector3 at = camera.Position;
        camera.Turn(300f, 0f);
        Near(at, camera.Position);
        Near(camera.Distance, Vector3.Distance(at, camera.Pivot));
        Assert.True(camera.Pivot.X < at.X + 9f - 1f, "the pivot did not swing");
        Assert.NotEqual(from, camera.Position);
    }

    /// <summary>A move made by hand stops a move to a place where it has got to.</summary>
    [Fact]
    public void AMoveByHandStopsAMoveToAPlace()
    {
        FlyCamera camera = Looking(Vector3.Zero, 4f);
        camera.LookAt(new Vector3(10f, 0f, 0f), Quaternion.Identity, 4f);
        camera.Animate(0.1f);

        camera.Orbit(5f, 0f);
        Assert.False(camera.Moving);

        Vector3 pivot = camera.Pivot;
        camera.Animate(1f);
        Near(pivot, camera.Pivot);
    }
}
