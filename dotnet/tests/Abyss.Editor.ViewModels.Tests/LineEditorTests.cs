using System.Numerics;
using System.Text;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Line's Inspector: its points a line each, added after the last as far on as the last piece
/// goes, set, and taken away while more than two are left, each written as its points choice; its
/// width and color along it a curve and a gradient; Alignment and Material in 3D alone, Tile Length
/// while tiled, its texture and blending while no material draws it, its sorting flat alone.
/// </summary>
public sealed class LineEditorTests
{
    private const string White = """{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}""";

    private static readonly ChoiceVariant[] Numbers =
    [
        new("Constant", """{"Constant":0.0}"""),
        new("RandomBetween", """{"RandomBetween":{"min":0.0,"max":0.0}}"""),
        new("Curve", """{"Curve":{"keys":[]}}"""),
        new("RandomBetweenCurves", """{"RandomBetweenCurves":{"min":{"keys":[]},"max":{"keys":[]}}}"""),
    ];

    private static readonly ChoiceVariant[] Colors =
    [
        new("Constant", $$"""{"Constant":{{White}}}"""),
        new("Gradient", """{"Gradient":{"keys":[]}}"""),
    ];

    /// <summary>A Line's snapshot, every value as the engine starts one but where <paramref name="values"/> says: a choice's JSON, or a field's number.</summary>
    private static ComponentSnapshot Line(Dictionary<string, string>? values = null)
    {
        string Of(string path, string value) => values?.GetValueOrDefault(path) ?? value;
        double Number(string field, double value) =>
            values?.GetValueOrDefault(field) is { } text ? double.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : value;
        ChoiceSnapshot Choice(string path, ChoiceVariant[] variants, string value) => new(new ComponentChoice(path, variants), Of(path, value));

        return Snapshots.Described(
            32,
            LineEditor.Component,
            40,
            Snapshots.Field("looping", 0, 0d, FieldKind.Bool),
            Snapshots.Field("world_space", 1, 0d, FieldKind.Bool),
            Snapshots.Field("flat", 2, Number("flat", 0d), FieldKind.Bool),
            Snapshots.Field(LineEditor.AlongSpline, 3, Number(LineEditor.AlongSpline, 0d), FieldKind.Bool),
            Snapshots.Field("width", 4, 0.2d),
            Snapshots.Field("tile_length", 8, 1d),
            Snapshots.Field("corner_vertices", 12, 0d, FieldKind.U32),
            Snapshots.Field("end_cap_vertices", 16, 0d, FieldKind.U32),
            Snapshots.Field("sorting_layer", 20, 0d, FieldKind.U32),
            Snapshots.Field("order_in_layer", 24, 0d, FieldKind.I32),
            Snapshots.Field("smoothness", 28, 16d, FieldKind.U32)) with
        {
            Choices =
            [
                Choice(LineEditor.Points, [], "[[0.0,0.0,0.0],[1.0,0.0,0.0]]"),
                Choice("width_over_line", Numbers, """{"Constant":1.0}"""),
                Choice("color_over_line", Colors, $$"""{"Constant":{{White}}}"""),
                Choice("alignment", [new("View", "\"View\""), new("Local", "\"Local\"")], "\"View\""),
                Choice("texture_mode", [new("Stretch", "\"Stretch\""), new("Tile", "\"Tile\"")], "\"Stretch\""),
                Choice("blending", [new("Alpha", "\"Alpha\""), new("Additive", "\"Additive\"")], "\"Alpha\""),
                Choice(LineEditor.Texture, [], "null"),
                Choice(LineEditor.Material, [], "null"),
            ],
        };
    }

    private static InspectorViewModel Inspecting(Dictionary<string, string>? values = null)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: 1, components: [Line(values)]));
        return inspector;
    }

    private static IReadOnlyList<InspectorRow> Rows(InspectorViewModel inspector) =>
        inspector.Sections.Single(section => section.Title == "Line").Rows!;

    private static List<string> Shown(InspectorViewModel inspector) =>
        [.. Rows(inspector).Where(row => row is not ShownWhileRow { Shown: false }).Select(row => row.Code)];

    /// <summary>Its points' row, shown while it is not drawn along a spline.</summary>
    private static LinePointsRow Points(InspectorViewModel inspector) =>
        Rows(inspector).Select(row => row is ShownWhileRow shown ? shown.Inner : row).OfType<LinePointsRow>().Single();

    /// <summary>
    /// In 3D: Along Spline, its points, Loop and World Space, its numbers, its width along it a curve
    /// and its color a gradient, its corners and ends, Alignment, Texture Mode, its material, its
    /// texture - solid until given one - and blending, and Flat. Flat: neither Alignment nor its
    /// material, and its sorting. Along a spline: Smoothness, and neither its points, Loop nor World
    /// Space.
    /// </summary>
    [Fact]
    public void ItShowsWhatEachWayOfDrawingItUses()
    {
        InspectorViewModel inspector = Inspecting();
        Assert.Equal(
            [LineEditor.AlongSpline, LineEditor.Points, "looping", "world_space", "width", "width_over_line", "color_over_line", "corner_vertices", "end_cap_vertices", "alignment", "texture_mode", LineEditor.Material, LineEditor.Texture, "blending", "flat"],
            Shown(inspector));
        Assert.Equal(
            [LineEditor.AlongSpline, "smoothness", "width"],
            Shown(Inspecting(new() { [LineEditor.AlongSpline] = "1" })).Take(3));
        IEnumerable<InspectorRow> rows = Rows(inspector).Select(row => row is ShownWhileRow shown ? shown.Inner : row);
        Assert.Single(rows.OfType<ParticleNumberRow>(), row => row.Code == "width_over_line");
        Assert.Single(rows.OfType<ParticleColorRow>(), row => row.Code == "color_over_line");
        Assert.Equal("Solid", rows.OfType<SpriteImageRow>().Single().Empty);

        Assert.Equal(
            [LineEditor.AlongSpline, LineEditor.Points, "looping", "world_space", "width", "width_over_line", "color_over_line", "corner_vertices", "end_cap_vertices", "texture_mode", LineEditor.Texture, "blending", "flat", "sorting_layer", "order_in_layer"],
            Shown(Inspecting(new() { ["flat"] = "1", [LineEditor.Material] = """{"material":"effects/beam.mat"}""" })));
        Assert.Contains("tile_length", Shown(Inspecting(new() { ["texture_mode"] = "\"Tile\"" })));
    }

    /// <summary>
    /// Its points a line each: one added after the last as far on as the last piece goes; one set; one
    /// taken away while more than two are left, and none at two; each written whole as its points, each
    /// edit from what the one before made.
    /// </summary>
    [Fact]
    public void ItsPointsAreAddedSetAndTakenAway()
    {
        InspectorViewModel inspector = Inspecting(new() { [LineEditor.Points] = "[[0.0,0.0,0.0],[1.0,0.0,0.0],[1.0,2.0,0.0]]" });
        List<(string Path, string After)> written = [];
        inspector.Changed += change =>
        {
            foreach (Change each in change is ManyChange many ? many.Changes : [change])
            {
                if (each is ChoiceChange chosen)
                {
                    written.Add((chosen.Path, chosen.After));
                }
            }
        };
        LinePointsRow row = Points(inspector);
        Assert.Equal([Vector3.Zero, Vector3.UnitX, new Vector3(1f, 2f, 0f)], row.Points);
        Assert.True(row.Removable);

        row.Add();
        Assert.Equal((LineEditor.Points, new Vector3(1f, 4f, 0f)), (written[^1].Path, Read(written[^1].After)[^1]));
        row.Set(0, new Vector3(-1f, 0f, 3f));
        Assert.Equal(new Vector3(-1f, 0f, 3f), Read(written[^1].After)[0]);
        row.Remove(1);
        Assert.Equal([new Vector3(-1f, 0f, 3f), new Vector3(1f, 2f, 0f), new Vector3(1f, 4f, 0f)], Read(written[^1].After));

        LinePointsRow two = Points(Inspecting());
        Assert.False(two.Removable);
    }

    /// <summary>
    /// Edit Points is offered over a Line drawn through its points, and not over one drawn along a
    /// spline, whose points are not drawn; it is again as Along Spline is unticked.
    /// </summary>
    [Fact]
    public void EditPointsIsOfferedOnlyWhileItIsDrawnThroughItsPoints()
    {
        InspectorSection Section(InspectorViewModel inspector) => inspector.Sections.Single(section => section.Title == "Line");
        Assert.True(Section(Inspecting()).EditsInScene);

        InspectorViewModel along = Inspecting(new() { [LineEditor.AlongSpline] = "1" });
        Assert.False(Section(along).EditsInScene);
        along.Apply(Snapshots.Of(2, [Snapshots.Entity(1)], selected: 1, components: [Line()]));
        Assert.True(Section(along).EditsInScene, "unticked, as the next capture says");
    }

    private static List<Vector3> Read(string json) => World.LinePointsOf(Encoding.UTF8.GetBytes(json))!;
}
