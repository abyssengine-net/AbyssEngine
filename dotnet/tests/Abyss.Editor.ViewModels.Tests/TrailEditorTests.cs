using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Trail's Inspector: its width along it a curve and its color a gradient, as an emitter's trails
/// have; Alignment in 3D alone, Tile Length while its texture is tiled, its texture and blending while
/// no material draws it, its material in 3D alone, and its sorting layer and order flat alone.
/// </summary>
public sealed class TrailEditorTests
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
        new("RandomBetween", "{\"RandomBetween\":{\"a\":" + White + ",\"b\":" + White + "}}"),
        new("Gradient", """{"Gradient":{"keys":[]}}"""),
        new("RandomBetweenGradients", """{"RandomBetweenGradients":{"a":{"keys":[]},"b":{"keys":[]}}}"""),
    ];

    /// <summary>A Trail's snapshot, every value as the engine starts one but where <paramref name="values"/> says: an enum's JSON, or a field's number.</summary>
    private static ComponentSnapshot Trail(Dictionary<string, string>? values = null)
    {
        string Of(string path, string value) => values?.GetValueOrDefault(path) ?? value;
        double Number(string field, double value) =>
            values?.GetValueOrDefault(field) is { } text ? double.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : value;
        ChoiceSnapshot Choice(string path, ChoiceVariant[] variants, string value) => new(new ComponentChoice(path, variants), Of(path, value));

        return Snapshots.Described(
            31,
            TrailEditor.Component,
            48,
            Snapshots.Field("emitting", 0, 1d, FieldKind.Bool),
            Snapshots.Field("time", 4, 1d),
            Snapshots.Field("minimum_vertex_distance", 8, 0.1d),
            Snapshots.Field("width", 12, 0.5d),
            Snapshots.Field("tile_length", 16, 1d),
            Snapshots.Field("flat", 20, Number("flat", 0d), FieldKind.Bool),
            Snapshots.Field("sorting_layer", 24, 0d, FieldKind.U32),
            Snapshots.Field("order_in_layer", 28, -1d, FieldKind.I32),
            Snapshots.Field("corner_vertices", 32, 0d, FieldKind.U32),
            Snapshots.Field("end_cap_vertices", 36, 0d, FieldKind.U32)) with
        {
            Choices =
            [
                Choice("width_over_trail", Numbers, """{"Curve":{"keys":[]}}"""),
                Choice("color_over_trail", Colors, """{"Gradient":{"keys":[]}}"""),
                Choice("alignment", [new("View", "\"View\""), new("Local", "\"Local\"")], "\"View\""),
                Choice("texture_mode", [new("Stretch", "\"Stretch\""), new("Tile", "\"Tile\"")], "\"Stretch\""),
                Choice("blending", [new("Alpha", "\"Alpha\""), new("Additive", "\"Additive\"")], "\"Alpha\""),
                Choice(TrailEditor.Texture, [], "null"),
                Choice(TrailEditor.Material, [], "null"),
            ],
        };
    }

    private static InspectorViewModel Inspecting(Dictionary<string, string>? values = null)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: 1, components: [Trail(values)]));
        return inspector;
    }

    private static IReadOnlyList<InspectorRow> Rows(InspectorViewModel inspector) =>
        inspector.Sections.Single(section => section.Title == "Trail").Rows!;

    /// <summary>The codes of the rows shown now, in order.</summary>
    private static List<string> Shown(InspectorViewModel inspector) =>
        [.. Rows(inspector).Where(row => row is not ShownWhileRow { Shown: false }).Select(row => row.Code)];

    /// <summary>
    /// In 3D: its numbers, its width along it a curve and its color a gradient, Alignment, Texture
    /// Mode, its material, its texture — the soft streak until given one — and its blending, and
    /// Flat; not Tile Length while stretched, nor the sorting layer and order.
    /// </summary>
    [Fact]
    public void InThreeDimensionsItShowsItsFacingAndItsMaterial()
    {
        InspectorViewModel inspector = Inspecting();
        Assert.Equal(
            ["emitting", "time", "minimum_vertex_distance", "width", "width_over_trail", "color_over_trail", "corner_vertices", "end_cap_vertices", "alignment", "texture_mode", TrailEditor.Material, TrailEditor.Texture, "blending", "flat"],
            Shown(inspector));
        IEnumerable<InspectorRow> rows = Rows(inspector).Select(row => row is ShownWhileRow shown ? shown.Inner : row);
        Assert.Single(rows.OfType<ParticleNumberRow>(), row => row.Code == "width_over_trail");
        Assert.Single(rows.OfType<ParticleColorRow>(), row => row.Code == "color_over_trail");
        SpriteImageRow texture = rows.OfType<SpriteImageRow>().Single();
        Assert.Equal(("Soft Streak", false), (texture.Empty, texture.OffersSame));

        Assert.Contains("tile_length", Shown(Inspecting(new() { ["texture_mode"] = "\"Tile\"" })));

        // A material file draws it in place of its texture and blending.
        List<string> drawn = Shown(Inspecting(new() { [TrailEditor.Material] = """{"material":"effects/glow.mat"}""" }));
        Assert.Contains(TrailEditor.Material, drawn);
        Assert.DoesNotContain(TrailEditor.Texture, drawn);
        Assert.DoesNotContain("blending", drawn);
    }

    /// <summary>
    /// Flat: its texture and blending whatever its material, and its sorting layer and order; neither
    /// Alignment nor its material, which only 3D has.
    /// </summary>
    [Fact]
    public void FlatItShowsWhereItIsSortedAmongSprites()
    {
        List<string> flat = Shown(Inspecting(new()
        {
            ["flat"] = "1",
            [TrailEditor.Material] = """{"material":"effects/glow.mat"}""",
        }));
        Assert.Equal(
            ["emitting", "time", "minimum_vertex_distance", "width", "width_over_trail", "color_over_trail", "corner_vertices", "end_cap_vertices", "texture_mode", TrailEditor.Texture, "blending", "flat", "sorting_layer", "order_in_layer"],
            flat);
    }
}
