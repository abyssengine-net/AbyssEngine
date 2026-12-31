using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How a camera's fog thickens with distance.</summary>
public enum FogFalloff : uint
{
    /// <summary>None at <see cref="CameraFog.Start"/>, all of it at <see cref="CameraFog.End"/>, evenly between: what hides where a world is drawn to.</summary>
    Linear = 0,

    /// <summary>Thickening faster the nearer it is, by <see cref="CameraFog.Density"/>: haze.</summary>
    Exponential = 1,

    /// <summary>Clear near, then thick: mist, water.</summary>
    ExponentialSquared = 2,
}

/// <summary>
/// How far a camera sees through the air: the color it fades to, how fast, and the glow toward the
/// sun. <c>CameraFog.Linear(sky, 96f, 128f)</c> hides the edge of a world drawn to 128 meters in the
/// sky's color.
/// </summary>
/// <remarks>
/// Colors are sRGB with alpha, alpha being how much fog there is at its thickest. Materials are
/// fogged but the sky behind them is not, so a fog in the sky's color blends the two. A camera's
/// <see cref="CameraSky"/> is tone-mapped like its materials, so a fog in the horizon's color matches
/// the sky whatever the camera's Tonemapping. The window's clear color is tone-mapped only by an HDR
/// camera, so a fog in the clear color looks darker on a camera that is not HDR and tone-maps (as
/// Bevy's cameras start out doing), unless its Tonemapping is None. Laid out as
/// <c>abyss_core::render::CameraFog</c>, 52 bytes.
/// </remarks>
/// <param name="Color">The color it fades to.</param>
/// <param name="SunColor">The glow's color when looking toward a directional light; transparent for none.</param>
/// <param name="SunExponent">How tight the glow is: higher is smaller.</param>
/// <param name="Falloff">How it thickens.</param>
/// <param name="Start">Where a linear fog starts, in meters from the camera.</param>
/// <param name="End">Where a linear fog is complete.</param>
/// <param name="Density">How fast an exponential fog thickens.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CameraFog(Color Color, Color SunColor, float SunExponent, FogFalloff Falloff, float Start, float End, float Density)
{
    /// <summary>A fog of <paramref name="color"/> from <paramref name="start"/> meters to whole at <paramref name="end"/>, no glow.</summary>
    public static CameraFog Linear(Color color, float start, float end) => new(color, Color.Transparent, 8f, FogFalloff.Linear, start, end, 0f);

    /// <summary>A fog of <paramref name="color"/> thickening by <paramref name="density"/>, squared for mist that is clear near, no glow.</summary>
    public static CameraFog Exponential(Color color, float density, bool squared = false) =>
        new(color, Color.Transparent, 8f, squared ? FogFalloff.ExponentialSquared : FogFalloff.Exponential, 0f, 0f, density);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Fogs a camera of the game's - a scene's camera - as <paramref name="fog"/> says, or clears it
    /// of fog for null. Writes nothing where it is fogged so already, so it may be asked every frame:
    /// a fog that turns blue as the camera goes under water, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidFog"/> for an entity that is no camera, or a fog that fogs
    /// nothing: a linear one whose end is not past its start or that starts behind the camera, a
    /// density not more than nothing, or a number that is not one.
    /// </exception>
    public void SetFog(ulong camera, CameraFog? fog)
    {
        ThrowIfDisposed();

        if (fog is CameraFog asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_fog(_handle, camera, &asked));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_fog(_handle, camera, null));
        }
    }

    /// <summary>How a camera of the game's is fogged; null where it is not.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidFog"/> for an entity that is no camera.</exception>
    public CameraFog? FogOf(ulong camera)
    {
        ThrowIfDisposed();

        CameraFog fog;
        uint fogged;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_fog(_handle, camera, &fog, &fogged));
        return fogged != 0 ? fog : null;
    }
}
