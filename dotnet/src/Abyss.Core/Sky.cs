using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A sky drawn behind everything a camera sees, where its clear color would show: a color straight
/// up, one at the horizon and one straight down, blended by view height, plus a glow toward each
/// directional light.
/// </summary>
/// <remarks>
/// Colors are sRGB and drawn as given, so a fog in the horizon's color fades the distance into the
/// sky; the glow is the fog's (<see cref="CameraFog.SunColor"/>), so a sky and a fog with the same
/// glow match. It is tone-mapped as the camera tone-maps its materials, whatever its Tonemapping.
/// Under a sun going through the air (<see cref="LightSun.ThroughTheAir"/>) the colors darken as it
/// sets, never below themselves times <see cref="Night"/>, and the stars come out as it gets dark.
/// Laid out as <c>abyss_core::sky::CameraSky</c>, 76 bytes.
/// </remarks>
/// <param name="Top">The color straight up.</param>
/// <param name="Horizon">The color at the horizon.</param>
/// <param name="Bottom">The color straight down.</param>
/// <param name="SunColor">The glow's color when looking toward a directional light, alpha its strength; transparent for none.</param>
/// <param name="SunExponent">How tight the glow is: higher is smaller; 1 or more.</param>
/// <param name="HorizonReach">How far above and below the horizon its color reaches, in degrees from 1 to 90; beyond it the sky is the top or bottom color.</param>
/// <param name="Night">How much of the three colors is left at night, when no sunlight reaches the air, sRGB; black for a black night.</param>
/// <param name="Stars">How bright the stars are where no sunlight reaches the air, as the colors are drawn; 0 draws none.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CameraSky(Vector3 Top, Vector3 Horizon, Vector3 Bottom, Vector4 SunColor, float SunExponent, float HorizonReach, Vector3 Night, float Stars)
{
    /// <summary>How much of a sky's colors is left at night at first, sRGB: with the default colors, a navy top and a blue-grey horizon.</summary>
    public static Vector3 DefaultNight => new(0.20f, 0.23f, 0.33f);

    /// <summary>A sky from <paramref name="top"/> through <paramref name="horizon"/> to <paramref name="bottom"/>, the horizon's color reaching <paramref name="reach"/> degrees, no glow, the <see cref="DefaultNight"/> and stars of brightness 1.</summary>
    public static CameraSky Gradient(Vector3 top, Vector3 horizon, Vector3 bottom, float reach = 45f) =>
        new(top, horizon, bottom, Vector4.Zero, 8f, reach, DefaultNight, 1f);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Gives a camera of the game's - a scene's camera - the sky <paramref name="sky"/> says, or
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
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_sky(_handle, camera, &asked));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_sky(_handle, camera, null));
        }
    }

    /// <summary>The sky a camera of the game's has; null where it has none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidSky"/> for an entity that is no camera.</exception>
    public CameraSky? SkyOf(ulong camera)
    {
        ThrowIfDisposed();

        CameraSky sky;
        uint has;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_sky(_handle, camera, &sky, &has));
        return has != 0 ? sky : null;
    }
}
