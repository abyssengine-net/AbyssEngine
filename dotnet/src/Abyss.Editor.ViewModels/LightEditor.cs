namespace Abyss.Editor.ViewModels;

/// <summary>
/// Bevy's directional, point and spot lights, each shown field by field under its own name, plus
/// Volumetric, a switch for Bevy's <c>VolumetricLight</c> marker: whether the light lights volumetric
/// fog, in shafts where its shadows fall.
/// </summary>
/// <remarks>
/// One editor serves all three, since the marker is one component whichever light has it and a
/// component belongs to one editor. Each light's section is titled, and offered by Add Component, as
/// that light (<see cref="TitleOf"/>). Volumetric is on while the light has the marker, which the
/// switch adds and removes; the marker belongs to this section, so it has no section of its own and
/// is not offered by Add Component, like a mesh's shadow markers (<see cref="MeshEditor"/>).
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
