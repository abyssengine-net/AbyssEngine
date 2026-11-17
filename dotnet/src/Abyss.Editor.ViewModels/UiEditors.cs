using Abyss.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A UI element's <c>UiTransform</c> as Translation, Rotation and Scale, its rotation one angle in
/// degrees, clockwise as Bevy turns it, rather than the cosine and sine it keeps.
/// </summary>
/// <remarks>
/// Translation and Scale are its fields as the generic editor shows them, a length with its unit
/// and two numbers; see <see cref="TurnRow"/> for the angle.
/// </remarks>
public sealed class UiTransformEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "UiTransform";

    /// <inheritdoc/>
    public override string Title => "UI Transform";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.Part(Component, "translation") is { } translation
        && rows.Turn(Component, "rotation", "Rotation") is { } rotation
        && rows.Part(Component, "scale") is { } scale
            ? [translation, rotation, scale]
            : null;
}

/// <summary>
/// A dropdown's <c>UiDropdown</c>: the option it has picked, from its own options by their words, and
/// where its list opens.
/// </summary>
/// <remarks>
/// Picked is the component's number, the option's place among the dropdown's counted from none, so
/// it is held and undone as the generic editor's is; see <see cref="PickedRow"/>.
/// </remarks>
public sealed class UiDropdownEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "UiDropdown";

    /// <summary>What the Opens list calls the places a list opens, where the words of their names are not enough.</summary>
    private static readonly Dictionary<string, string> OpensNames = new(StringComparer.Ordinal)
    {
        ["UnderTheField"] = "Under the Field",
    };

    /// <inheritdoc/>
    public override string Title => "UI Dropdown";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.FieldOf(Component, PickedRow.Field) is ({ } owner, { Values.Count: 1 } picked)
        && rows.Choice(Component, "opens", "Opens", OpensNames) is { } opens
            ? [new PickedRow(owner, picked), opens]
            : null;
}

/// <summary>
/// The option a dropdown has picked, as a list of its options by their words, as the last capture
/// read them. See <see cref="UiDropdownEditor"/>.
/// </summary>
/// <remarks>
/// Picking one writes its place to the field, on every entity picked, as one change, as the generic
/// editor writes a number; a number past the options, which the engine shows as its last, is said as
/// the number it is.
/// </remarks>
public sealed class PickedRow : InspectorRow
{
    /// <summary>The field the component keeps it in.</summary>
    public const string Field = "picked";

    private readonly FieldViewModel _field;

    internal PickedRow(ComponentViewModel component, FieldViewModel field)
        : base("Picked", Field)
    {
        Component = component.Id;
        _field = field;
    }

    /// <summary>The component it is a field of.</summary>
    public ComponentId Component { get; }

    /// <summary>The field.</summary>
    public FieldViewModel Value => _field;

    /// <summary>The words of each of the dropdown's options, in order.</summary>
    public IReadOnlyList<string> Options => Inspector?.DropdownOptions ?? [];

    /// <summary>The place of the option picked among them, counted from none; null while the entities picked have others.</summary>
    public int? Picked => _field.Values[0].Mixed ? null : (int)Math.Min(_field.Values[0].Exact.ToUInt64(), int.MaxValue);

    /// <summary>What the row says it has picked: the option's words, the number past the options, or null while the entities picked have others.</summary>
    public string? Shown => Picked switch
    {
        null => null,
        { } at when at < Options.Count => Options[at],
        { } at => at.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>Picks the option at <paramref name="place"/>, on every entity picked, as one change.</summary>
    /// <returns>Whether it could be written.</returns>
    public bool Pick(int place)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(place);
        if (_field.ReadOnly)
        {
            return false;
        }

        _field.Values[0].Exact = FieldValue.Whole((ulong)place);
        return true;
    }
}

/// <summary>
/// The stylesheets a UI document's top element names, as a list in its inspector: each dragged into
/// order, taken away by its cross, and one added from the project's sheets or dropped from the
/// Project panel — as a document's own inspector lists them, edited on the element while the
/// document is open on its own.
/// </summary>
/// <remarks>
/// The engine keeps them among the element's choices (<c>abyss_core::ui::style</c>), so a change is
/// held and undone as any enum's is, and with several picked, given to each as one change.
/// </remarks>
public sealed class UiStyleSheetsEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "UiStyleSheets";

    /// <inheritdoc/>
    public override string Title => "Style Sheets";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.ChoiceOf(Component, StyleSheetsRow.Path) is { } sheets ? [new StyleSheetsRow(sheets)] : null;
}

/// <summary>
/// The stylesheets a document's top element is styled by, in order — a later one's rule above an
/// earlier one's — as a list a sheet is added to, taken from and moved in. See
/// <see cref="UiStyleSheetsEditor"/>.
/// </summary>
/// <remarks>
/// Kept by the engine as <c>null</c> for none, or a list of sheets each <c>{"css": path}</c> with
/// the file's identity beside it where the project knows it, which finds it where it moved.
/// </remarks>
public sealed class StyleSheetsRow : InspectorRow
{
    /// <summary>Where the element keeps its sheets among its choices.</summary>
    public const string Path = "sheets";

    private readonly ChoiceViewModel _choice;

    internal StyleSheetsRow(ChoiceViewModel choice)
        : base("Style Sheets", Path) => _choice = choice;

    /// <summary>The sheets, by their paths under the asset root, in order.</summary>
    public IReadOnlyList<string> Sheets => [.. Listed(_choice.Value).Select(sheet => sheet.Css)];

    /// <summary>Whether the others picked are styled by other sheets.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Adds the sheet at <paramref name="path"/> last, the file of <paramref name="id"/>; nothing for one listed already.</summary>
    public void Add(string path, string? id = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Across<StyleSheetsRow>(row =>
        {
            List<(string Css, string? Guid)> sheets = Listed(row._choice.Value);
            if (!sheets.Any(sheet => sheet.Css == path))
            {
                sheets.Add((path, id));
                row.Write(sheets, $"{path} added to its style sheets");
            }
        });
    }

    /// <summary>Takes away the sheet at <paramref name="index"/>.</summary>
    public void Remove(int index) => Across<StyleSheetsRow>(row =>
    {
        List<(string Css, string? Guid)> sheets = Listed(row._choice.Value);
        if (index >= 0 && index < sheets.Count)
        {
            string gone = sheets[index].Css;
            sheets.RemoveAt(index);
            row.Write(sheets, $"{gone} taken from its style sheets");
        }
    });

    /// <summary>Moves the sheet at <paramref name="from"/> to <paramref name="to"/>, the others moving aside.</summary>
    public void Move(int from, int to) => Across<StyleSheetsRow>(row =>
    {
        List<(string Css, string? Guid)> sheets = Listed(row._choice.Value);
        if (from >= 0 && from < sheets.Count && to >= 0 && to < sheets.Count && from != to)
        {
            (string Css, string? Guid) moved = sheets[from];
            sheets.RemoveAt(from);
            sheets.Insert(to, moved);
            row.Write(sheets, $"{moved.Css} moved in its style sheets");
        }
    });

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<StyleSheetsRow>().Any(peer => !peer.Sheets.SequenceEqual(Sheets, StringComparer.Ordinal));
        if (mixed != Mixed)
        {
            Mixed = mixed;
            Notify(nameof(Mixed));
        }
    }

    /// <summary>Gives the element <paramref name="sheets"/>, as the engine keeps them.</summary>
    private void Write(List<(string Css, string? Guid)> sheets, string what)
    {
        string value = sheets.Count == 0
            ? "null"
            : new JsonArray([.. sheets.Select(sheet => (JsonNode)(sheet.Guid is { Length: > 0 } guid
                ? new JsonObject { ["css"] = sheet.Css, ["guid"] = guid }
                : new JsonObject { ["css"] = sheet.Css }))]).ToJsonString();
        _choice.Write(value, what);
    }

    /// <summary>The sheets a value lists, each its path and the identity beside it, if any.</summary>
    private static List<(string Css, string? Guid)> Listed(string value)
    {
        try
        {
            if (JsonNode.Parse(value) is not JsonArray listed)
            {
                return [];
            }

            return [.. listed.OfType<JsonObject>()
                .Select(sheet => (Css: sheet["css"]?.GetValue<string>() ?? string.Empty, Guid: sheet["guid"]?.GetValue<string>()))
                .Where(sheet => sheet.Css.Length > 0)];
        }
        catch (Exception unreadable) when (unreadable is JsonException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }
}

/// <summary>
/// The engine's <c>UiPanel</c>, a document shown in the world, as one section: its fields as the
/// generic editor shows them, and on the right of its header how many pixels its picture is.
/// </summary>
/// <remarks>
/// The picture is its Size by its Pixels Per Unit, each side rounded, one at least and
/// <see cref="MostPixels"/> at most, as the engine makes it (<c>abyss_core::ui::panel</c>): what
/// Pixels Per Unit buys, said as it is dragged.
/// </remarks>
public sealed class UiPanelEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "UiPanel";

    /// <summary>The most pixels a panel's picture is across, either way, as the engine has it.</summary>
    public const int MostPixels = 4096;

    /// <inheritdoc/>
    public override string Title => "UI Panel";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override string? Detail(IReadOnlyList<ComponentViewModel> members) =>
        members.FirstOrDefault(member => member.Name == Component) is { } panel
        && Pixels(panel) is { } pixels
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{pixels.Width} × {pixels.Height} px")
            : null;

    /// <summary>
    /// How many pixels the picture of <paramref name="panel"/> is, each way; null where its size or
    /// its pixels per unit differ between the entities picked.
    /// </summary>
    public static (int Width, int Height)? Pixels(ComponentViewModel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        FieldViewModel? size = panel.Fields.FirstOrDefault(field => field.Name == "size");
        FieldViewModel? per = panel.Fields.FirstOrDefault(field => field.Name == "pixels_per_unit");
        if (size is not { Values.Count: 2 } || per is not { Values.Count: 1 }
            || size.Values.Any(value => value.Mixed) || per.Values[0].Mixed)
        {
            return null;
        }

        return (Side(size.Values[0].Value * per.Values[0].Value), Side(size.Values[1].Value * per.Values[0].Value));
    }

    /// <summary>One side of the picture, as the engine rounds and bounds it.</summary>
    private static int Side(double length) =>
        double.IsFinite(length) ? (int)Math.Clamp(Math.Round(length, MidpointRounding.AwayFromZero), 1, MostPixels) : 1;
}
