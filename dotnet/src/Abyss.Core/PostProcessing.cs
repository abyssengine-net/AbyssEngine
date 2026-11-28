using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How a bloom's glow is put on the picture.</summary>
public enum BloomComposite : uint
{
    /// <summary>Mixed in, the picture giving up as much as the glow adds: natural, everything a little soft.</summary>
    EnergyConserving = 0,

    /// <summary>Added on top: only what glows changes, which with a threshold is only what is brighter than it.</summary>
    Additive = 1,
}

/// <summary>
/// A camera's bloom: what is bright spreads a glow round it, as light does in an eye or a lens. It
/// draws in HDR, so what is brighter than white - a sun drawn ten times white, a torch's flame -
/// glows, and with a <see cref="Threshold"/> of 1 only that does. Bevy's <c>Bloom</c>, field for field;
/// <see cref="Natural"/> is its default.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::post::CameraBloom</c> is, 40 bytes.</remarks>
/// <param name="Intensity">How much of the glow is put on, nothing or more: 0.15 natural, 0.05 old-school.</param>
/// <param name="LowFrequencyBoost">How much more of its widest spread is put on, nothing or more.</param>
/// <param name="LowFrequencyBoostCurvature">How quickly that boost falls off toward the narrowest, from 0 to 1.</param>
/// <param name="HighPassFrequency">How much of the narrowest is kept, from 0 to 1.</param>
/// <param name="Threshold">How bright a pixel must be to glow, nothing or more; 0 for every pixel.</param>
/// <param name="ThresholdSoftness">How softly a pixel near the threshold starts to glow, from 0 to 1.</param>
/// <param name="Composite">How the glow is put on.</param>
/// <param name="MaxMipDimension">The largest of the pictures the glow is spread over, in pixels: larger is finer and dearer.</param>
/// <param name="Scale">How far it spreads across and up, each more than nothing; 1 and 1 round, wider across for a lens's streak.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CameraBloom(
    float Intensity,
    float LowFrequencyBoost,
    float LowFrequencyBoostCurvature,
    float HighPassFrequency,
    float Threshold,
    float ThresholdSoftness,
    BloomComposite Composite,
    uint MaxMipDimension,
    Vector2 Scale)
{
    /// <summary>Bevy's default: every pixel spreading a little, mixed in, as an eye sees.</summary>
    public static CameraBloom Natural { get; } = new(0.15f, 0.7f, 0.95f, 1f, 0f, 0f, BloomComposite.EnergyConserving, 512, Vector2.One);

    /// <summary>Bevy's old-school bloom: only what is bright, added on top.</summary>
    public static CameraBloom OldSchool { get; } = new(0.05f, 0.7f, 0.95f, 1f, 0.6f, 0.2f, BloomComposite.Additive, 512, Vector2.One);

    /// <summary>Bevy's anamorphic bloom: <see cref="Natural"/> stretched four times across, a lens's streak.</summary>
    public static CameraBloom Anamorphic { get; } = Natural with { MaxMipDimension = 1024, Scale = new Vector2(4f, 1f) };

    /// <summary>Bevy's screen blur: the whole picture blurred, as for a menu over the game.</summary>
    public static CameraBloom ScreenBlur { get; } = new(1f, 0f, 0f, 1f / 3f, 0f, 0f, BloomComposite.EnergyConserving, 512, Vector2.One);
}

/// <summary>How a depth of field blurs what is out of focus.</summary>
public enum DepthOfFieldMode : uint
{
    /// <summary>A plain blur: cheaper.</summary>
    Gaussian = 0,

    /// <summary>A lens's blur, each bright point a disc of light: finer and dearer.</summary>
    Bokeh = 1,
}

/// <summary>
/// A camera's depth of field: what is <see cref="FocalDistance"/> away is sharp, and nearer and
/// farther blurs, as through a lens - the more, the lower its <see cref="ApertureFStops"/>. Bevy's
/// <c>DepthOfField</c>, field for field. A perspective camera's alone, and not drawn in WebGL2.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::post::CameraDepthOfField</c> is, 24 bytes.</remarks>
/// <param name="Mode">How it blurs.</param>
/// <param name="FocalDistance">How far away what is sharp is, in meters, more than nothing.</param>
/// <param name="SensorHeight">The height of the camera's sensor, in meters, which with the field of view is its focal length: 0.01866, a film camera's, is Bevy's.</param>
/// <param name="ApertureFStops">The lens's f-number, more than nothing: the lower, the less is sharp.</param>
/// <param name="MaxCircleOfConfusionDiameter">The widest a blur is, in pixels, nothing or more.</param>
/// <param name="MaxDepth">The farthest anything counts as, in meters, more than nothing or infinity: where the sky is, which is farther than anything.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CameraDepthOfField(
    DepthOfFieldMode Mode,
    float FocalDistance,
    float SensorHeight,
    float ApertureFStops,
    float MaxCircleOfConfusionDiameter,
    float MaxDepth)
{
    /// <summary>
    /// Sharp at <paramref name="distance"/> meters through a lens of <paramref name="fStops"/>, on
    /// Bevy's film sensor, blurring at most 64 pixels, the sky as far as <paramref name="farthest"/>.
    /// </summary>
    public static CameraDepthOfField Focused(float distance, float fStops = 1f, DepthOfFieldMode mode = DepthOfFieldMode.Gaussian, float farthest = float.PositiveInfinity) =>
        new(mode, distance, 0.01866f, fStops, 64f, farthest);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Gives a camera of the game's the bloom <paramref name="bloom"/> says, drawing it in HDR, or
    /// takes its bloom away for null (it goes on drawing in HDR). Writes nothing where it has that
    /// bloom already, so it may be asked every frame.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for an entity that is no camera, a strength,
    /// boost or threshold below nothing, a high pass or softness outside 0 to 1, a composite there
    /// is none of, a largest picture of no pixels, a spread of nothing, or a number that is not one.
    /// </exception>
    public void SetBloom(ulong camera, CameraBloom? bloom)
    {
        ThrowIfDisposed();

        if (bloom is CameraBloom asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_bloom(_handle, camera, &asked), nameof(AbyssFfi.abyss_camera_set_bloom));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_bloom(_handle, camera, null), nameof(AbyssFfi.abyss_camera_set_bloom));
        }
    }

    /// <summary>A camera of the game's bloom; null where it has none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidCameraEffect"/> for an entity that is no camera.</exception>
    public CameraBloom? BloomOf(ulong camera)
    {
        ThrowIfDisposed();

        CameraBloom bloom;
        uint has;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_bloom(_handle, camera, &bloom, &has), nameof(AbyssFfi.abyss_camera_bloom));
        return has != 0 ? bloom : null;
    }

    /// <summary>
    /// Gives a camera of the game's the depth of field <paramref name="depth"/> says, or takes it
    /// away for null. Writes nothing where it has that depth of field already, so it may be asked
    /// every frame: focused on what the player looks at, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for an entity that is no camera, a mode there is
    /// none of, a focal distance, sensor, f-number or farthest depth of nothing or less, a widest blur
    /// below nothing, or a number that is not one but the farthest depth's infinity.
    /// </exception>
    public void SetDepthOfField(ulong camera, CameraDepthOfField? depth)
    {
        ThrowIfDisposed();

        if (depth is CameraDepthOfField asked)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_depth_of_field(_handle, camera, &asked), nameof(AbyssFfi.abyss_camera_set_depth_of_field));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_depth_of_field(_handle, camera, null), nameof(AbyssFfi.abyss_camera_set_depth_of_field));
        }
    }

    /// <summary>A camera of the game's depth of field; null where it has none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidCameraEffect"/> for an entity that is no camera.</exception>
    public CameraDepthOfField? DepthOfFieldOf(ulong camera)
    {
        ThrowIfDisposed();

        CameraDepthOfField depth;
        uint has;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_depth_of_field(_handle, camera, &depth, &has), nameof(AbyssFfi.abyss_camera_depth_of_field));
        return has != 0 ? depth : null;
    }
}
