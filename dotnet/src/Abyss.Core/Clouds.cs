using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How many pixels and steps a camera's clouds are drawn with: how much they cost.</summary>
public enum CloudQuality : uint
{
    /// <summary>A sixteenth of the pixels, a quarter of them each frame in turn, and few steps: for phones.</summary>
    Low = 0,

    /// <summary>A quarter of the pixels.</summary>
    Medium = 1,

    /// <summary>A quarter of the pixels and twice the steps.</summary>
    High = 2,
}

/// <summary>
/// A band of volumetric clouds a 3D camera sees in its sky, between two altitudes over a world as
/// curved as the Earth: from below, inside or above, lit by the brightest directional light it sees
/// and by the sky around them, drifting with the wind.
/// </summary>
/// <remarks>
/// The textures the clouds are made of are kept as they are: a camera's own 3D noise or weather
/// texture is chosen in the Inspector. The color is sRGB. Laid out as
/// <c>abyss_core::clouds::CameraClouds</c>, 72 bytes.
/// </remarks>
/// <param name="Coverage">How much of the sky is cloud, from 0 (clear) to 1 (overcast).</param>
/// <param name="Density">How thick each cloud is: 1 a fair-weather cloud, higher hiding more of what is behind it; above 0.</param>
/// <param name="CloudType">What the clouds are like, from 0 (flat sheets) to 1 (towering heaps).</param>
/// <param name="Bottom">The band's bottom, in meters above the world's zero; 0 or more.</param>
/// <param name="Top">The band's top, in meters above the world's zero: above the bottom, and at most 100,000.</param>
/// <param name="Wind">Where the wind blows the clouds, in meters a second along X and Z.</param>
/// <param name="ShapeSize">How large the billows are, in meters before the shape noise repeats; above 0.</param>
/// <param name="DetailSize">How large the frayed edges are, in meters before the detail noise repeats; above 0.</param>
/// <param name="Erosion">How much the detail noise frays the edges, from 0 (smooth) to 1.</param>
/// <param name="WeatherSize">How far the weather reaches before it repeats, in meters: where clouds gather and where the sky is clear; above 0.</param>
/// <param name="Color">The clouds' color, tinting the light they scatter.</param>
/// <param name="SilverLining">How brightly their edges glow looking toward the sun, from 0 to 1.</param>
/// <param name="ShadowStrength">How dark their shadows on the ground are, from 0 (none) to 1 (as dark as the cloud above is thick).</param>
/// <param name="FadeDistance">How far away the clouds have thinned out into the sky, in meters; above 0.</param>
/// <param name="Quality">How many pixels and steps they are drawn with.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CameraClouds(
    float Coverage,
    float Density,
    float CloudType,
    float Bottom,
    float Top,
    Vector2 Wind,
    float ShapeSize,
    float DetailSize,
    float Erosion,
    float WeatherSize,
    Vector3 Color,
    float SilverLining,
    float ShadowStrength,
    float FadeDistance,
    CloudQuality Quality)
{
    /// <summary>The clouds a camera is given in the editor: fair-weather heaps from 1,500 to 4,000 meters, a little under half the sky.</summary>
    public static CameraClouds Default { get; } =
        new(0.45f, 1f, 0.75f, 1500f, 4000f, new Vector2(8f, 3f), 9000f, 700f, 0.45f, 40000f, Vector3.One, 0.6f, 0.6f, 40000f, CloudQuality.Medium);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Gives a camera of the game's - a scene's camera - the clouds <paramref name="clouds"/> says,
    /// keeping the textures they have, or takes its clouds away for null. Writes nothing where it
    /// has those clouds already, so it may be asked every frame: a sky clouding over, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidClouds"/> for an entity that is no camera, a share outside 0 to
    /// 1, a density, size or fade distance not above 0, a top not above the bottom, a band below 0 or
    /// above 100,000 meters, a quality that names none, or a number that is not one.
    /// </exception>
    public void SetClouds(ulong camera, CameraClouds? clouds)
    {
        ThrowIfDisposed();

        if (clouds is CameraClouds asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_clouds(_handle, camera, &asked));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_clouds(_handle, camera, null));
        }
    }

    /// <summary>The clouds a camera of the game's has; null where it has none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidClouds"/> for an entity that is no camera.</exception>
    public CameraClouds? CloudsOf(ulong camera)
    {
        ThrowIfDisposed();

        CameraClouds clouds;
        uint has;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_clouds(_handle, camera, &clouds, &has));
        return has != 0 ? clouds : null;
    }
}
