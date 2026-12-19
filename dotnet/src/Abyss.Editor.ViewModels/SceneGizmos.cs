using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One line the Scene panel draws over the scene, in the world, and its color.</summary>
/// <param name="From">Where it starts, in world space.</param>
/// <param name="To">Where it ends.</param>
/// <param name="Color">Its color: red, green, blue and alpha, each from zero to one.</param>
public readonly record struct GizmoLine(Vector3 From, Vector3 To, Vector4 Color);

/// <summary>
/// What the Scene panel draws over the scene for lights, cameras and sound sources: an icon where
/// each is, and the shape of the selected ones (a light's range, a camera's view, a sound's
/// distances).
/// </summary>
/// <remarks>
/// <para>
/// A selected directional light is a disc a fifth of a handle across with eight rays a handle long
/// along its direction, a handle being eighty pixels wherever it is. A point light is its range as
/// a sphere: its outline as the camera sees it and a circle about each axis, the far side of each at
/// a fifth of the strength. A spot light is four lines out to its range and the circle there. All
/// three are light yellow. A camera is its view from near plane to far plane in light gray; a Camera
/// Shot the view a unit ahead of it in the same gray, and a Third Person one its orbit about its pivot
/// too. An Audio Source is two spheres, drawn like a point light's, at its minimum and maximum
/// distance in light blue. A Particle Emitter is its emission shape in light aqua. The handles that
/// drag these shapes belong to the transform handles, not here.
/// </para>
/// <para>
/// A light's icon is the light's own color at full brightness, so lights can be told apart and a dim
/// one is not lost. A camera's, an Audio Source's, a Particle Plane's and a Particle Emitter's icons
/// are their shapes' colors.
/// </para>
/// </remarks>
public static class SceneGizmos
{
    /// <summary>The color of a light's shape: a light yellow.</summary>
    public static readonly Vector4 LightColor = new(254f / 255f, 253f / 255f, 136f / 255f, 128f / 255f);

    /// <summary>The color of a camera's shape: a light gray.</summary>
    public static readonly Vector4 CameraColor = new(233f / 255f, 233f / 255f, 233f / 255f, 128f / 255f);

    /// <summary>The color of an Audio Source's distances: a light blue.</summary>
    public static readonly Vector4 SoundColor = new(0.5f, 0.7f, 1f, 0.5f);

    /// <summary>The color of a UI Panel's rectangle: the lime a UI document's icon is.</summary>
    public static readonly Vector4 PanelColor = new(200f / 255f, 222f / 255f, 100f / 255f, 160f / 255f);

    /// <summary>The color of a Particle Plane: a light violet.</summary>
    public static readonly Vector4 PlaneColor = new(0.8f, 0.65f, 1f, 0.6f);

    /// <summary>The color of a Particle Emitter's shape: a light aqua.</summary>
    public static readonly Vector4 EmitterColor = new(0.55f, 0.95f, 0.9f, 0.6f);

    /// <summary>The color of a Fog Volume's box: a pale blue-gray.</summary>
    public static readonly Vector4 FogColor = new(0.78f, 0.84f, 0.95f, 0.6f);

    /// <summary>The color of a Spline's icon: the light blue the engine draws its curve in.</summary>
    public static readonly Vector4 SplineColor = new(0.39f, 0.71f, 1f, 0.6f);

    /// <summary>How far ahead of a Camera Shot, in world units, the frame of what it sees is drawn.</summary>
    public const float ShotDepth = 1f;

    /// <summary>How far up, in its own units, a Particle Emitter's cone is drawn to.</summary>
    public const float ConeLength = 1f;

    /// <summary>The widest a Particle Emitter's cone opens, from straight up, in degrees: as wide as it sends particles.</summary>
    public const float WidestCone = 89.9f;

    /// <summary>
    /// Whether one of <paramref name="kind"/> is marked by an icon, which is clicked to pick it: all
    /// but a UI Panel, whose picture is where it is, and is clicked.
    /// </summary>
    public static bool HasIcon(MarkerKind kind) => kind != MarkerKind.UiPanel;

    /// <summary>The color of the outline of what is picked: an orange.</summary>
    public static readonly Vector4 PickedOutline = new(1f, 102f / 255f, 0f, 1f);

    /// <summary>The color of the outline of what is under what is picked: a gray blue.</summary>
    public static readonly Vector4 ChildOutline = new(94f / 255f, 119f / 255f, 155f / 255f, 1f);

    /// <summary>How strong the part of a shape on the far side of it is: a fifth.</summary>
    public const float Behind = 0.2f;

    /// <summary>How many pixels across a handle is, wherever it is.</summary>
    public const float HandlePixels = 80f;

    /// <summary>How many straight lines a circle is drawn with.</summary>
    public const int CircleLines = 64;

    /// <summary>
    /// The color <paramref name="marker"/>'s icon is drawn in: a light's own, made as bright as it
    /// can be without changing what color it is, and white for one that is black; a camera's and a
    /// Camera Shot's the light gray of a camera's shape, an Audio Source's the light blue of its, a
    /// Fog Volume's the blue-gray of its box, and a Particle Emitter's, a Trail's, a Line's and a
    /// Particle Force Field's the aqua of an emitter's shape.
    /// </summary>
    public static Vector4 IconColor(SceneMarker marker)
    {
        if (marker.Kind is MarkerKind.Camera or MarkerKind.CameraBounds2D or MarkerKind.CameraShot)
        {
            return CameraColor with { W = 1f };
        }

        if (marker.Kind == MarkerKind.AudioSource)
        {
            return SoundColor with { W = 1f };
        }

        if (marker.Kind == MarkerKind.ParticlePlane)
        {
            return PlaneColor with { W = 1f };
        }

        if (marker.Kind is MarkerKind.ParticleEmitter or MarkerKind.Trail or MarkerKind.Line or MarkerKind.ParticleForceField)
        {
            return EmitterColor with { W = 1f };
        }

        if (marker.Kind == MarkerKind.FogVolume)
        {
            return FogColor with { W = 1f };
        }

        if (marker.Kind == MarkerKind.Spline)
        {
            return SplineColor with { W = 1f };
        }

        var color = new Vector3(marker.Color.X, marker.Color.Y, marker.Color.Z);
        float brightest = MathF.Max(color.X, MathF.Max(color.Y, color.Z));
        Vector3 bright = brightest > 0f ? color / brightest : Vector3.One;

        return new Vector4(bright, 1f);
    }

    /// <summary>
    /// The lines of <paramref name="marker"/>'s shape, seen by <paramref name="camera"/> into a view
    /// <paramref name="size"/> big: what the Scene panel draws for a light, a camera or an Audio Source
    /// that is picked.
    /// None for a camera projecting some way of its own.
    /// </summary>
    public static IReadOnlyList<GizmoLine> Shape(SceneMarker marker, FlyCamera camera, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(camera);

        var lines = new List<GizmoLine>();
        switch (marker.Kind)
        {
            case MarkerKind.DirectionalLight:
                Sun(marker, camera, size, lines);
                break;
            case MarkerKind.PointLight:
                Sphere(marker.Position, marker.Range, LightColor, camera, lines);
                break;
            case MarkerKind.SpotLight:
                Cone(marker, lines);
                break;
            case MarkerKind.Camera:
                View(marker, lines);
                break;
            case MarkerKind.AudioSource:
                Sphere(marker.Position, marker.Near, SoundColor, camera, lines);
                Sphere(marker.Position, marker.Far, SoundColor, camera, lines);
                break;
            case MarkerKind.UiPanel:
                Panel(marker, lines);
                break;
            case MarkerKind.ParticlePlane:
                ParticlePlane(marker, camera, size, lines);
                break;
            case MarkerKind.ParticleEmitter:
                Emitter(marker, lines);
                break;
            case MarkerKind.ParticleForceField:
                ForceField(marker, lines);
                break;
            case MarkerKind.PointLight2D:
                Light2D(marker, lines);
                break;
            case MarkerKind.CameraBounds2D:
                Bounds(marker, lines);
                break;
            case MarkerKind.FogVolume:
                FogBox(marker, lines);
                break;
            case MarkerKind.CameraShot:
                Shot(marker, lines);
                break;
        }

        return lines;
    }

    /// <summary>A point in a Particle Emitter's own space, its scale with it, in the world.</summary>
    internal static Vector3 FromEmitter(SceneMarker marker, Vector3 local) =>
        marker.Position + Vector3.Transform(local * marker.Scale, marker.Rotation);

    /// <summary>A point of the world in a Particle Emitter's own space: nought along an axis it has no size along.</summary>
    internal static Vector3 InEmitter(SceneMarker marker, Vector3 world)
    {
        Vector3 turned = Vector3.Transform(world - marker.Position, Quaternion.Inverse(marker.Rotation));
        static float Unscaled(float along, float scale) => scale != 0f ? along / scale : 0f;
        return new Vector3(Unscaled(turned.X, marker.Scale.X), Unscaled(turned.Y, marker.Scale.Y), Unscaled(turned.Z, marker.Scale.Z));
    }

    /// <summary>A way in a Particle Emitter's own space, in the world, of length one; none where its scale flattens it.</summary>
    internal static Vector3? WayFromEmitter(SceneMarker marker, Vector3 local)
    {
        Vector3 way = Vector3.Transform(local * marker.Scale, marker.Rotation);
        return way.LengthSquared() > 1e-12f ? Vector3.Normalize(way) : null;
    }

    /// <summary>
    /// A Particle Emitter: the shape its particles come from, in its own space, its scale with it. A
    /// cone is its disc, the circle its way out has reached <see cref="ConeLength"/> up and four lines
    /// between them; a sphere three circles, one about each axis; a hemisphere the circle it stands
    /// on and two half circles over it; a box its twelve edges; a circle its arc, and a line out to
    /// each end of one that does not go all the way round; an edge its line. Drawn flat, each is as
    /// its particles are placed, in its XY plane: a cone a fan, a sphere a circle, a hemisphere its
    /// upper half and a box a rectangle.
    /// </summary>
    private static void Emitter(SceneMarker marker, List<GizmoLine> lines)
    {
        Vector4 area = marker.Area;
        if (!float.IsFinite(area.X) || !float.IsFinite(area.Y) || !float.IsFinite(area.Z))
        {
            return;
        }

        void Line(Vector3 from, Vector3 to) => OwnLine(marker, from, to, EmitterColor, lines);
        void Arc(Vector3 center, Vector3 u, Vector3 v, float radius, float from, float to) =>
            OwnArc(marker, center, u, v, radius, from, to, EmitterColor, lines);

        const float Turn = 2f * MathF.PI;
        bool flat = marker.Flat;

        switch (marker.Shape)
        {
            case MarkerShape.Cone:
                float radius = MathF.Max(area.Y, 0f);
                float top = radius + (ConeLength * MathF.Tan(Math.Clamp(area.X, 0f, WidestCone) * MathF.PI / 180f));
                Vector3 up = Vector3.UnitY * ConeLength;
                if (flat)
                {
                    Line(-Vector3.UnitX * radius, Vector3.UnitX * radius);
                    Line(up - (Vector3.UnitX * top), up + (Vector3.UnitX * top));
                    Line(-Vector3.UnitX * radius, up - (Vector3.UnitX * top));
                    Line(Vector3.UnitX * radius, up + (Vector3.UnitX * top));
                    break;
                }

                Arc(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, radius, 0f, Turn);
                Arc(up, Vector3.UnitX, Vector3.UnitZ, top, 0f, Turn);
                foreach (Vector3 side in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
                {
                    Line(side * radius, up + (side * top));
                }

                break;

            case MarkerShape.Sphere:
                Arc(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, area.X, 0f, Turn);
                if (!flat)
                {
                    Arc(Vector3.Zero, Vector3.UnitY, Vector3.UnitZ, area.X, 0f, Turn);
                    Arc(Vector3.Zero, Vector3.UnitZ, Vector3.UnitX, area.X, 0f, Turn);
                }

                break;

            case MarkerShape.Hemisphere:
                Arc(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, area.X, 0f, MathF.PI);
                if (flat)
                {
                    Line(-Vector3.UnitX * area.X, Vector3.UnitX * area.X);
                    break;
                }

                Arc(Vector3.Zero, Vector3.UnitZ, Vector3.UnitY, area.X, 0f, MathF.PI);
                Arc(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, area.X, 0f, Turn);
                break;

            case MarkerShape.Box:
                Vector3 half = new Vector3(area.X, area.Y, flat ? 0f : area.Z) / 2f;
                Vector3 Corner(int corner) => half * new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);

                // Each edge once: from each corner to the one across each axis from it, where that one is further along it.
                for (int corner = 0; corner < (flat ? 4 : 8); corner++)
                {
                    foreach (int axis in flat ? new[] { 1, 2 } : [1, 2, 4])
                    {
                        if ((corner & axis) == 0)
                        {
                            Line(Corner(corner), Corner(corner | axis));
                        }
                    }
                }

                break;

            case MarkerShape.Circle:
                float arc = Math.Clamp(area.Z, 0f, 360f) * MathF.PI / 180f;
                Arc(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, area.X, 0f, arc);
                if (Math.Clamp(area.Z, 0f, 360f) < 360f)
                {
                    Line(Vector3.Zero, Vector3.UnitX * area.X);
                    Line(Vector3.Zero, new Vector3(MathF.Cos(arc), MathF.Sin(arc), 0f) * area.X);
                }

                break;

            case MarkerShape.Edge:
                Line(-Vector3.UnitX * (area.X / 2f), Vector3.UnitX * (area.X / 2f));
                break;
        }
    }

    /// <summary>
    /// A Particle Force Field: the outline of its reach, its End Range, and fainter that of its Start
    /// Range where it has one, in its own space, its scale with it. A sphere is three circles, one
    /// about each axis; a hemisphere the circle it stands on and two half circles over it; a cylinder
    /// the circles at its two ends, its Length apart along its Y, and four lines between them; a box
    /// its twelve edges, as far each way as its range.
    /// </summary>
    private static void ForceField(SceneMarker marker, List<GizmoLine> lines)
    {
        Vector4 area = marker.Area;
        if (!float.IsFinite(area.X) || !float.IsFinite(area.Y) || !float.IsFinite(area.Z))
        {
            return;
        }

        const float Turn = 2f * MathF.PI;
        foreach ((float range, Vector4 color) in area.X > 0f ? new[] { (area.Y, EmitterColor), (area.X, EmitterColor with { W = EmitterColor.W * 0.5f }) } : [(area.Y, EmitterColor)])
        {
            void Line(Vector3 from, Vector3 to) => OwnLine(marker, from, to, color, lines);
            void Arc(Vector3 center, Vector3 u, Vector3 v, float from, float to) =>
                OwnArc(marker, center, u, v, range, from, to, color, lines);

            switch (marker.Shape)
            {
                case MarkerShape.Sphere:
                    Arc(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, 0f, Turn);
                    Arc(Vector3.Zero, Vector3.UnitY, Vector3.UnitZ, 0f, Turn);
                    Arc(Vector3.Zero, Vector3.UnitZ, Vector3.UnitX, 0f, Turn);
                    break;

                case MarkerShape.Hemisphere:
                    Arc(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, 0f, Turn);
                    Arc(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, 0f, MathF.PI);
                    Arc(Vector3.Zero, Vector3.UnitZ, Vector3.UnitY, 0f, MathF.PI);
                    break;

                case MarkerShape.Cylinder:
                    Vector3 end = Vector3.UnitY * MathF.Max(area.Z, 0f) / 2f;
                    Arc(end, Vector3.UnitX, Vector3.UnitZ, 0f, Turn);
                    Arc(-end, Vector3.UnitX, Vector3.UnitZ, 0f, Turn);
                    foreach (Vector3 side in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
                    {
                        Line(end + (side * range), -end + (side * range));
                    }

                    break;

                case MarkerShape.Box:
                    Vector3 Corner(int corner) => new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f) * range;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        foreach (int axis in new[] { 1, 2, 4 })
                        {
                            if ((corner & axis) == 0)
                            {
                                Line(Corner(corner), Corner(corner | axis));
                            }
                        }
                    }

                    break;
            }
        }
    }

    /// <summary>A line between two points in a marker's own space, its scale with it, in the world.</summary>
    private static void OwnLine(SceneMarker marker, Vector3 from, Vector3 to, Vector4 color, List<GizmoLine> lines) =>
        lines.Add(new GizmoLine(FromEmitter(marker, from), FromEmitter(marker, to), color));

    /// <summary>
    /// An arc in a marker's own space, its scale with it, in the world: round from u toward v, from one
    /// angle to another, in radians; as many lines as a whole circle's for as much of it.
    /// </summary>
    private static void OwnArc(SceneMarker marker, Vector3 center, Vector3 u, Vector3 v, float radius, float from, float to, Vector4 color, List<GizmoLine> lines)
    {
        // As many as a whole circle's for as much of it, a quarter's sixteen however its angle rounds.
        int count = Math.Max(1, (int)MathF.Ceiling((CircleLines * MathF.Abs(to - from) / (2f * MathF.PI)) - 1e-3f));
        Vector3 At(int step)
        {
            float angle = from + ((to - from) * step / count);
            return center + (((u * MathF.Cos(angle)) + (v * MathF.Sin(angle))) * radius);
        }

        for (int i = 0; i < count; i++)
        {
            OwnLine(marker, At(i), At(i + 1), color, lines);
        }
    }

    /// <summary>
    /// The entities whose icons, <paramref name="iconSize"/> across about where each is, are under
    /// <paramref name="at"/>, the nearest the camera first, each once.
    /// </summary>
    public static IReadOnlyList<ulong> Under(
        IReadOnlyList<SceneMarker> markers,
        FlyCamera camera,
        Vector2 size,
        Vector2 at,
        float iconSize)
    {
        ArgumentNullException.ThrowIfNull(markers);

        return
        [
            .. markers
                .Where(marker => HasIcon(marker.Kind))
                .Select(marker => (marker.Entity, Depth: -SceneLens.ToView(camera, marker.Position).Z,
                    Where: SceneLens.ToScreen(camera, marker.Position, size)))
                .Where(each => each.Where is { } where
                    && MathF.Abs(where.X - at.X) <= iconSize / 2f
                    && MathF.Abs(where.Y - at.Y) <= iconSize / 2f)
                .OrderBy(each => each.Depth)
                .Select(each => each.Entity)
                .Distinct(),
        ];
    }

    /// <summary>
    /// The entities whose icons, <paramref name="iconSize"/> across about where each is, a rectangle
    /// from <paramref name="from"/> to <paramref name="to"/> touches, each once: an icon is drawn over
    /// the scene, so it is seen in the rectangle wherever any of it is.
    /// </summary>
    public static IReadOnlyList<ulong> Within(
        IReadOnlyList<SceneMarker> markers,
        FlyCamera camera,
        Vector2 size,
        Vector2 from,
        Vector2 to,
        float iconSize)
    {
        ArgumentNullException.ThrowIfNull(markers);

        Vector2 low = Vector2.Min(from, to);
        Vector2 high = Vector2.Max(from, to);

        return
        [
            .. markers
                .Where(marker => HasIcon(marker.Kind))
                .Select(marker => (marker.Entity, Where: SceneLens.ToScreen(camera, marker.Position, size)))
                .Where(each => each.Where is { } where
                    && where.X + (iconSize / 2f) >= low.X && where.X - (iconSize / 2f) <= high.X
                    && where.Y + (iconSize / 2f) >= low.Y && where.Y - (iconSize / 2f) <= high.Y)
                .Select(each => each.Entity)
                .Distinct(),
        ];
    }

    /// <summary>A directional light: a disc across the way it shines, and eight rays along it.</summary>
    private static void Sun(SceneMarker marker, FlyCamera camera, Vector2 size, List<GizmoLine> lines)
    {
        float handle = SceneLens.Across(camera, marker.Position, size, HandlePixels);
        if (handle <= 0f)
        {
            return;
        }

        (Vector3 right, Vector3 up, Vector3 forward) = Axes(marker.Rotation);
        float radius = handle * 0.2f;

        Circle(marker.Position, right, up, radius, LightColor, lines);

        // Out from the disc's edge to the right, the left, up, down, and between each.
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.PI / 4f;
            Vector3 start = marker.Position + (((right * MathF.Cos(angle)) + (up * MathF.Sin(angle))) * radius);
            lines.Add(new GizmoLine(start, start + (forward * handle), LightColor));
        }
    }

    /// <summary>
    /// A sphere - a point light's reach, an Audio Source's distance: the circle its edge makes seen
    /// from the camera, where the camera is outside it, and a circle about each axis of the world, the
    /// part of each on the sphere's far side a fifth as strong.
    /// </summary>
    private static void Sphere(Vector3 center, float radius, Vector4 color, FlyCamera camera, List<GizmoLine> lines)
    {
        if (!(radius > 0f) || !float.IsFinite(radius))
        {
            return;
        }

        Vector3 toEye = camera.Position - center;
        float distance2 = toEye.LengthSquared();
        float radius2 = radius * radius;

        // The edge seen from outside: where the lines from the camera that graze the sphere touch
        // it, a circle across the way to the camera, nearer it than the middle.
        if (distance2 > radius2)
        {
            Vector3 across = toEye / MathF.Sqrt(distance2);
            (Vector3 u, Vector3 v) = Across(across);
            Circle(center + (toEye * (radius2 / distance2)), u, v, MathF.Sqrt(radius2 - (radius2 * radius2 / distance2)), color, lines);
        }

        // A point of the sphere is on the side the camera sees where it is further towards the
        // camera than that circle.
        foreach ((Vector3 u, Vector3 v) in new[] { (Vector3.UnitY, Vector3.UnitZ), (Vector3.UnitZ, Vector3.UnitX), (Vector3.UnitX, Vector3.UnitY) })
        {
            for (int i = 0; i < CircleLines; i++)
            {
                Vector3 from = OnCircle(center, u, v, radius, i);
                Vector3 to = OnCircle(center, u, v, radius, i + 1);
                Vector3 middle = OnCircle(center, u, v, radius, i + 0.5f);
                bool seen = Vector3.Dot(middle - center, toEye) > radius2;

                lines.Add(new GizmoLine(from, to, seen ? color : color with { W = color.W * Behind }));
            }
        }
    }

    /// <summary>A spot light: four lines from it out to its reach, at its outer angle, and the circle there.</summary>
    private static void Cone(SceneMarker marker, List<GizmoLine> lines)
    {
        (Vector3 right, Vector3 up, Vector3 forward) = Axes(marker.Rotation);
        Vector3 arrival = marker.Position + (forward * marker.Range);
        float disc = marker.Range * MathF.Tan(marker.Angle);
        if (!float.IsFinite(disc))
        {
            return;
        }

        foreach (Vector3 edge in new[] { up, -up, right, -right })
        {
            lines.Add(new GizmoLine(marker.Position, arrival + (edge * disc), LightColor));
        }

        Circle(arrival, right, up, disc, LightColor, lines);
    }

    /// <summary>
    /// The way a Point Light 2D shines, in the world's XY plane: its entity's up, laid flat; +Y where
    /// its up is straight toward the camera.
    /// </summary>
    public static Vector2 Up2D(SceneMarker marker)
    {
        Vector3 up = Vector3.Transform(Vector3.UnitY, marker.Rotation);
        var flat = new Vector2(up.X, up.Y);
        return flat.LengthSquared() > 1e-12f ? Vector2.Normalize(flat) : Vector2.UnitY;
    }

    /// <summary>
    /// A Point Light 2D, in the world's XY plane about its up: its radius a circle, or for a spot an
    /// arc as wide as its outer angle with a line out to each end; its inner radius and its inner
    /// angle the same, at half the strength.
    /// </summary>
    private static void Light2D(SceneMarker marker, List<GizmoLine> lines)
    {
        Vector4 area = marker.Area;
        if (!float.IsFinite(marker.Range) || !float.IsFinite(area.X) || !float.IsFinite(area.Y) || !float.IsFinite(area.Z))
        {
            return;
        }

        Vector2 up = Up2D(marker);
        float facing = MathF.Atan2(up.Y, up.X);
        float outer = Math.Clamp(area.Y, 0f, 360f) * MathF.PI / 180f;
        float inner = Math.Clamp(area.Z, 0f, area.Y) * MathF.PI / 180f;
        Vector4 faint = LightColor with { W = LightColor.W / 2f };
        Vector3 Out(float angle, float radius) => marker.Position + (new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f) * radius);

        void Arc(float radius, float wide, Vector4 color)
        {
            int count = Math.Max(1, (int)MathF.Ceiling((CircleLines * wide / (2f * MathF.PI)) - 1e-3f));
            for (int i = 0; i < count; i++)
            {
                float from = facing - (wide / 2f) + (wide * i / count);
                float to = facing - (wide / 2f) + (wide * (i + 1) / count);
                lines.Add(new GizmoLine(Out(from, radius), Out(to, radius), color));
            }
        }

        Arc(marker.Range, outer, LightColor);
        if (area.X > 0f)
        {
            Arc(MathF.Min(area.X, marker.Range), outer, faint);
        }

        if (outer < 2f * MathF.PI)
        {
            lines.Add(new GizmoLine(marker.Position, Out(facing - (outer / 2f), marker.Range), LightColor));
            lines.Add(new GizmoLine(marker.Position, Out(facing + (outer / 2f), marker.Range), LightColor));
            if (inner < outer)
            {
                lines.Add(new GizmoLine(marker.Position, Out(facing - (inner / 2f), marker.Range), faint));
                lines.Add(new GizmoLine(marker.Position, Out(facing + (inner / 2f), marker.Range), faint));
            }
        }
    }

    /// <summary>
    /// A camera: what it sees, from its near plane to its far; and an orthographic one whose near
    /// plane is behind it, as a 2D camera's is, its frame where it is too, which a 2D view looking
    /// straight along it sees where it does not see the planes a thousand units away.
    /// </summary>
    private static void View(SceneMarker marker, List<GizmoLine> lines)
    {
        (Vector3 right, Vector3 up, Vector3 forward) = Axes(marker.Rotation);

        // The corners of a plane across the camera's view, left bottom, left top, right top and
        // right bottom, in that order.
        Vector3[] Plane(float distance, float left, float bottom, float rightmost, float top)
        {
            Vector3 middle = marker.Position + (forward * distance);
            return
            [
                middle + (right * left) + (up * bottom),
                middle + (right * left) + (up * top),
                middle + (right * rightmost) + (up * top),
                middle + (right * rightmost) + (up * bottom),
            ];
        }

        Vector3[] near;
        Vector3[] far;
        switch (marker.Projection)
        {
            case MarkerProjection.Perspective:
                float reach = MathF.Tan(marker.Angle / 2f);
                near = Plane(marker.Near, -reach * marker.Near * marker.Aspect, -reach * marker.Near, reach * marker.Near * marker.Aspect, reach * marker.Near);
                far = Plane(marker.Far, -reach * marker.Far * marker.Aspect, -reach * marker.Far, reach * marker.Far * marker.Aspect, reach * marker.Far);
                break;
            case MarkerProjection.Orthographic or MarkerProjection.Pixel:
                near = Plane(marker.Near, marker.Area.X, marker.Area.Y, marker.Area.Z, marker.Area.W);
                far = Plane(marker.Far, marker.Area.X, marker.Area.Y, marker.Area.Z, marker.Area.W);
                break;
            default:
                return;
        }

        for (int i = 0; i < 4; i++)
        {
            lines.Add(new GizmoLine(near[i], near[(i + 1) % 4], CameraColor));
            lines.Add(new GizmoLine(far[i], far[(i + 1) % 4], CameraColor));
            lines.Add(new GizmoLine(near[i], far[i], CameraColor));
        }

        if (marker.Projection is MarkerProjection.Orthographic or MarkerProjection.Pixel && marker.Near < 0f && marker.Far > 0f)
        {
            Vector3[] frame = Plane(0f, marker.Area.X, marker.Area.Y, marker.Area.Z, marker.Area.W);
            for (int i = 0; i < 4; i++)
            {
                lines.Add(new GizmoLine(frame[i], frame[(i + 1) % 4], CameraColor));
            }
        }
    }

    /// <summary>
    /// A Camera Shot: what it sees, as a frame <see cref="ShotDepth"/> ahead of it and the four lines
    /// out to the frame's corners; a Third Person one its orbit too, the circle about its pivot as far
    /// as its distance, level with the pivot, and the line from the pivot to the view.
    /// </summary>
    private static void Shot(SceneMarker marker, List<GizmoLine> lines)
    {
        if (!float.IsFinite(marker.Angle) || !float.IsFinite(marker.Aspect))
        {
            return;
        }

        (Vector3 right, Vector3 up, Vector3 forward) = Axes(marker.Rotation);
        float tall = MathF.Tan(Math.Clamp(marker.Angle, 0f, MathF.PI - 0.01f) / 2f) * ShotDepth;
        float wide = tall * marker.Aspect;
        Vector3 middle = marker.Position + (forward * ShotDepth);
        Vector3[] corners =
        [
            middle - (right * wide) - (up * tall),
            middle - (right * wide) + (up * tall),
            middle + (right * wide) + (up * tall),
            middle + (right * wide) - (up * tall),
        ];
        for (int i = 0; i < 4; i++)
        {
            lines.Add(new GizmoLine(corners[i], corners[(i + 1) % 4], CameraColor));
            lines.Add(new GizmoLine(marker.Position, corners[i], CameraColor));
        }

        if (marker.Range > 0f && float.IsFinite(marker.Range))
        {
            var pivot = new Vector3(marker.Area.X, marker.Area.Y, marker.Area.Z);
            Circle(pivot, Vector3.UnitX, Vector3.UnitZ, marker.Range, CameraColor, lines);
            lines.Add(new GizmoLine(pivot, marker.Position, CameraColor));
        }
    }

    /// <summary>
    /// A UI Panel's rectangle, and its front: a line out of its middle, a quarter of its shorter side
    /// long, along its +Z, the way it is seen from.
    /// </summary>
    private static void Panel(SceneMarker marker, List<GizmoLine> lines)
    {
        (Vector3 right, Vector3 up, Vector3 forward) = Axes(marker.Rotation);
        Vector4 area = marker.Area;
        Vector3 Corner(float x, float y) => marker.Position + (right * x) + (up * y);
        Vector3[] corners = [Corner(area.X, area.Y), Corner(area.X, area.W), Corner(area.Z, area.W), Corner(area.Z, area.Y)];
        for (int i = 0; i < 4; i++)
        {
            lines.Add(new GizmoLine(corners[i], corners[(i + 1) % 4], PanelColor));
        }

        float reach = MathF.Min(area.Z - area.X, area.W - area.Y) / 4f;
        lines.Add(new GizmoLine(marker.Position, marker.Position - (forward * reach), PanelColor));
    }

    /// <summary>
    /// A Fog Volume: the twelve edges of its box, a unit across in its own space, so as big as its
    /// scale, turned as it is.
    /// </summary>
    private static void FogBox(SceneMarker marker, List<GizmoLine> lines)
    {
        static Vector3 Corner(int corner) => new Vector3((corner & 1) == 0 ? -0.5f : 0.5f, (corner & 2) == 0 ? -0.5f : 0.5f, (corner & 4) == 0 ? -0.5f : 0.5f);

        // Each edge once: from each corner to the one across each axis from it, where that one is further along it.
        for (int corner = 0; corner < 8; corner++)
        {
            foreach (int axis in new[] { 1, 2, 4 })
            {
                if ((corner & axis) == 0)
                {
                    lines.Add(new GizmoLine(FromEmitter(marker, Corner(corner)), FromEmitter(marker, Corner(corner | axis)), FogColor));
                }
            }
        }
    }

    /// <summary>A Camera Bounds 2D: its box about where it is, in the world's XY plane, in a camera's gray.</summary>
    private static void Bounds(SceneMarker marker, List<GizmoLine> lines)
    {
        Vector4 area = marker.Area;
        Vector3 Corner(float x, float y) => marker.Position + new Vector3(x, y, 0f);
        Vector3[] corners = [Corner(area.X, area.Y), Corner(area.X, area.W), Corner(area.Z, area.W), Corner(area.Z, area.Y)];
        for (int i = 0; i < 4; i++)
        {
            lines.Add(new GizmoLine(corners[i], corners[(i + 1) % 4], CameraColor));
        }
    }

    /// <summary>
    /// A Particle Plane: its rectangle in its XZ plane, and a line half a handle long out of its
    /// middle the way it faces, its +Y; one that goes on for ever, a square three handles across.
    /// </summary>
    private static void ParticlePlane(SceneMarker marker, FlyCamera camera, Vector2 size, List<GizmoLine> lines)
    {
        (Vector3 right, Vector3 up, Vector3 forward) = Axes(marker.Rotation);
        float handle = SceneLens.Across(camera, marker.Position, size, HandlePixels);
        Vector4 area = marker.Area;
        if (area == Vector4.Zero)
        {
            if (handle <= 0f)
            {
                return;
            }

            float half = handle * 1.5f;
            area = new Vector4(-half, -half, half, half);
        }

        // Its Z is the way back from the way it faces.
        Vector3 Corner(float x, float z) => marker.Position + (right * x) - (forward * z);
        Vector3[] corners = [Corner(area.X, area.Y), Corner(area.X, area.W), Corner(area.Z, area.W), Corner(area.Z, area.Y)];
        for (int i = 0; i < 4; i++)
        {
            lines.Add(new GizmoLine(corners[i], corners[(i + 1) % 4], PlaneColor));
        }

        float reach = handle > 0f ? handle / 2f : MathF.Min(area.Z - area.X, area.W - area.Y) / 4f;
        lines.Add(new GizmoLine(marker.Position, marker.Position + (up * reach), PlaneColor));
    }

    /// <summary>Which ways are right, up and forward for something turned by <paramref name="rotation"/>, which faces its -Z.</summary>
    private static (Vector3 Right, Vector3 Up, Vector3 Forward) Axes(Quaternion rotation) =>
        (Vector3.Transform(Vector3.UnitX, rotation),
            Vector3.Transform(Vector3.UnitY, rotation),
            Vector3.Transform(-Vector3.UnitZ, rotation));

    /// <summary>Two ways, each across <paramref name="normal"/> and across each other.</summary>
    private static (Vector3 U, Vector3 V) Across(Vector3 normal)
    {
        Vector3 u = Vector3.Cross(normal, Vector3.UnitY);
        if (u.LengthSquared() < 1e-6f)
        {
            u = Vector3.Cross(normal, Vector3.UnitX);
        }

        u = Vector3.Normalize(u);
        return (u, Vector3.Cross(normal, u));
    }

    /// <summary>The point <paramref name="step"/> lines round a circle from <paramref name="u"/>, towards <paramref name="v"/>.</summary>
    private static Vector3 OnCircle(Vector3 center, Vector3 u, Vector3 v, float radius, float step)
    {
        float angle = step * 2f * MathF.PI / CircleLines;
        return center + (((u * MathF.Cos(angle)) + (v * MathF.Sin(angle))) * radius);
    }

    /// <summary>A circle about <paramref name="center"/>, in the plane of <paramref name="u"/> and <paramref name="v"/>.</summary>
    private static void Circle(Vector3 center, Vector3 u, Vector3 v, float radius, Vector4 color, List<GizmoLine> lines)
    {
        for (int i = 0; i < CircleLines; i++)
        {
            lines.Add(new GizmoLine(OnCircle(center, u, v, radius, i), OnCircle(center, u, v, radius, i + 1), color));
        }
    }
}
