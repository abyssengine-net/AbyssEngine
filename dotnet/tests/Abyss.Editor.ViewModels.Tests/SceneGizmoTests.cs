using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What the Scene panel draws over the scene for its lights and cameras: where a point is drawn,
/// each one's shape when it is picked, the color of its icon, and which icons are under a click.
/// </summary>
public sealed class SceneGizmoTests
{
    private static readonly Vector2 Size = new(200f, 100f);

    private static FlyCamera Camera(Vector3 position, Quaternion rotation)
    {
        var camera = new FlyCamera();
        camera.Place(position, rotation);
        return camera;
    }

    private static FlyCamera AtOrigin() => Camera(Vector3.Zero, Quaternion.Identity);

    private static void AssertNear(Vector3 expected, Vector3 actual, float within = 1e-4f) =>
        Assert.True(Vector3.Distance(expected, actual) < within, $"expected {expected}, got {actual}");

    private static void AssertNear(Vector2 expected, Vector2 actual, float within = 1e-3f) =>
        Assert.True(Vector2.Distance(expected, actual) < within, $"expected {expected}, got {actual}");

    /// <summary>
    /// A point is drawn where the ray through it starts, however the camera is turned and wherever in
    /// the view it is; one behind the near plane is drawn nowhere; and the lens the engine outlines
    /// through is the camera, seeing as the ray does.
    /// </summary>
    [Fact]
    public void APointIsDrawnWhereTheRayThroughItStarts()
    {
        var turned = Quaternion.CreateFromYawPitchRoll(0.4f, -0.3f, 0.1f);
        FlyCamera camera = Camera(new Vector3(1f, 2f, 3f), turned);

        foreach (Vector2 at in new[] { Size / 2f, new Vector2(10f, 90f), new Vector2(190f, 5f) })
        {
            (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, Size);
            AssertNear(at, SceneLens.ToScreen(camera, origin, Size)!.Value);
            AssertNear(at, SceneLens.ToScreen(camera, origin + (direction * 40f), Size)!.Value);
        }

        Vector3 behind = new Vector3(1f, 2f, 3f) + Vector3.Transform(new Vector3(0f, 0f, 1f), turned);
        Assert.Null(SceneLens.ToScreen(camera, behind, Size));
        Vector3 tooNear = new Vector3(1f, 2f, 3f) + Vector3.Transform(new Vector3(0f, 0f, -0.05f), turned);
        Assert.Null(SceneLens.ToScreen(camera, tooNear, Size));

        Lens lens = SceneLens.Of(camera, Size);
        Assert.Equal(new Lens(new Vector3(1f, 2f, 3f), turned, MathF.PI / 4f, 0.1f, 200f, 100f), lens);
    }

    /// <summary>
    /// A line is drawn as far as the near plane and no further, from whichever end is in front of
    /// it; a line all behind it, nowhere.
    /// </summary>
    [Fact]
    public void ALineIsDrawnUpToTheNearPlane()
    {
        FlyCamera camera = AtOrigin();

        (Vector2 from, Vector2 to) = SceneLens.Segment(camera, new Vector3(0f, 0f, -5f), new Vector3(1f, 0f, -5f), Size)!.Value;
        AssertNear(SceneLens.ToScreen(camera, new Vector3(0f, 0f, -5f), Size)!.Value, from);
        AssertNear(SceneLens.ToScreen(camera, new Vector3(1f, 0f, -5f), Size)!.Value, to);

        // From a point ahead and up to one behind: it reaches the near plane, a tenth of the way.
        var ahead = new Vector3(0f, 0.5f, -0.9f);
        var behindIt = new Vector3(0f, 0.5f, 0.1f);
        Vector2 cut = SceneLens.ToScreen(camera, new Vector3(0f, 0.5f, -0.1f), Size)!.Value;

        (from, to) = SceneLens.Segment(camera, ahead, behindIt, Size)!.Value;
        AssertNear(SceneLens.ToScreen(camera, ahead, Size)!.Value, from);
        AssertNear(cut, to);

        (from, to) = SceneLens.Segment(camera, behindIt, ahead, Size)!.Value;
        AssertNear(cut, from);
        AssertNear(SceneLens.ToScreen(camera, ahead, Size)!.Value, to);

        Assert.Null(SceneLens.Segment(camera, new Vector3(0f, 0f, 1f), new Vector3(3f, 0f, 2f), Size));
    }

    /// <summary>
    /// A handle is as many world units as eighty pixels are across the view where it is, which is
    /// further away more; and nothing behind the camera.
    /// </summary>
    [Fact]
    public void AHandleIsEightyPixelsAcrossWhereverItIs()
    {
        FlyCamera camera = AtOrigin();

        foreach (float depth in new[] { 2f, 10f, 50f })
        {
            var point = new Vector3(0.3f, -0.2f, -depth);
            float across = SceneLens.Across(camera, point, Size, SceneGizmos.HandlePixels);

            Vector2 here = SceneLens.ToScreen(camera, point, Size)!.Value;
            Vector2 there = SceneLens.ToScreen(camera, point + new Vector3(0f, across, 0f), Size)!.Value;
            Assert.Equal(80f, Vector2.Distance(here, there), 2);
        }

        Assert.Equal(0f, SceneLens.Across(camera, new Vector3(0f, 0f, 3f), Size, 80f));
    }

    /// <summary>
    /// A light's icon is its own color as bright as it can be without changing what color it is;
    /// a black light's is white, a camera's is the light gray of its shape, and a Trail's and a Line's
    /// the aqua of an emitter's, as the other effects'.
    /// </summary>
    [Fact]
    public void ALightsIconIsItsOwnColorAsBrightAsItCanBe()
    {
        Assert.Equal(new Vector4(1f, 0.5f, 0.25f, 1f), SceneGizmos.IconColor(Light(new Vector4(1f, 0.5f, 0.25f, 1f))));
        Assert.Equal(new Vector4(1f, 0.5f, 0.25f, 1f), SceneGizmos.IconColor(Light(new Vector4(0.4f, 0.2f, 0.1f, 0.3f))));
        Assert.Equal(new Vector4(0.5f, 1f, 0f, 1f), SceneGizmos.IconColor(Light(new Vector4(0.1f, 0.2f, 0f, 1f))));
        Assert.Equal(Vector4.One, SceneGizmos.IconColor(Light(new Vector4(0f, 0f, 0f, 1f))));

        Vector4 camera = SceneGizmos.IconColor(new SceneMarker { Kind = MarkerKind.Camera });
        Assert.Equal(new Vector4(233f / 255f, 233f / 255f, 233f / 255f, 1f), camera);

        Vector4 sound = SceneGizmos.IconColor(new SceneMarker { Kind = MarkerKind.AudioSource, Color = new Color(1f, 0f, 0f) });
        Assert.Equal(new Vector4(0.5f, 0.7f, 1f, 1f), sound);

        Vector4 aqua = SceneGizmos.EmitterColor with { W = 1f };
        Assert.Equal(aqua, SceneGizmos.IconColor(new SceneMarker { Kind = MarkerKind.ParticleEmitter }));
        Assert.Equal(aqua, SceneGizmos.IconColor(new SceneMarker { Kind = MarkerKind.Trail }));
        Assert.Equal(aqua, SceneGizmos.IconColor(new SceneMarker { Kind = MarkerKind.Line }));
        Assert.Equal(aqua, SceneGizmos.IconColor(new SceneMarker { Kind = MarkerKind.ParticleForceField }));

        static SceneMarker Light(Vector4 color) => new() { Kind = MarkerKind.PointLight, Color = new Color(color.X, color.Y, color.Z, color.W) };
    }

    /// <summary>
    /// A directional light picked is a disc a fifth of a handle across the way it shines, and eight
    /// rays a handle long from the disc's edge along it: right, left, up, down and between, in the
    /// light yellow of a light's shape.
    /// </summary>
    [Fact]
    public void APickedDirectionalLightIsADiscAndEightRays()
    {
        FlyCamera camera = AtOrigin();
        var shining = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.6f);
        var sun = new SceneMarker { Kind = MarkerKind.DirectionalLight, Position = new Vector3(1f, 0f, -10f), Rotation = shining };

        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(sun, camera, Size);
        float handle = SceneLens.Across(camera, sun.Position, Size, 80f);
        Vector3 forward = Vector3.Transform(-Vector3.UnitZ, shining);

        Assert.Equal(SceneGizmos.CircleLines + 8, lines.Count);
        Assert.All(lines, line => Assert.Equal(SceneGizmos.LightColor, line.Color));

        foreach (GizmoLine edge in lines.Take(SceneGizmos.CircleLines))
        {
            Assert.Equal(0.2f * handle, Vector3.Distance(edge.From, sun.Position), 4);
            Assert.Equal(0f, Vector3.Dot(edge.From - sun.Position, forward), 4);
        }

        GizmoLine[] rays = [.. lines.Skip(SceneGizmos.CircleLines)];
        foreach (GizmoLine ray in rays)
        {
            AssertNear(forward * handle, ray.To - ray.From);
            Assert.Equal(0.2f * handle, Vector3.Distance(ray.From, sun.Position), 4);
        }

        Vector3 right = Vector3.Transform(Vector3.UnitX, shining);
        Vector3 up = Vector3.Transform(Vector3.UnitY, shining);
        AssertNear(sun.Position + (right * 0.2f * handle), rays[0].From);
        AssertNear(sun.Position + (up * 0.2f * handle), rays[2].From);
        AssertNear(sun.Position + (Vector3.Normalize(right + up) * 0.2f * handle), rays[1].From);

        Assert.Empty(SceneGizmos.Shape(sun with { Position = new Vector3(0f, 0f, 5f) }, camera, Size));
    }

    /// <summary>
    /// A point light picked is its reach as a sphere: from outside, the circle its edge makes seen
    /// from the camera and a circle about each axis, each part of those on the side the camera sees
    /// as strong as a light's yellow and each on the far side a fifth of that; from inside, only
    /// the three, all of them a fifth.
    /// </summary>
    [Fact]
    public void APickedPointLightIsItsReachAsASphere()
    {
        var bulb = new SceneMarker { Kind = MarkerKind.PointLight, Position = new Vector3(0f, 0f, -10f), Range = 3f };
        Vector4 behind = SceneGizmos.LightColor with { W = SceneGizmos.LightColor.W * SceneGizmos.Behind };

        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(bulb, AtOrigin(), Size);
        Assert.Equal(4 * SceneGizmos.CircleLines, lines.Count);
        Assert.All(lines, line => Assert.Equal(3f, Vector3.Distance(line.From, bulb.Position), 3));

        // The edge, where lines from the camera graze the sphere: across the way to the camera.
        foreach (GizmoLine edge in lines.Take(SceneGizmos.CircleLines))
        {
            Assert.Equal(SceneGizmos.LightColor, edge.Color);
            Assert.Equal(0f, Vector3.Dot(edge.From, edge.From - bulb.Position), 3);
        }

        // About each axis, the part nearer the camera than the edge seen, and the part beyond it.
        GizmoLine[] axes = [.. lines.Skip(SceneGizmos.CircleLines)];
        Assert.All(axes, line => Assert.True(line.Color == SceneGizmos.LightColor || line.Color == behind));
        Assert.All(axes, line =>
        {
            Vector3 middle = (line.From + line.To) / 2f;
            bool near = middle.Z > -10f + (9f / 10f);
            if (MathF.Abs(middle.Z - (-10f + 0.9f)) > 0.05f)
            {
                Assert.Equal(near ? SceneGizmos.LightColor : behind, line.Color);
            }
        });
        Assert.Contains(axes, line => line.Color == behind);

        IReadOnlyList<GizmoLine> inside = SceneGizmos.Shape(bulb, Camera(new Vector3(0f, 1f, -10f), Quaternion.Identity), Size);
        Assert.Equal(3 * SceneGizmos.CircleLines, inside.Count);
        Assert.All(inside, line => Assert.Equal(behind, line.Color));

        Assert.Empty(SceneGizmos.Shape(bulb with { Range = 0f }, AtOrigin(), Size));
    }

    /// <summary>
    /// An Audio Source picked is two spheres drawn as a point light's reach is, at its minimum
    /// distance and at its maximum, in a light blue at half its strength; one of zero is not drawn.
    /// </summary>
    [Fact]
    public void APickedAudioSourceIsItsTwoDistancesAsSpheres()
    {
        var source = new SceneMarker { Kind = MarkerKind.AudioSource, Position = new Vector3(0f, 0f, -20f), Near = 2f, Far = 5f, Range = 9f };
        Vector4 behind = SceneGizmos.SoundColor with { W = SceneGizmos.SoundColor.W * SceneGizmos.Behind };
        Assert.Equal(new Vector4(0.5f, 0.7f, 1f, 0.5f), SceneGizmos.SoundColor);

        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(source, AtOrigin(), Size);
        Assert.Equal(8 * SceneGizmos.CircleLines, lines.Count);
        Assert.All(lines.Take(4 * SceneGizmos.CircleLines), line => Assert.Equal(2f, Vector3.Distance(line.From, source.Position), 3));
        Assert.All(lines.Skip(4 * SceneGizmos.CircleLines), line => Assert.Equal(5f, Vector3.Distance(line.From, source.Position), 3));
        Assert.All(lines, line => Assert.True(line.Color == SceneGizmos.SoundColor || line.Color == behind, $"{line.Color}"));
        Assert.Contains(lines, line => line.Color == behind);

        Assert.Equal(4 * SceneGizmos.CircleLines, SceneGizmos.Shape(source with { Near = 0f }, AtOrigin(), Size).Count);
    }

    /// <summary>
    /// A spot light picked is four lines from it out to its reach, at its outer angle up, down, right
    /// and left, and the circle they end on.
    /// </summary>
    [Fact]
    public void APickedSpotLightIsAConeOutToItsReach()
    {
        var down = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
        var spot = new SceneMarker
        {
            Kind = MarkerKind.SpotLight,
            Position = new Vector3(0f, 5f, -10f),
            Rotation = down,
            Range = 4f,
            Angle = 0.5f,
        };

        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(spot, AtOrigin(), Size);
        Assert.Equal(4 + SceneGizmos.CircleLines, lines.Count);

        var arrival = new Vector3(0f, 1f, -10f);
        float disc = 4f * MathF.Tan(0.5f);
        foreach (GizmoLine line in lines.Take(4))
        {
            AssertNear(spot.Position, line.From);
            Assert.Equal(disc, Vector3.Distance(line.To, arrival), 4);
            Assert.Equal(1f, line.To.Y, 4);
        }

        Assert.All(lines.Skip(4), line =>
        {
            Assert.Equal(1f, line.From.Y, 4);
            Assert.Equal(disc, Vector3.Distance(line.From, arrival), 4);
        });
    }

    /// <summary>
    /// A camera picked is what it sees, from its near plane to its far: twelve lines in a light gray,
    /// by its field of view and its width over its height, or by what it sees orthographically;
    /// and nothing for one projecting some way of its own.
    /// </summary>
    [Fact]
    public void APickedCameraIsWhatItSeesFromNearToFar()
    {
        var perspective = new SceneMarker
        {
            Kind = MarkerKind.Camera,
            Projection = MarkerProjection.Perspective,
            Position = new Vector3(0f, 1f, 0f),
            Rotation = Quaternion.Identity,
            Angle = MathF.PI / 2f,
            Aspect = 2f,
            Near = 1f,
            Far = 10f,
        };

        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(perspective, AtOrigin(), Size);
        Assert.Equal(12, lines.Count);
        Assert.All(lines, line => Assert.Equal(SceneGizmos.CameraColor, line.Color));

        Vector3[] corners = [.. lines.SelectMany(line => new[] { line.From, line.To }).Distinct()];
        Assert.Equal(8, corners.Length);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(-2f, 0f, -1f)) < 1e-4f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(2f, 2f, -1f)) < 1e-4f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(-20f, -9f, -10f)) < 1e-3f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(20f, 11f, -10f)) < 1e-3f);

        var flat = perspective with { Projection = MarkerProjection.Orthographic, Area = new Vector4(-3f, -1f, 3f, 2f), Near = 0f };
        corners = [.. SceneGizmos.Shape(flat, AtOrigin(), Size).SelectMany(line => new[] { line.From, line.To }).Distinct()];
        Assert.Equal(8, corners.Length);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(-3f, 0f, 0f)) < 1e-4f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(3f, 3f, -10f)) < 1e-4f);

        // A 2D camera's planes a thousand units either way, and its frame where it is.
        var drawn2D = flat with { Near = -1000f, Far = 1000f };
        IReadOnlyList<GizmoLine> framed = SceneGizmos.Shape(drawn2D, AtOrigin(), Size);
        Assert.Equal(16, framed.Count);
        corners = [.. framed.SelectMany(line => new[] { line.From, line.To }).Distinct()];
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(-3f, 0f, 0f)) < 1e-4f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(3f, 3f, 0f)) < 1e-4f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(3f, 3f, -1000f)) < 1e-2f);

        // A Pixel Perfect Camera's the same.
        Assert.Equal(framed, SceneGizmos.Shape(drawn2D with { Projection = MarkerProjection.Pixel }, AtOrigin(), Size));

        Assert.Empty(SceneGizmos.Shape(perspective with { Projection = MarkerProjection.Other }, AtOrigin(), Size));
    }

    /// <summary>
    /// A rectangle holds the icons it touches any of, each entity once, from whichever corner it is
    /// given; one an icon's half away from it holds none, and one behind the camera is in none.
    /// </summary>
    [Fact]
    public void ARectangleHoldsTheIconsItTouches()
    {
        FlyCamera camera = AtOrigin();
        SceneMarker[] markers =
        [
            new() { Entity = 1, Kind = MarkerKind.PointLight, Position = new Vector3(0f, 0f, -20f) },
            new() { Entity = 3, Kind = MarkerKind.Camera, Position = new Vector3(0f, 0f, -10f) },
            new() { Entity = 3, Kind = MarkerKind.PointLight, Position = new Vector3(0f, 0f, -10f) },
            new() { Entity = 4, Kind = MarkerKind.Camera, Position = new Vector3(0f, 0f, 5f) },
        ];

        Vector2 middle = Size / 2f;
        Assert.Equal([1UL, 3UL], SceneGizmos.Within(markers, camera, Size, middle - new Vector2(40f), middle - new Vector2(12.9f), 26f));
        Assert.Equal([1UL, 3UL], SceneGizmos.Within(markers, camera, Size, middle + new Vector2(12.9f, 40f), middle + new Vector2(40f, -40f), 26f));
        Assert.Empty(SceneGizmos.Within(markers, camera, Size, middle + new Vector2(13.1f, -40f), middle + new Vector2(60f, 40f), 26f));
        Assert.Empty(SceneGizmos.Within(markers, camera, Size, middle - new Vector2(40f, 60f), middle + new Vector2(40f, -13.1f), 26f));
    }

    /// <summary>
    /// The icons under a point are those it is within half an icon of, each way, the nearest the
    /// camera first and each entity once; one behind the camera is under nothing.
    /// </summary>
    [Fact]
    public void TheIconsUnderAPointAreThoseNearestFirst()
    {
        FlyCamera camera = AtOrigin();
        SceneMarker[] markers =
        [
            new() { Entity = 1, Kind = MarkerKind.PointLight, Position = new Vector3(0f, 0f, -20f) },
            new() { Entity = 2, Kind = MarkerKind.SpotLight, Position = new Vector3(0f, 0f, -5f) },
            new() { Entity = 3, Kind = MarkerKind.Camera, Position = new Vector3(0f, 0f, -10f) },
            new() { Entity = 3, Kind = MarkerKind.PointLight, Position = new Vector3(0f, 0f, -10f) },
            new() { Entity = 4, Kind = MarkerKind.Camera, Position = new Vector3(0f, 0f, 5f) },
            new() { Entity = 5, Kind = MarkerKind.Camera, Position = new Vector3(5f, 0f, -10f) },
        ];

        Vector2 middle = Size / 2f;
        Assert.Equal([2UL, 3UL, 1UL], SceneGizmos.Under(markers, camera, Size, middle, 26f));
        Assert.Equal([2UL, 3UL, 1UL], SceneGizmos.Under(markers, camera, Size, middle + new Vector2(12.9f, -12.9f), 26f));
        Assert.Empty(SceneGizmos.Under(markers, camera, Size, middle + new Vector2(13.1f, 0f), 26f));
        Assert.Empty(SceneGizmos.Under(markers, camera, Size, middle + new Vector2(0f, 13.1f), 26f));
    }

    /// <summary>
    /// A UI Panel picked is its rectangle, in the lime of a UI document's icon, turned and placed as
    /// it is, and a line out of its front a quarter of its shorter side long; it has no icon - its
    /// picture is where it is, and is clicked - so no point or rectangle finds it by one.
    /// </summary>
    [Fact]
    public void APickedUiPanelIsItsRectangleAndItsFront()
    {
        var panel = new SceneMarker
        {
            Entity = 7,
            Kind = MarkerKind.UiPanel,
            Position = new Vector3(0f, 1f, -5f),
            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f),
            Area = new Vector4(-2f, -1f, 2f, 1f),
        };

        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(panel, AtOrigin(), Size);
        Assert.Equal(5, lines.Count);
        Assert.All(lines, line => Assert.Equal(SceneGizmos.PanelColor, line.Color));

        // Turned a quarter about Y, its right is -Z and its front +X.
        Vector3[] corners = [.. lines.Take(4).SelectMany(line => new[] { line.From, line.To }).Distinct()];
        Assert.Equal(4, corners.Length);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(0f, 2f, -7f)) < 1e-4f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(0f, 0f, -3f)) < 1e-4f);
        Assert.Equal(panel.Position, lines[4].From);
        Assert.True(Vector3.Distance(lines[4].To, new Vector3(0.5f, 1f, -5f)) < 1e-4f, $"{lines[4].To}");

        Assert.False(SceneGizmos.HasIcon(MarkerKind.UiPanel));
        Assert.True(SceneGizmos.HasIcon(MarkerKind.Camera));
        SceneMarker[] ahead = [panel with { Position = new Vector3(0f, 0f, -5f) }];
        Vector2 middle = Size / 2f;
        Assert.Empty(SceneGizmos.Under(ahead, AtOrigin(), Size, middle, 26f));
        Assert.Empty(SceneGizmos.Within(ahead, AtOrigin(), Size, middle - new Vector2(40f), middle + new Vector2(40f), 26f));
    }

    /// <summary>
    /// A Particle Plane picked is its rectangle in its XZ plane, in a light violet, placed as it is,
    /// and a line half a handle long out of its middle the way it faces; one that goes on for ever is
    /// a square three handles across. It has an icon, its color, which a point finds it by.
    /// </summary>
    [Fact]
    public void APickedParticlePlaneIsItsRectangleAndTheWayItFaces()
    {
        var plane = new SceneMarker
        {
            Entity = 9,
            Kind = MarkerKind.ParticlePlane,
            Position = new Vector3(0f, 0f, -5f),
            Rotation = Quaternion.Identity,
            Area = new Vector4(-2f, -1f, 2f, 1f),
        };

        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(plane, AtOrigin(), Size);
        Assert.Equal(5, lines.Count);
        Assert.All(lines, line => Assert.Equal(SceneGizmos.PlaneColor, line.Color));
        Vector3[] corners = [.. lines.Take(4).SelectMany(line => new[] { line.From, line.To }).Distinct()];
        Assert.Equal(4, corners.Length);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(-2f, 0f, -6f)) < 1e-4f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(2f, 0f, -4f)) < 1e-4f);
        float handle = SceneLens.Across(AtOrigin(), plane.Position, Size, SceneGizmos.HandlePixels);
        Assert.Equal(plane.Position, lines[4].From);
        Assert.True(Vector3.Distance(lines[4].To, plane.Position + new Vector3(0f, handle / 2f, 0f)) < 1e-4f, $"{lines[4].To}");

        IReadOnlyList<GizmoLine> endless = SceneGizmos.Shape(plane with { Area = Vector4.Zero }, AtOrigin(), Size);
        Assert.Equal(5, endless.Count);
        Assert.True(MathF.Abs(Vector3.Distance(endless[0].From, endless[0].To) - (handle * 3f)) < 1e-3f, $"{handle}");

        Assert.True(SceneGizmos.HasIcon(MarkerKind.ParticlePlane));
        Assert.Equal(SceneGizmos.PlaneColor with { W = 1f }, SceneGizmos.IconColor(plane));
        Vector2 at = SceneLens.ToScreen(AtOrigin(), plane.Position, Size)!.Value;
        Assert.Equal([9UL], SceneGizmos.Under([plane], AtOrigin(), Size, at, 26f));
    }

    /// <summary>A Particle Emitter five units ahead, twice its size, its shape as given.</summary>
    /// <summary>
    /// A Point Light 2D is drawn in the world's XY plane: all round, a circle at its radius and a
    /// fainter one at its inner radius; a spot, an arc as wide as its outer angle about its up, a
    /// line out to each end, and fainter lines at its inner angle.
    /// </summary>
    [Fact]
    public void APointLight2DIsDrawnFlatAboutItsUp()
    {
        var light = new SceneMarker
        {
            Kind = MarkerKind.PointLight2D,
            Position = new Vector3(1f, 2f, 0f),
            Range = 3f,
            Area = new Vector4(1f, 360f, 360f, 0f),
            Rotation = Quaternion.Identity,
        };
        IReadOnlyList<GizmoLine> round = SceneGizmos.Shape(light, AtOrigin(), Size);
        Assert.Equal(2 * SceneGizmos.CircleLines, round.Count);
        Assert.All(round, line => Assert.Equal(0f, line.From.Z));
        Assert.Equal(SceneGizmos.CircleLines, round.Count(line => MathF.Abs(Vector3.Distance(line.From, light.Position) - 3f) < 1e-4f));
        Assert.Equal(SceneGizmos.CircleLines, round.Count(line => MathF.Abs(Vector3.Distance(line.From, light.Position) - 1f) < 1e-4f && line.Color.W < SceneGizmos.LightColor.W));

        SceneMarker spot = light with { Area = new Vector4(0f, 90f, 60f, 0f) };
        IReadOnlyList<GizmoLine> cone = SceneGizmos.Shape(spot, AtOrigin(), Size);
        Assert.Equal((SceneGizmos.CircleLines / 4) + 4, cone.Count);
        GizmoLine[] edges = [.. cone.Where(line => line.From == spot.Position)];
        Assert.Equal(4, edges.Length);
        float corner = 3f / MathF.Sqrt(2f);
        AssertNear(spot.Position + new Vector3(corner, corner, 0f), edges[0].To);
        AssertNear(spot.Position + new Vector3(-corner, corner, 0f), edges[1].To);
        Assert.True(edges[2].Color.W < edges[0].Color.W, "the inner angle fainter");
    }

    /// <summary>A Camera Bounds 2D is drawn as its box about where it is, in a camera's gray, its icon too.</summary>
    [Fact]
    public void ACameraBoundsIsDrawnAsItsBox()
    {
        var room = new SceneMarker
        {
            Kind = MarkerKind.CameraBounds2D,
            Position = new Vector3(1f, 2f, 0f),
            Rotation = Quaternion.Identity,
            Area = new Vector4(-10f, -6f, 10f, 6f),
        };
        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(room, AtOrigin(), Size);
        Assert.Equal(4, lines.Count);
        Assert.All(lines, line => Assert.Equal(SceneGizmos.CameraColor, line.Color));
        Vector3[] corners = [.. lines.Select(line => line.From)];
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(-9f, -4f, 0f)) < 1e-4f);
        Assert.Contains(corners, corner => Vector3.Distance(corner, new Vector3(11f, 8f, 0f)) < 1e-4f);
        Assert.Equal(SceneGizmos.CameraColor with { W = 1f }, SceneGizmos.IconColor(room));
        Assert.True(SceneGizmos.HasIcon(MarkerKind.CameraBounds2D));
    }

    /// <summary>
    /// A Fog Volume picked is the twelve edges of its box, a unit across sized by its scale and turned
    /// as it is, in a pale blue-gray; its icon in the same.
    /// </summary>
    [Fact]
    public void APickedFogVolumeIsItsBox()
    {
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var mist = new SceneMarker
        {
            Kind = MarkerKind.FogVolume,
            Position = new Vector3(0f, 1f, -8f),
            Rotation = turn,
            Scale = new Vector3(10f, 4f, 6f),
        };
        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(mist, AtOrigin(), Size);
        Assert.Equal(12, lines.Count);
        Assert.All(lines, line => Assert.Equal(SceneGizmos.FogColor, line.Color));

        // Turned a quarter about Y, its 10 along X lies along Z, and its 6 along Z along X.
        Vector3[] ends = Ends(lines);
        Assert.Contains(ends, end => Vector3.Distance(end, new Vector3(3f, 3f, -13f)) < 1e-4f);
        Assert.Contains(ends, end => Vector3.Distance(end, new Vector3(-3f, -1f, -3f)) < 1e-4f);
        Assert.All(ends, end => Assert.True(MathF.Abs(end.X) <= 3.0001f && MathF.Abs(end.Z + 8f) <= 5.0001f, $"{end}"));
        Assert.Equal(SceneGizmos.FogColor with { W = 1f }, SceneGizmos.IconColor(mist));
        Assert.True(SceneGizmos.HasIcon(MarkerKind.FogVolume));
    }

    /// <summary>
    /// A Camera Shot picked is what it sees, a frame a unit ahead as wide as its aspect and the four
    /// lines out to it, in the camera's gray, as its icon is; a Third Person one its orbit too, level
    /// about its pivot as far as its distance, and the line from the pivot to it.
    /// </summary>
    [Fact]
    public void APickedCameraShotIsWhatItSeesAndItsOrbit()
    {
        var eyes = new SceneMarker
        {
            Kind = MarkerKind.CameraShot,
            Projection = MarkerProjection.Perspective,
            Position = new Vector3(0f, 1.6f, 5f),
            Rotation = Quaternion.Identity,
            Angle = MathF.PI / 2f,
            Aspect = 2f,
        };
        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(eyes, AtOrigin(), Size);
        Assert.Equal(8, lines.Count);
        Assert.All(lines, line => Assert.Equal(SceneGizmos.CameraColor, line.Color));
        // A quarter turn from top to bottom: a unit up and down at a unit ahead, and twice that across.
        Vector3[] ends = Ends(lines);
        Assert.Contains(ends, end => Vector3.Distance(end, new Vector3(2f, 2.6f, 4f)) < 1e-4f);
        Assert.Contains(ends, end => Vector3.Distance(end, new Vector3(-2f, 0.6f, 4f)) < 1e-4f);
        Assert.Equal(SceneGizmos.CameraColor with { W = 1f }, SceneGizmos.IconColor(eyes));
        Assert.True(SceneGizmos.HasIcon(MarkerKind.CameraShot));

        SceneMarker behind = eyes with { Position = new Vector3(0f, 1.5f, 9f), Range = 4f, Area = new Vector4(0f, 1.5f, 5f, 0f) };
        lines = SceneGizmos.Shape(behind, AtOrigin(), Size);
        Assert.Equal(8 + SceneGizmos.CircleLines + 1, lines.Count);
        Assert.Contains(lines, line => line.From == new Vector3(0f, 1.5f, 5f) && line.To == new Vector3(0f, 1.5f, 9f));
        Assert.All(
            lines.Skip(8).Take(SceneGizmos.CircleLines),
            line => Assert.True(MathF.Abs(Vector3.Distance(line.From, new Vector3(0f, 1.5f, 5f)) - 4f) < 1e-4f && line.From.Y == 1.5f, $"{line}"));
    }

    private static SceneMarker Emitter(MarkerShape shape, Vector4 area, bool flat = false) => new()
    {
        Entity = 11,
        Kind = MarkerKind.ParticleEmitter,
        Position = new Vector3(0f, 0f, -5f),
        Rotation = Quaternion.Identity,
        Scale = new Vector3(2f),
        Shape = shape,
        Area = area,
        Flat = flat,
    };

    private static Vector3[] Ends(IReadOnlyList<GizmoLine> lines) =>
        [.. lines.SelectMany(line => new[] { line.From, line.To })];

    /// <summary>
    /// A cone picked is its disc, the circle its way out has reached a unit up, and four lines
    /// between them, in a light aqua, its scale with it; turned over, it opens down. Drawn flat, it
    /// is a fan in its XY plane: its disc's width, the line a unit up, and the two sides.
    /// </summary>
    [Fact]
    public void APickedEmittersConeIsItsDiscAndWhereItsWayOutReaches()
    {
        SceneMarker cone = Emitter(MarkerShape.Cone, new Vector4(45f, 1f, 1f, 0f));
        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(cone, AtOrigin(), Size);

        Assert.Equal((2 * SceneGizmos.CircleLines) + 4, lines.Count);
        Assert.All(lines, line => Assert.Equal(SceneGizmos.EmitterColor, line.Color));
        Assert.All(lines.Take(SceneGizmos.CircleLines), line =>
            Assert.True(MathF.Abs(Vector3.Distance(line.From, cone.Position) - 2f) < 1e-4f && MathF.Abs(line.From.Y) < 1e-5f, $"{line.From}"));

        // A unit up, twice as far for its scale, and as far out again as it is up, at 45 degrees.
        Vector3 top = cone.Position + new Vector3(0f, 2f, 0f);
        Assert.All(lines.Skip(SceneGizmos.CircleLines).Take(SceneGizmos.CircleLines), line =>
            Assert.True(MathF.Abs(Vector3.Distance(line.From, top) - 4f) < 1e-4f && MathF.Abs(line.From.Y - 2f) < 1e-5f, $"{line.From}"));
        GizmoLine side = lines[2 * SceneGizmos.CircleLines];
        AssertNear(cone.Position + new Vector3(2f, 0f, 0f), side.From);
        AssertNear(cone.Position + new Vector3(4f, 2f, 0f), side.To);

        SceneMarker over = cone with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI) };
        Assert.All(SceneGizmos.Shape(over, AtOrigin(), Size).Skip(SceneGizmos.CircleLines).Take(SceneGizmos.CircleLines), line =>
            Assert.True(MathF.Abs(line.From.Y + 2f) < 1e-4f, $"{line.From}"));

        IReadOnlyList<GizmoLine> fan = SceneGizmos.Shape(cone with { Flat = true }, AtOrigin(), Size);
        Assert.Equal(4, fan.Count);
        Assert.All(Ends(fan), end => Assert.Equal(-5f, end.Z, 5));
        AssertNear(cone.Position + new Vector3(-2f, 0f, 0f), fan[0].From);
        AssertNear(cone.Position + new Vector3(4f, 2f, 0f), fan[1].To);
        AssertNear(cone.Position + new Vector3(-2f, 0f, 0f), fan[2].From);
        AssertNear(cone.Position + new Vector3(-4f, 2f, 0f), fan[2].To);
        AssertNear(cone.Position + new Vector3(2f, 0f, 0f), fan[3].From);
        AssertNear(cone.Position + new Vector3(4f, 2f, 0f), fan[3].To);

        // None wider than it sends particles.
        IReadOnlyList<GizmoLine> widest = SceneGizmos.Shape(cone with { Area = new Vector4(120f, 1f, 1f, 0f) }, AtOrigin(), Size);
        float reach = 1f + MathF.Tan(SceneGizmos.WidestCone * MathF.PI / 180f);
        float drawn = Vector3.Distance(widest[2 * SceneGizmos.CircleLines].To, top);
        Assert.True(MathF.Abs(drawn - (reach * 2f)) < 0.5f, $"{drawn}");
    }

    /// <summary>
    /// A sphere picked is three circles, one about each axis; a hemisphere the circle it stands on and
    /// two half circles over it; drawn flat, a circle and its upper half on its width, in its XY plane.
    /// </summary>
    [Fact]
    public void APickedEmittersSphereIsItsCircles()
    {
        SceneMarker sphere = Emitter(MarkerShape.Sphere, new Vector4(1.5f, 1f, 0f, 0f));
        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(sphere, AtOrigin(), Size);
        Assert.Equal(3 * SceneGizmos.CircleLines, lines.Count);
        Assert.All(Ends(lines), end => Assert.Equal(3f, Vector3.Distance(end, sphere.Position), 4));
        Assert.Equal(SceneGizmos.CircleLines, SceneGizmos.Shape(sphere with { Flat = true }, AtOrigin(), Size).Count);

        SceneMarker half = sphere with { Shape = MarkerShape.Hemisphere };
        IReadOnlyList<GizmoLine> dome = SceneGizmos.Shape(half, AtOrigin(), Size);
        Assert.Equal(2 * SceneGizmos.CircleLines, dome.Count);
        Assert.All(Ends(dome), end => Assert.True(end.Y > -1e-4f && MathF.Abs(Vector3.Distance(end, half.Position) - 3f) < 1e-4f, $"{end}"));
        Assert.Contains(Ends(dome), end => end.Y > 2.99f);

        IReadOnlyList<GizmoLine> flat = SceneGizmos.Shape(half with { Flat = true }, AtOrigin(), Size);
        Assert.Equal((SceneGizmos.CircleLines / 2) + 1, flat.Count);
        Assert.All(Ends(flat), end => Assert.True(end.Y > -1e-4f && MathF.Abs(end.Z + 5f) < 1e-5f, $"{end}"));
    }

    /// <summary>
    /// A Particle Force Field picked is the outline of its End Range in the emitters' aqua, and of its
    /// Start Range, where it has one, fainter, its scale with it: a sphere three circles each, a
    /// hemisphere the circle it stands on and two half circles over it, a cylinder its two end circles
    /// its Length apart and four lines between, a box its twelve edges as far each way as its range.
    /// </summary>
    [Fact]
    public void APickedForceFieldIsTheOutlineOfItsReach()
    {
        SceneMarker Field(MarkerShape shape, Vector4 area) =>
            Emitter(shape, area) with { Kind = MarkerKind.ParticleForceField };

        SceneMarker sphere = Field(MarkerShape.Sphere, new Vector4(0f, 1.5f, 1f, 0f));
        IReadOnlyList<GizmoLine> reach = SceneGizmos.Shape(sphere, AtOrigin(), Size);
        Assert.Equal(3 * SceneGizmos.CircleLines, reach.Count);
        Assert.All(Ends(reach), end => Assert.Equal(3f, Vector3.Distance(end, sphere.Position), 4));
        Assert.All(reach, line => Assert.Equal(SceneGizmos.EmitterColor, line.Color));

        IReadOnlyList<GizmoLine> hollow = SceneGizmos.Shape(sphere with { Area = new Vector4(0.5f, 1.5f, 1f, 0f) }, AtOrigin(), Size);
        Assert.Equal(6 * SceneGizmos.CircleLines, hollow.Count);
        Assert.All(hollow.Skip(3 * SceneGizmos.CircleLines), line =>
            Assert.True(line.Color.W < SceneGizmos.EmitterColor.W && MathF.Abs(Vector3.Distance(line.From, sphere.Position) - 1f) < 1e-4f, $"{line.From}"));

        IReadOnlyList<GizmoLine> dome = SceneGizmos.Shape(sphere with { Shape = MarkerShape.Hemisphere }, AtOrigin(), Size);
        Assert.Equal(2 * SceneGizmos.CircleLines, dome.Count);
        Assert.All(Ends(dome), end => Assert.True(end.Y > -1e-4f, $"{end}"));

        SceneMarker cylinder = Field(MarkerShape.Cylinder, new Vector4(0f, 1f, 2f, 0f));
        IReadOnlyList<GizmoLine> tube = SceneGizmos.Shape(cylinder, AtOrigin(), Size);
        Assert.Equal((2 * SceneGizmos.CircleLines) + 4, tube.Count);
        Assert.All(Ends(tube), end => Assert.True(MathF.Abs(MathF.Abs(end.Y) - 2f) < 1e-4f, $"{end}"));
        Assert.All(Ends(tube), end => Assert.Equal(2f, new Vector2(end.X, end.Z + 5f).Length(), 4));

        IReadOnlyList<GizmoLine> box = SceneGizmos.Shape(Field(MarkerShape.Box, new Vector4(0f, 1f, 1f, 0f)), AtOrigin(), Size);
        Assert.Equal(12, box.Count);
        Assert.All(Ends(box), corner => AssertNear(new Vector3(2f), Vector3.Abs(corner - sphere.Position)));
    }

    /// <summary>A box picked is its twelve edges about its middle; drawn flat, its rectangle in its XY plane.</summary>
    [Fact]
    public void APickedEmittersBoxIsItsEdges()
    {
        SceneMarker box = Emitter(MarkerShape.Box, new Vector4(1f, 2f, 3f, 0f));
        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(box, AtOrigin(), Size);
        Assert.Equal(12, lines.Count);
        Vector3[] corners = [.. Ends(lines).Distinct()];
        Assert.Equal(8, corners.Length);
        Assert.All(corners, corner => AssertNear(new Vector3(1f, 2f, 3f), Vector3.Abs(corner - box.Position)));
        Assert.All(lines, line => Assert.Equal(1, new[] { line.From.X != line.To.X, line.From.Y != line.To.Y, line.From.Z != line.To.Z }.Count(differs => differs)));

        IReadOnlyList<GizmoLine> flat = SceneGizmos.Shape(box with { Flat = true }, AtOrigin(), Size);
        Assert.Equal(4, flat.Count);
        Assert.All(Ends(flat), corner => AssertNear(new Vector3(1f, 2f, 0f), Vector3.Abs(corner - box.Position)));
    }

    /// <summary>
    /// A circle picked is its arc in its XY plane, from +X toward +Y, and a line out to each end of one
    /// that does not go all the way round; an edge its line along X, about its middle.
    /// </summary>
    [Fact]
    public void APickedEmittersCircleIsItsArcAndAnEdgeItsLine()
    {
        SceneMarker quarter = Emitter(MarkerShape.Circle, new Vector4(1f, 1f, 90f, 0f));
        IReadOnlyList<GizmoLine> lines = SceneGizmos.Shape(quarter, AtOrigin(), Size);
        Assert.Equal((SceneGizmos.CircleLines / 4) + 2, lines.Count);
        AssertNear(quarter.Position + new Vector3(2f, 0f, 0f), lines[0].From);
        AssertNear(quarter.Position + new Vector3(0f, 2f, 0f), lines[(SceneGizmos.CircleLines / 4) - 1].To);

        // A line out from its middle to where it starts, and one to where it ends.
        Assert.Equal(quarter.Position, lines[^2].From);
        AssertNear(quarter.Position + new Vector3(2f, 0f, 0f), lines[^2].To);
        Assert.Equal(quarter.Position, lines[^1].From);
        AssertNear(quarter.Position + new Vector3(0f, 2f, 0f), lines[^1].To);
        Assert.All(Ends(lines), end => Assert.True(end.X > -1e-4f && end.Y > -1e-4f && MathF.Abs(end.Z + 5f) < 1e-5f, $"{end}"));

        Assert.Equal(SceneGizmos.CircleLines, SceneGizmos.Shape(quarter with { Area = new Vector4(1f, 1f, 360f, 0f) }, AtOrigin(), Size).Count);

        SceneMarker edge = Emitter(MarkerShape.Edge, new Vector4(3f, 0f, 0f, 0f)) with
        {
            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f),
        };
        GizmoLine line = Assert.Single(SceneGizmos.Shape(edge, AtOrigin(), Size));
        AssertNear(edge.Position + new Vector3(0f, 0f, 3f), line.From);
        AssertNear(edge.Position + new Vector3(0f, 0f, -3f), line.To);
    }

    /// <summary>A Particle Emitter has an icon, its shape's color, which a point finds it by; its shape's numbers not numbers draw nothing.</summary>
    [Fact]
    public void AnEmitterHasAnIconInItsShapesColor()
    {
        SceneMarker cone = Emitter(MarkerShape.Cone, new Vector4(25f, 1f, 1f, 0f));
        Assert.True(SceneGizmos.HasIcon(MarkerKind.ParticleEmitter));
        Assert.Equal(SceneGizmos.EmitterColor with { W = 1f }, SceneGizmos.IconColor(cone));
        Vector2 at = SceneLens.ToScreen(AtOrigin(), cone.Position, Size)!.Value;
        Assert.Equal([11UL], SceneGizmos.Under([cone], AtOrigin(), Size, at, 26f));

        Assert.Empty(SceneGizmos.Shape(cone with { Area = new Vector4(float.NaN, 1f, 1f, 0f) }, AtOrigin(), Size));
    }
}
