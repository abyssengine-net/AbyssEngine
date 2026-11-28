using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Bevy's <c>Node</c>, a UI element's layout, as foldable groups in the order a layout is thought
/// through - Display, Position, Flex, Align, Size, Margin &amp; Padding, Border, Grid - rather than
/// forty-odd rows in the order Bevy declares them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two of a kind side by side</b>: Width and Height under their names on one row, Min and Max
/// folded below them in the same two columns, Grow beside Shrink, a row gap beside a column gap.
/// <b>A rectangle's four sides as one length</b> - Margin, Padding, the border's width and the
/// corners' radius - with a dash where they differ and a fold opening each; see
/// <see cref="SidesRow"/>. <b>Direction, Wrap and the alignments as pictures</b> of what each value
/// does, drawn along the element's own direction; see <see cref="IconsRow"/>.
/// </para>
/// <para>
/// <b>Nothing of Node's is left out</b>: what no group names - a field a later Bevy adds - is shown
/// after them as the generic editor shows it. Position opens on its own for an element placed
/// absolutely and Grid for one laid out as a grid; every other group starts open.
/// </para>
/// <para>
/// <b>What fills and edges the element is in it too</b>: a Background group of its color, its
/// gradients and its image - Bevy's <c>BackgroundColor</c>, <c>BackgroundGradient</c> and
/// <c>ImageNode</c>, drawn in that order - and the border's color and gradients in Border, each a
/// layer the element carries or not; see <see cref="LayerRow"/> and <see cref="GradientsRow"/>. They stay
/// the components they are, so a script and a stylesheet see no change, and are no sections of their
/// own, nor offered by Add Component, as they come with Node.
/// </para>
/// </remarks>
public sealed class NodeEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Node";

    /// <summary>The engine's name for an element's background color.</summary>
    public const string BackgroundColor = "BackgroundColor";

    /// <summary>The engine's name for an element's image.</summary>
    public const string Image = "ImageNode";

    /// <summary>The engine's name for an element's gradients.</summary>
    public const string BackgroundGradient = "BackgroundGradient";

    /// <summary>The engine's name for its border's gradients.</summary>
    public const string BorderGradient = "BorderGradient";

    /// <summary>The engine's name for an element's border's color.</summary>
    public const string BorderColor = "BorderColor";

    /// <summary>The engine's name for what an element sets over its stylesheets' rules, which its rows' marks show and no row of its own does.</summary>
    public const string Inline = "UiInline";

    /// <inheritdoc/>
    public override string Title => "Node";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component, BackgroundColor, BackgroundGradient, Image, BorderColor, BorderGradient, Inline];

    /// <inheritdoc/>
    /// <remarks>Each layer: elements picked together share Node's section whether they carry it or not.</remarks>
    protected internal override bool Optional(string component) => component != Component;

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows)
    {
        if (rows.ComponentNamed(Component) is not { } node)
        {
            return null;
        }

        var built = new List<InspectorRow>();
        var claimed = new HashSet<string>(StringComparer.Ordinal);

        ChoiceViewModel? Choice(string path)
        {
            claimed.Add(Top(path));
            return rows.ChoiceOf(Component, path);
        }

        FieldViewModel? Field(string path)
        {
            claimed.Add(Top(path));
            return rows.FieldOf(Component, path).Field;
        }

        InspectorRow? Chosen(string path, string label, IReadOnlyDictionary<string, string>? names = null) =>
            Choice(path) is { } found ? new ChoiceRow(label, found, names) : null;

        InspectorRow? Number(string path, string label) =>
            Field(path) is { } found ? new FieldRow(label, found) { Component = node.Id } : null;

        ChoiceViewModel? direction = rows.ChoiceOf(Component, "flex_direction");
        ChoiceViewModel? wrapping = rows.ChoiceOf(Component, "flex_wrap");

        InspectorRow? Icons(string path, string label, IconKind kind) =>
            Choice(path) is { } found ? new IconsRow(label, kind, found, direction, wrapping) : null;

        InspectorRow? Pair(string label, string? leftHeading, string left, string? rightHeading, string right)
        {
            PairSide? one = Side(leftHeading, left);
            PairSide? other = Side(rightHeading, right);
            return one is not null && other is not null ? new PairRow(label, node.Id, one, other) : null;
        }

        PairSide? Side(string? heading, string path) =>
            Choice(path) is { } choice ? new PairSide(heading, choice, null)
            : Field(path) is { } field ? new PairSide(heading, null, field)
            : null;

        InspectorRow? Sides(string label, string path, params (string Label, string Side)[] sides)
        {
            var found = new List<(string Label, ChoiceViewModel Side)>(sides.Length);
            foreach ((string called, string side) in sides)
            {
                if (Choice($"{path}.{side}") is not { Units: not null } choice)
                {
                    return null;
                }

                found.Add((called, choice));
            }

            return new SidesRow(label, path, node.Id, found);
        }

        void Group(string label, bool open, params InspectorRow?[] members)
        {
            InspectorRow[] present = [.. members.OfType<InspectorRow>()];
            if (present.Length > 0)
            {
                built.Add(new GroupRow(label, open, present.Length));
                built.AddRange(present);
            }
        }

        // A fold inside a group: the rows under it, after it, counted as the group's too.
        InspectorRow?[] Fold(string label, params InspectorRow?[] members)
        {
            InspectorRow[] present = [.. members.OfType<InspectorRow>()];
            return present.Length == 0 ? [] : [new GroupRow(label, false, present.Length, inner: true), .. present];
        }

        (string, string)[] edges = [("Top", "top"), ("Right", "right"), ("Bottom", "bottom"), ("Left", "left")];

        Group(
            "Display",
            true,
            Chosen("display", "Display"),
            Chosen("box_sizing", "Box Sizing"),
            Chosen("overflow.x", "Overflow X"),
            Chosen("overflow.y", "Overflow Y"),
            Pair("Clip Margin", "Box", "overflow_clip_margin.visual_box", "Margin", "overflow_clip_margin"),
            Number("scrollbar_width", "Scrollbar Width"),
            Chosen("direction", "Inline Direction", Directions));

        Group(
            "Position",
            rows.ChoiceOf(Component, "position_type")?.Variant == "Absolute",
            Chosen("position_type", "Position Type"),
            Chosen("left", "Left"),
            Chosen("right", "Right"),
            Chosen("top", "Top"),
            Chosen("bottom", "Bottom"));

        Group(
            "Flex",
            true,
            Chosen("flex_basis", "Basis"),
            Pair(string.Empty, "Shrink", "flex_shrink", "Grow", "flex_grow"),
            Icons("flex_direction", "Direction", IconKind.Direction),
            Icons("flex_wrap", "Wrap", IconKind.Wrap),
            Pair("Gap", "Row", "row_gap", "Column", "column_gap"));

        Group(
            "Align",
            true,
            Icons("align_items", "Align Items", IconKind.Items),
            Icons("justify_content", "Justify Content", IconKind.Justify),
            Icons("align_self", "Align Self", IconKind.Self),
            Icons("align_content", "Align Content", IconKind.Content));

        InspectorRow?[] size =
        [
            Pair("Size", "Width", "width", "Height", "height"),
            .. Fold(
                "Min - Max",
                Pair("Min", null, "min_width", null, "min_height"),
                Pair("Max", null, "max_width", null, "max_height")),
            Chosen("aspect_ratio", "Aspect Ratio"),
        ];
        Group("Size", true, size);

        ChoiceViewModel? color = rows.ChoiceOf(BackgroundColor, "0") is { Color: not null } found ? found : null;
        Group(
            "Background",
            true,
            Colors("Color", BackgroundColor, color is null ? [] : [color], color is null ? null : new ChoiceRow("Color", color)),
            Gradients(rows, BackgroundGradient),
            Layer(
                rows,
                "Image",
                Image,
                [new("image_mode", "\"Stretch\"")],
                rows.ChoiceOf(Image, SpriteImageRow.Path) is { } image ? new SpriteImageRow(image) : null,
                rows.ChoiceOf(Image, "image_mode") is { } mode ? new WordsRow("Mode", mode, ImageModes) : null,
                rows.Choice(Image, "color", "Tint"),
                rows.Ticks(Image, "Flip", ("flip_x", "X"), ("flip_y", "Y")),
                rows.Choice(Image, "visual_box", "Box", Boxes),
                rows.Choice(Image, "rect", "Region")));

        Group(
            "Margin & Padding",
            true,
            Sides("Margin", "margin", edges),
            Sides("Padding", "padding", edges));

        Group(
            "Border",
            true,
            Sides("Width", "border", edges),
            Sides("Radius", "border_radius", ("Top Left", "top_left.x"), ("Top Right", "top_right.x"), ("Bottom Right", "bottom_right.x"), ("Bottom Left", "bottom_left.x")),
            BorderSides(rows) is { } border ? Colors("Color", BorderColor, [.. border.Sides.Select(side => side.Side)], border) : Colors("Color", BorderColor, [], null),
            Gradients(rows, BorderGradient));

        Group(
            "Grid",
            rows.ChoiceOf(Component, "display")?.Variant == "Grid",
            Chosen("grid_auto_flow", "Auto Flow"),
            Chosen("justify_items", "Justify Items"),
            Chosen("justify_self", "Justify Self"),
            Chosen("grid_row.start", "Row Start"),
            Chosen("grid_row.span", "Row Span"),
            Chosen("grid_row.end", "Row End"),
            Chosen("grid_column.start", "Column Start"),
            Chosen("grid_column.span", "Column Span"),
            Chosen("grid_column.end", "Column End"));

        // What none of the groups names, as the generic editor shows it: nothing of Node's left out.
        string[] rest =
        [
            .. node.Fields.Select(field => Top(field.Name))
                .Concat(node.Choices.Select(choice => Top(choice.Path)))
                .Where(name => name.Length > 0 && !claimed.Contains(name))
                .Distinct(StringComparer.Ordinal),
        ];
        if (rest.Length > 0 && rows.Part(Component, rest) is { } others)
        {
            built.Add(new GroupRow("Other", true, 1));
            built.Add(others);
        }

        return built.Count > 0 ? built : null;
    }

    /// <summary>
    /// A layer that is a component of the element's or not - its image - its rows while the element
    /// carries it: put on starting as <paramref name="starting"/> says, and taken off with what Bevy
    /// worked out for it alone.
    /// </summary>
    private static LayerRow Layer(InspectorRows rows, string label, string component, IReadOnlyList<KeyValuePair<string, string>>? starting, params InspectorRow?[] within)
    {
        bool carried = rows.ComponentNamed(component) is not null;
        return new LayerRow(
            label,
            component,
            [.. within.OfType<InspectorRow>()],
            () => carried,
            inspector => inspector?.Mark(component, carry: true, starting),
            inspector => inspector?.TakeOff(component));
    }

    /// <summary>
    /// A layer that is colors of a component every element carries - Bevy's <c>Node</c> requires its
    /// background's and its border's (bevy_ui 0.19.1, <c>src/ui_node.rs</c>, <c>Node</c>'s
    /// <c>#[require]</c>) - there while any of them shows, as none does while it is clear: put on as
    /// white where none shows, and taken away by making each clear, each one change.
    /// </summary>
    private static LayerRow Colors(string label, string component, IReadOnlyList<ChoiceViewModel> colors, InspectorRow? within) =>
        new(
            label,
            component,
            within is null ? [] : [within],
            () => colors.Any(Shows),
            inspector => Paint(inspector, component, colors, new LinearColor(1d, 1d, 1d, 1d), all: false),
            inspector => Paint(inspector, component, colors, new LinearColor(0d, 0d, 0d, 0d), all: true));

    /// <summary>Whether a color shows: it is not clear.</summary>
    private static bool Shows(ChoiceViewModel color) => color.Color is { Value.A: > 0d };

    /// <summary>
    /// Gives <paramref name="colors"/> <paramref name="to"/> on every element picked - or, unless
    /// <paramref name="all"/>, on those whose colors all are clear - as one change.
    /// </summary>
    private static void Paint(InspectorViewModel? inspector, string component, IReadOnlyList<ChoiceViewModel> colors, LinearColor to, bool all)
    {
        if (colors.Count == 0)
        {
            return;
        }

        using IDisposable? together = inspector?.Together($"{component} {(all ? "cleared" : "shown")}");
        var clear = new HashSet<ComponentViewModel>();
        colors[0].Picked(each => clear.Add(each.Owner));
        foreach (ChoiceViewModel color in colors)
        {
            color.Picked(each =>
            {
                if (Shows(each))
                {
                    clear.Remove(each.Owner);
                }
            });
        }

        foreach (ChoiceViewModel color in colors)
        {
            color.Picked(each =>
            {
                if (all || clear.Contains(each.Owner))
                {
                    each.Pick(to);
                }
            });
        }
    }

    /// <summary>
    /// A layer of gradients, a background's or a border's: Bevy's list of them, put on holding one,
    /// white to black from the top, and edited as rows; see <see cref="GradientsRow"/>.
    /// </summary>
    private static LayerRow Gradients(InspectorRows rows, string component) =>
        Layer(
            rows,
            "Gradient",
            component,
            [new("0", $"[{GradientsRow.Starting}]")],
            rows.ChoiceOf(component, "0") is { } list ? new GradientsRow("Gradient", list) : null);

    /// <summary>The border's color as one swatch for its four sides, or null where the element has none.</summary>
    private static ColorSidesRow? BorderSides(InspectorRows rows)
    {
        var sides = new List<(string Label, ChoiceViewModel Side)>(4);
        foreach ((string label, string path) in new[] { ("Top", "top"), ("Right", "right"), ("Bottom", "bottom"), ("Left", "left") })
        {
            if (rows.ChoiceOf(BorderColor, path) is not { Color: not null } side)
            {
                return null;
            }

            sides.Add((label, side));
        }

        return new ColorSidesRow("Color", BorderColor, sides[0].Side.ComponentId, sides);
    }

    /// <summary>
    /// An image's modes, as its Mode row shows them: Stretch first, as a background wants; 9-Slice
    /// started with an 8-pixel inset all round, the middle and the sides stretched, where Bevy's own
    /// slicer starts with none, which draws as Stretch, or with no value at all in a world that has
    /// not registered its default (bevy_sprite 0.19.1, <c>src/texture_slice/slicer.rs:15-24</c>);
    /// and Bevy's Auto as Natural, the element sized to the picture.
    /// </summary>
    private static readonly IReadOnlyList<(string Variant, string Word, string? Starting)> ImageModes =
    [
        ("Stretch", "Stretch", null),
        ("Tiled", "Tile", null),
        ("Sliced", "9-Slice", "{\"Sliced\":{\"border\":{\"min_inset\":[8.0,8.0],\"max_inset\":[8.0,8.0]},\"center_scale_mode\":\"Stretch\",\"sides_scale_mode\":\"Stretch\",\"max_corner_scale\":1.0}}"),
        ("Auto", "Natural", null),
    ];

    /// <summary>What the boxes an image can fill are called on their buttons.</summary>
    private static readonly IReadOnlyDictionary<string, string> Boxes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ContentBox"] = "Content",
        ["PaddingBox"] = "Padding",
        ["BorderBox"] = "Border",
    };

    /// <summary>What Bevy's inline directions are called on their buttons.</summary>
    private static readonly IReadOnlyDictionary<string, string> Directions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Ltr"] = "Left to Right",
        ["Rtl"] = "Right to Left",
    };

    /// <summary>The field a path is in: <c>margin</c> for <c>margin.left</c>.</summary>
    private static string Top(string path)
    {
        int dot = path.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? path : path[..dot];
    }
}

/// <summary>
/// A heading that folds the rows after it away, <see cref="Count"/> of them: one of
/// <see cref="NodeEditor"/>'s groups, or a fold inside one - Size's Min - Max.
/// </summary>
/// <remarks>
/// The rows it folds stay rows of the section's own, after it, so each does what it does to every
/// entity picked as it would anywhere; the heading only says how many are its. A fold inside a
/// group is counted among the group's rows, and its rows too.
/// </remarks>
public sealed class GroupRow : InspectorRow
{
    internal GroupRow(string label, bool open, int count, bool inner = false)
        : base(label, label)
    {
        Open = open;
        Count = count;
        Inner = inner;
    }

    /// <summary>Whether it is open the first time it is shown; after that it stays as somebody left it.</summary>
    public bool Open { get; }

    /// <summary>How many of the rows after it are its.</summary>
    public int Count { get; }

    /// <summary>Whether it is a fold inside a group, drawn as a row is, rather than a group's heading.</summary>
    public bool Inner { get; }
}

/// <summary>
/// One of what an element is filled or edged with - its color, its image, its border's color - a
/// component of its own the element carries or not: its rows while it does, put on by its group's
/// + and taken off by its x.
/// </summary>
/// <remarks>
/// <para>
/// What it is stays what it was, so a script and a stylesheet see it as they always did; only where
/// the Inspector shows it changes. An image is a component the element carries or not: put on, it
/// starts stretched across the element, and taken off, it goes with what Bevy worked out for it
/// alone. A color is a component every element carries, clear unless set: there while it shows,
/// put on as white and taken away by making it clear.
/// </para>
/// <para>
/// With several picked it is put on each that lacks it and taken off each that has it, as one
/// change; while only some have it, it says so and shows none of its rows.
/// </para>
/// </remarks>
public sealed class LayerRow : InspectorRow
{
    private readonly Func<bool> _present;
    private readonly Action<InspectorViewModel?> _add;
    private readonly Action<InspectorViewModel?> _remove;

    internal LayerRow(string label, string code, IReadOnlyList<InspectorRow> rows, Func<bool> present, Action<InspectorViewModel?> add, Action<InspectorViewModel?> remove)
        : base(label, code)
    {
        Rows = rows;
        _present = present;
        _add = add;
        _remove = remove;
    }

    /// <summary>Whether the element has it: carries the image, or shows the color.</summary>
    public bool Present => _present();

    /// <summary>Whether some of those picked carry it and some do not.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Its rows, while the element carries it.</summary>
    public IReadOnlyList<InspectorRow> Rows { get; }

    /// <inheritdoc/>
    internal override IReadOnlyList<InspectorRow> Within => Rows;

    /// <summary>Puts it on every element picked that lacks it, as one change.</summary>
    public void Add() => _add(Inspector);

    /// <summary>Takes it off every element picked that has it, as one change.</summary>
    public void Remove() => _remove(Inspector);

    /// <inheritdoc/>
    internal override void Refresh()
    {
        foreach (InspectorRow row in Rows)
        {
            row.Refresh();
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        LayerRow[] same = [.. peers.OfType<LayerRow>()];
        bool mixed = same.Any(peer => peer.Present != Present);
        if (mixed != Mixed)
        {
            Mixed = mixed;
            Notify(nameof(Mixed));
        }

        LayerRow[] alike = [.. same.Where(peer => peer.Rows.Count == Rows.Count)];
        for (int at = 0; at < Rows.Count; at++)
        {
            Rows[at].Compare([.. alike.Select(peer => peer.Rows[at]).Where(peer => peer.GetType() == Rows[at].GetType())]);
        }
    }
}

/// <summary>
/// A rectangle's four sides' colors as one swatch - a border's - the color all four hold, or a
/// dash where they differ; picked, given to all four as one change; and a fold opening each.
/// </summary>
public sealed class ColorSidesRow : InspectorRow
{
    internal ColorSidesRow(string label, string code, ComponentId component, IReadOnlyList<(string Label, ChoiceViewModel Side)> sides)
        : base(label, code)
    {
        Component = component;
        Sides = sides;
        ColorViewModel first = sides[0].Side.Color!;
        All = new ColorViewModel(
            label,
            first.Value,
            value => Each(side => side.Set(value)),
            alpha: first.ShowsAlpha,
            computed: sides.Any(side => side.Side.Computed),
            held: holding => Each(side => side.Editing = holding, together: false));
        Follow();
    }

    /// <summary>The component the sides are in.</summary>
    public ComponentId Component { get; }

    /// <summary>Each side, by what the fold calls it, in order: top, right, bottom, left.</summary>
    public IReadOnlyList<(string Label, ChoiceViewModel Side)> Sides { get; }

    /// <summary>The color all four hold, as one swatch: picked, given to every side.</summary>
    public ColorViewModel All { get; }

    /// <summary>Whether any side shows the Animation window's clip at the playhead.</summary>
    public bool Animated => Sides.Any(each => each.Side.Animated);

    /// <inheritdoc/>
    internal override void Refresh() => Follow();

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers) => Follow();

    /// <summary>Shows the color the sides hold, and the dash where they or those picked differ.</summary>
    private void Follow()
    {
        ColorViewModel?[] colors = [.. Sides.Select(each => each.Side.Color)];
        if (colors[0] is not { } first)
        {
            return;
        }

        All.Update(first.Value);
        All.Differs(colors.Any(color => color is null || color.Mixed || color.Value != first.Value));
    }

    private void Each(Action<ColorViewModel> act, bool together = true)
    {
        using IDisposable? gathered = together ? Inspector?.Together($"{Sides[0].Side.ComponentName}.{Code}") : null;
        foreach ((_, ChoiceViewModel side) in Sides)
        {
            if (side.Color is { } color)
            {
                act(color);
            }
        }
    }
}

/// <summary>
/// An enum as words side by side in an order of the editor's, each called as the editor says, the
/// one held lit, and the numbers of the variant held under them: an image's Mode - Stretch, Tile,
/// 9-Slice, Natural. A variant the editor gives a value to start from starts as that, where the
/// engine's would be no use or the engine has none.
/// </summary>
public sealed class WordsRow : InspectorRow
{
    internal WordsRow(string label, ChoiceViewModel choice, IReadOnlyList<(string Variant, string Word, string? Starting)> words)
        : base(label, choice.Path)
    {
        Choice = choice;
        Words = [.. words.Where(word => choice.Variants.Any(variant => variant.Name == word.Variant))];
    }

    /// <summary>The enum.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>Its variants, in the order shown, each with its word and, where the engine has none, the value it starts as.</summary>
    public IReadOnlyList<(string Variant, string Word, string? Starting)> Words { get; }

    /// <summary>Whether <paramref name="variant"/> can be chosen: the engine or the editor has a value to start it as.</summary>
    public bool CanChoose(string variant) =>
        Words.Any(word => word.Variant == variant && word.Starting is not null)
        || Choice.Variants.Any(each => each.Name == variant && ChoiceViewModel.CanChoose(each));

    /// <summary>
    /// Chooses <paramref name="variant"/>, for every entity picked, as one change: starting as the
    /// editor says where it says, and as the engine does otherwise.
    /// </summary>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool Choose(string variant) =>
        Words.FirstOrDefault(word => word.Variant == variant).Starting is { } starting
            ? Choice.ChooseWith(variant, starting)
            : Choice.Choose(variant);
}

/// <summary>Which of Node's layout lists an <see cref="IconsRow"/> pictures, and so along which axis its pictures run.</summary>
public enum IconKind
{
    /// <summary>The flex direction: which way the children run.</summary>
    Direction,

    /// <summary>Whether the children wrap onto more lines.</summary>
    Wrap,

    /// <summary>Align Items: the children across the cross axis.</summary>
    Items,

    /// <summary>Justify Content: the children along the main axis.</summary>
    Justify,

    /// <summary>Align Self: the element itself across its parent's cross axis.</summary>
    Self,

    /// <summary>Align Content: the lines of children across the cross axis.</summary>
    Content,
}

/// <summary>
/// One of Node's layout lists - Direction, Wrap, Align Items, Justify Content, Align Self, Align
/// Content - as a row of buttons, each a small picture of what its value does to the element, the
/// one it holds lit; the values seldom used behind three dots at the row's end, lit while one of them is.
/// </summary>
/// <remarks>
/// <para>
/// <b>The pictures follow the element's direction</b>: drawn for a row, a column's are turned across
/// their diagonal, so a column's Justify Content packs boxes from the top; a reversed direction runs
/// Justify Content's the other way, and wrapping reversed runs Align Items' and Align Content's the
/// other way - what each value does to this element, not to a row in general. Align Self's are drawn
/// for a row: it is the parent's direction that turns them.
/// </para>
/// <para>
/// The enum is the component's own, so it is chosen, held, copied and undone as any is, and with
/// several picked, given to each. Shown here are Bevy's Flex Start and Flex End, as Start and End;
/// its Start and End, which follow the writing direction instead, are behind the three dots.
/// </para>
/// </remarks>
public sealed class IconsRow : InspectorRow
{
    /// <summary>The values a layout is made of, each a button, in the order they are shown; the rest of the enum's are behind the three dots.</summary>
    private static readonly Dictionary<IconKind, string[]> Common = new()
    {
        [IconKind.Direction] = ["Row", "RowReverse", "Column", "ColumnReverse"],
        [IconKind.Wrap] = ["NoWrap", "Wrap", "WrapReverse"],
        [IconKind.Items] = ["Default", "FlexStart", "Center", "FlexEnd", "Stretch"],
        [IconKind.Justify] = ["FlexStart", "Center", "FlexEnd", "SpaceBetween", "SpaceAround", "SpaceEvenly"],
        [IconKind.Self] = ["Auto", "FlexStart", "Center", "FlexEnd", "Stretch"],
        [IconKind.Content] = ["Default", "FlexStart", "Center", "FlexEnd", "Stretch", "SpaceBetween", "SpaceAround"],
    };

    private readonly ChoiceViewModel? _direction;
    private readonly ChoiceViewModel? _wrap;

    internal IconsRow(string label, IconKind kind, ChoiceViewModel choice, ChoiceViewModel? direction, ChoiceViewModel? wrap)
        : base(label, choice.Path)
    {
        Kind = kind;
        Choice = choice;
        _direction = direction;
        _wrap = wrap;
        string[] common = Common[kind];
        Shown = [.. common.Where(name => choice.Variants.Any(variant => variant.Name == name))];
        Rare = [.. choice.Variants.Select(variant => variant.Name).Where(name => !common.Contains(name))];
        Auto = Shown.FirstOrDefault(name => name is "Default" or "Auto");
    }

    /// <summary>Which list it is.</summary>
    public IconKind Kind { get; }

    /// <summary>The enum.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>The values shown as buttons, in order.</summary>
    public IReadOnlyList<string> Shown { get; }

    /// <summary>The values behind the three dots, in the order the enum declares them.</summary>
    public IReadOnlyList<string> Rare { get; }

    /// <summary>The value written as a word rather than drawn - Default, or Align Self's Auto - or null for none.</summary>
    public string? Auto { get; }

    /// <summary>The value it holds, or null where those picked hold different ones.</summary>
    public string? Held => Choice.Mixed ? null : Choice.Variant;

    /// <summary>Whether it holds one of the values behind the three dots.</summary>
    public bool RareHeld => Held is { } held && Rare.Contains(held);

    /// <summary>
    /// Whether its pictures are drawn for a column: the element runs as one. Direction's own are drawn
    /// as they are, and Align Self's for a row: it places the element across its parent's cross axis,
    /// which the parent's direction turns, not its own.
    /// </summary>
    public bool Column => Kind is not (IconKind.Direction or IconKind.Self) && _direction is { Mixed: false, Variant: "Column" or "ColumnReverse" };

    /// <summary>Whether its pictures run the main axis the other way: Justify Content's, for a reversed direction.</summary>
    public bool MainReversed => Kind == IconKind.Justify && _direction is { Mixed: false, Variant: "RowReverse" or "ColumnReverse" };

    /// <summary>Whether its pictures run the cross axis the other way: Align Items' and Align Content's, for wrapping reversed.</summary>
    public bool CrossReversed => Kind is IconKind.Items or IconKind.Content && _wrap is { Mixed: false, Variant: "WrapReverse" };

    /// <summary>Chooses <paramref name="variant"/>, for every entity picked, as one change.</summary>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool Choose(string variant) => Choice.Choose(variant);
}

/// <summary>One of a <see cref="PairRow"/>'s two: an enum or a number, under a heading of its own or none.</summary>
/// <param name="Heading">What is written above it, or null for nothing: <c>Width</c>.</param>
/// <param name="Choice">The enum it is - a length, words or a list - or null for a number.</param>
/// <param name="Field">The number it is, or null for an enum.</param>
public sealed record PairSide(string? Heading, ChoiceViewModel? Choice, FieldViewModel? Field)
{
    /// <summary>The path of what it is, in its component: <c>width</c>.</summary>
    public string Path => Choice?.Path ?? Field?.Name ?? string.Empty;
}

/// <summary>
/// Two of a kind side by side under one name: Width and Height, Grow beside Shrink. Each is the
/// enum or the number it is, edited, held, copied and undone as it is on a row of its own.
/// </summary>
public sealed class PairRow : InspectorRow
{
    internal PairRow(string label, ComponentId component, PairSide left, PairSide right)
        : base(label, $"{left.Path},{right.Path}")
    {
        Component = component;
        Left = left;
        Right = right;
    }

    /// <summary>The component both are in.</summary>
    public ComponentId Component { get; }

    /// <summary>The one on the left.</summary>
    public PairSide Left { get; }

    /// <summary>The one on the right.</summary>
    public PairSide Right { get; }

    /// <summary>Whether either shows the Animation window's clip at the playhead.</summary>
    public bool Animated => Animates(Left) || Animates(Right);

    private static bool Animates(PairSide side) => side.Choice?.Animated ?? side.Field?.Animated ?? false;
}

/// <summary>
/// A rectangle's four sides as one length - Margin, Padding, a border's width, the corners' radius -
/// with a dash where they differ, and a fold opening each as a length of its own.
/// </summary>
/// <remarks>
/// <para>
/// <b>A number typed is given to every side</b>, each in its own unit, and a unit chosen to every
/// side, each keeping its number - as one change, and on every entity picked. A side holding
/// another length than the rest shows the dash, as several picked holding different ones do.
/// </para>
/// <para>
/// Copied, it is the length all four hold, <c>6px</c>; pasted, every side is given it.
/// </para>
/// </remarks>
public sealed class SidesRow : InspectorRow, ICopyable
{
    internal SidesRow(string label, string code, ComponentId component, IReadOnlyList<(string Label, ChoiceViewModel Side)> sides)
        : base(label, code)
    {
        Component = component;
        Sides = sides;
    }

    /// <summary>The component the sides are in.</summary>
    public ComponentId Component { get; }

    /// <summary>Each side, by what the fold calls it, in order: top, right, bottom, left.</summary>
    public IReadOnlyList<(string Label, ChoiceViewModel Side)> Sides { get; }

    /// <summary>The units a side can be in.</summary>
    public IReadOnlyList<UnitChoice> Units => Sides[0].Side.Units ?? [];

    /// <summary>Whether every side holds the same length, on every entity picked.</summary>
    public bool Same
    {
        get
        {
            ChoiceViewModel first = Sides[0].Side;
            return Sides.All(each => !each.Side.Mixed
                && JsonText.Same.Equals(each.Side.Value, first.Value)
                && each.Side.Fields.SelectMany(row => row.Shown).All(box => !box.Mixed));
        }
    }

    /// <summary>The unit all four hold, or null where they differ.</summary>
    public UnitChoice? Unit => Same ? Sides[0].Side.Unit : null;

    /// <summary>The number all four hold, or null where they differ or hold none.</summary>
    public double? Number => Same ? Sides[0].Side.NumberHeld() : null;

    /// <summary>Whether any side shows the Animation window's clip at the playhead.</summary>
    public bool Animated => Sides.Any(each => each.Side.Animated);

    /// <summary>Whether Bevy works any side out for itself, so none is set here.</summary>
    public bool Computed => Sides.Any(each => each.Side.Computed);

    /// <summary>Whether its box is being dragged or typed in, or its list is open: every side held against the world meanwhile.</summary>
    public bool Editing
    {
        get => Sides[0].Side.Editing;
        set
        {
            foreach ((_, ChoiceViewModel side) in Sides)
            {
                side.Editing = value;
            }
        }
    }

    /// <summary>Whether <paramref name="unit"/> can be chosen for every side.</summary>
    public bool CanChooseUnit(UnitChoice unit) => Sides.All(each => each.Side.CanChooseUnit(unit));

    /// <summary>Gives every side <paramref name="number"/>, each in its own unit, as one change.</summary>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool SetNumber(double number) => All(side => side.SetNumber(number));

    /// <summary>Gives every side the unit <paramref name="variant"/>, each keeping its number, as one change.</summary>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool ChooseUnit(string variant) => All(side => side.ChooseUnit(variant));

    /// <inheritdoc/>
    public string? Copied => Same ? Sides[0].Side.LengthCopy?.Copied : null;

    /// <inheritdoc/>
    public string? WhyNotPasted(string? text) => Sides[0].Side.LengthCopy is { } copy ? copy.WhyNotPasted(text) : Copying.Unsettable;

    /// <inheritdoc/>
    public bool Paste(string text) => All(side => side.LengthCopy?.Paste(text) == true);

    /// <summary>Does <paramref name="act"/> to every side, as one change.</summary>
    private bool All(Func<ChoiceViewModel, bool> act)
    {
        using IDisposable? together = Inspector?.Together($"{Sides[0].Side.ComponentName}.{Code}");
        bool done = false;
        foreach ((_, ChoiceViewModel side) in Sides)
        {
            done |= act(side);
        }

        return done;
    }
}
