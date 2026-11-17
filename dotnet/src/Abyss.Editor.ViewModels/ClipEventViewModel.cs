using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The event picked on a clip's timeline: its struct's fields, edited with the rows a component's
/// get — sliders, tooltips and all — and written back into the clip's settings as each changes.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it starts as, where the settings say nothing.</b> A field an event's JSON does not name
/// shows what the struct starts as, and a game gets that; a field edited is written, with every
/// other field of the struct beside it, so what the timeline shows is what the game is given.
/// </para>
/// <para>
/// <b>A type no script declares</b> — renamed, or the game not built — has no rows: its fields are
/// kept as they were written, and the timeline says it is not known.
/// </para>
/// </remarks>
public sealed class ClipEventViewModel : IFieldOwner
{
    private readonly AnimationEventType? _type;
    private readonly Action<ClipEvent> _changed;
    private readonly Dictionary<string, FieldValue[]> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FieldViewModel> _byName = new(StringComparer.Ordinal);
    private readonly List<FieldViewModel> _fields = [];

    /// <summary>Shows an event, its fields as its type describes them.</summary>
    /// <param name="placed">The event, as the clip's settings have it.</param>
    /// <param name="type">Its type, as the game registered it, or null for one no script declares.</param>
    /// <param name="changed">Told the event as each edit leaves it.</param>
    public ClipEventViewModel(ClipEvent placed, AnimationEventType? type, Action<ClipEvent> changed)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(changed);
        Event = placed;
        _type = type;
        _changed = changed;

        if (type is null)
        {
            return;
        }

        Dictionary<string, FieldValue[]> written = ClipEventFields.Read(placed.Fields)
            .GroupBy(field => field.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Last().Values, StringComparer.Ordinal);

        foreach (ComponentField field in type.Fields)
        {
            int width = field.Kind.SizeOf();
            var values = new FieldValue[field.Count];
            for (int i = 0; i < field.Count; i++)
            {
                values[i] = written.TryGetValue(field.Name, out FieldValue[]? said) && i < said.Length
                    ? said[i]
                    : field.Kind.Decode(type.Start.AsSpan(field.Offset + (i * width), width));
            }

            _values[field.Name] = values;
            Show(field, values, type.Hints);
        }
    }

    /// <summary>The event as it is now.</summary>
    public ClipEvent Event { get; private set; }

    /// <summary>Whether a script of the game's declares its type.</summary>
    public bool Known => _type is not null;

    /// <summary>Its fields, a row each, a struct's fields grouped into one; what the panel draws.</summary>
    public IReadOnlyList<FieldViewModel> Fields => _fields;

    bool IFieldOwner.ReadOnly => !Known;

    void IFieldOwner.Edited(ValueEdit edit)
    {
        if (_type is null)
        {
            return;
        }

        foreach (ComponentField field in _type.Fields)
        {
            int width = field.Kind.SizeOf();
            if (edit.Offset < field.Offset || edit.Offset >= field.Offset + (width * field.Count))
            {
                continue;
            }

            int at = (edit.Offset - field.Offset) / width;
            _values[field.Name][at] = edit.Value;
            (string row, string label) = Split(field.Name, field.Count, at);
            _byName[row].Update(label, edit.Value);
            break;
        }

        Event = Event with { Fields = ClipEventFields.Write(_type.Fields.Select(field => (field.Name, _values[field.Name]))) };
        _changed(Event);
    }

    void IFieldOwner.Across(FieldViewModel row, Action<FieldViewModel> act) => act(row);

    IDisposable IFieldOwner.Together(string what) => Nothing.Instance;

    /// <summary>A field's row, and a box on it for each of its values.</summary>
    private void Show(ComponentField field, FieldValue[] values, IReadOnlyList<FieldHint> hints)
    {
        int width = field.Kind.SizeOf();
        for (int i = 0; i < values.Length; i++)
        {
            (string row, string label) = Split(field.Name, field.Count, i);
            if (!_byName.TryGetValue(row, out FieldViewModel? target))
            {
                (string? tooltip, FieldAsset asset, IReadOnlyList<FieldChoice>? choices, bool flags) = (null, FieldAsset.None, null, false);
                foreach (FieldHint hint in hints)
                {
                    if (hint.Field == row)
                    {
                        (tooltip, asset, choices, flags) = (hint.Tooltip, hint.Asset, hint.Choices, hint.Flags);
                    }
                }

                target = new FieldViewModel(this, row, tooltip, computed: false, asset, choices: choices, flags: flags);
                _byName[row] = target;
                _fields.Add(target);
            }

            string named = field.Count == 1 ? field.Name : $"{field.Name}.{label}";
            ValueHints said = HintsFor(hints, named, field.Kind);
            target.Add(label, field.Offset + (i * width), field.Kind, values[i], row == named ? said with { Tooltip = null } : said);
        }
    }

    /// <summary>The row a value is on and its label there: a field of a struct on its struct's row, an array's elements on the array's.</summary>
    private static (string Row, string Label) Split(string name, int count, int element)
    {
        if (count > 1)
        {
            return (name, element switch { 0 => "x", 1 => "y", 2 => "z", 3 => "w", _ => element.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        }

        int dot = name.LastIndexOf('.');
        return dot <= 0 || dot == name.Length - 1 ? (name, name) : (name[..dot], name[(dot + 1)..]);
    }

    /// <summary>What a field's own hint and the hints of the structs it is inside say about it, as a component's rows read them.</summary>
    private static ValueHints HintsFor(IReadOnlyList<FieldHint> hints, string name, FieldKind kind)
    {
        FieldRange? range = null;
        string? tooltip = null;
        bool hidden = false;
        foreach (FieldHint hint in hints)
        {
            if (!hint.Covers(name))
            {
                continue;
            }

            hidden |= hint.Hidden;
            if (hint.Field.Length == name.Length)
            {
                range = hint.Range?.For(kind);
                tooltip = hint.Tooltip;
            }
        }

        return new ValueHints(range, tooltip, hidden);
    }

    /// <summary>Edits that need nothing gathered: each is written as it is made.</summary>
    private sealed class Nothing : IDisposable
    {
        internal static Nothing Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
