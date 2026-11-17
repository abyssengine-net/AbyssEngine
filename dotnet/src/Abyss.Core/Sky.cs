using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A sky drawn behind everything a camera sees, where its clear color would show: a color straight
/// up, one at the horizon and one straight down, blended by how high the camera looks, and a glow
/// toward each directional light. Colors are sRGB and drawn as given, so a fog of the horizon's color
/// fades the far world into the sky; the glow is the fog's (<see cref="CameraFog.SunColor"/>), so a
/// sky and a fog given the same glow glow alike. Mapped as the camera maps its materials, whatever
/// its Tonemapping.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::sky::CameraSky</c> is, 60 bytes.</remarks>
/// <param name="Top">The color straight up.</param>
/// <param name="Horizon">The color at the horizon.</param>
/// <param name="Bottom">The color straight down.</param>
/// <param name="SunColor">What it glows looking toward a directional light, alpha how strongly; nothing for no glow.</param>
/// <param name="SunExponent">How tight the glow is: higher, smaller; 1 or more.</param>
/// <param name="HorizonReach">How far above and below the horizon its color reaches, in degrees, from 1 to 90: past it the sky is the top's color or the bottom's.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CameraSky(Vector3 Top, Vector3 Horizon, Vector3 Bottom, Vector4 SunColor, float SunExponent, float HorizonReach)
{
    /// <summary>A sky from <paramref name="top"/> through <paramref name="horizon"/> to <paramref name="bottom"/>, the horizon's color reaching <paramref name="reach"/> degrees, no glow.</summary>
    public static CameraSky Gradient(Vector3 top, Vector3 horizon, Vector3 bottom, float reach = 45f) =>
        new(top, horizon, bottom, Vector4.Zero, 8f, reach);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Gives a camera of the game's — a scene's camera — the sky <paramref name="sky"/> says, or
    /// takes its sky away for null, its clear color showing again. Writes nothing where it has that
    /// sky already, so it may be asked every frame: a sky going from day to dusk, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidSky"/> for an entity that is no camera, a horizon reaching less
    /// than a degree or past 90, a glow's exponent below 1, or a number that is not one.
    /// </exception>
    public void SetSky(ulong camera, CameraSky? sky)
    {
        ThrowIfDisposed();

        if (sky is CameraSky asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_sky(_handle, camera, &asked), nameof(AbyssFfi.abyss_camera_set_sky));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_sky(_handle, camera, null), nameof(AbyssFfi.abyss_camera_set_sky));
        }
    }

    /// <summary>The sky a camera of the game's has; null where it has none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidSky"/> for an entity that is no camera.</exception>
    public CameraSky? SkyOf(ulong camera)
    {
        ThrowIfDisposed();

        CameraSky sky;
        uint has;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_sky(_handle, camera, &sky, &has), nameof(AbyssFfi.abyss_camera_sky));
        return has != 0 ? sky : null;
    }
}
