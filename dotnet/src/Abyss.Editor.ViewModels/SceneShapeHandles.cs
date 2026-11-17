using System.Numerics;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What a dot on a light's, a camera's, an Audio Source's or a Particle Emitter's shape changes.</summary>
public enum ShapeDotKind
{
    /// <summary>How far a light reaches: a point light's from each of its six, a spot light's from the middle of its circle, a Point Light 2D's from round its circle or the middle of its arc.</summary>
    Reach,

    /// <summary>A spot light's angle, from the four round its circle; a Point Light 2D's outer angle, from either end of its arc.</summary>
    Angle,

    /// <summary>A camera's field of view, or an orthographic one's size, from the middles of its far plane's sides.</summary>
    View,

    /// <summary>An Audio Source's minimum distance, from each of the six on its inner sphere.</summary>
    MinDistance,

    /// <summary>An Audio Source's maximum distance, from each of the six on its outer sphere.</summary>
    MaxDistance,

    /// <summary>A Particle Emitter's radius: a cone's, from round its disc; a sphere's, a hemisphere's or a circle's, from round it.</summary>
    Radius,

    /// <summary>A Particle Emitter's cone's angle, from round the circle its way out has reached.</summary>
    ConeAngle,

    /// <summary>A Particle Emitter's box's width, from the middles of its sides along X.</summary>
    Width,

    /// <summary>A Particle Emitter's box's height, from the middles of its sides along Y.</summary>
    Height,

    /// <summary>A Particle Emitter's box's depth, from the middles of its sides along Z.</summary>
    Depth,

    /// <summary>A Particle Emitter's circle's arc, from where it ends.</summary>
    Arc,

    /// <summary>A Particle Emitter's edge's length, from either end.</summary>
    Length,

    /// <summary>How far a Point Light 2D reaches whole, from round its inner circle or the middle of its inner arc.</summary>
    InnerReach,
}

/// <summary>One dot on the shape of a picked light, camera, Audio Source or Particle Emitter.</summary>
/// <param name="Entity">The light, camera, Audio Source or Particle Emitter it is on.</param>
/// <param name="Kind">What it changes.</param>
/// <param name="Index">Which of its kind on the shape it is.</param>
/// <param name="At">Where it is, in the world.</param>
/// <param name="Slide">The way it is dragged along, of length one.</param>
/// <param name="Color">Its color.</param>
public readonly record struct ShapeDot(ulong Entity, ShapeDotKind Kind, int Index, Vector3 At, Vector3 Slide, Vector4 Color);

/// <summary>
/// The dots on a picked light's, camera's or Audio Source's shape that drag its reach, its angle, its
/// view or its distances, on the shape the Scene panel draws for it.
/// </summary>
/// <remarks>
/// <para>
/// A point light's reach has a dot where each of the world's six directions leaves the sphere, not
/// drawn within five degrees of the way the camera looks at it, and fainter on the far side;
/// dragged along that direction, the reach is how far the dot is from the light. A spot light has
/// one at the middle of the circle at its reach, dragged along the way it shines, and four round
/// the circle, dragged across it, which set its angle; the whole cone is kept to 179 degrees, and
/// Bevy's outer angle is half of it, so to 89.5. A camera has one at the middle of each side of
/// its far plane, dragged out from its middle, which sets how high it sees there: its field of
/// view, or an orthographic one's size. An Audio Source has a point light's six on each of its two
/// spheres, which set its minimum and its maximum distance; the minimum is kept below the maximum
/// by a hundredth of it, and the maximum from a hundredth to a million. A dot is three hundredths of
/// a handle across each way from its middle, facing the camera, in the shape's color at twice its
/// alpha; a dragged one moves as an arrow of the Move handle does.
/// </para>
/// <para>
/// <b>A Particle Emitter's shape</b> has its dots where it is drawn, in its own space, its scale with
/// it, each dragged along one of its axes: a cone one at each side of its disc, which sets its
/// radius, and one at each side of the circle above, which sets its angle, from none to 89.9
/// degrees; a sphere one where each of its axes leaves it, a hemisphere those over the circle it
/// stands on, and a circle one on each of its axes within its arc, which set the radius; a box one
/// at the middle of each side, which sets how big it is along that side's axis, from its middle as
/// it is sent from; an edge one at each end, which sets its length the same way; and a circle one
/// where its arc ends, dragged round in its plane, which sets its arc, from none to 360 degrees,
/// not round past either. Drawn flat, its shape has only the dots in its XY plane. A dot writes
/// its emitter's shape, as the Inspector does.
/// </para>
/// <para>
/// <b>A dot changes its own light or camera</b>, not every one picked; and the inner angle of a
/// spot light whose outer angle is made smaller than it comes in with it, as Bevy asks (bevy_light
/// 0.19.1, MIT OR Apache-2.0, <c>src/spot_light.rs:118-127</c>).
/// </para>
/// </remarks>
public sealed class SceneShapeHandles
{
    /// <summary>How big a dot is, in handles, from its middle to its side.</summary>
    public const float DotSize = 0.03f;

    /// <summary>Within how many degrees of the way the camera looks at a point light a dot is not drawn.</summary>
    private const float Hidden = 5f;

    /// <summary>The widest a spot light's outer angle is, from its middle to its edge: half the widest cone's 179 degrees.</summary>
    public const float WidestAngle = 179f / 2f * MathF.PI / 180f;

    /// <summary>The least a spot light reaches.</summary>
    public const float LeastReach = 0.01f;

    private Drag? _drag;

    /// <summary>The dot under the pointer, which a press takes; none while one is held.</summary>
    public ShapeDot? Hover { get; private set; }

    /// <summary>The dot held, or none.</summary>
    public ShapeDot? Held => _drag?.Dot;

    /// <summary>Whether a dot is held.</summary>
    public bool Dragging => _drag is not null;

    /// <summary>What a drag going on started from: the light's or camera's change undone, or null with none.</summary>
    public Change? Before => _drag?.Undo;

    /// <summary>The color of a light's dots: its shape's at twice its alpha.</summary>
    public static Vector4 LightDot { get; } = SceneGizmos.LightColor with { W = MathF.Min(1f, SceneGizmos.LightColor.W * 2f) };

    /// <summary>The color of a camera's dots: its shape's at twice its alpha.</summary>
    public static Vector4 CameraDot { get; } = SceneGizmos.CameraColor with { W = MathF.Min(1f, SceneGizmos.CameraColor.W * 2f) };

    /// <summary>The color of an Audio Source's dots: its shape's at twice its alpha.</summary>
    public static Vector4 SoundDot { get; } = SceneGizmos.SoundColor with { W = MathF.Min(1f, SceneGizmos.SoundColor.W * 2f) };

    /// <summary>The color of a Particle Emitter's dots: its shape's at twice its alpha.</summary>
    public static Vector4 EmitterDot { get; } = SceneGizmos.EmitterColor with { W = MathF.Min(1f, SceneGizmos.EmitterColor.W * 2f) };

    /// <summary>Where a Particle Emitter's shape is among its choices, which its dots write.</summary>
    public const string EmitterShapePath = "shape";

    /// <summary>The least an Audio Source's maximum distance is.</summary>
    public const float LeastMaxDistance = 0.01f;

    /// <summary>The most an Audio Source's maximum distance is.</summary>
    public const float MostMaxDistance = 1_000_000f;

    /// <summary>How many times its minimum distance an Audio Source's maximum is, at the least.</summary>
    public const float DistanceGap = 1.01f;

    /// <summary>The dots on <paramref name="marker"/>'s shape, as the camera sees it; none for a directional light, a camera projecting some way of its own, or a Particle Plane.</summary>
    public static IReadOnlyList<ShapeDot> Dots(SceneMarker marker, FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);

        return marker.Kind switch
        {
            MarkerKind.PointLight => Radius(marker, camera, marker.Range, ShapeDotKind.Reach, LightDot),
            MarkerKind.SpotLight => Cone(marker),
            MarkerKind.Camera => Frustum(marker),
            MarkerKind.AudioSource =>
            [
                .. Radius(marker, camera, marker.Near, ShapeDotKind.MinDistance, SoundDot),
                .. Radius(marker, camera, marker.Far, ShapeDotKind.MaxDistance, SoundDot),
            ],
            MarkerKind.ParticleEmitter => Emitter(marker, camera),
            MarkerKind.PointLight2D => Light2D(marker),
            MarkerKind.CameraBounds2D => Bounds(marker),
            _ => [],
        };
    }

    /// <summary>
    /// Whether a dot of <paramref name="dot"/>'s kind is on the shape of one of <paramref name="kind"/>:
    /// which of an entity's rows a dot is on, where it is a light and a Particle Emitter both.
    /// </summary>
    public static bool IsOn(MarkerKind kind, ShapeDotKind dot) => kind switch
    {
        MarkerKind.PointLight => dot == ShapeDotKind.Reach,
        MarkerKind.SpotLight => dot is ShapeDotKind.Reach or ShapeDotKind.Angle,
        MarkerKind.Camera => dot == ShapeDotKind.View,
        MarkerKind.AudioSource => dot is ShapeDotKind.MinDistance or ShapeDotKind.MaxDistance,
        MarkerKind.ParticleEmitter => dot is >= ShapeDotKind.Radius and <= ShapeDotKind.Length,
        MarkerKind.PointLight2D => dot is ShapeDotKind.Reach or ShapeDotKind.InnerReach or ShapeDotKind.Angle,
        MarkerKind.CameraBounds2D => dot is ShapeDotKind.Width or ShapeDotKind.Height,
        _ => false,
    };

    /// <summary>
    /// Finds the dot under <paramref name="at"/> on the shapes of <paramref name="markers"/>, which a
    /// press takes: the nearest within five pixels of its square. None while one is held.
    /// </summary>
    public ShapeDot? Point(IReadOnlyList<SceneMarker> markers, FlyCamera camera, Vector2 size, Vector2 at)
    {
        ArgumentNullException.ThrowIfNull(markers);
        ArgumentNullException.ThrowIfNull(camera);

        Hover = null;
        if (_drag is not null)
        {
            return null;
        }

        float nearest = float.PositiveInfinity;
        foreach (SceneMarker marker in markers)
        {
            foreach (ShapeDot dot in Dots(marker, camera))
            {
                if (Square(dot, camera, size) is not { } square)
                {
                    continue;
                }

                float distance = ScreenShapes.ToShape(at, square);
                if (distance <= SceneHandles.PickDistance && distance <= nearest)
                {
                    nearest = distance;
                    Hover = dot;
                }
            }
        }

        return Hover;
    }

    /// <summary>Forgets the dot under the pointer.</summary>
    public void PointNowhere() => Hover = null;

    /// <summary>
    /// The square a dot is drawn as on the screen: three hundredths of a handle each way from its
    /// middle, facing the camera; null where it is not in front of the near plane.
    /// </summary>
    public static IReadOnlyList<Vector2>? Square(ShapeDot dot, FlyCamera camera, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(camera);

        float half = SceneLens.Across(camera, dot.At, size, SceneGizmos.HandlePixels) * DotSize;
        if (half <= 0f)
        {
            return null;
        }

        Vector3 right = Vector3.Transform(Vector3.UnitX, camera.Rotation) * half;
        Vector3 up = Vector3.Transform(Vector3.UnitY, camera.Rotation) * half;
        var corners = new List<Vector2>(4);

        foreach (Vector3 corner in new[] { dot.At + right + up, dot.At + right - up, dot.At - right - up, dot.At - right + up })
        {
            if (SceneLens.ToScreen(camera, corner, size) is not { } seen)
            {
                return null;
            }

            corners.Add(seen);
        }

        return corners;
    }

    /// <summary>
    /// Takes <paramref name="dot"/> at <paramref name="at"/>, to drag the shape of
    /// <paramref name="marker"/> by it; false where it cannot be: the world has no such field to
    /// write, or the dot is not on the marker's shape.
    /// </summary>
    /// <param name="dot">The dot pressed: <see cref="Hover"/>.</param>
    /// <param name="at">Where the pointer is.</param>
    /// <param name="marker">The light or camera it is on, as it was last drawn.</param>
    /// <param name="overlay">The world, for what its light or camera holds now.</param>
    /// <param name="camera">The Scene panel's camera.</param>
    /// <param name="size">The view's size.</param>
    public bool Begin(ShapeDot dot, Vector2 at, SceneMarker marker, ISceneOverlay overlay, FlyCamera camera, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(camera);

        if (_drag is not null || dot.Entity != marker.Entity)
        {
            return false;
        }

        var drag = Drag.Of(dot, at, marker, overlay, camera, size);
        if (drag is null)
        {
            return false;
        }

        _drag = drag;
        Hover = null;
        return true;
    }

    /// <summary>
    /// Takes the drag to <paramref name="at"/>, and gives the change that makes the light or camera
    /// as the dot has taken it, from before the drag; null when nothing is held.
    /// </summary>
    public Change? DragTo(Vector2 at, FlyCamera camera, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return _drag?.To(at, camera, size);
    }

    /// <summary>
    /// <paramref name="marker"/> as the drag going on has made it, so its shape is drawn where the dot
    /// has taken it rather than where the world was a frame ago; as it is otherwise.
    /// </summary>
    public SceneMarker Shaped(SceneMarker marker) =>
        _drag is { } drag && drag.Dot.Entity == marker.Entity && drag.Now is { } now && now.Kind == marker.Kind ? now : marker;

    /// <summary>Lets go of the dot held.</summary>
    public void End() => _drag = null;

    /// <summary>
    /// The six on a sphere about <paramref name="marker"/>, <paramref name="radius"/> across from its
    /// middle, where the world's directions leave it: a point light's reach, an Audio Source's distance.
    /// </summary>
    private static List<ShapeDot> Radius(SceneMarker marker, FlyCamera camera, float radius, ShapeDotKind kind, Vector4 dot)
    {
        Vector3[] directions = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitX, -Vector3.UnitY, -Vector3.UnitZ];
        Vector3 fromCamera = marker.Position - camera.Position;
        float distance2 = fromCamera.LengthSquared();
        float radius2 = radius * radius;
        var dots = new List<ShapeDot>(6);

        if (distance2 <= 0f || !(radius > 0f) || !float.IsFinite(radius))
        {
            return dots;
        }

        // How far round from the side toward the camera the sphere's edge is, seen from it; inside
        // the sphere, everything is its far side.
        float offset2 = radius2 * radius2 / distance2;
        float front = offset2 / radius2 < 1f
            ? MathF.Atan2(MathF.Sqrt(radius2 - offset2), MathF.Sqrt(offset2)) * 180f / MathF.PI
            : -1000f;

        for (int i = 0; i < directions.Length; i++)
        {
            float angle = Degrees(directions[i], -fromCamera);
            if (angle <= Hidden || angle >= 180f - Hidden)
            {
                continue;
            }

            Vector4 color = angle > front + Hidden ? dot with { W = MathF.Min(1f, SceneGizmos.Behind * dot.W) } : dot;
            dots.Add(new ShapeDot(marker.Entity, kind, i, marker.Position + (directions[i] * radius), directions[i], color));
        }

        return dots;
    }

    /// <summary>A Particle Emitter's, on its shape; see the class's notes.</summary>
    private static List<ShapeDot> Emitter(SceneMarker marker, FlyCamera camera)
    {
        var dots = new List<ShapeDot>();
        Vector4 area = marker.Area;
        if (!float.IsFinite(area.X) || !float.IsFinite(area.Y) || !float.IsFinite(area.Z))
        {
            return dots;
        }

        // One at local, dragged along slide, unless that is the way the camera looks at it.
        void Add(ShapeDotKind kind, int index, Vector3 local, Vector3 slide)
        {
            if (SceneGizmos.WayFromEmitter(marker, slide) is not { } way)
            {
                return;
            }

            Vector3 at = SceneGizmos.FromEmitter(marker, local);
            float angle = Degrees(way, camera.Position - at);
            if (kind == ShapeDotKind.Arc || (angle > Hidden && angle < 180f - Hidden))
            {
                dots.Add(new ShapeDot(marker.Entity, kind, index, at, way, EmitterDot));
            }
        }

        // Along an axis from the middle, and back, as far as it says.
        void Both(ShapeDotKind kind, Vector3 axis, float far)
        {
            Add(kind, 0, axis * far, axis);
            Add(kind, 1, -axis * far, -axis);
        }

        bool flat = marker.Flat;
        Vector3[] round = flat ? [Vector3.UnitX, -Vector3.UnitX] : [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ];

        switch (marker.Shape)
        {
            case MarkerShape.Cone:
                float radius = MathF.Max(area.Y, 0f);
                float top = radius + (SceneGizmos.ConeLength * MathF.Tan(Math.Clamp(area.X, 0f, SceneGizmos.WidestCone) * MathF.PI / 180f));
                for (int i = 0; i < round.Length; i++)
                {
                    Add(ShapeDotKind.Radius, i, round[i] * radius, round[i]);
                    Add(ShapeDotKind.ConeAngle, i, (Vector3.UnitY * SceneGizmos.ConeLength) + (round[i] * top), round[i]);
                }

                break;

            case MarkerShape.Sphere or MarkerShape.Hemisphere:
                Vector3[] axes = (marker.Shape, flat) switch
                {
                    (MarkerShape.Sphere, true) => [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY],
                    (MarkerShape.Sphere, false) => [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ],
                    (_, true) => [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY],
                    _ => [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ],
                };

                for (int i = 0; i < axes.Length; i++)
                {
                    Add(ShapeDotKind.Radius, i, axes[i] * area.X, axes[i]);
                }

                break;

            case MarkerShape.Box:
                Both(ShapeDotKind.Width, Vector3.UnitX, area.X / 2f);
                Both(ShapeDotKind.Height, Vector3.UnitY, area.Y / 2f);
                if (!flat)
                {
                    Both(ShapeDotKind.Depth, Vector3.UnitZ, area.Z / 2f);
                }

                break;

            case MarkerShape.Circle:
                float arc = Math.Clamp(area.Z, 0f, 360f);
                static Vector3 Out(float degrees) => new(MathF.Cos(degrees * MathF.PI / 180f), MathF.Sin(degrees * MathF.PI / 180f), 0f);

                // On each axis within the arc, but not where it ends, where its own is; one in its
                // middle where none is.
                int on = 0;
                for (int i = 0; i < 4; i++)
                {
                    float degrees = i * 90f;
                    float fromEnd = MathF.Abs((((degrees - arc) % 360f) + 540f) % 360f - 180f);
                    if (degrees <= arc && fromEnd > 1f)
                    {
                        Add(ShapeDotKind.Radius, i, Out(degrees) * area.X, Out(degrees));
                        on++;
                    }
                }

                if (on == 0)
                {
                    Add(ShapeDotKind.Radius, 4, Out(arc / 2f) * area.X, Out(arc / 2f));
                }

                Add(ShapeDotKind.Arc, 0, Out(arc) * area.X, Out(arc + 90f));
                break;

            case MarkerShape.Edge:
                Both(ShapeDotKind.Length, Vector3.UnitX, area.X / 2f);
                break;
        }

        return dots;
    }

    /// <summary>A spot light's one at the middle of its circle and four round it.</summary>
    private static List<ShapeDot> Cone(SceneMarker marker)
    {
        (Vector3 forward, Vector3 up, Vector3 right) = Axes(marker.Rotation);
        Vector3 middle = marker.Position + (forward * marker.Range);
        float disc = marker.Range * MathF.Tan(marker.Angle);

        return
        [
            new ShapeDot(marker.Entity, ShapeDotKind.Reach, 0, middle, forward, LightDot),
            new ShapeDot(marker.Entity, ShapeDotKind.Angle, 0, middle + (up * disc), up, LightDot),
            new ShapeDot(marker.Entity, ShapeDotKind.Angle, 1, middle - (up * disc), -up, LightDot),
            new ShapeDot(marker.Entity, ShapeDotKind.Angle, 2, middle + (right * disc), right, LightDot),
            new ShapeDot(marker.Entity, ShapeDotKind.Angle, 3, middle - (right * disc), -right, LightDot),
        ];
    }

    /// <summary>
    /// A Point Light 2D's, in the world's XY plane: one each way along X and Y round its circle and
    /// its inner one; a spot's at the middle of its arc and its inner arc, and one at either end of its
    /// arc. None on an inner radius of nothing, which the light's own handle would hide.
    /// </summary>
    private static List<ShapeDot> Light2D(SceneMarker marker)
    {
        var dots = new List<ShapeDot>();
        Vector4 area = marker.Area;
        if (!(marker.Range > 0f) || !float.IsFinite(marker.Range) || !float.IsFinite(area.X) || !float.IsFinite(area.Y))
        {
            return dots;
        }

        Vector2 up = SceneGizmos.Up2D(marker);
        float outer = Math.Clamp(area.Y, 0f, 360f);
        float inner = Math.Clamp(area.X, 0f, marker.Range);
        Vector3[] ways = outer >= 360f
            ? [Vector3.UnitX, Vector3.UnitY, -Vector3.UnitX, -Vector3.UnitY]
            : [new Vector3(up, 0f)];

        for (int i = 0; i < ways.Length; i++)
        {
            dots.Add(new ShapeDot(marker.Entity, ShapeDotKind.Reach, i, marker.Position + (ways[i] * marker.Range), ways[i], LightDot));
            if (inner > 0f)
            {
                dots.Add(new ShapeDot(marker.Entity, ShapeDotKind.InnerReach, i, marker.Position + (ways[i] * inner), ways[i], LightDot));
            }
        }

        if (outer < 360f)
        {
            float facing = MathF.Atan2(up.Y, up.X);
            for (int side = 0; side < 2; side++)
            {
                float turn = side == 0 ? 1f : -1f;
                float angle = facing + (turn * outer / 2f * MathF.PI / 180f);
                var end = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f);
                Vector3 opening = new Vector3(-MathF.Sin(angle), MathF.Cos(angle), 0f) * turn;
                dots.Add(new ShapeDot(marker.Entity, ShapeDotKind.Angle, side, marker.Position + (end * marker.Range), opening, LightDot));
            }
        }

        return dots;
    }

    /// <summary>
    /// A Camera Bounds 2D's four, at the middles of its box's sides: right and left drag how wide it
    /// is, top and bottom how high, about where it is.
    /// </summary>
    private static List<ShapeDot> Bounds(SceneMarker marker)
    {
        Vector4 area = marker.Area;
        if (!float.IsFinite(area.X) || !float.IsFinite(area.Y) || !float.IsFinite(area.Z) || !float.IsFinite(area.W))
        {
            return [];
        }

        return
        [
            new ShapeDot(marker.Entity, ShapeDotKind.Width, 0, marker.Position + new Vector3(area.Z, 0f, 0f), Vector3.UnitX, CameraDot),
            new ShapeDot(marker.Entity, ShapeDotKind.Width, 1, marker.Position + new Vector3(area.X, 0f, 0f), -Vector3.UnitX, CameraDot),
            new ShapeDot(marker.Entity, ShapeDotKind.Height, 0, marker.Position + new Vector3(0f, area.W, 0f), Vector3.UnitY, CameraDot),
            new ShapeDot(marker.Entity, ShapeDotKind.Height, 1, marker.Position + new Vector3(0f, area.Y, 0f), -Vector3.UnitY, CameraDot),
        ];
    }

    /// <summary>
    /// A camera's four, at the middles of its far plane's sides: top, bottom, right, left. None for a
    /// Pixel Perfect Camera, whose Reference Resolution says what it sees.
    /// </summary>
    private static List<ShapeDot> Frustum(SceneMarker marker)
    {
        if (Far(marker) is not { } far)
        {
            return [];
        }

        (Vector3 forward, Vector3 up, Vector3 right) = Axes(marker.Rotation);

        return
        [
            new ShapeDot(marker.Entity, ShapeDotKind.View, 0, far.Middle + (up * far.Half), up, CameraDot),
            new ShapeDot(marker.Entity, ShapeDotKind.View, 1, far.Middle - (up * far.Half), -up, CameraDot),
            new ShapeDot(marker.Entity, ShapeDotKind.View, 2, far.Middle + (right * far.Half * far.Aspect), right, CameraDot),
            new ShapeDot(marker.Entity, ShapeDotKind.View, 3, far.Middle - (right * far.Half * far.Aspect), -right, CameraDot),
        ];
    }

    /// <summary>The middle of a camera's far plane, half how high it is there, and how wide it is for how high; null for one that projects some way of its own.</summary>
    private static (Vector3 Middle, float Half, float Aspect)? Far(SceneMarker marker)
    {
        (Vector3 forward, Vector3 up, Vector3 right) = Axes(marker.Rotation);
        Vector3 ahead = marker.Position + (forward * marker.Far);

        switch (marker.Projection)
        {
            case MarkerProjection.Perspective:
                return (ahead, marker.Far * MathF.Tan(marker.Angle / 2f), marker.Aspect);

            case MarkerProjection.Orthographic:
                Vector4 area = marker.Area;
                float half = (area.W - area.Y) / 2f;
                if (!(half > 0f))
                {
                    return null;
                }

                Vector3 middle = ahead + (right * ((area.X + area.Z) / 2f)) + (up * ((area.Y + area.W) / 2f));
                return (middle, half, (area.Z - area.X) / (area.W - area.Y));

            default:
                return null;
        }
    }

    /// <summary>The way a light shines or a camera looks, its up and its right: Bevy's -Z, +Y and +X turned.</summary>
    private static (Vector3 Forward, Vector3 Up, Vector3 Right) Axes(Quaternion rotation) =>
        (Vector3.Transform(-Vector3.UnitZ, rotation), Vector3.Transform(Vector3.UnitY, rotation), Vector3.Transform(Vector3.UnitX, rotation));

    /// <summary>The angle between two directions, in degrees, from 0 to 180; 0 when either has no length.</summary>
    private static float Degrees(Vector3 a, Vector3 b)
    {
        float lengths = a.Length() * b.Length();
        return lengths <= 0f ? 0f : MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / lengths, -1f, 1f)) * 180f / MathF.PI;
    }

    /// <summary>A drag of one dot, from where it was taken.</summary>
    private sealed class Drag
    {
        /// <summary>What a menu reads for the change a dot makes.</summary>
        private string Named(SceneMarker marker) => (marker.Kind, Dot.Kind) switch
        {
            (MarkerKind.PointLight, _) => "PointLight.range",
            (MarkerKind.SpotLight, ShapeDotKind.Reach) => "SpotLight.range",
            (MarkerKind.SpotLight, _) => "SpotLight.outer_angle",
            (MarkerKind.AudioSource, ShapeDotKind.MinDistance) => "AudioSource.min_distance",
            (MarkerKind.AudioSource, _) => "AudioSource.max_distance",
            (MarkerKind.ParticleEmitter, _) => $"ParticleEmitter.{EmitterShapePath}",
            (MarkerKind.PointLight2D, ShapeDotKind.Reach) => "PointLight2D.radius",
            (MarkerKind.PointLight2D, ShapeDotKind.InnerReach) => "PointLight2D.inner_radius",
            (MarkerKind.PointLight2D, _) => "PointLight2D.outer_angle",
            (MarkerKind.CameraBounds2D, ShapeDotKind.Width) => "CameraBounds2D.size.x",
            (MarkerKind.CameraBounds2D, _) => "CameraBounds2D.size.y",
            _ => marker.Projection == MarkerProjection.Perspective ? "Projection.fov" : "Projection.scaling_mode",
        };

        private readonly SceneMarker _start;
        private readonly Vector3 _origin;
        private readonly Vector3 _offset;
        private readonly float _offsetHandle;
        private readonly FieldEdit[] _fields;
        private readonly (ComponentId Component, string Value)? _choice;
        private Vector3 _last;
        private Vector2 _lastMouse;

        private Drag(ShapeDot dot, SceneMarker start, Vector3 offset, float offsetHandle, Vector2 at, FieldEdit[] fields, (ComponentId Component, string Value)? choice)
        {
            Dot = dot;
            _start = start;
            _origin = dot.At;
            _offset = offset;
            _offsetHandle = offsetHandle;
            _last = dot.At;
            _lastMouse = at;
            _fields = fields;
            _choice = choice;
            Undo = choice is { } held
                ? new ChoiceChange(start.Entity, held.Component, PathOf(start), held.Value, held.Value, Named(start))
                : fields.Length == 1 ? new FieldChange(fields[0], fields[0], Named(start)) : new FieldsChange(fields, fields, Named(start));
        }

        public ShapeDot Dot { get; }

        /// <summary>Where among its component's choices the one a dot writes is: a Particle Emitter's shape, or a camera's projection whole.</summary>
        private static string PathOf(SceneMarker marker) => marker.Kind == MarkerKind.ParticleEmitter ? EmitterShapePath : string.Empty;

        /// <summary>The light or camera as the drag has made it.</summary>
        public SceneMarker? Now { get; private set; }

        /// <summary>The change from before the drag to before the drag: what Escape writes.</summary>
        public Change? Undo { get; }

        /// <summary>A drag of <paramref name="dot"/>, with what its light or camera holds now; null where the world has no field to write.</summary>
        public static Drag? Of(ShapeDot dot, Vector2 at, SceneMarker marker, ISceneOverlay overlay, FlyCamera camera, Vector2 size)
        {
            FieldEdit[] fields;
            (ComponentId Component, string Value)? choice = null;

            switch (marker.Kind, dot.Kind)
            {
                case (MarkerKind.PointLight, ShapeDotKind.Reach):
                    fields = [.. Fields(overlay, marker.Entity, "PointLight", "range")];
                    break;
                case (MarkerKind.SpotLight, ShapeDotKind.Reach):
                    fields = [.. Fields(overlay, marker.Entity, "SpotLight", "range")];
                    break;
                case (MarkerKind.SpotLight, ShapeDotKind.Angle):
                    fields = [.. Fields(overlay, marker.Entity, "SpotLight", "outer_angle", "inner_angle")];
                    break;
                case (MarkerKind.AudioSource, ShapeDotKind.MinDistance):
                    fields = [.. Fields(overlay, marker.Entity, "AudioSource", "min_distance")];
                    break;
                case (MarkerKind.AudioSource, ShapeDotKind.MaxDistance):
                    fields = [.. Fields(overlay, marker.Entity, "AudioSource", "max_distance")];
                    break;
                case (MarkerKind.PointLight2D, ShapeDotKind.Reach):
                    fields = [.. Fields(overlay, marker.Entity, "PointLight2D", "radius")];
                    break;
                case (MarkerKind.PointLight2D, ShapeDotKind.InnerReach):
                    fields = [.. Fields(overlay, marker.Entity, "PointLight2D", "inner_radius")];
                    break;
                case (MarkerKind.PointLight2D, ShapeDotKind.Angle):
                    fields = [.. Fields(overlay, marker.Entity, "PointLight2D", "outer_angle", "inner_angle")];
                    break;
                case (MarkerKind.CameraBounds2D, ShapeDotKind.Width):
                    fields = [.. Fields(overlay, marker.Entity, "CameraBounds2D", "size.x")];
                    break;
                case (MarkerKind.CameraBounds2D, ShapeDotKind.Height):
                    fields = [.. Fields(overlay, marker.Entity, "CameraBounds2D", "size.y")];
                    break;
                case (MarkerKind.Camera, ShapeDotKind.View):
                    fields = [];
                    choice = overlay.Choice(marker.Entity, "Projection");
                    if (choice is null)
                    {
                        return null;
                    }

                    break;
                case (MarkerKind.ParticleEmitter, _):
                    fields = [];
                    choice = overlay.Choice(marker.Entity, "ParticleEmitter", EmitterShapePath);

                    // Only the shape it was drawn as: one set to another since has other numbers.
                    if (choice is null || Variant(choice.Value.Value) != marker.Shape.ToString())
                    {
                        return null;
                    }

                    break;
                default:
                    return null;
            }

            if (choice is null && fields.Length == 0)
            {
                return null;
            }

            // Where on the line the pointer took it, kept as the dot is dragged, as an arrow keeps it.
            Vector3 offset = Vector3.Zero;
            float offsetHandle = 0f;
            if (SceneHandles.OnLine(at, dot.At, dot.Slide, camera, size) is { } point)
            {
                offset = dot.At - point;
                offsetHandle = SceneLens.Across(camera, point, size, SceneGizmos.HandlePixels);
            }

            return new Drag(dot, marker, offset, offsetHandle, at, fields, choice);
        }

        /// <summary>The fields named, each as it is now; none where any is missing.</summary>
        private static IEnumerable<FieldEdit> Fields(ISceneOverlay overlay, ulong entity, string component, params string[] names)
        {
            var found = new List<FieldEdit>(names.Length);
            foreach (string name in names)
            {
                if (overlay.Field(entity, component, name) is not { } field)
                {
                    return [];
                }

                found.Add(field);
            }

            return found;
        }

        /// <summary>Takes the dot to where the pointer is along its line, and the change that makes its light or camera so.</summary>
        public Change? To(Vector2 at, FlyCamera camera, Vector2 size)
        {
            if (Dot.Kind == ShapeDotKind.Arc)
            {
                if (OnEmitterPlane(at, camera, size) is { } round)
                {
                    _last = round;
                    _lastMouse = at;
                }
            }
            else if (SceneHandles.OnLine(at, _origin, Dot.Slide, camera, size) is { } point)
            {
                float scaled = _offsetHandle > 0f ? SceneLens.Across(camera, point, size, SceneGizmos.HandlePixels) / _offsetHandle : 1f;
                _last = point + (_offset * scaled);
                _lastMouse = at;
            }
            else
            {
                _last += Dot.Slide * SceneHandles.LineTranslation(_lastMouse, at, _last, Dot.Slide, camera, size);
                _lastMouse = at;
            }

            Now = Reshaped(_last);
            return Now is { } now ? Changed(now) : null;
        }

        /// <summary>Where the pointer's ray meets the plane of a Particle Emitter's circle, its own XY plane, in front of the camera; null where it does not.</summary>
        private Vector3? OnEmitterPlane(Vector2 at, FlyCamera camera, Vector2 size)
        {
            if (SceneGizmos.WayFromEmitter(_start, Vector3.UnitX) is not { } right || SceneGizmos.WayFromEmitter(_start, Vector3.UnitY) is not { } up)
            {
                return null;
            }

            (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, size);
            Vector3 normal = Vector3.Cross(right, up);
            float across = Vector3.Dot(direction, normal);
            if (MathF.Abs(across) < 1e-6f)
            {
                return null;
            }

            float along = Vector3.Dot(_start.Position - origin, normal) / across;
            return float.IsFinite(along) && along > 0f ? origin + (direction * along) : null;
        }

        /// <summary>The light or camera with the dot at <paramref name="at"/>; null where it cannot be.</summary>
        private SceneMarker? Reshaped(Vector3 at)
        {
            (Vector3 forward, _, _) = Axes(_start.Rotation);

            switch (_start.Kind, Dot.Kind)
            {
                case (MarkerKind.ParticleEmitter, _):
                    return Emitted(at);

                case (MarkerKind.PointLight, _):
                    return _start with { Range = Vector3.Distance(at, _start.Position) };

                case (MarkerKind.SpotLight, ShapeDotKind.Reach):
                    return _start with { Range = MathF.Max(Vector3.Dot(at - _start.Position, forward), LeastReach) };

                case (MarkerKind.SpotLight, _):
                    Vector3 middle = _start.Position + (forward * _start.Range);
                    float disc = Vector3.Dot(at - middle, Dot.Slide);
                    return _start with { Angle = Math.Clamp(MathF.Atan(disc / _start.Range), 0f, WidestAngle) };

                case (MarkerKind.PointLight2D, ShapeDotKind.Reach):
                    return _start with { Range = MathF.Max(Flat(at - _start.Position).Length(), LeastReach) };

                case (MarkerKind.PointLight2D, ShapeDotKind.InnerReach):
                    return _start with { Area = _start.Area with { X = Math.Clamp(Flat(at - _start.Position).Length(), 0f, _start.Range) } };

                case (MarkerKind.PointLight2D, _):
                    // Twice how far round from its up the dot is: the arc stays even about it.
                    Vector2 away = Flat(at - _start.Position);
                    float round = away.LengthSquared() > 1e-12f
                        ? MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(away), SceneGizmos.Up2D(_start)), -1f, 1f)) * 180f / MathF.PI
                        : _start.Area.Y / 2f;
                    return _start with { Area = _start.Area with { Y = Math.Clamp(round * 2f, 0f, 360f) } };

                case (MarkerKind.CameraBounds2D, _):
                    // As far each way from where it is as the dot is dragged from it.
                    float side = MathF.Max(MathF.Abs(Vector3.Dot(at - _start.Position, Dot.Slide)), LeastReach / 2f);
                    return Dot.Kind == ShapeDotKind.Width
                        ? _start with { Area = _start.Area with { X = -side, Z = side } }
                        : _start with { Area = _start.Area with { Y = -side, W = side } };

                case (MarkerKind.AudioSource, ShapeDotKind.MinDistance):
                    return _start with { Near = Math.Clamp(Vector3.Distance(at, _start.Position), 0f, _start.Far / DistanceGap) };

                case (MarkerKind.AudioSource, _):
                    float outer = MathF.Max(MathF.Max(Vector3.Distance(at, _start.Position), LeastMaxDistance), _start.Near * DistanceGap);
                    return _start with { Far = MathF.Min(outer, MostMaxDistance) };

                default:
                    if (Far(_start) is not { } far)
                    {
                        return null;
                    }

                    float half = Vector3.Distance(at, far.Middle) / (Dot.Index >= 2 ? far.Aspect : 1f);
                    if (_start.Projection == MarkerProjection.Perspective)
                    {
                        double degrees = Math.Clamp(2.0 * Math.Atan(half / _start.Far) * 180.0 / Math.PI, ProjectionRow.FieldOfViewRange.Min, ProjectionRow.FieldOfViewRange.Max);
                        return _start with { Angle = (float)(degrees * Math.PI / 180.0) };
                    }

                    float grown = half / far.Half;
                    return _start with { Area = _start.Area * grown };
            }
        }

        /// <summary>A Particle Emitter with the dot at <paramref name="at"/>, its shape's numbers as the class's notes say.</summary>
        private SceneMarker Emitted(Vector3 at)
        {
            Vector3 local = SceneGizmos.InEmitter(_start, at);
            Vector3 turned = SceneGizmos.InEmitter(_start, _start.Position + Dot.Slide);
            Vector3 axis = turned.LengthSquared() > 1e-12f ? Vector3.Normalize(turned) : Vector3.UnitX;
            float along = MathF.Max(Vector3.Dot(local, axis), 0f);
            Vector4 area = _start.Area;

            switch (_start.Shape, Dot.Kind)
            {
                case (MarkerShape.Cone, ShapeDotKind.Radius):
                    return _start with { Area = area with { Y = along } };

                case (MarkerShape.Cone, _):
                    float opened = MathF.Atan(MathF.Max(along - MathF.Max(area.Y, 0f), 0f) / SceneGizmos.ConeLength) * 180f / MathF.PI;
                    return _start with { Area = area with { X = Math.Clamp(opened, 0f, SceneGizmos.WidestCone) } };

                case (MarkerShape.Box, ShapeDotKind.Height):
                    return _start with { Area = area with { Y = along * 2f } };

                case (MarkerShape.Box, ShapeDotKind.Depth):
                    return _start with { Area = area with { Z = along * 2f } };

                case (MarkerShape.Box or MarkerShape.Edge, _):
                    return _start with { Area = area with { X = along * 2f } };

                case (MarkerShape.Circle, ShapeDotKind.Arc):
                    // Round from +X toward +Y, kept from going round past either end.
                    float was = Now?.Area.Z ?? area.Z;
                    float degrees = MathF.Atan2(local.Y, local.X) * 180f / MathF.PI;
                    degrees = degrees < 0f ? degrees + 360f : degrees;
                    degrees = degrees - was > 180f ? degrees - 360f : was - degrees > 180f ? degrees + 360f : degrees;
                    return _start with { Area = area with { Z = Math.Clamp(degrees, 0f, 360f) } };

                default:
                    return _start with { Area = area with { X = along } };
            }
        }

        /// <summary>A way in the world laid flat on its XY plane, where a Point Light 2D shines.</summary>
        private static Vector2 Flat(Vector3 way) => new(way.X, way.Y);

        /// <summary>The variant a choice's value names: its one key.</summary>
        private static string? Variant(string value) =>
            JsonNode.Parse(value) is JsonObject { Count: 1 } root ? root.First().Key : null;

        /// <summary>A Particle Emitter's shape, as it was before the drag, with what the dot sets of it from <paramref name="now"/>; null where its variant has no such number.</summary>
        private string? EmitterShape(string value, SceneMarker now)
        {
            if (JsonNode.Parse(value) is not JsonObject { Count: 1 } root || root.First().Value is not JsonObject content)
            {
                return null;
            }

            (string Field, float Value) set = (_start.Shape, Dot.Kind) switch
            {
                (MarkerShape.Cone, ShapeDotKind.Radius) => ("radius", now.Area.Y),
                (MarkerShape.Cone, _) => ("angle", now.Area.X),
                (MarkerShape.Box, ShapeDotKind.Width) => ("width", now.Area.X),
                (MarkerShape.Box, ShapeDotKind.Height) => ("height", now.Area.Y),
                (MarkerShape.Box, _) => ("depth", now.Area.Z),
                (MarkerShape.Circle, ShapeDotKind.Arc) => ("arc", now.Area.Z),
                (MarkerShape.Edge, _) => ("length", now.Area.X),
                _ => ("radius", now.Area.X),
            };

            if (!content.ContainsKey(set.Field))
            {
                return null;
            }

            content[set.Field] = JsonValue.Create(set.Value);
            return root.ToJsonString();
        }

        /// <summary>The change from what the light or camera held before the drag to <paramref name="now"/>.</summary>
        private Change? Changed(SceneMarker now)
        {
            switch (_start.Kind, Dot.Kind)
            {
                case (MarkerKind.ParticleEmitter, _):
                    return _choice is { } held && EmitterShape(held.Value, now) is { } shaped
                        ? new ChoiceChange(_start.Entity, held.Component, EmitterShapePath, held.Value, shaped, Named(now))
                        : null;

                case (MarkerKind.PointLight, _):
                    return new FieldChange(_fields[0], _fields[0] with { Value = now.Range }, Named(now));

                case (MarkerKind.SpotLight, ShapeDotKind.Reach):
                    return new FieldChange(_fields[0], _fields[0] with { Value = now.Range }, Named(now));

                case (MarkerKind.SpotLight, _):
                    // The inner angle no wider than the outer, as Bevy asks.
                    FieldEdit inner = _fields[1] with { Value = Math.Min(_fields[1].Value.Number, now.Angle) };
                    return new FieldsChange(_fields, [_fields[0] with { Value = now.Angle }, inner], Named(now));

                case (MarkerKind.PointLight2D, ShapeDotKind.Reach):
                    return new FieldChange(_fields[0], _fields[0] with { Value = now.Range }, Named(now));

                case (MarkerKind.PointLight2D, ShapeDotKind.InnerReach):
                    return new FieldChange(_fields[0], _fields[0] with { Value = now.Area.X }, Named(now));

                case (MarkerKind.PointLight2D, _):
                    // The inner angle no wider than the outer.
                    FieldEdit within = _fields[1] with { Value = Math.Min(_fields[1].Value.Number, now.Area.Y) };
                    return new FieldsChange(_fields, [_fields[0] with { Value = now.Area.Y }, within], Named(now));

                case (MarkerKind.CameraBounds2D, _):
                    // Its size before its entity's scale, which the box is drawn with.
                    bool across = Dot.Kind == ShapeDotKind.Width;
                    float scale = MathF.Abs(across ? _start.Scale.X : _start.Scale.Y);
                    float drawn = across ? now.Area.Z - now.Area.X : now.Area.W - now.Area.Y;
                    return scale > 0f ? new FieldChange(_fields[0], _fields[0] with { Value = drawn / scale }, Named(now)) : null;

                case (MarkerKind.AudioSource, ShapeDotKind.MinDistance):
                    return new FieldChange(_fields[0], _fields[0] with { Value = now.Near }, Named(now));

                case (MarkerKind.AudioSource, _):
                    return new FieldChange(_fields[0], _fields[0] with { Value = now.Far }, Named(now));

                default:
                    if (_choice is not { } choice)
                    {
                        return null;
                    }

                    string? after = now.Projection == MarkerProjection.Perspective
                        ? ProjectionRow.WithFieldOfView(choice.Value, now.Angle * 180.0 / Math.PI)
                        : ProjectionRow.WithSize(choice.Value, (now.Area.W - now.Area.Y) / 2.0);

                    return after is null
                        ? null
                        : new ChoiceChange(_start.Entity, choice.Component, string.Empty, choice.Value, after, Named(now));
            }
        }
    }
}
