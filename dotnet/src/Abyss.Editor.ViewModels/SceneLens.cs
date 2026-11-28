using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// How the Scene panel's camera sees: the ray through a point of the view, which is what a click
/// there picks along, where a point of the world is on the screen, and how the engine's camera is
/// to project to see as this says.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bevy's perspective, as the engine's camera is made</b>: a field of view of pi/4 from top to
/// bottom (bevy_camera 0.19.1, <c>src/projection.rs:284-287</c>), across the view's own width and
/// height. <see cref="FlyCamera"/> says where it is, which way it looks and how far it has gone
/// toward orthographic, and this says the rest, so the editor works out a ray without asking and
/// tells the engine's camera how to project (<see cref="Projection"/>).
/// </para>
/// <para>
/// <b>Its near and far planes go with its size</b>: the far plane two thousand times the size out
/// and never nearer than a thousand units, and the near plane five millionths of that, never nearer
/// than a hundred-thousandth of a unit - a tenth of a unit at the size a camera starts at. So a
/// camera zoomed out over a large world culls none of it, and one zoomed in on something small
/// draws it whole.
/// </para>
/// <para>
/// <b>Orthographic</b> once its field of view has narrowed below three degrees: the pivot's sphere
/// fills the view's shorter side, and its near plane is as far behind it as its far plane is in
/// front, as Bevy's own 2D camera's is, so nothing between the camera and what it looks at is cut
/// away.
/// </para>
/// <para>
/// A ray starts on the near plane, as Bevy's <c>Camera::viewport_to_world</c> starts one
/// (bevy_camera 0.19.1, <c>src/camera.rs:612</c>), so what is nearer than anything is drawn is not
/// in the way; and a point of the view is measured from its top-left corner, down being down.
/// </para>
/// </remarks>
public static class SceneLens
{
    /// <summary>The field of view in perspective, from the view's top to its bottom, in radians.</summary>
    public const float FieldOfView = MathF.PI / 4f;

    /// <summary>The field of view at and below which the camera is drawn orthographic: three degrees, in radians.</summary>
    public const float OrthographicBelow = 3f * MathF.PI / 180f;

    /// <summary>How far out the camera's far plane is, in world units: two thousand times its size, from a thousand units out.</summary>
    public static float FarOf(FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return Math.Clamp(2000f * camera.Size, 1000f, 1.8e19f);
    }

    /// <summary>
    /// How far along where the camera looks its near plane is, in world units: five millionths of
    /// its far plane in perspective, and as far behind it as the far plane is in front drawn
    /// orthographic.
    /// </summary>
    public static float NearOf(FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        float far = FarOf(camera);
        return camera.Flat ? -far : Math.Max(1e-5f, far / 200_000f);
    }

    /// <summary>
    /// Half of how much of the world the view shows from its top to its bottom, drawn orthographic:
    /// the camera's size where the view is wider than it is tall, and as much more as it is taller
    /// where it is not.
    /// </summary>
    public static float HalfHeight(FlyCamera camera, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return size.X >= size.Y ? camera.Size : camera.Size * size.Y / size.X;
    }

    /// <summary>How the engine's camera is to project to see as <paramref name="camera"/> does.</summary>
    public static SceneProjection Projection(FlyCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return camera.Flat
            ? new SceneProjection(0f, NearOf(camera), FarOf(camera), 2f * camera.Size)
            : new SceneProjection(camera.FieldOfView, NearOf(camera), FarOf(camera), 0f);
    }

    /// <summary>
    /// The ray through <paramref name="at"/> in a view <paramref name="size"/> big, looked through
    /// <paramref name="camera"/>: where it starts, on the near plane, and which way it goes, of
    /// length one; the way the camera looks, drawn orthographic.
    /// </summary>
    /// <param name="camera">Where the camera is and which way it looks.</param>
    /// <param name="at">The point, from the view's top-left corner, in the same units as its size.</param>
    /// <param name="size">How big the view is.</param>
    /// <exception cref="ArgumentOutOfRangeException">The view has no width or no height.</exception>
    public static (Vector3 Origin, Vector3 Direction) Ray(FlyCamera camera, Vector2 at, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.X, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Y, nameof(size));

        // How far across the view the point is from its middle, from -1 at its left and its foot to
        // 1 at its right and its top.
        var across = new Vector2((2f * at.X / size.X) - 1f, 1f - (2f * at.Y / size.Y));
        float aspect = size.X / size.Y;
        float near = NearOf(camera);

        if (camera.Flat)
        {
            float half = HalfHeight(camera, size);
            var onNear = new Vector3(across.X * half * aspect, across.Y * half, -near);
            return (camera.Position + Vector3.Transform(onNear, camera.Rotation), camera.Forward);
        }

        // Where the point is on a plane one unit in front of the camera, in the camera's own space:
        // right is +X, up is +Y, and it looks along -Z.
        float reach = MathF.Tan(camera.FieldOfView / 2f);
        var onPlane = new Vector3(across.X * reach * aspect, across.Y * reach, -1f);

        Vector3 direction = Vector3.Normalize(Vector3.Transform(onPlane, camera.Rotation));
        Vector3 origin = camera.Position + Vector3.Transform(onPlane * near, camera.Rotation);
        return (origin, direction);
    }

    /// <summary>
    /// The lens the engine works out an outline through: <paramref name="camera"/>, seeing as this
    /// says, into a view <paramref name="size"/> big.
    /// </summary>
    public static Lens Of(FlyCamera camera, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return camera.Flat
            ? new Lens(camera.Position, camera.Rotation, 0f, NearOf(camera), size.X, size.Y, HalfHeight(camera, size))
            : new Lens(camera.Position, camera.Rotation, camera.FieldOfView, NearOf(camera), size.X, size.Y);
    }

    /// <summary>
    /// A point of the world in the camera's own space: right is +X, up is +Y, and it looks along
    /// -Z, so how far in front of the camera a point is, is its -Z.
    /// </summary>
    public static Vector3 ToView(FlyCamera camera, Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return Vector3.Transform(point - camera.Position, Quaternion.Inverse(camera.Rotation));
    }

    /// <summary>
    /// Where a point of the world is in a view <paramref name="size"/> big, from its top-left corner,
    /// down being down: the point a ray through it starts from (see <see cref="Ray"/>). Null where
    /// it is not in front of the near plane.
    /// </summary>
    public static Vector2? ToScreen(FlyCamera camera, Vector3 point, Vector2 size)
    {
        Vector3 seen = ToView(camera, point);
        return -seen.Z >= NearOf(camera) ? OnScreen(camera, seen, size) : null;
    }

    /// <summary>
    /// The part of the line from <paramref name="from"/> to <paramref name="to"/> in the world that
    /// is in front of the near plane, in a view <paramref name="size"/> big; null where none of it is.
    /// </summary>
    public static (Vector2 From, Vector2 To)? Segment(FlyCamera camera, Vector3 from, Vector3 to, Vector2 size)
    {
        Vector3 start = ToView(camera, from);
        Vector3 end = ToView(camera, to);
        float near = NearOf(camera);
        bool startIn = -start.Z >= near;
        bool endIn = -end.Z >= near;

        if (!startIn && !endIn)
        {
            return null;
        }

        // Cut where it crosses the near plane, keeping the part in front.
        if (!startIn || !endIn)
        {
            Vector3 crossing = Vector3.Lerp(start, end, (-near - start.Z) / (end.Z - start.Z));
            (start, end) = startIn ? (start, crossing) : (crossing, end);
        }

        return (OnScreen(camera, start, size), OnScreen(camera, end, size));
    }

    /// <summary>
    /// How many world units at <paramref name="point"/> are <paramref name="pixels"/> across the view
    /// there, at its depth, which is what a handle's size is worked out from; zero where it is not in
    /// front of the camera. Drawn orthographic, it is the same at every depth.
    /// </summary>
    /// <remarks>
    /// From what a unit across is on the screen, at the point's distance along the way the camera
    /// looks.
    /// </remarks>
    public static float Across(FlyCamera camera, Vector3 point, Vector2 size, float pixels)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (camera.Flat)
        {
            return pixels * 2f * HalfHeight(camera, size) / size.Y;
        }

        float depth = -ToView(camera, point).Z;
        if (depth <= 0f)
        {
            return 0f;
        }

        float unit = size.Y / 2f / (depth * MathF.Tan(camera.FieldOfView / 2f));
        return pixels / unit;
    }

    /// <summary>A point in the camera's own space, in front of it, on the screen.</summary>
    private static Vector2 OnScreen(FlyCamera camera, Vector3 seen, Vector2 size)
    {
        // Half of what the view takes in from its middle to its top: at the point's depth in
        // perspective, and anywhere drawn orthographic.
        float half = camera.Flat ? HalfHeight(camera, size) : -seen.Z * MathF.Tan(camera.FieldOfView / 2f);

        return new Vector2(
            ((seen.X / (half * (size.X / size.Y))) + 1f) * 0.5f * size.X,
            (1f - (seen.Y / half)) * 0.5f * size.Y);
    }
}
