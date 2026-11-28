namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's Trail: how long the points it leaves last and how often it leaves one, how wide it is
/// and its color along it - a curve and a gradient, as a Particle Emitter's trails have - how its
/// corners and ends are rounded, and how it is drawn: which way it faces in 3D, its texture or material, flat among sprites.
/// </summary>
public sealed class TrailEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Trail";

    /// <summary>Where a Trail keeps its texture among its choices, as an emitter keeps its.</summary>
    public const string Texture = "texture";

    /// <summary>Where a Trail keeps its material among its choices, as an emitter keeps its.</summary>
    public const string Material = "material";

    /// <inheritdoc/>
    public override string Title => "Trail";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows)
    {
        InspectorRow? Field(string field, string label) => rows.Numbers(Component, field, label);
        InspectorRow? Choice(string field, string label) => rows.Choice(Component, field, label);
        ChoicePart? Part(string field) => rows.ChoiceOf(Component, field) is { } choice ? new ChoicePart(choice, []) : null;
        InspectorRow? While(InspectorRow? row, Func<bool> shown) => row is null ? null : new ShownWhileRow(row, shown);

        FieldViewModel? flat = rows.FieldOf(Component, "flat").Field;
        bool Flat() => flat is { Values: [{ } value, ..] } && value.Value != 0;
        ChoiceViewModel? lying = rows.ChoiceOf(Component, "texture_mode");
        bool Tiled() => lying?.Value == "\"Tile\"";

        // A material file says how it looks in 3D; flat, or with none, its texture and blending do.
        ChoiceViewModel? material = rows.ChoiceOf(Component, Material);
        bool Textured() => Flat() || material is null || ParticleMaterialRow.KeyOf(material.Value).Length == 0;

        InspectorRow?[] made =
        [
            Field("emitting", "Emitting"),
            Field("time", "Time"),
            Field("minimum_vertex_distance", "Minimum Vertex Distance"),
            Field("width", "Width"),
            Part("width_over_trail") is { } width ? new ParticleNumberRow("Width over Trail", "width_over_trail", width, "%.2f") : null,
            Part("color_over_trail") is { } color ? new ParticleColorRow("Color over Trail", "color_over_trail", color) : null,
            Field("corner_vertices", "Corner Vertices"),
            Field("end_cap_vertices", "End Cap Vertices"),
            While(Choice("alignment", "Alignment"), () => !Flat()),
            Choice("texture_mode", "Texture Mode"),
            While(Field("tile_length", "Tile Length"), Tiled),
            While(material is null ? null : new ParticleMaterialRow(material), () => !Flat()),
            While(
                rows.ChoiceOf(Component, Texture) is { } texture
                    ? new SpriteImageRow(texture, "Texture", "Soft Streak", "The picture the trail is drawn with: drop an image here, or pick one of the engine's shapes or the project's images with the button. A soft streak until it is given one")
                    : null,
                Textured),
            While(Choice("blending", "Blending"), Textured),
            Field("flat", "Flat"),
            While(Field("sorting_layer", "Sorting Layer"), Flat),
            While(Field("order_in_layer", "Order in Layer"), Flat),
        ];

        return made.Any(row => row is null) ? null : [.. made.OfType<InspectorRow>()];
    }
}
