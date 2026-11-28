using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Scene panel's camera orthographic: going there by narrowing its view as it backs away, the
/// pivot kept; seeing every depth alike; the lens the engine outlines through and the projection
/// it draws with following it; and its pan, zoom and framing.
/// </summary>
public sealed class FlyCameraOrthographicTests
{
    private const float Close = 1e-3f;

    private static readonly Vector2 View = new(800f, 600f);

    private static void Near(Vector3 expected, Vector3 actual, float within = Close) =>
        Assert.True(Vector3.Distance(expected, actual) <= within, $"{actual} is not {expected}");

    private static void Near(Vector2 expected, Vector2 actual, float within = 0.01f) =>
        Assert.True(Vector2.Distance(expected, actual) <= within, $"{actual} is not {expected}");

    private static void Near(float expected, float actual, float within = Close) =>
        Assert.InRange(actual, expected - within, expected + within);

    /// <summary>A camera looking at <paramref name="pivot"/> along -Z, taking in a sphere <paramref name="size"/> across, orthographic.</summary>
    private static FlyCamera Flat(Vector3 pivot, float size = 2f)
    {
        var camera = new FlyCamera();
        camera.LookAt(pivot, Quaternion.Identity, size, instant: true, orthographic: true);
        return camera;
    }

    /// <summary>
    /// Going orthographic, the field of view narrows as the camera backs away, the pivot where it
    /// was; below three degrees it is drawn orthographic, twice its size back; and it comes back to
    /// perspective the same way.
    /// </summary>
    [Fact]
    public void GoingOrthographicNarrowsTheViewAsTheCameraBacksAway()
    {
        var camera = new FlyCamera();
        camera.LookAt(new Vector3(1f, 0f, -3f), Quaternion.Identity, 4f, instant: true);
        float before = camera.Distance;

        camera.SetOrthographic(true);
        Assert.True(camera.Orthographic);
        Assert.False(camera.Flat);

        camera.Animate(0.1f);
        float eased = 1f - MathF.Pow(0.8f, 4f);
        Near(SceneLens.FieldOfView * (1f - eased), camera.FieldOfView);
        Assert.True(camera.Distance > before, "it did not back away");
        Near(new Vector3(1f, 0f, -3f), camera.Pivot);
        Assert.False(camera.Flat);

        // At 0.3 seconds the field of view is a little over a degree: drawn orthographic already,
        // the engine's camera and the outline's lens with no field of view.
        camera.Animate(0.2f);
        Assert.InRange(camera.FieldOfView, 0.001f, SceneLens.OrthographicBelow);
        Assert.True(camera.Flat);
        Assert.Equal(0f, SceneLens.Projection(camera).FieldOfView);
        Assert.Equal(0f, SceneLens.Of(camera, View).FieldOfView);

        camera.Animate(0.2f);
        Assert.True(camera.Flat);
        Near(8f, camera.Distance);
        Near(new Vector3(1f, 0f, -3f), camera.Pivot);

        camera.ToggleOrthographic();
        Assert.False(camera.Orthographic);
        camera.Animate(FlyCamera.MoveSeconds);
        Assert.False(camera.Flat);
        Near(SceneLens.FieldOfView, camera.FieldOfView);
        Near(before, camera.Distance);
    }

    /// <summary>
    /// Focusing on a point moves the pivot along where the camera looks to its depth, the camera
    /// where it was and every point where it was on the screen, the size the sphere that fills the
    /// view there; and going orthographic from at rest focuses first on what the middle of the view
    /// shows, so what is looked at keeps its size, wherever the pivot was. Coming back, a point
    /// behind the camera, a move under way and nothing ahead focus on nothing.
    /// </summary>
    [Fact]
    public void GoingOrthographicFocusesOnWhatIsAhead()
    {
        var camera = new FlyCamera();
        camera.LookAt(new Vector3(0f, 0f, -10f), Quaternion.Identity, 4f, instant: true);
        Vector3 at = camera.Position;
        Vector3 aside = new(3f, 2f, -60f);
        Vector2 seen = Assert.IsType<Vector2>(SceneLens.ToScreen(camera, aside, View));

        camera.FocusOn(new Vector3(1f, 0f, at.Z - 100f));
        Near(new Vector3(0f, 0f, at.Z - 100f), camera.Pivot);
        Near(at, camera.Position);
        Near(100f * MathF.Sin(SceneLens.FieldOfView / 2f), camera.Size);
        Near(seen, Assert.IsType<Vector2>(SceneLens.ToScreen(camera, aside, View)));

        camera.FocusOn(at + new Vector3(0f, 0f, 5f));
        Near(new Vector3(0f, 0f, at.Z - 100f), camera.Pivot);

        camera.LookAt(new Vector3(0f, 0f, at.Z - 50f), Quaternion.Identity, 4f);
        Vector3 moving = camera.Pivot;
        camera.FocusOn(new Vector3(0f, 0f, at.Z - 20f));
        Near(moving, camera.Pivot);
        Near(new Vector3(0f, 0f, at.Z - 50f), camera.TargetPivot);
        camera.Animate(FlyCamera.MoveSeconds);

        camera.LookAt(new Vector3(0f, 0f, -10f), Quaternion.Identity, 4f, instant: true);
        int asked = 0;
        camera.Ahead = () =>
        {
            asked++;
            return new Vector3(0f, 1f, at.Z - 40f);
        };
        camera.SetOrthographic(true);
        Assert.Equal(1, asked);
        camera.Animate(FlyCamera.MoveSeconds);
        Assert.True(camera.Flat);
        Near(new Vector3(0f, 0f, at.Z - 40f), camera.Pivot);
        Near(40f * MathF.Sin(SceneLens.FieldOfView / 2f), camera.Size);

        camera.SetOrthographic(false);
        Assert.Equal(1, asked);
        camera.SetOrthographic(true);
        Assert.Equal(1, asked);

        camera.Animate(FlyCamera.MoveSeconds);
        camera.SetOrthographic(false, instant: true);
        camera.Ahead = () => null;
        Vector3 pivot = camera.Pivot;
        camera.SetOrthographic(true, instant: true);
        Near(pivot, camera.Pivot);
    }

    /// <summary>
    /// Orthographic, a point is where it is on the screen at any depth, behind the camera too; the
    /// ray through a point goes the way the camera looks and passes through what is drawn there;
    /// and a number of pixels is as much of the world at any depth.
    /// </summary>
    [Fact]
    public void AnOrthographicViewIsTheSameAtEveryDepth()
    {
        FlyCamera camera = Flat(new Vector3(0f, 0f, -5f), 2f);

        // Two units across a view that takes in four from top to bottom: a unit right is a quarter
        // of the view's height, 150 pixels, right of its middle.
        foreach (float depth in new[] { -5f, -50f, 30f })
        {
            Near(new Vector2(550f, 150f), Assert.IsType<Vector2>(SceneLens.ToScreen(camera, new Vector3(1f, 1f, depth), View)));
        }

        foreach (Vector2 at in new[] { View / 2f, new Vector2(10f, 590f), new Vector2(700f, 40f) })
        {
            (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, View);
            Near(camera.Forward, direction);
            Near(at, Assert.IsType<Vector2>(SceneLens.ToScreen(camera, origin + (direction * 37f), View)));
        }

        Near(10f * 4f / View.Y, SceneLens.Across(camera, new Vector3(0f, 0f, -5f), View, 10f));
        Near(10f * 4f / View.Y, SceneLens.Across(camera, new Vector3(3f, 0f, -500f), View, 10f));
    }

    /// <summary>
    /// The lens the engine outlines through and the projection it draws with follow the camera:
    /// in perspective its field of view and its planes, a tenth of a unit and twenty thousand out at
    /// the size a camera starts at; orthographic no field of view, half the view's height of the
    /// world, more of it in a view taller than it is wide, and its near plane behind it. Its far
    /// plane goes with its size, and never nearer than a thousand units.
    /// </summary>
    [Fact]
    public void TheLensAndTheProjectionFollowTheCamera()
    {
        var camera = new FlyCamera();
        Assert.Equal(new SceneProjection(SceneLens.FieldOfView, 0.1f, 20_000f, 0f), SceneLens.Projection(camera));
        Assert.Equal(new Lens(camera.Position, camera.Rotation, SceneLens.FieldOfView, 0.1f, 800f, 600f), SceneLens.Of(camera, View));

        camera.LookAt(Vector3.Zero, Quaternion.Identity, 0.1f, instant: true);
        Assert.Equal(1000f, SceneLens.FarOf(camera));
        Near(0.005f, SceneLens.NearOf(camera), 1e-6f);

        FlyCamera flat = Flat(Vector3.Zero, 3f);
        Assert.Equal(new SceneProjection(0f, -6000f, 6000f, 6f), SceneLens.Projection(flat));
        Assert.Equal(new Lens(flat.Position, flat.Rotation, 0f, -6000f, 800f, 600f, 3f), SceneLens.Of(flat, View));
        Near(6f, SceneLens.HalfHeight(flat, new Vector2(300f, 600f)));
    }

    /// <summary>
    /// Orthographic, a pan keeps what is under the pointer under it at any depth; a zoom drag takes
    /// a thousandth of the size for each unit dragged, of the size it has got to, in and out; the
    /// wheel toward the pointer keeps what is under it there; framing keeps it orthographic.
    /// </summary>
    [Fact]
    public void AnOrthographicCameraPansZoomsAndFrames()
    {
        FlyCamera camera = Flat(new Vector3(0f, 0f, -5f), 2f);
        camera.Orbit(40f, 30f);
        Vector3 far = camera.Pivot + (camera.Forward * 40f) + (Vector3.Transform(Vector3.UnitX, camera.Rotation) * 0.5f);
        Vector2 before = Assert.IsType<Vector2>(SceneLens.ToScreen(camera, far, View));

        camera.Pan(30f, -20f, View, faster: false);
        Near(before + new Vector2(30f, -20f), Assert.IsType<Vector2>(SceneLens.ToScreen(camera, far, View)), 0.05f);

        camera.BeginZoom();
        float size = camera.Size;
        camera.ZoomBy(0f, 40f, faster: false);
        Near(size * (1f - (40f * 0.75f * 0.001f)), camera.Size);
        camera.ZoomBy(0f, 40f, faster: false);
        Near(size * MathF.Pow(1f - (40f * 0.75f * 0.001f), 2f), camera.Size, 1e-4f);

        camera.BeginZoom();
        size = camera.Size;
        camera.ZoomBy(0f, -40f, faster: false);
        Near(size * (1f + (40f * 0.75f * 0.001f)), camera.Size, 1e-4f);

        // The wheel toward the pointer keeps what is under it under it, at the pivot's depth, and
        // the pivot at that depth.
        var at = new Vector2(620f, 210f);
        (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, View);
        Vector3 under = origin + (direction * Vector3.Dot(camera.Pivot - origin, camera.Forward));
        Vector3 pivot = camera.Pivot;
        camera.Zoom(3f, at, View);
        Near(at, Assert.IsType<Vector2>(SceneLens.ToScreen(camera, under, View)), 0.05f);
        Near(0f, Vector3.Dot(camera.Pivot - pivot, camera.Forward));

        Assert.True(camera.Frame([new HandlePlacement { Entity = 1, Bounded = true, Low = Vector3.Zero, High = Vector3.One }]));
        camera.Animate(FlyCamera.MoveSeconds);
        Assert.True(camera.Orthographic);
        Assert.True(camera.Flat);
    }
}
