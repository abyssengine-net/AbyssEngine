using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A sky drawn from a cubemap behind everything a camera sees, where its clear color would show, and
/// lighting what the camera sees: an image imported as a Cubemap, which
/// <see cref="World.LoadCubemap(ImageAddress)"/> gives. Nothing is drawn or lit until the cubemap is
/// in hand, or where the image is imported as another Texture Type.
/// </summary>
/// <param name="Image">The cubemap, as <see cref="World.LoadCubemap(ImageAddress)"/> gives it.</param>
/// <param name="Brightness">How bright it is drawn, in candela per square meter: about 1,000 for a clear day at a camera's own exposure.</param>
/// <param name="Turn">How far it is turned about the up axis, in degrees, as the same turn about Y turns an entity.</param>
/// <param name="LightsScene">Whether it lights what the camera sees: each surface by the sky round it, a shiny one reflecting it.</param>
/// <param name="LightIntensity">How strong the light it gives is, in candela per square meter: about 900 beside a sky drawn at 1,000.</param>
public readonly record struct CameraSkybox(
    ImageId Image,
    float Brightness = 1000f,
    float Turn = 0f,
    bool LightsScene = true,
    float LightIntensity = 900f);

/// <summary>A <see cref="CameraSkybox"/> as the engine lays it out: <c>abyss_core::skybox::CameraSkybox</c>, 24 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SkyboxLayout
{
    public ulong Image;
    public float Brightness;
    public float Turn;
    public uint LightsScene;
    public float LightIntensity;

    /// <summary>The engine's layout of <paramref name="sky"/>.</summary>
    public static SkyboxLayout Of(CameraSkybox sky) => new()
    {
        Image = sky.Image.Value,
        Brightness = sky.Brightness,
        Turn = sky.Turn,
        LightsScene = sky.LightsScene ? 1u : 0u,
        LightIntensity = sky.LightIntensity,
    };

    /// <summary>The skybox it lays out.</summary>
    public readonly CameraSkybox Skybox => new(new ImageId(Image), Brightness, Turn, LightsScene != 0, LightIntensity);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Starts loading the cubemap an image is imported as, by its key - <c>Addresses.Skies.Day</c> - and
    /// returns the id it will be known by, for a camera's <see cref="CameraSkybox"/>: its own, apart from
    /// the flat image the same file is, which a material draws.
    /// </summary>
    /// <param name="image">The key the build wrote for an addressable image.</param>
    public ImageId LoadCubemap(ImageAddress image) => LoadCubemap(PathOf(image));

    /// <summary>
    /// Starts loading the cubemap the image at <paramref name="path"/> is imported as and returns the id it
    /// will be known by. Only its import is read, the editor's or a pack's, and nothing is in it until one
    /// is in hand, or where the image is imported as another Texture Type.
    /// </summary>
    /// <param name="path">Relative to the asset root.</param>
    /// <exception cref="AbyssException">Assets are not enabled, or the path would escape the asset root.</exception>
    public ImageId LoadCubemap(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_asset_load_cubemap(_handle, path, &id), nameof(AbyssFfi.abyss_asset_load_cubemap));
        }

        return new ImageId(id);
    }

    /// <summary>
    /// Gives a camera of the game's - a scene's camera - the skybox <paramref name="sky"/> says, or takes
    /// its skybox away for null, its clear color showing again. Writes nothing where it has that skybox
    /// already, so it may be asked every frame: a sky turning slowly, say.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidSky"/> for an entity that is no camera, an image that is no cubemap
    /// <see cref="LoadCubemap(ImageAddress)"/> gave, a brightness or a light below none, or a number that is not one.
    /// </exception>
    public void SetSkybox(ulong camera, CameraSkybox? sky)
    {
        ThrowIfDisposed();

        if (sky is CameraSkybox told)
        {
            SkyboxLayout asked = SkyboxLayout.Of(told);
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_skybox(_handle, camera, &asked), nameof(AbyssFfi.abyss_camera_set_skybox));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_skybox(_handle, camera, null), nameof(AbyssFfi.abyss_camera_set_skybox));
        }
    }

    /// <summary>The skybox a camera of the game's has; null where it has none.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidSky"/> for an entity that is no camera.</exception>
    public CameraSkybox? SkyboxOf(ulong camera)
    {
        ThrowIfDisposed();

        SkyboxLayout sky;
        uint has;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_skybox(_handle, camera, &sky, &has), nameof(AbyssFfi.abyss_camera_skybox));
        return has != 0 ? sky.Skybox : null;
    }
}
