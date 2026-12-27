using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A directional light seen in the sky as the sun: a glaring disk where its light comes from, in the
/// sky of every 3D camera with a <see cref="CameraSky"/> that sees the light.
/// </summary>
/// <remarks>
/// Hills and buildings hide the disk and its glare, and clouds and volumetric fog cover them. The
/// disk is as bright as the light, far brighter than the sky. A camera with a skybox and no Sky draws
/// none. Through the air, the sun reddens and dims near the horizon and is gone below it, and the
/// scene's light, the sky, the clouds and the fog follow it; the light's color and brightness are
/// the sun's straight overhead. Shafts of its light fan out through gaps in the clouds and around
/// hills and buildings in front of it. A light is a sun or a <see cref="LightMoon">moon</see>, not
/// both. Laid out as <c>abyss_core::sun::LightSun</c>, 20 bytes.
/// </remarks>
/// <param name="DiskSize">How wide the disk is across, in degrees: above 0 and at most 90. The real sun is 0.53.</param>
/// <param name="DiskBrightness">How bright the disk is, times the light's own brightness: 0 or more, 0 drawing no disk.</param>
/// <param name="Glare">How bright the glare around the disk is, times the disk's light: 0 or more, 0 drawing none.</param>
/// <param name="ThroughTheAir">Whether its light reddens near the horizon and is gone below it.</param>
/// <param name="Shafts">How strong the light shafts around what hides the sun are: 0 or more, 0 drawing none.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct LightSun(float DiskSize, float DiskBrightness, float Glare, bool ThroughTheAir, float Shafts)
{
    /// <summary>The sun a light is made in the editor: the real sun's size, as bright as its light, glaring, through the air, with shafts.</summary>
    public static LightSun Default { get; } = new(0.53f, 1f, 1f, true, 1f);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Makes a directional light of the game's - a scene's directional light - the sun
    /// <paramref name="sun"/> says, or no sun for null. Writes nothing where it is so already, so it
    /// may be asked every frame: a disk swelling as the sun sets, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidLight"/> for an entity that is no directional light, a light
    /// that is a moon, a disk not wider than nothing or wider than 90 degrees, a brightness, a glare or shafts less than
    /// nothing, or a number that is not one.
    /// </exception>
    public void SetSun(ulong light, LightSun? sun)
    {
        ThrowIfDisposed();

        if (sun is LightSun asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_light_set_sun(_handle, light, &asked));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_light_set_sun(_handle, light, null));
        }
    }

    /// <summary>The sun a directional light of the game's is; null where it is none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidLight"/> for an entity that is no directional light.</exception>
    public LightSun? SunOf(ulong light)
    {
        ThrowIfDisposed();

        LightSun sun;
        uint isSun;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_light_sun(_handle, light, &sun, &isSun));
        return isSun != 0 ? sun : null;
    }
}
