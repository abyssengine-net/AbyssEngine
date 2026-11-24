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
/// thick it is, how it absorbs and scatters light, and how the light is tinted. Its density texture
/// and that texture's offset are left out, as they take a 3D image, which the editor imports none of;
/// a game's Rust gives them.
/// </summary>
public sealed class FogVolumeEditor : ComponentEditor
{
    /// <summary>Bevy's name for the component.</summary>
    public const string Component = "FogVolume";

    /// <inheritdoc/>
    public override string Title => "Fog Volume";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.Part(Component, "fog_color", "density_factor", "absorption", "scattering", "scattering_asymmetry", "light_tint", "light_intensity") is { } fields
            ? [fields]
            : null;
}
