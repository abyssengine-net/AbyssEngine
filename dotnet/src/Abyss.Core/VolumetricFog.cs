using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Fog a 3D camera draws by marching rays through the air: it shows inside each <see cref="FogVolume"/>
/// it sees, lit by the light all round and by each volumetric light, in shafts where it casts
/// shadows. Colors are sRGB with alpha.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::volumetric::CameraVolumetricFog</c> is, 28 bytes.</remarks>
/// <param name="AmbientColor">The color of the light the fog is lit by all round.</param>
/// <param name="AmbientIntensity">How bright that light is; 0 where a skybox lights the scene alone.</param>
/// <param name="Jitter">How far each ray starts off from where it would, at random, in meters; bands the fog less under temporal antialiasing.</param>
/// <param name="StepCount">How many steps each ray takes, from 1 to <see cref="MostSteps"/>: more is smoother and slower.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CameraVolumetricFog(Vector4 AmbientColor, float AmbientIntensity, float Jitter, uint StepCount)
{
    /// <summary>The most steps a ray may take.</summary>
    public const uint MostSteps = 1024;

    /// <summary>Bevy's own: white light all round at 0.1, no jitter, 64 steps.</summary>
    public static CameraVolumetricFog Default { get; } = new(Vector4.One, 0.1f, 0f, 64);
}

/// <summary>
/// A box of fog a unit across, placed, turned and sized by its entity's transform, which a camera with
/// <see cref="CameraVolumetricFog"/> draws. Colors are sRGB with alpha.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::volumetric::FogVolumeSettings</c> is, 52 bytes.</remarks>
/// <param name="Color">The fog's color, which it shows only where light falls on it.</param>
/// <param name="Density">How thick it is, from 0.</param>
/// <param name="Absorption">How much of the light it absorbs, from 0 to 1: more is darker.</param>
/// <param name="Scattering">How much of the light it scatters, from 0 to 1.</param>
/// <param name="ScatteringAsymmetry">How much of what it scatters goes on toward the camera, between -1 and 1: more makes shafts brighter looking toward the light.</param>
/// <param name="LightTint">A color the light is tinted.</param>
/// <param name="LightIntensity">How much brighter the light is made, from 0; 1 leaves it as it is.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct FogVolume(Vector4 Color, float Density, float Absorption, float Scattering, float ScatteringAsymmetry, Vector4 LightTint, float LightIntensity)
{
    /// <summary>Bevy's own: white, a density of 0.1, absorption and scattering 0.3, asymmetry 0.5, the light untinted.</summary>
    public static FogVolume Default { get; } = new(Vector4.One, 0.1f, 0.3f, 0.3f, 0.5f, Vector4.One, 1f);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Gives a 3D camera of the game's volumetric fog as <paramref name="fog"/> says, or takes it off
    /// for null. Writes nothing where it has that fog already, so it may be asked every frame. A game
    /// built for WebGL2 draws none.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidFog"/> for an entity that is no 3D camera, or a fog with a step
    /// count of 0 or past <see cref="CameraVolumetricFog.MostSteps"/>, an ambient intensity or jitter
    /// below 0, or a number that is not one.
    /// </exception>
    public void SetVolumetricFog(ulong camera, CameraVolumetricFog? fog)
    {
        ThrowIfDisposed();

        if (fog is CameraVolumetricFog asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_volumetric_fog(_handle, camera, &asked), nameof(AbyssFfi.abyss_camera_set_volumetric_fog));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_volumetric_fog(_handle, camera, null), nameof(AbyssFfi.abyss_camera_set_volumetric_fog));
        }
    }

    /// <summary>A 3D camera's volumetric fog; null where it has none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidFog"/> for an entity that is no 3D camera.</exception>
    public CameraVolumetricFog? VolumetricFogOf(ulong camera)
    {
        ThrowIfDisposed();

        CameraVolumetricFog fog;
        uint fogged;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_volumetric_fog(_handle, camera, &fog, &fogged), nameof(AbyssFfi.abyss_camera_volumetric_fog));
        return fogged != 0 ? fog : null;
    }

    /// <summary>
    /// Makes an entity a box of fog as <paramref name="volume"/> says, or takes its fog away for null.
    /// A density texture its Rust gave it stays. Writes nothing where it is that fog already, so it may
    /// be asked every frame: fog thickening as a storm comes, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.EntityNotFound"/> for an entity that is not there, and
    /// <see cref="AbyssStatus.InvalidFog"/> for a density or light intensity below 0, an absorption or
    /// scattering outside 0 to 1, an asymmetry not between -1 and 1, or a number that is not one.
    /// </exception>
    public void SetFogVolume(ulong entity, FogVolume? volume)
    {
        ThrowIfDisposed();

        if (volume is FogVolume asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_fog_volume_set(_handle, entity, &asked), nameof(AbyssFfi.abyss_fog_volume_set));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_fog_volume_set(_handle, entity, null), nameof(AbyssFfi.abyss_fog_volume_set));
        }
    }

    /// <summary>An entity's box of fog; null where it is none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.EntityNotFound"/> for an entity that is not there.</exception>
    public FogVolume? FogVolumeOf(ulong entity)
    {
        ThrowIfDisposed();

        FogVolume volume;
        uint isOne;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_fog_volume(_handle, entity, &volume, &isOne), nameof(AbyssFfi.abyss_fog_volume));
        return isOne != 0 ? volume : null;
    }
}
