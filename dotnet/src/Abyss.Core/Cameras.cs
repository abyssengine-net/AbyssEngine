using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Cameras, as a game moves them from its code beyond what their components say: shaken for a hit
/// or a boss's slam.
/// </summary>
/// <remarks>
/// A camera with a Camera Follow 2D follows its Target while the game plays, kept inside the Camera
/// Bounds 2D box the target is in; a shake moves it about where it follows. See
/// <c>abyss_core::camera_follow</c>.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldCameras(World world)
{
    /// <summary>
    /// Shakes <paramref name="camera"/> around its position by at most <paramref name="strength"/> units,
    /// fading over <paramref name="seconds"/>; a Pixel Perfect Camera shakes by whole art pixels. A
    /// stronger shake replaces the current one, and a weaker one does nothing. It moves the camera only
    /// during play.
    /// </summary>
    /// <param name="camera">The camera's entity.</param>
    /// <param name="strength">The largest offset at the start, in units.</param>
    /// <param name="seconds">How long it lasts.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed entity, and
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for an entity that is not a camera, or an invalid
    /// strength or duration.
    /// </exception>
    public void Shake(ulong camera, float strength, float seconds = 0.4f)
    {
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_shake(world.CheckedHandle, camera, strength, seconds));
    }
}

public sealed partial class World
{
    /// <summary>Cameras, as a game shakes them; see <see cref="WorldCameras"/>.</summary>
    public WorldCameras Cameras => new(this);
}
