using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A directional light seen in the sky as the moon: a disk where its light comes from, lit as the
/// brightest sun lights it, in the sky of every 3D camera with a <see cref="CameraSky"/> that sees
/// the light.
/// </summary>
/// <remarks>
/// The disk is drawn as the sky's colors are, not by the camera's exposure, and only where it is
/// brighter than the sky: pale by day, bright at night, its dark part faint and hiding the stars.
/// It is drawn in its own <see cref="Color"/>; the light's color lights the scene alone, so a white
/// moon may light the night blue. A moon opposite the brightest sun is full, one beside it new; with
/// no sun it is full. The scene is lit by the light times how much of the moon is lit, so the
/// light's brightness is the full moon's. Through the air, it reddens and dims near the horizon and
/// is gone below it. A light is a sun or a moon, not both.
/// </remarks>
/// <param name="DiskSize">How wide the disk is across, in degrees: above 0 and at most 90. The real moon is 0.52.</param>
/// <param name="DiskBrightness">How bright the disk's lit part is, in its <paramref name="Color"/>, as the sky's colors are drawn: 0 or more, 0 drawing no disk.</param>
/// <param name="Color">The disk's color, sRGB: white for the real moon's.</param>
/// <param name="ThroughTheAir">Whether its light reddens near the horizon and is gone below it.</param>
public readonly record struct LightMoon(float DiskSize, float DiskBrightness, Vector3 Color, bool ThroughTheAir)
{
    /// <summary>The moon a light is made in the editor: the real moon's size, white and twice as bright as white, through the air.</summary>
    public static LightMoon Default { get; } = new(0.52f, 2f, Vector3.One, true);
}

/// <summary>A <see cref="LightMoon"/> as the engine lays it out: <c>abyss_core::moon::LightMoon</c>, 24 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MoonLayout
{
    public float DiskSize;
    public float DiskBrightness;
    public Vector3 Color;
    public byte ThroughTheAir;

    /// <summary>The engine's layout of <paramref name="moon"/>.</summary>
    public static MoonLayout Of(LightMoon moon) => new()
    {
        DiskSize = moon.DiskSize,
        DiskBrightness = moon.DiskBrightness,
        Color = moon.Color,
        ThroughTheAir = moon.ThroughTheAir ? (byte)1 : (byte)0,
    };

    /// <summary>The moon it lays out.</summary>
    public readonly LightMoon Moon => new(DiskSize, DiskBrightness, Color, ThroughTheAir != 0);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Makes a directional light of the game's - a scene's directional light - the moon
    /// <paramref name="moon"/> says, or no moon for null. Writes nothing where it is so already, so it
    /// may be asked every frame: a moon swelling as it rises, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidLight"/> for an entity that is no directional light, a light
    /// that is a sun, a disk not wider than nothing or wider than 90 degrees, a brightness less than
    /// nothing, or a number that is not one.
    /// </exception>
    public void SetMoon(ulong light, LightMoon? moon)
    {
        ThrowIfDisposed();

        if (moon is LightMoon told)
        {
            MoonLayout asked = MoonLayout.Of(told);
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_light_set_moon(_handle, light, &asked));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_light_set_moon(_handle, light, null));
        }
    }

    /// <summary>The moon a directional light of the game's is; null where it is none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidLight"/> for an entity that is no directional light.</exception>
    public LightMoon? MoonOf(ulong light)
    {
        ThrowIfDisposed();

        MoonLayout moon;
        uint isMoon;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_light_moon(_handle, light, &moon, &isMoon));
        return isMoon != 0 ? moon.Moon : null;
    }
}
