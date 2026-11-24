namespace Abyss.Editor.ViewModels;

/// <summary>
/// Bevy's directional, point and spot lights, each shown as its fields are, under its own name, and
/// Volumetric, a switch standing for Bevy's <c>VolumetricLight</c>: whether the light lights
/// volumetric fog, in shafts where its shadows fall.
/// </summary>
/// <remarks>
/// <para>
/// <b>One editor for the three</b>, as the marker is one component whichever light carries it, and a
/// component is taken on by one editor alone. Each light's section is headed and offered by Add
/// Component as that light (<see cref="TitleOf"/>).
/// </para>
/// <para>
/// <b>Volumetric</b> is on while the light carries the marker, which the switch puts on and takes off;
/// the marker is this section's, so it is neither a section of its own nor offered by Add Component,
/// as a mesh's shadow markers are not (<see cref="MeshEditor"/>).
/// </para>
/// </remarks>
public sealed class LightEditor : ComponentEditor
{
    /// <summary>Bevy's directional light.</summary>
    public const string Directional = "DirectionalLight";

    /// <summary>Bevy's point light.</summary>
    public const string Point = "PointLight";

    /// <summary>Bevy's spot light.</summary>
    public const string Spot = "SpotLight";

    /// <summary>Bevy's marker for a light that lights volumetric fog.</summary>
    public const string Volumetric = "VolumetricLight";

    /// <inheritdoc/>
    public override string Title => "Light";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Directional, Point, Spot, Volumetric];

    /// <inheritdoc/>
    protected internal override string TitleOf(string component) => component switch
    {
        Directional => "Directional Light",
        Point => "Point Light",
        Spot => "Spot Light",
        _ => Title,
    };

    /// <inheritdoc/>
    protected internal override string? Offered(string component, IReadOnlySet<string> carried) =>
        component == Volumetric ? null : TitleOf(component);

    /// <inheritdoc/>
    /// <remarks>One light to an entity: its section shows one kind's fields.</remarks>
    protected internal override string? WhyNotAdd(string component, IReadOnlySet<string> carried) =>
        new[] { Directional, Point, Spot }.FirstOrDefault(carried.Contains) is { } light && light != component
            ? $"It is a {TitleOf(light)} already: remove it first"
            : null;

    /// <inheritdoc/>
    protected internal override bool Optional(string component) => component == Volumetric;

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        (rows.Fields(Directional) ?? rows.Fields(Point) ?? rows.Fields(Spot)) is { } fields
            ? [fields, new MarkerSwitchRow("Volumetric", Volumetric, onWhileCarried: true)]
            : null;
}
