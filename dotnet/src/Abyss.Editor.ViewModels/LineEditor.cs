using System.Numerics;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's Line: whether it is drawn along the Spline on its entity, and how smoothly; or its
/// points, a line each, with Edit Points over the section to place them in the Scene view, whether it
/// loops and whether its points are in the world; how wide it is and its color
/// along it, a curve and a gradient as a Trail's; how its corners and ends are rounded; and how it is
/// drawn, as a Trail is.
/// </summary>
public sealed class LineEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Line";

    /// <summary>Where a Line keeps its points among its choices.</summary>
    public const string Points = World.LinePoints;

    /// <summary>Where a Line keeps its texture among its choices, as a Trail keeps its.</summary>
    public const string Texture = "texture";

    /// <summary>Where a Line keeps its material among its choices, as a Trail keeps its.</summary>
    public const string Material = "material";

    /// <summary>The field that draws a Line along the curve of the Spline on its entity, in place of its points.</summary>
    public const string AlongSpline = "along_spline";

    /// <inheritdoc/>
    public override string Title => "Line";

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

        // Along a spline its points, Loop and World Space are not drawn; first, so ticking it moves
        // nothing under the pointer.
        FieldViewModel? along = rows.FieldOf(Component, AlongSpline).Field;
        bool Along() => along is { Values: [{ } value, ..] } && value.Value != 0;
        ChoiceViewModel? lying = rows.ChoiceOf(Component, "texture_mode");
        bool Tiled() => lying?.Value == "\"Tile\"";

        // A material file says how it looks in 3D; flat, or with none, its texture and blending do.
        ChoiceViewModel? material = rows.ChoiceOf(Component, Material);
        bool Textured() => Flat() || material is null || ParticleMaterialRow.KeyOf(material.Value).Length == 0;

        InspectorRow?[] made =
        [
            Field(AlongSpline, "Along Spline"),
            While(Field("smoothness", "Smoothness"), Along),
            While(rows.ChoiceOf(Component, Points) is { } points ? new LinePointsRow("Points", points) : null, () => !Along()),
            While(Field("looping", "Loop"), () => !Along()),
            While(Field("world_space", "World Space"), () => !Along()),
            Field("width", "Width"),
            Part("width_over_line") is { } width ? new ParticleNumberRow("Width over Line", "width_over_line", width, "%.2f") : null,
            Part("color_over_line") is { } color ? new ParticleColorRow("Color over Line", "color_over_line", color) : null,
            Field("corner_vertices", "Corner Vertices"),
            Field("end_cap_vertices", "End Cap Vertices"),
            While(Choice("alignment", "Alignment"), () => !Flat()),
            Choice("texture_mode", "Texture Mode"),
            While(Field("tile_length", "Tile Length"), Tiled),
            While(material is null ? null : new ParticleMaterialRow(material), () => !Flat()),
            While(
                rows.ChoiceOf(Component, Texture) is { } texture
                    ? new SpriteImageRow(texture, "Texture", "Solid", "The picture the line is drawn with: drop an image here, or pick one of the engine's shapes or the project's images with the button. Solid white until it is given one")
                    : null,
                Textured),
            While(Choice("blending", "Blending"), Textured),
            Field("flat", "Flat"),
            While(Field("sorting_layer", "Sorting Layer"), Flat),
            While(Field("order_in_layer", "Order in Layer"), Flat),
        ];

        return made.Any(row => row is null) ? null : [.. made.OfType<InspectorRow>()];
    }

    /// <inheritdoc/>
    /// <remarks>Edit Points is offered while one of the Lines picked is drawn through its points, not along a spline.</remarks>
    protected internal override bool EditsInScene(IReadOnlyList<ComponentViewModel> members) =>
        members.FirstOrDefault(member => member.Name == Component)?.Fields.FirstOrDefault(field => field.Name == AlongSpline) is not { } along
        || along.Values.Any(value => value.Value == 0);
}

/// <summary>A Line's points as a list, one to a line - its X, its Y and its Z - added after the last and taken away, two at least.</summary>
public sealed class LinePointsRow : InspectorRow
{
    /// <summary>The fewest points a Line has.</summary>
    public const int Fewest = 2;

    internal LinePointsRow(string label, ChoiceViewModel choice)
        : base(label, LineEditor.Points) => Choice = choice;

    /// <summary>The Line's list of points, written whole.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>Its points, in order, in its entity's space or the world's as it says.</summary>
    public IReadOnlyList<Vector3> Points => Read(Choice.Value);

    /// <summary>Whether those picked hold other points: shown and not edited while they do.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Whether a number is being dragged: held against the world meanwhile.</summary>
    public bool Editing
    {
        get => Choice.Editing;
        set => Choice.Editing = value;
    }

    /// <summary>Whether a point can be taken away: more than <see cref="Fewest"/> are there.</summary>
    public bool Removable => Points.Count > Fewest;

    /// <summary>Adds a point after the last, as far on from it, the way it goes, as it is from the one before.</summary>
    public void Add() => Edit(list => [.. list, Next(list)], "add point");

    /// <summary>Takes the point at <paramref name="index"/> away, where more than <see cref="Fewest"/> are there.</summary>
    public void Remove(int index) => Edit(list => list.Count > Fewest ? [.. list.Where((_, at) => at != index)] : list, "remove point");

    /// <summary>Gives the point at <paramref name="index"/> <paramref name="point"/>.</summary>
    public void Set(int index, Vector3 point) => Edit(list => [.. list.Select((each, at) => at == index ? point : each)], "point");

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<LinePointsRow>().Any(peer => !peer.Points.SequenceEqual(Points));
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    /// <summary>The points a list's value holds; none for one that holds none.</summary>
    internal static IReadOnlyList<Vector3> Read(string value) => World.LinePointsOf(Encoding.UTF8.GetBytes(value)) ?? [];

    /// <summary>The point a new one is put at: a unit along X from the last where there is one alone, or as far on as the last piece goes.</summary>
    private static Vector3 Next(IReadOnlyList<Vector3> points) => points.Count switch
    {
        0 => Vector3.Zero,
        1 => points[0] + Vector3.UnitX,
        _ => points[^1] + (points[^1] - points[^2]),
    };

    private void Edit(Func<IReadOnlyList<Vector3>, IReadOnlyList<Vector3>> change, string what) =>
        Choice.Picked(each => each.Write(World.LinePointsWritten(change(Read(each.Value))), what));
}
