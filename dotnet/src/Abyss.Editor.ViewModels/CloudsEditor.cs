namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's <c>Clouds</c>, a band of volumetric clouds a 3D camera draws in its sky: how much
/// of the sky they cover and how thick, where the band lies, the wind, their shape, their light and
/// their quality. Its textures are kept by their files, as a sprite keeps its image: the shape's and
/// the detail's take only an image imported as a 3D texture, the weather's any flat one. Offered
/// only to a 3D camera.
/// </summary>
public sealed class CloudsEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Clouds";

    /// <summary>Where Clouds keep the 3D texture their billows are made of, among their choices.</summary>
    public const string ShapeTexture = "shape_texture";

    /// <summary>Where Clouds keep the 3D texture that frays their edges, among their choices.</summary>
    public const string DetailTexture = "detail_texture";

    /// <summary>Where Clouds keep the flat texture that says where they gather, among their choices.</summary>
    public const string WeatherTexture = "weather_texture";

    /// <summary>Bevy's 3D camera, which alone draws clouds.</summary>
    private const string Camera3d = "Camera3d";

    /// <inheritdoc/>
    public override string Title => "Clouds";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.Part(Component, "coverage", "density", "cloud_type", "bottom", "top", "wind") is { } sky
        && rows.Part(Component, "shape_size") is { } shapeSize
        && rows.ChoiceOf(Component, ShapeTexture) is { } shape
        && rows.Part(Component, "detail_size", "erosion") is { } detailSize
        && rows.ChoiceOf(Component, DetailTexture) is { } detail
        && rows.Part(Component, "weather_size") is { } weatherSize
        && rows.ChoiceOf(Component, WeatherTexture) is { } weather
        && rows.Part(Component, "color", "silver_lining", "shadow_strength", "fade_distance", "quality") is { } look
            ?
            [
                sky,
                shapeSize,
                new SpriteImageRow(shape, "Shape Texture", "Built-in", "The billows, from its red: an image imported as a 3D texture", offersShapes: false, volumes: true),
                detailSize,
                new SpriteImageRow(detail, "Detail Texture", "Built-in", "What frays their edges, from its red: an image imported as a 3D texture", offersShapes: false, volumes: true),
                weatherSize,
                new SpriteImageRow(weather, "Weather Texture", "Built-in", "Where they gather, from its red times Coverage", offersShapes: false),
                look,
            ]
            : null;

    /// <inheritdoc/>
    protected internal override string? WhyNotAdd(string component, IReadOnlySet<string> carried) =>
        carried.Contains(Camera3d) ? null : "Only a 3D camera draws clouds";
}
