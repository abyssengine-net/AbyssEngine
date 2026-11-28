using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

public sealed unsafe partial class World
{
    /// <summary>
    /// The point of the world on the XY plane under <paramref name="screen"/>, in logical pixels from
    /// the top left of where <paramref name="camera"/> draws - its window, as
    /// <see cref="InputState.CursorX"/> and <see cref="InputState.CursorY"/> measure - or null where
    /// it sees none there. A Pixel Perfect Camera's point goes through its enlargement, so what is
    /// under the pointer is found whether the camera draws small or not.
    /// </summary>
    /// <param name="camera">The camera, by its entity.</param>
    /// <param name="screen">The point, in logical pixels from the top left.</param>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.MalformedEntityId"/> for bits that pack no entity, and <see cref="AbyssStatus.InvalidProjection"/> for a point that is not one.</exception>
    public Vector2? ScreenToWorld(ulong camera, Vector2 screen)
    {
        ThrowIfDisposed();
        Vector2 point;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_screen_to_world(_handle, camera, screen.X, screen.Y, (float*)&point, &found),
            nameof(AbyssFfi.abyss_camera_screen_to_world));
        return found != 0 ? point : null;
    }

    /// <summary>
    /// The ray <paramref name="camera"/> sees along through <paramref name="screen"/>, in logical
    /// pixels from the top left of where it draws, as <see cref="InputState.CursorX"/> and
    /// <see cref="InputState.CursorY"/> measure the pointer; null where it sees nothing through it.
    /// What is under the pointer in a 3D world is what the ray meets first: cast it into the world's
    /// colliders, <c>Physics3D.Raycast(ray.Origin, ray.Direction)</c>. Through a Pixel Perfect
    /// Camera's enlargement, as <see cref="ScreenToWorld"/>.
    /// </summary>
    /// <param name="camera">The camera, by its entity.</param>
    /// <param name="screen">The point, in logical pixels from the top left.</param>
    /// <exception cref="AbyssException">As <see cref="ScreenToWorld"/> says.</exception>
    public Ray3D? ScreenRay(ulong camera, Vector2 screen)
    {
        ThrowIfDisposed();
        Vector3 origin;
        Vector3 direction;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_screen_ray(_handle, camera, screen.X, screen.Y, (float*)&origin, (float*)&direction, &found),
            nameof(AbyssFfi.abyss_camera_screen_ray));
        return found != 0 ? new Ray3D(origin, direction) : null;
    }

    /// <summary>
    /// Where the world's <paramref name="point"/> is drawn, in logical pixels from the top left of
    /// where <paramref name="camera"/> draws, or null where it does not see it: through a Pixel Perfect
    /// Camera's enlargement, as <see cref="ScreenToWorld"/>.
    /// </summary>
    /// <param name="camera">The camera, by its entity.</param>
    /// <param name="point">The point of the world.</param>
    /// <exception cref="AbyssException">As <see cref="ScreenToWorld"/> says.</exception>
    public Vector2? WorldToScreen(ulong camera, Vector3 point)
    {
        ThrowIfDisposed();
        Vector2 at;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_world_to_screen(_handle, camera, (float*)&point, (float*)&at, &found),
            nameof(AbyssFfi.abyss_camera_world_to_screen));
        return found != 0 ? at : null;
    }
}
