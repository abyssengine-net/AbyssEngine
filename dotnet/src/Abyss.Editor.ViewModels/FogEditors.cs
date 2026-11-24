namespace Abyss.Editor.ViewModels;

/// <summary>
/// Bevy's <c>VolumetricFog</c>, the fog a 3D camera draws by marching rays through the air, shown as
/// its fields are; offered only to a 3D camera.
/// </summary>
public sealed class VolumetricFogEditor : ComponentEditor
{
    /// <summary>Bevy's name for the component.</summary>
    public const string Component = "VolumetricFog";

    /// <summary>Bevy's 3D camera, which alone draws volumetric fog.</summary>
    private const string Camera3d = "Camera3d";

    /// <inheritdoc/>
    public override string Title => "Volumetric Fog";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override string? WhyNotAdd(string component, IReadOnlySet<string> carried) =>
        carried.Contains(Camera3d) ? null : "Only a 3D camera draws volumetric fog";
}

/// <summary>
/// Bevy's <c>FogVolume</c>, a box of fog a unit across sized by its entity's scale: its color, how
/// thick it is and where, from a 3D texture's red, how it absorbs and scatters light, and how the light
/// is tinted. Its density texture is kept by its file, as a sprite keeps its image, and only an image
/// imported as a 3D texture is offered or taken.
/// </summary>
public sealed class FogVolumeEditor : ComponentEditor
{
    /// <summary>Bevy's name for the component.</summary>
    public const string Component = "FogVolume";

    /// <summary>Where a Fog Volume keeps its density texture among its choices: the field Bevy names it by.</summary>
    public const string DensityTexture = "density_texture";

    /// <inheritdoc/>
    public override string Title => "Fog Volume";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.Part(Component, "fog_color", "density_factor") is { } thick
        && rows.ChoiceOf(Component, DensityTexture) is { } texture
        && rows.Part(Component, "density_texture_offset", "absorption", "scattering", "scattering_asymmetry", "light_tint", "light_intensity") is { } light
            ? [thick, new SpriteImageRow(texture, "Density Texture", "None", "Thicker where its red is brighter, stretched across the box: drop an image imported as a 3D texture here, or pick one of the project's with the button", offersShapes: false, volumes: true), light]
            : null;
}
