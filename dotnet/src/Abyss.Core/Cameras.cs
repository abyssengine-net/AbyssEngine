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
    /// Shakes <paramref name="camera"/> about where it is as far as <paramref name="strength"/> units
    /// at most, less as it fades over <paramref name="seconds"/>; a Pixel Perfect Camera by whole art
    /// pixels. A stronger shake than the one going on takes over from it, and a weaker one does
    /// nothing. It moves the camera only while the game plays.
    /// </summary>
    /// <param name="camera">The camera, by its entity.</param>
    /// <param name="strength">How far it moves at most as it starts, in units.</param>
    /// <param name="seconds">How long it lasts.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that pack no entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for one that is gone, and
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for one that is no camera, or a strength or a
    /// number of seconds that is not one.
    /// </exception>
    public void Shake(ulong camera, float strength, float seconds = 0.4f)
    {
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_shake(world.Handle, camera, strength, seconds),
            nameof(AbyssFfi.abyss_camera_shake));
    }
}

public sealed partial class World
{
    /// <summary>Cameras, as a game shakes them; see <see cref="WorldCameras"/>.</summary>
    public WorldCameras Cameras => new(this);
}
