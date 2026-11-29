using System.Numerics;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The dots the Scene view draws on a picked light's or camera's shape: where each is, which is
/// under the pointer, and what dragging one writes.
/// </summary>
public sealed class SceneShapeHandleTests
{
    private static readonly Vector2 Size = new(400f, 300f);

    private const string Perspective =
        """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.5,"near":0.1,"far":10.0,"near_clip_plane":[0.0,0.0,-1.0,-0.1]}}""";

    private const string Orthographic =
        """{"Orthographic":{"near":0.0,"far":10.0,"viewport_origin":[0.5,0.5],"scaling_mode":{"FixedVertical":{"viewport_height":4.0}},"scale":1.0,"area":{"min":[-3.0,-2.0],"max":[3.0,2.0]}}}""";

    private static FlyCamera Looking(Vector3 eye, Vector3 target)
    {
        Vector3 forward = Vector3.Normalize(target - eye);
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        var turned = new Matrix4x4(right.X, right.Y, right.Z, 0f, up.X, up.Y, up.Z, 0f, -forward.X, -forward.Y, -forward.Z, 0f, 0f, 0f, 0f, 1f);

        var camera = new FlyCamera();
        camera.Place(eye, Quaternion.CreateFromRotationMatrix(turned));
        return camera;
    }

    private static FlyCamera Aside() => Looking(new Vector3(5f, 4f, 9f), Vector3.Zero);

    private static Vector2 Screen(FlyCamera camera, Vector3 point) => SceneLens.ToScreen(camera, point, Size)!.Value;

    private static Vector2 Toward(FlyCamera camera, Vector3 from, Vector3 direction) =>
        Vector2.Normalize(Screen(camera, from + direction) - Screen(camera, from));

    private static void AssertNear(Vector3 expected, Vector3 actual, float within = 1e-4f) =>
        Assert.True(Vector3.Distance(expected, actual) < within, $"expected {expected}, got {actual}");

    /// <summary>That the dot is drawn under the pointer, within half a pixel.</summary>
    private static void AssertUnder(Vector2 pointer, ShapeDot dot, FlyCamera camera) =>
        Assert.True(Vector2.Distance(pointer, Screen(camera, dot.At)) < 0.5f, $"pointer {pointer}, dot {Screen(camera, dot.At)}");

    private static SceneMarker Bulb(float range = 2f) => new() { Entity = 1, Kind = MarkerKind.PointLight, Range = range, Rotation = Quaternion.Identity };

    /// <summary>A spot light at the origin shining along -Z, as Bevy's shines along its -Z.</summary>
    private static SceneMarker Spot() => new() { Entity = 2, Kind = MarkerKind.SpotLight, Range = 4f, Angle = 0.4f, Rotation = Quaternion.Identity };

    /// <summary>An Audio Source at the origin heard whole within 2 and falling off to 5.</summary>
    private static SceneMarker Sound(float near = 2f, float far = 5f) =>
        new() { Entity = 6, Kind = MarkerKind.AudioSource, Near = near, Far = far, Range = 9f, Rotation = Quaternion.Identity };

    /// <summary>A Point Light 2D at the origin, four units round, turned a half turn so it shines down -Y.</summary>
    private static SceneMarker Light2D(float outer = 360f, float inner = 360f, float innerRadius = 0f) => new()
    {
        Entity = 12,
        Kind = MarkerKind.PointLight2D,
        Range = 4f,
        Area = new Vector4(innerRadius, outer, inner, 0f),
        Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI),
    };

    private static SceneMarker Camera(MarkerProjection projection) => new()
    {
        Entity = 3,
        Kind = MarkerKind.Camera,
        Projection = projection,
        Rotation = Quaternion.Identity,
        Angle = MathF.PI / 4f,
        Aspect = 1.5f,
        Near = 0.1f,
        Far = 10f,
        Area = new Vector4(-3f, -2f, 3f, 2f),
    };

    /// <summary>
    /// A point light has a dot where each of the world's six directions leaves its reach, not where
    /// one points at the camera, and those on the far side of the sphere a fifth as strong; a spot
    /// light one at the middle of the circle at its reach and four round it; a camera one at the
    /// middle of each side of its far plane, perspective or orthographic; a sun none.
    /// </summary>
    [Fact]
    public void EachShapeHasItsDotsWhereItEnds()
    {
        FlyCamera ahead = Looking(new Vector3(0f, 0f, 10f), Vector3.Zero);
        IReadOnlyList<ShapeDot> round = SceneShapeHandles.Dots(Bulb(), ahead);

        // Straight down the Z axis, its two dots are hidden, and the four round the middle are past
        // the edge the camera sees.
        Assert.Equal([0, 1, 3, 4], round.Select(dot => dot.Index));
        AssertNear(new Vector3(2f, 0f, 0f), round[0].At);
        AssertNear(new Vector3(0f, -2f, 0f), round[3].At);
        Assert.All(round, dot => Assert.Equal(SceneGizmos.Behind * SceneShapeHandles.LightDot.W, dot.Color.W, 5));
        Assert.Equal(new Vector3(1f, 0f, 0f), round[0].Slide);

        // From aside, the dots toward the camera are full strength.
        IReadOnlyList<ShapeDot> aside = SceneShapeHandles.Dots(Bulb(), Aside());
        Assert.Equal(6, aside.Count);
        Assert.Equal(SceneShapeHandles.LightDot, aside.Single(dot => dot.Index == 2).Color);
        Assert.Equal(SceneGizmos.Behind * SceneShapeHandles.LightDot.W, aside.Single(dot => dot.Index == 5).Color.W, 5);
        Assert.Equal(1f, SceneShapeHandles.LightDot.W);

        IReadOnlyList<ShapeDot> cone = SceneShapeHandles.Dots(Spot(), ahead);
        float disc = 4f * MathF.Tan(0.4f);
        Assert.Equal([ShapeDotKind.Reach, ShapeDotKind.Angle, ShapeDotKind.Angle, ShapeDotKind.Angle, ShapeDotKind.Angle], cone.Select(dot => dot.Kind));
        AssertNear(new Vector3(0f, 0f, -4f), cone[0].At);
        AssertNear(new Vector3(0f, disc, -4f), cone[1].At);
        AssertNear(new Vector3(-disc, 0f, -4f), cone[4].At);
        AssertNear(new Vector3(0f, 0f, -1f), cone[0].Slide);

        IReadOnlyList<ShapeDot> seeing = SceneShapeHandles.Dots(Camera(MarkerProjection.Perspective), ahead);
        float half = 10f * MathF.Tan(MathF.PI / 8f);
        AssertNear(new Vector3(0f, half, -10f), seeing[0].At);
        AssertNear(new Vector3(half * 1.5f, 0f, -10f), seeing[2].At);
        Assert.All(seeing, dot => Assert.Equal(SceneShapeHandles.CameraDot, dot.Color));

        IReadOnlyList<ShapeDot> flat = SceneShapeHandles.Dots(Camera(MarkerProjection.Orthographic), ahead);
        AssertNear(new Vector3(0f, 2f, -10f), flat[0].At);
        AssertNear(new Vector3(-3f, 0f, -10f), flat[3].At);

        // What an orthographic camera sees need not be about its middle.
        IReadOnlyList<ShapeDot> aslant = SceneShapeHandles.Dots(Camera(MarkerProjection.Orthographic) with { Area = new Vector4(-1f, -2f, 5f, 2f) }, ahead);
        AssertNear(new Vector3(2f, 2f, -10f), aslant[0].At);
        AssertNear(new Vector3(5f, 0f, -10f), aslant[2].At);

        // Near the sphere less of it shows: a dot sixty degrees round from the camera is past its edge.
        IReadOnlyList<ShapeDot> close = SceneShapeHandles.Dots(Bulb(), Looking(new Vector3(1.5f, 2.598f, 0f), Vector3.Zero));
        Assert.Equal(SceneGizmos.Behind * SceneShapeHandles.LightDot.W, close.Single(dot => dot.Index == 0).Color.W, 5);
        Assert.Equal(SceneShapeHandles.LightDot, close.Single(dot => dot.Index == 1).Color);

        Assert.Empty(SceneShapeHandles.Dots(new SceneMarker { Entity = 4, Kind = MarkerKind.DirectionalLight, Rotation = Quaternion.Identity }, ahead));
        Assert.Empty(SceneShapeHandles.Dots(Camera(MarkerProjection.Other), ahead));
        Assert.Empty(SceneShapeHandles.Dots(Camera(MarkerProjection.Pixel), ahead));
    }

    /// <summary>The dot under the pointer is the nearest within five pixels of its square; none far off.</summary>
    [Fact]
    public void TheDotUnderThePointerIsTaken()
    {
        var shapes = new SceneShapeHandles();
        FlyCamera camera = Aside();
        SceneMarker bulb = Bulb();
        Vector2 onX = Screen(camera, new Vector3(2f, 0f, 0f));

        ShapeDot dot = shapes.Point([bulb], camera, Size, onX + new Vector2(3f, 3f))!.Value;
        Assert.Equal((1UL, 0), (dot.Entity, dot.Index));
        Assert.Equal(dot, shapes.Hover);
        Assert.Null(shapes.Point([bulb], camera, Size, onX + new Vector2(12f, 0f)));

        IReadOnlyList<Vector2> square = SceneShapeHandles.Square(dot, camera, Size)!;
        float across = square.Max(point => point.X) - square.Min(point => point.X);
        Assert.InRange(across, 2f * 80f * SceneShapeHandles.DotSize * 0.9f, 2f * 80f * SceneShapeHandles.DotSize * 1.1f);

        shapes.PointNowhere();
        Assert.Null(shapes.Hover);
    }

    /// <summary>
    /// A point light's dot dragged out sets its reach to how far the dot is from it: a change of
    /// <c>PointLight.range</c> from what the world holds, and the shape drawn as the dot has taken it;
    /// Escape's change puts what the world held back; and the reach is not drawn so once let go of.
    /// </summary>
    [Fact]
    public void APointLightsDotSetsItsReach()
    {
        var shapes = new SceneShapeHandles();
        FlyCamera camera = Aside();
        SceneMarker bulb = Bulb();
        var overlay = new Holding { ["PointLight.range"] = 2.0 };
        var dot = SceneShapeHandles.Dots(bulb, camera).Single(each => each.Index == 0);
        Vector2 taken = Screen(camera, dot.At);

        Assert.True(shapes.Begin(dot, taken, bulb, overlay, camera, Size));
        Assert.True(shapes.Dragging);
        Assert.Equal(dot, shapes.Held);

        FieldChange change = Assert.IsType<FieldChange>(shapes.DragTo(taken + (Toward(camera, dot.At, Vector3.UnitX) * 40f), camera, Size));
        Assert.Equal("PointLight.range", change.Name);
        Assert.Equal(overlay.Edit("PointLight.range") with { Entity = 1 }, change.Before);
        Assert.True(change.After.Value.Number > 2.5, $"{change.After.Value}");
        Assert.Equal(change.After with { Value = 0 }, change.Before with { Value = 0 });
        Assert.Equal((float)change.After.Value, shapes.Shaped(bulb).Range);
        SceneMarker other = Spot() with { Entity = 1 };
        Assert.Equal(other, shapes.Shaped(other));
        SceneMarker twin = bulb with { Entity = 5 };
        Assert.Equal(twin, shapes.Shaped(twin));

        FieldChange back = Assert.IsType<FieldChange>(shapes.Before);
        Assert.Equal(back.Before, back.After);

        shapes.End();
        Assert.False(shapes.Dragging);
        Assert.Equal(bulb, shapes.Shaped(bulb));
        Assert.Null(shapes.DragTo(taken, camera, Size));
    }

    /// <summary>
    /// A dot keeps where on it the pointer took it, as an arrow of the Move handle does: taken off
    /// its middle and not moved, the reach is as it was, wherever the light is; dragged nearer, that
    /// much of a handle off its middle still.
    /// </summary>
    [Fact]
    public void ADotKeepsWhereThePointerTookIt()
    {
        FlyCamera camera = Aside();
        var overlay = new Holding { ["PointLight.range"] = 2.0 };

        var still = new SceneShapeHandles();
        SceneMarker away = Bulb() with { Position = new Vector3(1f, 0.5f, -2f) };
        ShapeDot onX = SceneShapeHandles.Dots(away, camera).Single(each => each.Index == 0);
        Vector2 offX = Screen(camera, onX.At) + (Toward(camera, onX.At, Vector3.UnitX) * 3f);
        Assert.True(still.Begin(onX, offX, away, overlay, camera, Size));
        FieldChange unmoved = Assert.IsType<FieldChange>(still.DragTo(offX, camera, Size));
        Assert.Equal(2.0, unmoved.After.Value.Number, 1e-4);

        // Nearer the camera a handle is less of the world, and the dot as much of one off the pointer.
        var nearer = new SceneShapeHandles();
        SceneMarker bulb = Bulb();
        ShapeDot onZ = SceneShapeHandles.Dots(bulb, camera).Single(each => each.Index == 2);
        Vector2 along = Toward(camera, onZ.At, Vector3.UnitZ);
        Vector2 offZ = Screen(camera, onZ.At) + (along * 4f);
        Vector3 taken = SceneHandles.OnLine(offZ, onZ.At, onZ.Slide, camera, Size)!.Value;
        Assert.True(nearer.Begin(onZ, offZ, bulb, overlay, camera, Size));

        Vector2 there = offZ + (along * 60f);
        FieldChange dragged = Assert.IsType<FieldChange>(nearer.DragTo(there, camera, Size));
        Vector3 under = SceneHandles.OnLine(there, onZ.At, onZ.Slide, camera, Size)!.Value;
        float before = SceneLens.Across(camera, taken, Size, SceneGizmos.HandlePixels);
        float now = SceneLens.Across(camera, under, Size, SceneGizmos.HandlePixels);
        Assert.True(now < before * 0.9f, $"{now} against {before}");
        Assert.Equal((onZ.At.Z - taken.Z) / before, (dragged.After.Value.Number - under.Z) / now, 1e-4);
    }

    /// <summary>
    /// A dot dragged toward where its line vanishes, past where the pointer's ray can meet it, goes on
    /// out as far as the pointer goes along the line on the screen.
    /// </summary>
    [Fact]
    public void ADotGoesOnPastWhereItsLineCanBeMet()
    {
        var shapes = new SceneShapeHandles();
        FlyCamera camera = Looking(new Vector3(-3f, 2.5f, -6f), Vector3.Zero);
        SceneMarker bulb = Bulb();
        ShapeDot dot = SceneShapeHandles.Dots(bulb, camera).Single(each => each.Index == 0);
        Vector2 taken = Screen(camera, dot.At);
        Vector2 vanishing = Screen(camera, Vector3.UnitX * 1e5f);
        Assert.True(shapes.Begin(dot, taken, bulb, new Holding { ["PointLight.range"] = 2.0 }, camera, Size));

        double reach = 2.0;
        int unmet = 0;
        for (int step = 1; step <= 50; step++)
        {
            Vector2 at = Vector2.Lerp(taken, vanishing, step * 0.0198f);
            unmet += SceneHandles.OnLine(at, dot.At, dot.Slide, camera, Size) is null ? 1 : 0;
            double further = Assert.IsType<FieldChange>(shapes.DragTo(at, camera, Size)).After.Value.Number;
            Assert.True(further > reach, $"step {step}: {further} after {reach}");
            reach = further;
        }

        Assert.InRange(unmet, 1, 49);
    }

    /// <summary>
    /// A spot light's middle dot sets its reach along the way it shines, no less than a hundredth; a
    /// dot round its circle its outer angle, out to half a cone of 179 degrees, with the inner angle
    /// no wider than it, as Bevy asks.
    /// </summary>
    [Fact]
    public void ASpotLightsDotsSetItsReachAndAngle()
    {
        FlyCamera camera = Aside();
        SceneMarker spot = Spot();
        var overlay = new Holding { ["SpotLight.range"] = 4.0, ["SpotLight.outer_angle"] = 0.4, ["SpotLight.inner_angle"] = 0.3 };
        IReadOnlyList<ShapeDot> dots = SceneShapeHandles.Dots(spot, camera);

        var reach = new SceneShapeHandles();
        Vector2 middle = Screen(camera, dots[0].At);
        Assert.True(reach.Begin(dots[0], middle, spot, overlay, camera, Size));
        FieldChange further = Assert.IsType<FieldChange>(reach.DragTo(middle + (Toward(camera, dots[0].At, -Vector3.UnitZ) * 30f), camera, Size));
        Assert.Equal("SpotLight.range", further.Name);
        Assert.True(further.After.Value.Number > 4.2, $"{further.After.Value}");
        FieldChange behind = Assert.IsType<FieldChange>(reach.DragTo(Screen(camera, new Vector3(0f, 0f, 3f)), camera, Size));
        Assert.Equal(SceneShapeHandles.LeastReach, (float)behind.After.Value);

        var angle = new SceneShapeHandles();
        Vector2 rim = Screen(camera, dots[1].At);
        Assert.True(angle.Begin(dots[1], rim, spot, overlay, camera, Size));
        FieldsChange wider = Assert.IsType<FieldsChange>(angle.DragTo(rim + (Toward(camera, dots[1].At, Vector3.UnitY) * 30f), camera, Size));
        Assert.Equal("SpotLight.outer_angle", wider.Name);
        Assert.True(wider.After[0].Value.Number > 0.45, $"{wider.After[0].Value}");
        Assert.Equal(0.3, wider.After[1].Value.Number, 6);

        FieldsChange narrower = Assert.IsType<FieldsChange>(angle.DragTo(Screen(camera, new Vector3(0f, 0.2f, -4f)), camera, Size));
        Assert.True(narrower.After[0].Value.Number < 0.3, $"{narrower.After[0].Value}");
        Assert.Equal(narrower.After[0].Value, narrower.After[1].Value);

        FieldsChange closed = Assert.IsType<FieldsChange>(angle.DragTo(Screen(camera, new Vector3(0f, -1f, -4f)), camera, Size));
        Assert.Equal((0.0, 0.0), (closed.After[0].Value, closed.After[1].Value));
        Assert.Equal(overlay.Edit("SpotLight.outer_angle") with { Entity = 2 }, closed.Before[0]);

        // From far off and level with a point six hundred up its circle, as wide as it can be.
        FlyCamera far = Looking(new Vector3(0f, 300f, 600f), new Vector3(0f, 300f, -4f));
        var widest = new SceneShapeHandles();
        ShapeDot up = SceneShapeHandles.Dots(spot, far)[1];
        Assert.True(widest.Begin(up, Screen(far, up.At), spot, overlay, far, Size));
        FieldsChange open = Assert.IsType<FieldsChange>(widest.DragTo(Screen(far, new Vector3(0f, 600f, -4f)), far, Size));
        Assert.Equal(SceneShapeHandles.WidestAngle, (float)open.After[0].Value, 6);
        Assert.Equal(89.5, open.After[0].Value.Number * 180.0 / Math.PI, 3);
    }

    /// <summary>
    /// A Point Light 2D has a dot each way along X and Y round its circle, and round its inner one
    /// where it reaches whole some way; a spot one at the middle of its arc, along its up, and one at
    /// either end. Its dots set its radius and its inner radius across the world's XY plane, and its
    /// outer angle as twice how far round from its up the dot is, the inner angle no wider.
    /// </summary>
    [Fact]
    public void APointLight2DsDotsSetItsReachAndItsCone()
    {
        FlyCamera ahead = Looking(new Vector3(0f, 0f, 10f), Vector3.Zero);
        IReadOnlyList<ShapeDot> round = SceneShapeHandles.Dots(Light2D(), ahead);
        Assert.Equal(4, round.Count);
        Assert.All(round, dot => Assert.Equal(ShapeDotKind.Reach, dot.Kind));
        AssertNear(new Vector3(4f, 0f, 0f), round[0].At);
        AssertNear(new Vector3(0f, -4f, 0f), round[3].At);
        IReadOnlyList<ShapeDot> whole = SceneShapeHandles.Dots(Light2D(innerRadius: 1f), ahead);
        AssertNear(new Vector3(1f, 0f, 0f), whole.First(dot => dot.Kind == ShapeDotKind.InnerReach).At);
        Assert.Equal(8, whole.Count);

        SceneMarker spot = Light2D(90f, 60f);
        IReadOnlyList<ShapeDot> cone = SceneShapeHandles.Dots(spot, ahead);
        Assert.Equal([ShapeDotKind.Reach, ShapeDotKind.Angle, ShapeDotKind.Angle], cone.Select(dot => dot.Kind));
        float corner = 4f / MathF.Sqrt(2f);
        AssertNear(new Vector3(0f, -4f, 0f), cone[0].At);
        AssertNear(new Vector3(corner, -corner, 0f), cone[1].At);
        AssertNear(new Vector3(-corner, -corner, 0f), cone[2].At);

        var overlay = new Holding { ["PointLight2D.radius"] = 4.0, ["PointLight2D.inner_radius"] = 0.0, ["PointLight2D.outer_angle"] = 90.0, ["PointLight2D.inner_angle"] = 60.0 };
        var reach = new SceneShapeHandles();
        Assert.True(reach.Begin(cone[0], Screen(ahead, cone[0].At), spot, overlay, ahead, Size));
        FieldChange further = Assert.IsType<FieldChange>(reach.DragTo(Screen(ahead, new Vector3(0f, -6f, 0f)), ahead, Size));
        Assert.Equal("PointLight2D.radius", further.Name);
        Assert.Equal(6.0, further.After.Value.Number, 3);

        var angle = new SceneShapeHandles();
        Vector3 opening = Vector3.Normalize(new Vector3(1f, 1f, 0f));
        Assert.True(angle.Begin(cone[1], Screen(ahead, cone[1].At), spot, overlay, ahead, Size));
        FieldsChange wider = Assert.IsType<FieldsChange>(angle.DragTo(Screen(ahead, cone[1].At + (opening * 2f)), ahead, Size));
        Assert.Equal("PointLight2D.outer_angle", wider.Name);
        Vector3 dragged = cone[1].At + (opening * 2f);
        double expected = 2.0 * Math.Acos(-dragged.Y / dragged.Length()) * 180.0 / Math.PI;
        Assert.Equal(expected, wider.After[0].Value.Number, 2);
        Assert.Equal(60.0, wider.After[1].Value.Number, 6);
        FieldsChange narrower = Assert.IsType<FieldsChange>(angle.DragTo(Screen(ahead, cone[1].At - (opening * 2.5f)), ahead, Size));
        Assert.True(narrower.After[0].Value.Number < 60.0, $"{narrower.After[0].Value}");
        Assert.Equal(narrower.After[0].Value, narrower.After[1].Value);
    }

    /// <summary>
    /// A Camera Bounds 2D has a dot at the middle of each side of its box; one dragged out sets how
    /// wide or high it is, about where it is, before its entity's scale.
    /// </summary>
    [Fact]
    public void ACameraBoundsDotsSetItsSize()
    {
        FlyCamera ahead = Looking(new Vector3(0f, 0f, 10f), Vector3.Zero);
        var room = new SceneMarker
        {
            Entity = 14,
            Kind = MarkerKind.CameraBounds2D,
            Position = new Vector3(1f, 0f, 0f),
            Rotation = Quaternion.Identity,
            Scale = new Vector3(2f, 1f, 1f),
            Area = new Vector4(-4f, -3f, 4f, 3f),
        };
        IReadOnlyList<ShapeDot> dots = SceneShapeHandles.Dots(room, ahead);
        Assert.Equal([ShapeDotKind.Width, ShapeDotKind.Width, ShapeDotKind.Height, ShapeDotKind.Height], dots.Select(dot => dot.Kind));
        AssertNear(new Vector3(5f, 0f, 0f), dots[0].At);
        AssertNear(new Vector3(-3f, 0f, 0f), dots[1].At);
        AssertNear(new Vector3(1f, -3f, 0f), dots[3].At);
        Assert.All(dots, dot => Assert.Equal(SceneShapeHandles.CameraDot, dot.Color));
        Assert.True(SceneShapeHandles.IsOn(MarkerKind.CameraBounds2D, ShapeDotKind.Height));

        var overlay = new Holding { ["CameraBounds2D.size.x"] = 4.0, ["CameraBounds2D.size.y"] = 6.0 };
        var wide = new SceneShapeHandles();
        Assert.True(wide.Begin(dots[1], Screen(ahead, dots[1].At), room, overlay, ahead, Size));
        FieldChange wider = Assert.IsType<FieldChange>(wide.DragTo(Screen(ahead, new Vector3(-5f, 0f, 0f)), ahead, Size));
        Assert.Equal("CameraBounds2D.size.x", wider.Name);
        Assert.Equal(6.0, wider.After.Value.Number, 3);

        var high = new SceneShapeHandles();
        Assert.True(high.Begin(dots[2], Screen(ahead, dots[2].At), room, overlay, ahead, Size));
        FieldChange lower = Assert.IsType<FieldChange>(high.DragTo(Screen(ahead, new Vector3(1f, 2f, 0f)), ahead, Size));
        Assert.Equal("CameraBounds2D.size.y", lower.Name);
        Assert.Equal(4.0, lower.After.Value.Number, 3);
    }

    /// <summary>
    /// A camera's dot dragged up sets how high it sees at its far plane: a perspective one's field of
    /// view, twice the angle up to the dot from the camera; an orthographic one's size, half that
    /// height; each as a change of its projection, the rest of it as it was.
    /// </summary>
    [Fact]
    public void ACamerasDotSetsItsView()
    {
        FlyCamera camera = Looking(new Vector3(6f, 3f, -5f), new Vector3(0f, 0f, -10f));

        var lens = new SceneShapeHandles();
        SceneMarker seeing = Camera(MarkerProjection.Perspective);
        var holding = new Holding { Projection = Perspective };
        ShapeDot top = SceneShapeHandles.Dots(seeing, camera)[0];
        Vector2 taken = Screen(camera, top.At);
        Assert.True(lens.Begin(top, taken, seeing, holding, camera, Size));

        ChoiceChange wider = Assert.IsType<ChoiceChange>(lens.DragTo(taken + (Toward(camera, top.At, Vector3.UnitY) * 30f), camera, Size));
        Assert.Equal(("Projection.fov", Perspective, string.Empty), (wider.Name, wider.Before, wider.Path));
        double fov = JsonNode.Parse(wider.After)!["Perspective"]!["fov"]!.GetValue<double>();
        Assert.True(fov > (MathF.PI / 4f) + 0.05, $"{fov}");
        Assert.Equal(fov, lens.Shaped(seeing).Angle, 5);
        Assert.Equal(1.5, JsonNode.Parse(wider.After)!["Perspective"]!["aspect_ratio"]!.GetValue<double>());
        AssertUnder(taken + (Toward(camera, top.At, Vector3.UnitY) * 30f), SceneShapeHandles.Dots(lens.Shaped(seeing), camera)[0], camera);

        var flat = new SceneShapeHandles();
        SceneMarker ortho = Camera(MarkerProjection.Orthographic);
        ShapeDot side = SceneShapeHandles.Dots(ortho, camera)[2];
        Vector2 at = Screen(camera, side.At);
        Assert.True(flat.Begin(side, at, ortho, new Holding { Projection = Orthographic }, camera, Size));

        ChoiceChange bigger = Assert.IsType<ChoiceChange>(flat.DragTo(at + (Toward(camera, side.At, Vector3.UnitX) * 30f), camera, Size));
        Assert.Equal("Projection.scaling_mode", bigger.Name);
        double viewport = JsonNode.Parse(bigger.After)!["Orthographic"]!["scaling_mode"]!["FixedVertical"]!["viewport_height"]!.GetValue<double>();
        Vector4 area = flat.Shaped(ortho).Area;
        Assert.Equal(area.W - area.Y, viewport, 4);
        Assert.True(viewport > 4.2, $"{viewport}");
        Assert.Equal(1.5f, (area.Z - area.X) / (area.W - area.Y), 4);

        // A side dot is as far out as the pointer, the height it makes that over how wide it is.
        AssertUnder(at + (Toward(camera, side.At, Vector3.UnitX) * 30f), SceneShapeHandles.Dots(flat.Shaped(ortho), camera)[2], camera);
    }

    /// <summary>
    /// An Audio Source has a point light's six on each of its spheres, in its light blue at twice its
    /// alpha: those on the inner set its minimum distance, kept a hundredth of the maximum below it;
    /// those on the outer its maximum, kept a hundredth above the minimum, from a hundredth to a
    /// million; each a change of its own field.
    /// </summary>
    [Fact]
    public void AnAudioSourcesDotsSetItsDistances()
    {
        FlyCamera camera = Aside();
        SceneMarker source = Sound();
        IReadOnlyList<ShapeDot> dots = SceneShapeHandles.Dots(source, camera);
        Assert.Equal([.. Enumerable.Repeat(ShapeDotKind.MinDistance, 6), .. Enumerable.Repeat(ShapeDotKind.MaxDistance, 6)], dots.Select(dot => dot.Kind));
        AssertNear(new Vector3(2f, 0f, 0f), dots[0].At);
        AssertNear(new Vector3(0f, 0f, -5f), dots[11].At);
        Assert.Equal(new Vector4(0.5f, 0.7f, 1f, 1f), SceneShapeHandles.SoundDot);
        Assert.Equal(SceneShapeHandles.SoundDot, dots[2].Color);
        Assert.Equal(SceneShapeHandles.SoundDot with { W = SceneGizmos.Behind }, dots[5].Color);
        Assert.Empty(SceneShapeHandles.Dots(Sound(near: 0f, far: float.PositiveInfinity), camera));

        var overlay = new Holding { ["AudioSource.min_distance"] = 2.0, ["AudioSource.max_distance"] = 5.0 };

        var inner = new SceneShapeHandles();
        Vector2 taken = Screen(camera, dots[0].At);
        Assert.True(inner.Begin(dots[0], taken, source, overlay, camera, Size));
        FieldChange out1 = Assert.IsType<FieldChange>(inner.DragTo(taken + (Toward(camera, dots[0].At, Vector3.UnitX) * 20f), camera, Size));
        Assert.Equal("AudioSource.min_distance", out1.Name);
        Assert.Equal(overlay.Edit("AudioSource.min_distance") with { Entity = 6 }, out1.Before);
        Assert.InRange(out1.After.Value.Number, 2.2, 4.9);
        Assert.Equal((float)out1.After.Value, inner.Shaped(source).Near);
        FieldChange past = Assert.IsType<FieldChange>(inner.DragTo(Screen(camera, new Vector3(8f, 0f, 0f)), camera, Size));
        Assert.Equal(5f / SceneShapeHandles.DistanceGap, (float)past.After.Value, 4);

        var outer = new SceneShapeHandles();
        ShapeDot onX = dots[6];
        Vector2 rim = Screen(camera, onX.At);
        Assert.True(outer.Begin(onX, rim, source, overlay, camera, Size));
        FieldChange further = Assert.IsType<FieldChange>(outer.DragTo(rim + (Toward(camera, onX.At, Vector3.UnitX) * 20f), camera, Size));
        Assert.Equal("AudioSource.max_distance", further.Name);
        Assert.Equal(overlay.Edit("AudioSource.max_distance") with { Entity = 6 }, further.Before);
        Assert.True(further.After.Value.Number > 5.3, $"{further.After.Value}");
        Assert.Equal((float)further.After.Value, outer.Shaped(source).Far);
        FieldChange within = Assert.IsType<FieldChange>(outer.DragTo(Screen(camera, new Vector3(1f, 0f, 0f)), camera, Size));
        Assert.Equal(2f * SceneShapeHandles.DistanceGap, (float)within.After.Value, 4);

        // With no minimum, the maximum is no less than a hundredth; from far off, no more than a million.
        var least = new SceneShapeHandles();
        SceneMarker none = Sound(near: 0f);
        ShapeDot edge = SceneShapeHandles.Dots(none, camera)[0];
        Assert.Equal(ShapeDotKind.MaxDistance, edge.Kind);
        Assert.True(least.Begin(edge, Screen(camera, edge.At), none, overlay, camera, Size));
        FieldChange least1 = Assert.IsType<FieldChange>(least.DragTo(Screen(camera, Vector3.Zero), camera, Size));
        Assert.Equal(SceneShapeHandles.LeastMaxDistance, (float)least1.After.Value);

        FlyCamera far = Looking(new Vector3(0f, 0f, 5e6f), Vector3.Zero);
        var most = new SceneShapeHandles();
        SceneMarker wide = Sound(far: 900_000f);
        ShapeDot farOut = SceneShapeHandles.Dots(wide, far).Single(dot => dot.Kind == ShapeDotKind.MaxDistance && dot.Index == 0);
        Assert.True(most.Begin(farOut, Screen(far, farOut.At), wide, overlay, far, Size));
        FieldChange most1 = Assert.IsType<FieldChange>(most.DragTo(Screen(far, new Vector3(2e6f, 0f, 0f)), far, Size));
        Assert.Equal(SceneShapeHandles.MostMaxDistance, (float)most1.After.Value);

        Assert.False(new SceneShapeHandles().Begin(dots[0], taken, source, new Holding { ["AudioSource.max_distance"] = 5.0 }, camera, Size));
        Assert.False(new SceneShapeHandles().Begin(dots[6], rim, source, new Holding { ["AudioSource.min_distance"] = 2.0 }, camera, Size));
    }

    /// <summary>
    /// A dot is not taken where the world has nothing to write, nor for a light other than its own,
    /// nor while another is held.
    /// </summary>
    [Fact]
    public void ADotIsTakenOnlyWhereItCanWrite()
    {
        var shapes = new SceneShapeHandles();
        FlyCamera camera = Aside();
        SceneMarker bulb = Bulb();
        ShapeDot dot = SceneShapeHandles.Dots(bulb, camera)[0];
        Vector2 taken = Screen(camera, dot.At);

        Assert.False(shapes.Begin(dot, taken, bulb, new Holding(), camera, Size));
        Assert.False(shapes.Begin(dot, taken, bulb with { Entity = 9 }, new Holding { ["PointLight.range"] = 2.0 }, camera, Size));
        Assert.False(shapes.Begin(dot, taken, bulb, new Holding { ["SpotLight.range"] = 2.0 }, camera, Size));

        Assert.True(shapes.Begin(dot, taken, bulb, new Holding { ["PointLight.range"] = 2.0 }, camera, Size));
        Assert.False(shapes.Begin(dot, taken, bulb, new Holding { ["PointLight.range"] = 2.0 }, camera, Size));
        Assert.Null(shapes.Point([bulb], camera, Size, taken));
    }

    /// <summary>
    /// Against a world: a point light made in the hierarchy, its dot dragged, has its reach changed in
    /// the world as one change to undo, and Ctrl+Z puts it back.
    /// </summary>
    [Fact]
    public void APointLightsReachIsDraggedInTheWorld()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.PointLight, null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        ulong light = editor.Hierarchy.SelectedId;
        world.RunBevyFrame();

        var overlay = new WorldOverlay(world);
        SceneMarker marker = Assert.Single(overlay.Markers());
        FieldEdit range = overlay.Field(light, "PointLight", "range")!.Value;
        Assert.Equal(marker.Range, (float)range.Value);
        Assert.Null(overlay.Field(light, "PointLight", "color"));
        Assert.Null(overlay.Field(light, "SpotLight", "range"));
        Assert.Null(overlay.Choice(light, "Projection"));

        FlyCamera camera = Looking(marker.Position + new Vector3(4f, 3f, 12f), marker.Position);
        SceneShapeHandles shapes = editor.Scene.Shapes;
        ShapeDot dot = SceneShapeHandles.Dots(marker, camera).Single(each => each.Index == 0);
        Vector2 taken = Screen(camera, dot.At);
        int made = editor.History.Count;

        Assert.True(shapes.Begin(dot, taken, marker, overlay, camera, Size));
        for (int step = 1; step <= 3; step++)
        {
            editor.Do(shapes.DragTo(taken + (Toward(camera, dot.At, Vector3.UnitX) * (step * 10f)), camera, Size)!);
            editor.History.Hold(1);
        }

        shapes.End();
        editor.History.Hold(0);
        world.RunBevyFrame();

        float reached = Assert.Single(overlay.Markers()).Range;
        Assert.True(reached > marker.Range + 0.1f, $"{reached}");
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo PointLight.range", editor.History.UndoName);

        editor.History.Undo.Execute();
        world.RunBevyFrame();
        Assert.Equal(marker.Range, Assert.Single(overlay.Markers()).Range);

        // A camera's projection is read whole, for its dots to write over.
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong seeing = batch.Entities[0];
        world.Apply(commands);
        Assert.True(world.AddComponent(seeing, world.ComponentByName("Camera3d")!.Value));
        world.RunBevyFrame();

        (ComponentId projection, string value) = overlay.Choice(seeing, "Projection")!.Value;
        Assert.Equal(world.ComponentByName("Projection"), projection);
        Assert.Contains("\"Perspective\"", value, StringComparison.Ordinal);
    }

    /// <summary>
    /// Against a world: an Audio Source made in the hierarchy is marked with its distances, 1 and
    /// 500 as it starts; its inner dot dragged writes its minimum distance as one change to undo.
    /// </summary>
    [Fact]
    public void AnAudioSourcesDistanceIsDraggedInTheWorld()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.AudioSource, null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        ulong source = editor.Hierarchy.SelectedId;
        world.RunBevyFrame();

        var overlay = new WorldOverlay(world);
        SceneMarker marker = Assert.Single(overlay.Markers());
        Assert.Equal((source, MarkerKind.AudioSource, 1f, 500f), (marker.Entity, marker.Kind, marker.Near, marker.Far));
        Assert.Equal(1.0, overlay.Field(source, "AudioSource", "min_distance")!.Value.Value.Number);
        Assert.Equal(500.0, overlay.Field(source, "AudioSource", "max_distance")!.Value.Value.Number);

        FlyCamera camera = Looking(marker.Position + new Vector3(2f, 1.5f, 6f), marker.Position);
        SceneShapeHandles shapes = editor.Scene.Shapes;
        ShapeDot dot = SceneShapeHandles.Dots(marker, camera).First(each => each.Kind == ShapeDotKind.MinDistance && each.Index == 0);
        Vector2 taken = Screen(camera, dot.At);
        int made = editor.History.Count;

        Assert.True(shapes.Begin(dot, taken, marker, overlay, camera, Size));
        editor.Do(shapes.DragTo(taken + (Toward(camera, dot.At, Vector3.UnitX) * 30f), camera, Size)!);
        shapes.End();
        world.RunBevyFrame();

        float near = Assert.Single(overlay.Markers()).Near;
        Assert.True(near > 1.2f, $"{near}");
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo AudioSource.min_distance", editor.History.UndoName);

        editor.History.Undo.Execute();
        world.RunBevyFrame();
        Assert.Equal(1f, Assert.Single(overlay.Markers()).Near);
    }

    /// <summary>A Particle Emitter at the origin, its scale as given, its shape as given.</summary>
    private static SceneMarker Emitter(MarkerShape shape, Vector4 area, bool flat = false, float scale = 1f) => new()
    {
        Entity = 7,
        Kind = MarkerKind.ParticleEmitter,
        Rotation = Quaternion.Identity,
        Scale = new Vector3(scale),
        Shape = shape,
        Area = area,
        Flat = flat,
    };

    private static IReadOnlyList<(ShapeDotKind, int)> Named(IReadOnlyList<ShapeDot> dots) =>
        [.. dots.Select(dot => (dot.Kind, dot.Index))];

    private static double Number(Change? change, string variant, string field) =>
        JsonNode.Parse(Assert.IsType<ChoiceChange>(change).After)![variant]![field]!.GetValue<double>();

    private static void AssertNear(double expected, double actual, double within = 1e-3) =>
        Assert.True(Math.Abs(expected - actual) < within, $"expected {expected}, got {actual}");

    /// <summary>
    /// A Particle Emitter's shape has its dots where it is drawn, its scale with it, in its shape's
    /// color: a cone four round its disc and four round the circle a unit up; a sphere six, a
    /// hemisphere five, a box one at the middle of each side, a circle one on each axis within its arc
    /// and one where it ends, or one in its middle where none is, and an edge one at each end; drawn
    /// flat, only those in its XY plane. Seen along an axis, the dots dragged along it are not drawn.
    /// </summary>
    [Fact]
    public void AnEmittersShapeHasItsDotsWhereItIsDrawn()
    {
        FlyCamera camera = Aside();
        SceneMarker cone = Emitter(MarkerShape.Cone, new Vector4(45f, 1f, 1f, 0f), scale: 2f);
        IReadOnlyList<ShapeDot> dots = SceneShapeHandles.Dots(cone, camera);
        Assert.Equal(8, dots.Count);
        Assert.All(dots, dot => Assert.Equal(SceneShapeHandles.EmitterDot, dot.Color));
        ShapeDot rim = dots.Single(dot => dot is { Kind: ShapeDotKind.Radius, Index: 0 });
        AssertNear(new Vector3(2f, 0f, 0f), rim.At);
        AssertNear(Vector3.UnitX, rim.Slide);
        ShapeDot opening = dots.Single(dot => dot is { Kind: ShapeDotKind.ConeAngle, Index: 3 });
        AssertNear(new Vector3(0f, 2f, -4f), opening.At);
        AssertNear(-Vector3.UnitZ, opening.Slide);
        Assert.Equal(
            [(ShapeDotKind.Radius, 0), (ShapeDotKind.ConeAngle, 0), (ShapeDotKind.Radius, 1), (ShapeDotKind.ConeAngle, 1)],
            Named(SceneShapeHandles.Dots(cone with { Flat = true }, camera)));

        SceneMarker sphere = Emitter(MarkerShape.Sphere, new Vector4(1f, 1f, 0f, 0f));
        Assert.Equal(6, SceneShapeHandles.Dots(sphere, camera).Count);
        Assert.Equal(4, SceneShapeHandles.Dots(sphere with { Flat = true }, camera).Count);
        Assert.Equal(4, SceneShapeHandles.Dots(sphere, Looking(new Vector3(0f, 0f, 10f), Vector3.Zero)).Count);
        IReadOnlyList<ShapeDot> dome = SceneShapeHandles.Dots(sphere with { Shape = MarkerShape.Hemisphere }, camera);
        Assert.Equal(5, dome.Count);
        Assert.All(dome, dot => Assert.True(dot.At.Y >= 0f, $"{dot.At}"));
        Assert.Equal(3, SceneShapeHandles.Dots(sphere with { Shape = MarkerShape.Hemisphere, Flat = true }, camera).Count);

        SceneMarker box = Emitter(MarkerShape.Box, new Vector4(1f, 2f, 3f, 0f));
        IReadOnlyList<ShapeDot> sides = SceneShapeHandles.Dots(box, camera);
        Assert.Equal(
            [(ShapeDotKind.Width, 0), (ShapeDotKind.Width, 1), (ShapeDotKind.Height, 0), (ShapeDotKind.Height, 1), (ShapeDotKind.Depth, 0), (ShapeDotKind.Depth, 1)],
            Named(sides));
        AssertNear(new Vector3(0f, -1f, 0f), sides[3].At);
        Assert.Equal(4, SceneShapeHandles.Dots(box with { Flat = true }, camera).Count);

        SceneMarker quarter = Emitter(MarkerShape.Circle, new Vector4(2f, 1f, 90f, 0f));
        IReadOnlyList<ShapeDot> round = SceneShapeHandles.Dots(quarter, camera);
        Assert.Equal([(ShapeDotKind.Radius, 0), (ShapeDotKind.Arc, 0)], Named(round));
        AssertNear(new Vector3(0f, 2f, 0f), round[1].At);
        AssertNear(-Vector3.UnitX, round[1].Slide);
        Assert.Equal(
            [(ShapeDotKind.Radius, 1), (ShapeDotKind.Radius, 2), (ShapeDotKind.Radius, 3), (ShapeDotKind.Arc, 0)],
            Named(SceneShapeHandles.Dots(quarter with { Area = new Vector4(2f, 1f, 360f, 0f) }, camera)));
        IReadOnlyList<ShapeDot> sliver = SceneShapeHandles.Dots(quarter with { Area = new Vector4(2f, 1f, 0.5f, 0f) }, camera);
        Assert.Equal([(ShapeDotKind.Radius, 4), (ShapeDotKind.Arc, 0)], Named(sliver));

        IReadOnlyList<ShapeDot> ends = SceneShapeHandles.Dots(Emitter(MarkerShape.Edge, new Vector4(3f, 0f, 0f, 0f)), camera);
        Assert.Equal([(ShapeDotKind.Length, 0), (ShapeDotKind.Length, 1)], Named(ends));
        AssertNear(new Vector3(-1.5f, 0f, 0f), ends[1].At);
    }

    /// <summary>
    /// Each row's dots are on its own kind's shape, and an emitter's on no light's: so a dot finds its
    /// own row of an entity that is a light and a Particle Emitter both.
    /// </summary>
    [Fact]
    public void ADotIsOnItsOwnRowOfAnEntityThatIsTwoThings()
    {
        FlyCamera camera = Aside();
        SceneMarker[] rows =
        [
            Bulb(), Spot(), Camera(MarkerProjection.Perspective), Sound(),
            Emitter(MarkerShape.Cone, new Vector4(30f, 1f, 1f, 0f)), Emitter(MarkerShape.Box, new Vector4(1f, 1f, 1f, 0f)),
            Emitter(MarkerShape.Circle, new Vector4(1f, 1f, 180f, 0f)), Emitter(MarkerShape.Edge, new Vector4(1f, 0f, 0f, 0f)),
        ];

        foreach (SceneMarker row in rows)
        {
            IReadOnlyList<ShapeDot> dots = SceneShapeHandles.Dots(row, camera);
            Assert.NotEmpty(dots);
            Assert.All(dots, dot => Assert.True(SceneShapeHandles.IsOn(row.Kind, dot.Kind), $"{row.Kind} {dot.Kind}"));
            Assert.All(dots, dot => Assert.Equal(
                row.Kind == MarkerKind.ParticleEmitter,
                SceneShapeHandles.IsOn(MarkerKind.ParticleEmitter, dot.Kind)));
        }

        Assert.False(SceneShapeHandles.IsOn(MarkerKind.PointLight, ShapeDotKind.Radius));
        Assert.False(SceneShapeHandles.IsOn(MarkerKind.ParticlePlane, ShapeDotKind.Radius));
    }

    /// <summary>
    /// A cone's dot at the side of its disc dragged out sets its radius, as far out as it is taken,
    /// its scale undone; one on the circle above sets its angle, none when taken in past its disc.
    /// Each writes the shape with its other numbers as they were, a change to its choice named for
    /// it; a shape set to another since, or none, takes no drag.
    /// </summary>
    [Fact]
    public void AConesDotsSetItsRadiusAndItsAngle()
    {
        const string Cone = """{"Cone":{"angle":45.0,"radius":1.0,"thickness":0.5}}""";
        var shapes = new SceneShapeHandles();
        FlyCamera camera = Aside();
        SceneMarker marker = Emitter(MarkerShape.Cone, new Vector4(45f, 1f, 0.5f, 0f), scale: 2f);
        var holding = new Holding { Shape = Cone };
        ShapeDot rim = SceneShapeHandles.Dots(marker, camera).Single(dot => dot is { Kind: ShapeDotKind.Radius, Index: 0 });
        Vector2 taken = Screen(camera, rim.At);

        Assert.False(shapes.Begin(rim, taken, marker, new Holding { Shape = """{"Sphere":{"radius":1.0,"thickness":1.0}}""" }, camera, Size));
        Assert.False(shapes.Begin(rim, taken, marker, new Holding(), camera, Size));

        Assert.True(shapes.Begin(rim, taken, marker, holding, camera, Size));
        var undo = Assert.IsType<ChoiceChange>(shapes.Before);
        Assert.Equal(("shape", Cone, Cone, "ParticleEmitter.shape"), (undo.Path, undo.Before, undo.After, undo.Name));

        Change? change = shapes.DragTo(Screen(camera, new Vector3(3f, 0f, 0f)), camera, Size);
        var written = Assert.IsType<ChoiceChange>(change);
        Assert.Equal((7UL, "shape", Cone, "ParticleEmitter.shape"), (written.Entity, written.Path, written.Before, written.Name));
        AssertNear(1.5, Number(change, "Cone", "radius"));
        Assert.Equal((45.0, 0.5), (Number(change, "Cone", "angle"), Number(change, "Cone", "thickness")));
        AssertNear(1.5, shapes.Shaped(marker).Area.Y);
        shapes.End();

        ShapeDot opening = SceneShapeHandles.Dots(marker, camera).Single(dot => dot is { Kind: ShapeDotKind.ConeAngle, Index: 0 });
        AssertNear(new Vector3(4f, 2f, 0f), opening.At);
        Assert.True(shapes.Begin(opening, Screen(camera, opening.At), marker, holding, camera, Size));
        change = shapes.DragTo(Screen(camera, new Vector3(2f * (1f + MathF.Sqrt(3f)), 2f, 0f)), camera, Size);
        AssertNear(60.0, Number(change, "Cone", "angle"), 0.01);
        Assert.Equal(1.0, Number(change, "Cone", "radius"));
        Assert.Equal(0.0, Number(shapes.DragTo(Screen(camera, new Vector3(1f, 2f, 0f)), camera, Size), "Cone", "angle"));
        shapes.End();
    }

    /// <summary>
    /// A box's dot at the middle of a side sets how big it is along that side's axis, from its middle,
    /// its scale undone; an edge's at an end its length the same way; neither below none.
    /// </summary>
    [Fact]
    public void ABoxsAndAnEdgesDotsSetTheirSizes()
    {
        const string Box = """{"Box":{"width":1.0,"height":2.0,"depth":3.0}}""";
        var shapes = new SceneShapeHandles();
        FlyCamera camera = Aside();
        SceneMarker box = Emitter(MarkerShape.Box, new Vector4(1f, 2f, 3f, 0f), scale: 2f);
        ShapeDot depth = SceneShapeHandles.Dots(box, camera).Single(dot => dot is { Kind: ShapeDotKind.Depth, Index: 1 });
        AssertNear(new Vector3(0f, 0f, -3f), depth.At);

        Assert.True(shapes.Begin(depth, Screen(camera, depth.At), box, new Holding { Shape = Box }, camera, Size));
        Change? change = shapes.DragTo(Screen(camera, new Vector3(0f, 0f, -5f)), camera, Size);
        AssertNear(5.0, Number(change, "Box", "depth"));
        Assert.Equal((1.0, 2.0), (Number(change, "Box", "width"), Number(change, "Box", "height")));
        Assert.Equal(0.0, Number(shapes.DragTo(Screen(camera, new Vector3(0f, 0f, 2f)), camera, Size), "Box", "depth"));
        shapes.End();

        ShapeDot top = SceneShapeHandles.Dots(box, camera).Single(dot => dot is { Kind: ShapeDotKind.Height, Index: 0 });
        AssertNear(new Vector3(0f, 2f, 0f), top.At);
        Assert.True(shapes.Begin(top, Screen(camera, top.At), box, new Holding { Shape = Box }, camera, Size));
        change = shapes.DragTo(Screen(camera, new Vector3(0f, 3f, 0f)), camera, Size);
        AssertNear(3.0, Number(change, "Box", "height"));
        Assert.Equal((1.0, 3.0), (Number(change, "Box", "width"), Number(change, "Box", "depth")));
        shapes.End();

        SceneMarker edge = Emitter(MarkerShape.Edge, new Vector4(3f, 0f, 0f, 0f), scale: 2f);
        ShapeDot end = SceneShapeHandles.Dots(edge, camera).Single(dot => dot is { Kind: ShapeDotKind.Length, Index: 0 });
        Assert.True(shapes.Begin(end, Screen(camera, end.At), edge, new Holding { Shape = """{"Edge":{"length":3.0}}""" }, camera, Size));
        AssertNear(4.0, Number(shapes.DragTo(Screen(camera, new Vector3(4f, 0f, 0f)), camera, Size), "Edge", "length"));
        shapes.End();
    }

    /// <summary>
    /// A circle's dot where its arc ends, dragged round in its plane, sets its arc, from +X toward +Y:
    /// all the way round at the most, however far on it is taken, and from there back as it is taken
    /// back; and not back past none. Its radius and thickness are as they were.
    /// </summary>
    [Fact]
    public void ACirclesDotSetsItsArcRoundItsPlane()
    {
        const string Circle = """{"Circle":{"radius":2.0,"thickness":0.25,"arc":90.0}}""";
        var shapes = new SceneShapeHandles();
        FlyCamera camera = Looking(new Vector3(1f, 2f, 10f), Vector3.Zero);
        SceneMarker marker = Emitter(MarkerShape.Circle, new Vector4(2f, 0.25f, 90f, 0f));
        ShapeDot end = SceneShapeHandles.Dots(marker, camera).Single(dot => dot.Kind == ShapeDotKind.Arc);
        Vector2 Round(float degrees) =>
            Screen(camera, new Vector3(MathF.Cos(degrees * MathF.PI / 180f), MathF.Sin(degrees * MathF.PI / 180f), 0f) * 3f);

        Assert.True(shapes.Begin(end, Screen(camera, end.At), marker, new Holding { Shape = Circle }, camera, Size));
        Change? change = null;
        foreach (float degrees in new[] { 135f, 225f, 315f })
        {
            change = shapes.DragTo(Round(degrees), camera, Size);
            AssertNear(degrees, Number(change, "Circle", "arc"), 0.01);
        }

        Assert.Equal((2.0, 0.25), (Number(change, "Circle", "radius"), Number(change, "Circle", "thickness")));
        foreach (float degrees in new[] { 355f, 10f, 60f })
        {
            change = shapes.DragTo(Round(degrees), camera, Size);
        }

        Assert.Equal(360.0, Number(change, "Circle", "arc"));
        AssertNear(300.0, Number(shapes.DragTo(Round(300f), camera, Size), "Circle", "arc"), 0.01);
        shapes.End();

        Assert.True(shapes.Begin(end, Screen(camera, end.At), marker, new Holding { Shape = Circle }, camera, Size));
        AssertNear(45.0, Number(shapes.DragTo(Round(45f), camera, Size), "Circle", "arc"), 0.01);
        Assert.Equal(0.0, Number(shapes.DragTo(Round(-10f), camera, Size), "Circle", "arc"));
        shapes.End();
    }

    /// <summary>
    /// Against a world: a Particle Emitter made in the hierarchy is marked with its cone, 25 degrees
    /// and a radius of 1 as it starts; the dot at its disc's side dragged writes its radius as one
    /// change to undo.
    /// </summary>
    [Fact]
    public void AnEmittersConeIsDraggedInTheWorld()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.ParticleEmitter, null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        ulong emitter = editor.Hierarchy.SelectedId;
        world.RunBevyFrame();

        var overlay = new WorldOverlay(world);
        SceneMarker marker = Assert.Single(overlay.Markers());
        Assert.Equal((emitter, MarkerKind.ParticleEmitter, MarkerShape.Cone), (marker.Entity, marker.Kind, marker.Shape));
        Assert.Equal(new Vector4(25f, 1f, 1f, 0f), marker.Area);

        FlyCamera camera = Looking(marker.Position + new Vector3(2f, 3f, 6f), marker.Position);
        SceneShapeHandles shapes = editor.Scene.Shapes;
        ShapeDot dot = SceneShapeHandles.Dots(marker, camera).Single(each => each is { Kind: ShapeDotKind.Radius, Index: 0 });
        Vector2 taken = Screen(camera, dot.At);
        int made = editor.History.Count;

        Assert.True(shapes.Begin(dot, taken, marker, overlay, camera, Size));
        editor.Do(shapes.DragTo(taken + (Toward(camera, dot.At, Vector3.UnitX) * 30f), camera, Size)!);
        shapes.End();
        world.RunBevyFrame();

        SceneMarker dragged = Assert.Single(overlay.Markers());
        Assert.True(dragged.Area.Y > 1.2f, $"{dragged.Area}");
        Assert.Equal((25f, 1f), (dragged.Area.X, dragged.Area.Z));
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo ParticleEmitter.shape", editor.History.UndoName);

        editor.History.Undo.Execute();
        world.RunBevyFrame();
        Assert.Equal(new Vector4(25f, 1f, 1f, 0f), Assert.Single(overlay.Markers()).Area);
    }

    /// <summary>What a light's or camera's component holds, as a test says, for a dot to write over.</summary>
    private sealed class Holding : ISceneOverlay
    {
        private readonly Dictionary<string, double> _fields = [];

        public string? Projection { get; init; }

        public string? Shape { get; init; }

        public double this[string field]
        {
            set => _fields[field] = value;
        }

        public FieldEdit Edit(string field) =>
            new(0, new ComponentId(field.StartsWith("Spot", StringComparison.Ordinal) ? 7u : 5u), 4 * (Array.IndexOf([.. _fields.Keys], field) + 1), FieldKind.F32, _fields[field]);

        public IReadOnlyList<SceneMarker> Markers() => [];

        public ReadOnlySpan<OutlineEdge> Outline(IReadOnlyList<ulong> picked, Lens lens) => [];

        public IReadOnlyList<HandlePlacement> Placements(IReadOnlyList<ulong> picked) => [];

        public void Place(IReadOnlyList<Placed> moves)
        {
        }

        public FieldEdit? Field(ulong entity, string component, string field) =>
            _fields.ContainsKey($"{component}.{field}") ? Edit($"{component}.{field}") with { Entity = entity } : null;

        public (ComponentId Component, string Value)? Choice(ulong entity, string component) =>
            Projection is { } value && component == "Projection" ? (new ComponentId(9), value) : null;

        public (ComponentId Component, string Value)? Choice(ulong entity, string component, string path) =>
            path.Length == 0 ? Choice(entity, component)
            : Shape is { } value && component == "ParticleEmitter" && path == "shape" ? (new ComponentId(11), value) : null;

        public ReadOnlySpan<GizmoSegment> GameGizmos(IReadOnlyList<ulong> picked) => [];

        public SceneDraw Draw(SceneDraw wanted) => wanted;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
