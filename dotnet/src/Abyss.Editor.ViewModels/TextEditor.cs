using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A UI element's <c>Text</c>, and the engine's <c>LocalizedText</c> along with it, as one section:
/// what it says, typed in a box, or the string of the game's it says where it is localized. See
/// <see cref="LocalizedTextRow"/>.
/// </summary>
/// <remarks>
/// A Localized Text is put on and taken off by the row's Localize, not offered by Add Component: it
/// names an entry of a string table, which Localize finds or makes. Entities picked together share the
/// section whether they say a string or their own words.
/// </remarks>
public sealed class TextEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Text";

    /// <summary>The engine's name for what fills it from a string table.</summary>
    public const string Localized = "LocalizedText";

    /// <inheritdoc/>
    public override string Title => "Text";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component, Localized];

    /// <inheritdoc/>
    protected internal override bool Optional(string component) => component == Localized;

    /// <inheritdoc/>
    protected internal override string? Offered(string component, IReadOnlySet<string> carried) =>
        component == Component ? Title : null;

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.ChoiceOf(Component, "0") is { } text
            ? [new LocalizedTextRow(text, rows.ChoiceOf(Localized, "table"), rows.FieldOf(Localized, "entry").Field, rows.ChoiceOf(Localized, "name"))]
            : null;
}

/// <summary>
/// What a UI element says: its own words, typed in a box, or a string of the game's, an entry of a
/// string table filled in the language shown (see <see cref="EditorViewModel.Localize"/>). The
/// words it was written as are what its document keeps either way.
/// </summary>
public sealed class LocalizedTextRow : InspectorRow
{
    private readonly ChoiceViewModel? _table;
    private readonly FieldViewModel? _entry;
    private readonly ChoiceViewModel? _name;

    internal LocalizedTextRow(ChoiceViewModel text, ChoiceViewModel? table, FieldViewModel? entry, ChoiceViewModel? name)
        : base("Text", "0")
    {
        Text = text;
        (_table, _entry, _name) = (table, entry, name);
    }

    /// <summary>Its own words: the text typed in the box, and what its document keeps.</summary>
    public ChoiceViewModel Text { get; }

    /// <summary>The string of the game's it says; null for its own words.</summary>
    public StringKey? Key =>
        _table?.Text is { } table && _name?.Text is { } name && _entry is { Values: [var entry, ..] }
        && AssetGuid.Parse(table) is { Known: true } id
            ? new StringKey(id, (uint)Math.Clamp(entry.Value, 0, uint.MaxValue), name)
            : null;

    /// <summary>Whether the others picked say another string, or their own words where this says one, or one where it does not.</summary>
    public bool Mixed { get; private set; }

    /// <summary>The element, and those picked with it, each with the string it says now: what Localize and its undo are made of.</summary>
    public IReadOnlyList<(ulong Entity, StringKey? Was)> Picked
    {
        get
        {
            List<(ulong Entity, StringKey? Was)> picked = [];
            Across<LocalizedTextRow>(row => picked.Add((row.Inspector?.Entity ?? 0, row.Key)));
            return [.. picked.Where(element => element.Entity != 0)];
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        StringKey? key = Key;
        bool mixed = peers.OfType<LocalizedTextRow>().Any(peer => peer.Key != key);
        if (mixed != Mixed)
        {
            Mixed = mixed;
            Notify(nameof(Mixed));
        }
    }
}
