namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's <c>Sky</c>, a gradient drawn behind everything a 3D camera sees, shown as its fields
/// are; offered only to a 3D camera, and not to one drawing a <see cref="SkyboxEditor.Component"/>.
/// </summary>
public sealed class SkyEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Sky";

    /// <inheritdoc/>
    public override string Title => "Sky";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    /// <remarks>
    /// A sky drawn over a skybox covers it whole (<c>abyss-core/src/sky.rs</c>, its notes), so one
    /// camera draws one or the other.
    /// </remarks>
    protected internal override string? WhyNotAdd(string component, IReadOnlySet<string> carried) =>
        SkyboxEditor.WhyNoSky(carried, SkyboxEditor.Component, "Skybox");
}

/// <summary>
/// The engine's <c>Skybox</c>: the image imported as a Cubemap a 3D camera draws behind everything it
/// sees, how bright, turned how far about the up axis, and whether and how strongly it lights what
/// the camera sees. Kept by its file, as a sprite keeps its image, and only an image imported as a
/// Cubemap is offered or taken.
/// </summary>
public sealed class SkyboxEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Skybox";

    /// <summary>Where a Skybox keeps its image among its choices, as a sprite keeps its own.</summary>
    public const string Image = "image";

    /// <summary>Bevy's 3D camera, which alone draws a sky.</summary>
    private const string Camera3d = "Camera3d";

    /// <inheritdoc/>
    public override string Title => "Skybox";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.ChoiceOf(Component, Image) is { } image
        && rows.Numbers(Component, "brightness", "Brightness") is { } brightness
        && rows.Numbers(Component, "turn", "Turn") is { } turn
        && rows.Numbers(Component, "lights_scene", "Lights the Scene") is { } lights
        && rows.Numbers(Component, "light_intensity", "Light Intensity") is { } intensity
            ? [new SpriteImageRow(image, "Image", "None", "The sky it draws: drop an image imported as a Cubemap here, or pick one of the project's with the button", offersShapes: false, cubemaps: true), brightness, turn, lights, intensity]
            : null;

    /// <inheritdoc/>
    protected internal override string? WhyNotAdd(string component, IReadOnlySet<string> carried) =>
        WhyNoSky(carried, SkyEditor.Component, "Sky");

    /// <summary>
    /// Why a sky cannot be put on an entity carrying <paramref name="carried"/>: it is no 3D camera, or
    /// it draws <paramref name="other"/>, the other kind, already. Null where it can.
    /// </summary>
    internal static string? WhyNoSky(IReadOnlySet<string> carried, string other, string otherTitle) =>
        !carried.Contains(Camera3d) ? "Only a 3D camera draws a sky"
        : carried.Contains(other) ? $"It draws a {otherTitle} already: remove it first"
        : null;
}
