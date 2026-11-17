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
/// How far a camera sees through the air: what it fogs to, how fast, and the glow it takes toward the
/// sun — <c>CameraFog.Linear(sky, 96f, 128f)</c> hides the edge of a world drawn to 128 meters in the
/// sky's color. Colors are sRGB with alpha, alpha how much fog there is at its thickest. Materials
/// are fogged; the sky behind them is not, so a fog the sky's color makes the two one. A camera's
/// <see cref="CameraSky"/> is mapped as its materials are, so a fog of its horizon's color is the sky
/// whatever the camera's Tonemapping; the window's clear color is mapped only by a camera in HDR, so
/// a fog of the clear color's shows darker on one that is not and tone-maps, as Bevy's start out
/// doing, unless its Tonemapping is None.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::render::CameraFog</c> is, 52 bytes.</remarks>
/// <param name="Color">What it fogs to.</param>
/// <param name="SunColor">What it glows looking toward a directional light; nothing for no glow.</param>
/// <param name="SunExponent">How tight the glow is: higher, smaller.</param>
/// <param name="Falloff">How it thickens.</param>
/// <param name="Start">Where a linear fog starts, in meters from the camera.</param>
/// <param name="End">Where a linear fog is whole.</param>
/// <param name="Density">How fast an exponential fog thickens.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CameraFog(Vector4 Color, Vector4 SunColor, float SunExponent, FogFalloff Falloff, float Start, float End, float Density)
{
    /// <summary>A fog of <paramref name="color"/> from <paramref name="start"/> meters to whole at <paramref name="end"/>, no glow.</summary>
    public static CameraFog Linear(Vector4 color, float start, float end) => new(color, Vector4.Zero, 8f, FogFalloff.Linear, start, end, 0f);

    /// <summary>A fog of <paramref name="color"/> thickening by <paramref name="density"/>, squared for mist that is clear near, no glow.</summary>
    public static CameraFog Exponential(Vector4 color, float density, bool squared = false) =>
        new(color, Vector4.Zero, 8f, squared ? FogFalloff.ExponentialSquared : FogFalloff.Exponential, 0f, 0f, density);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Fogs a camera of the game's — a scene's camera — as <paramref name="fog"/> says, or clears it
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
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_fog(_handle, camera, &asked), nameof(AbyssFfi.abyss_camera_set_fog));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_fog(_handle, camera, null), nameof(AbyssFfi.abyss_camera_set_fog));
        }
    }

    /// <summary>How a camera of the game's is fogged; null where it is not.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidFog"/> for an entity that is no camera.</exception>
    public CameraFog? FogOf(ulong camera)
    {
        ThrowIfDisposed();

        CameraFog fog;
        uint fogged;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_fog(_handle, camera, &fog, &fogged), nameof(AbyssFfi.abyss_camera_fog));
        return fogged != 0 ? fog : null;
    }
}
