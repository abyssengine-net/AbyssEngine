namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's Particle Force Field: its shape and its reach, a cylinder's Length while it is one;
/// then what it does, each in a group of its own as the emitter's modules are - its Direction along
/// X, Y and Z, its Gravity and Focus, its Rotation's Speed, Attraction and Randomness, its Drag,
/// by size and by speed, and its Vector Field - a 3D texture, kept by its file as a Fog Volume's
/// density texture is, with its Speed and Attraction - each number a constant, a curve over a
/// particle's life, or random between two, as the emitter's are.
/// </summary>
public sealed class ForceFieldEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "ParticleForceField";

    /// <summary>Where a Particle Force Field keeps its Vector Field among its choices: the field that holds it.</summary>
    public const string VectorField = "vector_field";

    /// <inheritdoc/>
    public override string Title => "Particle Force Field";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows)
    {
        InspectorRow? Field(string field, string label) => rows.Numbers(Component, field, label);
        InspectorRow? Number(string field, string label) =>
            rows.ChoiceOf(Component, field) is { } choice ? new ParticleNumberRow(label, field, new ChoicePart(choice, []), "%.2f") : null;

        ChoiceViewModel? shape = rows.ChoiceOf(Component, "shape");
        bool Cylinder() => shape?.Value == "\"Cylinder\"";
        InspectorRow? length = Field("length", "Length");
        InspectorRow? vectors = rows.ChoiceOf(Component, VectorField) is { } texture
            ? new SpriteImageRow(texture, "Volume Texture", "None", "The 3D texture of ways it carries particles along, stretched over the box round its reach: its red, green and blue a way along its X, Y and Z", offersShapes: false, volumes: true)
            : null;

        InspectorRow?[] Group(string label, params InspectorRow?[] inside) =>
            [new GroupRow(label, open: true, inside.Length), .. inside];

        InspectorRow?[] made =
        [
            rows.Choice(Component, "shape", "Shape"),
            Field("start_range", "Start Range"),
            Field("end_range", "End Range"),
            length is null ? null : new ShownWhileRow(length, Cylinder),
            .. Group("Direction", Number("direction_x", "X"), Number("direction_y", "Y"), Number("direction_z", "Z")),
            .. Group("Gravity", Number("gravity", "Strength"), Field("gravity_focus", "Focus")),
            .. Group(
                "Rotation",
                Number("rotation_speed", "Speed"),
                Number("rotation_attraction", "Attraction"),
                Field("rotation_randomness", "Randomness")),
            .. Group(
                "Drag",
                Number("drag", "Strength"),
                Field("drag_by_size", "Multiply by Size"),
                Field("drag_by_speed", "Multiply by Velocity")),
            .. Group(
                "Vector Field",
                vectors,
                Number("vector_field_speed", "Speed"),
                Number("vector_field_attraction", "Attraction")),
        ];

        return made.Any(row => row is null) ? null : [.. made.OfType<InspectorRow>()];
    }
}
