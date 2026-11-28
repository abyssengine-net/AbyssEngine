using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>Which kind of light a <see cref="SceneLight"/> is.</summary>
public enum LightKind : uint
{
    /// <summary>A directional light, the sun: shining one way everywhere, its strength in lux.</summary>
    Directional = 0,

    /// <summary>A point light, shining every way from where it is, its strength in lumens.</summary>
    Point = 1,

    /// <summary>A spot light, shining in a cone, its strength in lumens.</summary>
    Spot = 2,
}

/// <summary>
/// A light's color and strength, as <see cref="World.LightOf"/> reads them: a sun of 2,000 lux is
/// a bright day, 100 lux moonlight. The color is sRGB.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::lighting::SceneLight</c> is, 20 bytes.</remarks>
/// <param name="Kind">Which kind of light it is: the light's own, which <see cref="World.SetLight"/> does not change.</param>
/// <param name="Color">Its color, sRGB.</param>
/// <param name="Intensity">How strong it is: lux for a directional light, lumens for a point or a spot light.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct SceneLight(LightKind Kind, Vector3 Color, float Intensity);

/// <summary>
/// The light a camera sees everything by, from no way in particular: what keeps a shadow from
/// being black. Its color is sRGB; its brightness in candela per square meter, where 500 lights a
/// day and 50 a night.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::lighting::AmbientLighting</c> is, 16 bytes.</remarks>
/// <param name="Color">Its color, sRGB.</param>
/// <param name="Brightness">How bright it is, in candela per square meter.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct AmbientLighting(Vector3 Color, float Brightness);

public sealed unsafe partial class World
{
    /// <summary>
    /// Gives a light of the game's - a scene's directional, point or spot light - the
    /// <paramref name="color"/> (sRGB) and <paramref name="intensity"/> asked. Writes nothing where it
    /// is so already, so it may be asked every frame: a sun going down, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidLight"/> for an entity that is no light, an intensity less than
    /// nothing, or a number that is not one.
    /// </exception>
    public void SetLight(ulong light, Vector3 color, float intensity)
    {
        ThrowIfDisposed();

        SceneLight asked = new(LightKind.Directional, color, intensity);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_light_set(_handle, light, &asked), nameof(AbyssFfi.abyss_light_set));
    }

    /// <summary>A light's kind, color and strength.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidLight"/> for an entity that is no light.</exception>
    public SceneLight LightOf(ulong light)
    {
        ThrowIfDisposed();

        SceneLight read;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_light(_handle, light, &read), nameof(AbyssFfi.abyss_light));
        return read;
    }

    /// <summary>
    /// Lights what a camera of the game's sees by <paramref name="ambient"/>, or by the world's
    /// ambient light again for null. Writes nothing where it is so already, so it may be asked every
    /// frame: a night darkening, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidLight"/> for an entity that is no camera, a brightness less
    /// than nothing, or a number that is not one.
    /// </exception>
    public void SetAmbientLight(ulong camera, AmbientLighting? ambient)
    {
        ThrowIfDisposed();

        if (ambient is AmbientLighting asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_ambient(_handle, camera, &asked), nameof(AbyssFfi.abyss_camera_set_ambient));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_ambient(_handle, camera, null), nameof(AbyssFfi.abyss_camera_set_ambient));
        }
    }

    /// <summary>The ambient light a camera of the game's sees by as its own; null where it sees by the world's.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidLight"/> for an entity that is no camera.</exception>
    public AmbientLighting? AmbientLightOf(ulong camera)
    {
        ThrowIfDisposed();

        AmbientLighting ambient;
        uint own;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_ambient(_handle, camera, &ambient, &own), nameof(AbyssFfi.abyss_camera_ambient));
        return own != 0 ? ambient : null;
    }
}
