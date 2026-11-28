using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Bevy's <c>Node</c> as its editor arranges it: foldable groups in the order a layout is thought
/// through, two of a kind side by side, a rectangle's four sides as one length, and nothing of it
/// left out.
/// </summary>
public sealed class NodeEditorTests
{
    private const ulong A = 1;
    private const ulong B = 2;

    private static readonly string[] Lengths =
    [
        "left", "right", "top", "bottom", "width", "height", "min_width", "min_height", "max_width", "max_height",
        "margin.left", "margin.right", "margin.top", "margin.bottom", "padding.left", "padding.right", "padding.top", "padding.bottom",
        "border.left", "border.right", "border.top", "border.bottom",
        "border_radius.top_left.x", "border_radius.top_left.y", "border_radius.top_right.x", "border_radius.top_right.y",
        "border_radius.bottom_right.x", "border_radius.bottom_right.y", "border_radius.bottom_left.x", "border_radius.bottom_left.y",
        "flex_basis", "row_gap", "column_gap",
    ];

    /// <summary>Every enum of Node's, as the engine describes it, by its path, and what it holds unless a test says otherwise.</summary>
    private static readonly (ComponentChoice Choice, string Value)[] Choices =
    [
        (Words("display", "Flex", "Grid", "Block", "None"), "\"Flex\""),
        (Words("box_sizing", "BorderBox", "ContentBox"), "\"BorderBox\""),
        (Words("position_type", "Relative", "Absolute"), "\"Relative\""),
        (Words("overflow.x", "Visible", "Clip", "Hidden", "Scroll"), "\"Visible\""),
        (Words("overflow.y", "Visible", "Clip", "Hidden", "Scroll"), "\"Visible\""),
        (Words("overflow_clip_margin.visual_box", "ContentBox", "PaddingBox", "BorderBox"), "\"PaddingBox\""),
        (new ComponentChoice("aspect_ratio", [new ChoiceVariant("None", null), new ChoiceVariant("Some", "0.0")]), "null"),
        (Words("align_items", "Default", "Start", "End", "FlexStart", "FlexEnd", "Center", "Baseline", "Stretch"), "\"Default\""),
        (Words("justify_items", "Default", "Start", "End", "Center", "Baseline", "Stretch"), "\"Default\""),
        (Words("align_self", "Auto", "Start", "End", "FlexStart", "FlexEnd", "Center", "Baseline", "Stretch"), "\"Auto\""),
        (Words("justify_self", "Auto", "Start", "End", "Center", "Baseline", "Stretch"), "\"Auto\""),
        (Words("align_content", "Default", "Start", "End", "FlexStart", "FlexEnd", "Center", "Stretch", "SpaceBetween", "SpaceEvenly", "SpaceAround"), "\"Default\""),
        (Words("justify_content", "Default", "Start", "End", "FlexStart", "FlexEnd", "Center", "Stretch", "SpaceBetween", "SpaceEvenly", "SpaceAround"), "\"Default\""),
        (Words("direction", "Ltr", "Rtl"), "\"Ltr\""),
        (Words("flex_direction", "Row", "Column", "RowReverse", "ColumnReverse"), "\"Row\""),
        (Words("flex_wrap", "NoWrap", "Wrap", "WrapReverse"), "\"NoWrap\""),
        (Words("grid_auto_flow", "Row", "Column", "RowDense", "ColumnDense"), "\"Row\""),
        .. new[] { "grid_row.start", "grid_row.span", "grid_row.end", "grid_column.start", "grid_column.span", "grid_column.end" }
            .Select(path => (new ComponentChoice(path, [new ChoiceVariant("None", null), new ChoiceVariant("Some", null)]), "null")),
        .. Lengths.Select(path => (Val(path), "\"Auto\"")),
    ];

    private static ComponentChoice Words(string path, params string[] variants) =>
        new(path, [.. variants.Select(variant => new ChoiceVariant(variant, $"\"{variant}\""))]);

    private static ComponentChoice Val(string path) => new(
        path,
        [
            new ChoiceVariant("Auto", "\"Auto\""),
            new ChoiceVariant("Px", "{\"Px\":0.0}"),
            new ChoiceVariant("Percent", "{\"Percent\":0.0}"),
            new ChoiceVariant("Vw", "{\"Vw\":0.0}"),
            new ChoiceVariant("Vh", "{\"Vh\":0.0}"),
            new ChoiceVariant("VMin", "{\"VMin\":0.0}"),
            new ChoiceVariant("VMax", "{\"VMax\":0.0}"),
        ]);

    /// <summary>A Node, every enum holding what <see cref="Choices"/> says but where <paramref name="held"/> says otherwise, and any more enums after.</summary>
    private static ComponentSnapshot Node(IReadOnlyDictionary<string, string>? held = null, params ComponentChoice[] more) =>
        Snapshots.Described(
            9,
            "Node",
            64,
            Snapshots.Field("scrollbar_width", 0, 0),
            Snapshots.Field("overflow_clip_margin.margin", 4, 0),
            Snapshots.Field("flex_grow", 8, 0),
            Snapshots.Field("flex_shrink", 12, 1)) with
        {
            Choices =
            [
                .. Choices.Select(each => new ChoiceSnapshot(each.Choice, held?.GetValueOrDefault(each.Choice.Path) ?? each.Value)),
                .. more.Select(choice => new ChoiceSnapshot(choice, "\"Auto\"")),
            ],
        };

    private static InspectorViewModel Inspecting(ComponentSnapshot component, params (ulong Entity, ComponentSnapshot Component)[] others)
    {
        var inspector = new InspectorViewModel();
        if (others.Length > 0)
        {
            inspector.Inspect(A, [.. others.Select(other => other.Entity)]);
        }

        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: [component]) with
        {
            Also = [.. others.Select(other => new InspectionSnapshot(1, other.Entity, 2, 0, [], [other.Component]))],
        });
        return inspector;
    }

    private static IReadOnlyList<InspectorRow> Rows(InspectorViewModel inspector) =>
        inspector.Sections.Single(section => section.Title == "Node").Rows!;

    private static SidesRow Sides(InspectorViewModel inspector, string code) =>
        Rows(inspector).OfType<SidesRow>().Single(row => row.Code == code);

    /// <summary>What a row shows of its component, by path.</summary>
    private static IEnumerable<string> Shown(InspectorRow row) => row switch
    {
        ChoiceRow choice => [choice.Choice.Path],
        IconsRow icons => [icons.Choice.Path],
        FieldRow numbers => [numbers.Field.Name],
        PairRow pair => [pair.Left.Path, pair.Right.Path],
        SidesRow sides => sides.Sides.Select(side => side.Side.Path),
        FieldsRow fields => fields.Component.Fields.Select(field => field.Name).Concat(fields.Component.Choices.Select(choice => choice.Path)).Where(fields.Shows),
        _ => [],
    };

    /// <summary>
    /// Node is groups in the order a layout is thought through, each heading the rows that follow it
    /// up to the next; Size's Width and Height side by side and its Min - Max folded; and every
    /// field and enum of Node's is shown, once.
    /// </summary>
    [Fact]
    public void ANodeIsGroupedInTheOrderALayoutIsThoughtThrough()
    {
        InspectorViewModel inspector = Inspecting(Node());
        IReadOnlyList<InspectorRow> rows = Rows(inspector);
        ComponentViewModel node = inspector.Components.Single(component => component.Name == "Node");

        List<GroupRow> groups = [.. rows.OfType<GroupRow>().Where(group => !group.Inner)];
        Assert.Equal(["Display", "Position", "Flex", "Align", "Size", "Background", "Margin & Padding", "Border", "Grid"], groups.Select(group => group.Label));
        Assert.IsType<GroupRow>(rows[0]);
        for (int at = 0; at < groups.Count; at++)
        {
            int from = rows.ToList().IndexOf(groups[at]);
            int next = at + 1 < groups.Count ? rows.ToList().IndexOf(groups[at + 1]) : rows.Count;
            Assert.Equal(next - from - 1, groups[at].Count);
        }

        Assert.Equal([true, false, true, true, true, true, true, true, false], groups.Select(group => group.Open));

        PairRow size = rows.OfType<PairRow>().Single(row => row.Label == "Size");
        Assert.Equal(("width", "Width", "height", "Height"), (size.Left.Path, size.Left.Heading, size.Right.Path, size.Right.Heading));
        int fold = rows.ToList().FindIndex(row => row is GroupRow { Inner: true });
        GroupRow minMax = Assert.IsType<GroupRow>(rows[fold]);
        Assert.Equal(("Min - Max", 2, false), (minMax.Label, minMax.Count, minMax.Open));
        Assert.Equal(["min_width", "min_height", "max_width", "max_height"], rows.Skip(fold + 1).Take(2).SelectMany(Shown));

        // Every enum is shown but a corner's radius down, which its radius across keeps round.
        List<string> shown = [.. rows.SelectMany(Shown)];
        string[] down = [.. node.Choices.Select(choice => choice.Path).Where(path => path.StartsWith("border_radius.", StringComparison.Ordinal) && path.EndsWith(".y", StringComparison.Ordinal))];
        Assert.Equal(4, down.Length);
        Assert.Equal(shown.Count, shown.Distinct().Count());
        Assert.Equal(node.Fields.Select(field => field.Name).Concat(node.Choices.Select(choice => choice.Path)).Except(down).Order(), shown.Order());
        Assert.Equal(Choices.Length + 4 - down.Length, shown.Count);
        Assert.DoesNotContain(rows, row => row is FieldsRow);
    }

    /// <summary>Position starts open for an element placed absolutely, and Grid for one laid out as a grid.</summary>
    [Fact]
    public void PositionAndGridStartOpenWhereTheyMatter()
    {
        IReadOnlyList<InspectorRow> rows = Rows(Inspecting(Node(new Dictionary<string, string>
        {
            ["position_type"] = "\"Absolute\"",
            ["display"] = "\"Grid\"",
        })));

        Assert.True(rows.OfType<GroupRow>().Single(group => group.Label == "Position").Open);
        Assert.True(rows.OfType<GroupRow>().Single(group => group.Label == "Grid").Open);
    }

    /// <summary>
    /// A margin is one length for its four sides: the one they hold, or none where they differ; a
    /// number typed given to each in its own unit, and a unit chosen to each keeping its number, each
    /// as one change; copied as the length they hold, and pasted to all four.
    /// </summary>
    [Fact]
    public void AMarginIsOneLengthForItsFourSides()
    {
        string[] sides = ["margin.top", "margin.right", "margin.bottom", "margin.left"];
        InspectorViewModel inspector = Inspecting(Node(sides.ToDictionary(side => side, _ => "{\"Px\":6.0}")));
        SidesRow margin = Sides(inspector, "margin");
        List<Change> changes = [];
        inspector.Changed += changes.Add;

        Assert.Equal(["Top", "Right", "Bottom", "Left"], margin.Sides.Select(side => side.Label));
        Assert.True(margin.Same);
        Assert.Equal((6.0, "px"), (margin.Number, margin.Unit?.Label));
        Assert.Equal("6px", margin.Copied);

        Assert.True(margin.SetNumber(8));
        ManyChange typed = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal(sides, typed.Changes.Cast<ChoiceChange>().Select(change => change.Path));
        Assert.All(typed.Changes.Cast<ChoiceChange>(), change => Assert.Equal("{\"Px\":8}", change.After));

        inspector = Inspecting(Node(new Dictionary<string, string>
        {
            ["margin.top"] = "{\"Px\":6.0}",
            ["margin.right"] = "{\"Px\":6.0}",
            ["margin.bottom"] = "{\"Px\":6.0}",
            ["margin.left"] = "{\"Percent\":10.0}",
        }));
        margin = Sides(inspector, "margin");
        changes = [];
        inspector.Changed += changes.Add;

        Assert.False(margin.Same);
        Assert.Null(margin.Number);
        Assert.Null(margin.Unit);
        Assert.Null(margin.Copied);
        Assert.True(margin.SetNumber(5));
        Assert.Equal(
            ["{\"Px\":5}", "{\"Px\":5}", "{\"Px\":5}", "{\"Percent\":5}"],
            Assert.IsType<ManyChange>(Assert.Single(changes)).Changes.Cast<ChoiceChange>().Select(change => change.After));

        Assert.True(margin.ChooseUnit("Vw"));
        Assert.Equal(
            ["{\"Vw\":5}", "{\"Vw\":5}", "{\"Vw\":5}", "{\"Vw\":5}"],
            Assert.IsType<ManyChange>(changes[1]).Changes.Cast<ChoiceChange>().Select(change => change.After));
        Assert.True(margin.Same);

        Assert.Null(margin.WhyNotPasted("auto"));
        Assert.True(margin.Paste("auto"));
        Assert.All(Assert.IsType<ManyChange>(changes[2]).Changes.Cast<ChoiceChange>(), change => Assert.Equal("\"Auto\"", change.After));
        Assert.False(margin.SetNumber(double.NaN));
        Assert.Equal(3, changes.Count);

        // Its box held is every side held against the world.
        margin.Editing = true;
        Assert.All(margin.Sides, side => Assert.True(side.Side.Editing));
        margin.Editing = false;
        Assert.All(margin.Sides, side => Assert.False(side.Side.Editing));
    }

    /// <summary>
    /// A corner's radius is one length round it: typed, each corner is given it across and Auto down
    /// as one change, where Bevy starts both at zero, which would draw it square; a corner round
    /// already given another length is given it alone.
    /// </summary>
    [Fact]
    public void ACornersRadiusIsOneLengthRoundIt()
    {
        string[] corners = ["border_radius.top_left", "border_radius.top_right", "border_radius.bottom_right", "border_radius.bottom_left"];
        InspectorViewModel inspector = Inspecting(Node(corners.SelectMany(corner => new[] { corner + ".x", corner + ".y" }).ToDictionary(path => path, _ => "{\"Px\":0.0}")));
        SidesRow radius = Sides(inspector, "border_radius");
        List<Change> changes = [];
        inspector.Changed += changes.Add;

        Assert.Equal(["Top Left", "Top Right", "Bottom Right", "Bottom Left"], radius.Sides.Select(side => side.Label));
        Assert.Equal((0.0, "px"), (radius.Number, radius.Unit?.Label));
        Assert.True(radius.SetNumber(12));
        ManyChange typed = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal(
            corners.SelectMany(corner => new[] { (corner + ".x", "{\"Px\":12}"), (corner + ".y", "\"Auto\"") }),
            typed.Changes.Cast<ChoiceChange>().Select(change => (change.Path, change.After)));

        Assert.True(radius.Sides[0].Side.SetNumber(4));
        ChoiceChange alone = Assert.IsType<ChoiceChange>(changes[1]);
        Assert.Equal(("border_radius.top_left.x", "{\"Px\":4}"), (alone.Path, alone.After));
        Assert.Equal(2, changes.Count);
    }

    /// <summary>A margin the same on each element, and another on one of those picked, is a dash.</summary>
    [Fact]
    public void AMarginOneOfThosePickedHoldsOtherwiseIsADash()
    {
        string[] sides = ["margin.top", "margin.right", "margin.bottom", "margin.left"];
        InspectorViewModel inspector = Inspecting(
            Node(sides.ToDictionary(side => side, _ => "{\"Px\":6.0}")),
            (B, Node(sides.ToDictionary(side => side, _ => "{\"Px\":2.0}"))));

        Assert.False(Sides(inspector, "margin").Same);
        Assert.True(Sides(inspector, "padding").Same);
    }

    /// <summary>
    /// Direction, Wrap and the four alignments are rows of pictures: the values a layout is made of
    /// as buttons, Auto among them where the list has one, the rest behind three dots that says so while one
    /// of them is held; and the pictures follow the element - turned for a column, Justify Content's
    /// run the other way for a reversed direction, the cross alignments' for wrapping reversed.
    /// </summary>
    [Fact]
    public void TheLayoutsListsArePicturesThatFollowTheElement()
    {
        IReadOnlyList<InspectorRow> rows = Rows(Inspecting(Node(new Dictionary<string, string> { ["align_items"] = "\"Baseline\"" })));
        IconsRow Icons(string path) => rows.OfType<IconsRow>().Single(row => row.Choice.Path == path);

        Assert.Equal(
            ["Direction", "Wrap", "Align Items", "Justify Content", "Align Self", "Align Content"],
            rows.OfType<IconsRow>().Select(row => row.Label));
        Assert.Equal(["Row", "RowReverse", "Column", "ColumnReverse"], Icons("flex_direction").Shown);
        Assert.Empty(Icons("flex_direction").Rare);
        Assert.Equal(["Default", "FlexStart", "Center", "FlexEnd", "Stretch"], Icons("align_items").Shown);
        Assert.Equal(["Start", "End", "Baseline"], Icons("align_items").Rare);
        Assert.Equal("Default", Icons("align_items").Auto);
        Assert.Equal(["FlexStart", "Center", "FlexEnd", "SpaceBetween", "SpaceAround", "SpaceEvenly"], Icons("justify_content").Shown);
        Assert.Equal(["Default", "Start", "End", "Stretch"], Icons("justify_content").Rare);
        Assert.Null(Icons("justify_content").Auto);
        Assert.Equal("Auto", Icons("align_self").Auto);
        Assert.Equal(["Start", "End", "SpaceEvenly"], Icons("align_content").Rare);

        Assert.Equal(("Baseline", true), (Icons("align_items").Held, Icons("align_items").RareHeld));
        Assert.False(Icons("align_self").RareHeld);
        Assert.DoesNotContain(rows.OfType<IconsRow>(), row => row.Column || row.MainReversed || row.CrossReversed);

        rows = Rows(Inspecting(Node(new Dictionary<string, string>
        {
            ["flex_direction"] = "\"ColumnReverse\"",
            ["flex_wrap"] = "\"WrapReverse\"",
        })));
        Assert.True(Icons("justify_content").Column);
        Assert.True(Icons("flex_wrap").Column);
        Assert.False(Icons("flex_direction").Column);
        Assert.Equal((true, false), (Icons("justify_content").MainReversed, Icons("justify_content").CrossReversed));
        Assert.Equal((false, true), (Icons("align_items").MainReversed, Icons("align_items").CrossReversed));
        Assert.True(Icons("align_content").CrossReversed);
        Assert.False(Icons("flex_wrap").CrossReversed);
        Assert.Equal((false, false), (Icons("align_self").Column, Icons("align_self").CrossReversed));

        // Those picked running different ways are drawn for a row.
        InspectorViewModel several = Inspecting(
            Node(new Dictionary<string, string> { ["flex_direction"] = "\"Column\"" }),
            (B, Node()));
        Assert.False(Rows(several).OfType<IconsRow>().Single(row => row.Choice.Path == "justify_content").Column);
        Assert.Null(Rows(several).OfType<IconsRow>().Single(row => row.Choice.Path == "flex_direction").Held);
    }

    private const string White = "{\"Srgba\":{\"red\":1.0,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}";
    private const string Black = "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":1.0}}";
    private const string Clear = "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}";

    private static ComponentChoice Color(string path) => new(path, [new ChoiceVariant("Srgba", White), new ChoiceVariant("LinearRgba", "{\"LinearRgba\":{\"red\":1.0,\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}")]);

    private static ComponentSnapshot Background(string color) =>
        Snapshots.Undescribed(10, "BackgroundColor", 16) with { Choices = [new ChoiceSnapshot(Color("0"), color)] };

    private static ComponentSnapshot Border(string top, string right, string bottom, string left) =>
        Snapshots.Undescribed(11, "BorderColor", 64) with
        {
            Choices = [new ChoiceSnapshot(Color("top"), top), new ChoiceSnapshot(Color("right"), right), new ChoiceSnapshot(Color("bottom"), bottom), new ChoiceSnapshot(Color("left"), left)],
        };

    private static ComponentSnapshot Picture(string mode = "\"Stretch\"") =>
        Snapshots.Described(12, "ImageNode", 40, Snapshots.Field("flip_x", 0, 0, FieldKind.Bool), Snapshots.Field("flip_y", 1, 0, FieldKind.Bool)) with
        {
            Choices =
            [
                new ChoiceSnapshot(new ComponentChoice("image", []), "{\"image\":\"ui/star.png\"}"),
                new ChoiceSnapshot(
                    new ComponentChoice("image_mode", [new ChoiceVariant("Auto", "\"Auto\""), new ChoiceVariant("Stretch", "\"Stretch\""), new ChoiceVariant("Sliced", null), new ChoiceVariant("Tiled", "{\"Tiled\":{\"tile_x\":false,\"tile_y\":false,\"stretch_value\":0.0}}")]),
                    mode),
                new ChoiceSnapshot(Color("color"), White),
                new ChoiceSnapshot(Words("visual_box", "ContentBox", "PaddingBox", "BorderBox"), "\"PaddingBox\""),
                new ChoiceSnapshot(new ComponentChoice("rect", [new ChoiceVariant("None", null), new ChoiceVariant("Some", "{\"min\":[0.0,0.0],\"max\":[0.0,0.0]}")]), "null"),
            ],
        };

    private static InspectorViewModel Carrying(params ComponentSnapshot[] components)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: A, components: components));
        return inspector;
    }

    private static LayerRow Layer(InspectorViewModel inspector, string code) =>
        Rows(inspector).OfType<LayerRow>().Single(layer => layer.Code == code);

    /// <summary>
    /// An element's background is layers of its Node - its color, there while it is not clear, and
    /// its image, while it carries one - and its border's color a layer of its Border; none of them a
    /// section of its own. A color is shown as white and taken away by making it clear; an image put
    /// on starts stretched, and is taken off.
    /// </summary>
    [Fact]
    public void AnElementsBackgroundIsLayersOfItsNode()
    {
        InspectorViewModel inspector = Carrying(Node(), Background(Clear), Border(White, White, White, White), Picture());
        IReadOnlyList<InspectorRow> rows = Rows(inspector);
        Assert.Equal(["Node"], inspector.Sections.Select(section => section.Title));

        int background = rows.ToList().FindIndex(row => row is GroupRow { Label: "Background" });
        Assert.Equal(["BackgroundColor", "BackgroundGradient", "ImageNode"], rows.Skip(background + 1).Take(((GroupRow)rows[background]).Count).Select(row => row.Code));
        LayerRow color = Layer(inspector, "BackgroundColor");
        LayerRow image = Layer(inspector, "ImageNode");
        LayerRow border = Layer(inspector, "BorderColor");
        Assert.Equal((false, true, true), (color.Present, image.Present, border.Present));
        Assert.Equal("Color", Assert.IsType<ChoiceRow>(Assert.Single(color.Rows)).Label);
        Assert.Equal(["Image", "Mode", "Tint", "Flip", "Box", "Region"], image.Rows.Select(row => row.Label));
        Assert.IsType<ColorSidesRow>(Assert.Single(border.Rows));

        List<Change> changes = [];
        inspector.Changed += changes.Add;
        color.Add();
        Assert.Contains("\"alpha\":1", Assert.IsType<ChoiceChange>(Assert.Single(changes)).After, StringComparison.Ordinal);
        border.Remove();
        ManyChange cleared = Assert.IsType<ManyChange>(changes[1]);
        Assert.Equal(4, cleared.Changes.Count);
        Assert.All(cleared.Changes.Cast<ChoiceChange>(), change => Assert.Contains("\"alpha\":0", change.After, StringComparison.Ordinal));
        image.Remove();
        Assert.IsType<RemoveComponentChange>(changes[2]);

        inspector = Carrying(Node(), Background(Black), Border(Clear, Clear, Clear, Clear));
        changes = [];
        inspector.Changed += changes.Add;
        Assert.Equal((true, false, false), (Layer(inspector, "BackgroundColor").Present, Layer(inspector, "ImageNode").Present, Layer(inspector, "BorderColor").Present));
        Assert.Empty(Layer(inspector, "ImageNode").Rows);
        Layer(inspector, "ImageNode").Add();
        AddComponentChange added = Assert.IsType<AddComponentChange>(Assert.Single(changes));
        Assert.Equal(("ImageNode", "image_mode", "\"Stretch\""), (added.Component, added.Choices!.Single().Key, added.Choices!.Single().Value));

        // Shown already, a color is not made white again.
        Layer(inspector, "BackgroundColor").Add();
        Assert.Single(changes);
    }

    /// <summary>
    /// A border's color is one swatch for its four sides: the color they hold, a dash where they
    /// differ, and picked, given to all four as one change.
    /// </summary>
    [Fact]
    public void ABordersColorIsOneSwatchForItsFourSides()
    {
        ColorSidesRow Sides(InspectorViewModel inspector) => Assert.IsType<ColorSidesRow>(Assert.Single(Layer(inspector, "BorderColor").Rows));

        InspectorViewModel inspector = Carrying(Node(), Background(Clear), Border(White, White, White, White));
        Assert.False(Sides(inspector).All.Mixed);
        Assert.Equal(new LinearColor(1d, 1d, 1d, 1d), Sides(inspector).All.Value);
        Assert.Equal(["Top", "Right", "Bottom", "Left"], Sides(inspector).Sides.Select(side => side.Label));

        inspector = Carrying(Node(), Background(Clear), Border(White, White, White, Black));
        List<Change> changes = [];
        inspector.Changed += changes.Add;
        Assert.True(Sides(inspector).All.Mixed);
        Sides(inspector).All.Set(new LinearColor(0d, 0d, 1d, 1d));
        Assert.Equal(4, Assert.IsType<ManyChange>(Assert.Single(changes)).Changes.Count);
    }

    /// <summary>
    /// An image's Mode is its words in a background's order - Stretch, Tile, 9-Slice, Natural - and
    /// 9-Slice, which Bevy has no value to start from, starts as the editor's slicer.
    /// </summary>
    [Fact]
    public void AnImagesModeIsWordsAndItsNineSliceStartsAsTheEditorSays()
    {
        InspectorViewModel inspector = Carrying(Node(), Background(Clear), Picture());
        WordsRow mode = Layer(inspector, "ImageNode").Rows.OfType<WordsRow>().Single();
        List<Change> changes = [];
        inspector.Changed += changes.Add;

        Assert.Equal(["Stretch", "Tiled", "Sliced", "Auto"], mode.Words.Select(word => word.Variant));
        Assert.Equal(["Stretch", "Tile", "9-Slice", "Natural"], mode.Words.Select(word => word.Word));
        Assert.True(mode.CanChoose("Sliced"));
        Assert.True(mode.Choose("Sliced"));
        Assert.StartsWith("{\"Sliced\":{\"border\":", Assert.IsType<ChoiceChange>(Assert.Single(changes)).After, StringComparison.Ordinal);
        Assert.True(mode.Choose("Auto"));
        Assert.Equal("\"Auto\"", Assert.IsType<ChoiceChange>(changes[1]).After);
        Assert.False(mode.Choose("Auto"));
    }

    /// <summary>A color shown on one of those picked and clear on another is a layer some of them have.</summary>
    [Fact]
    public void ALayerSomeOfThosePickedHaveSaysSo()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: [Node(), Background(White)]) with
        {
            Also = [new InspectionSnapshot(1, B, 2, 0, [], [Node(), Background(Clear)])],
        });

        Assert.True(Layer(inspector, "BackgroundColor").Mixed);
        Assert.False(Layer(inspector, "ImageNode").Mixed);
    }

    /// <summary>A row inside a layer reaches every element picked, as a row of the section does: an image picked for two elements is given to both.</summary>
    [Fact]
    public void ARowInsideALayerReachesEveryElementPicked()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: [Node(), Background(Clear), Picture()]) with
        {
            Also = [new InspectionSnapshot(1, B, 2, 0, [], [Node(), Background(Clear), Picture()])],
        });
        List<Change> changes = [];
        inspector.Changed += changes.Add;

        Layer(inspector, "ImageNode").Rows.OfType<SpriteImageRow>().Single().Set("ui/moon.png");
        Assert.Equal([A, B], Assert.IsType<ManyChange>(Assert.Single(changes)).Changes.Cast<ChoiceChange>().Select(change => change.Entity));
    }

    /// <summary>What none of the groups names - a field a later Bevy adds - is shown after them, as the generic editor shows it.</summary>
    [Fact]
    public void WhatNoGroupNamesIsShownAfterThem()
    {
        IReadOnlyList<InspectorRow> rows = Rows(Inspecting(Node(null, Val("inset_block"))));

        Assert.Equal("Other", Assert.IsType<GroupRow>(rows[^2]).Label);
        FieldsRow others = Assert.IsType<FieldsRow>(rows[^1]);
        Assert.Equal(["inset_block"], Shown(others));
    }
}
