using System.Collections.ObjectModel;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One component of the inspected entity, and the fields the engine could describe.
/// </summary>
/// <remarks>
/// <para>
/// <b>A component that cannot be described is still listed.</b> Most of what an entity carries is
/// Bevy's own and is not a set of numbers at byte offsets — <c>Mesh3d</c> holds an asset handle —
/// and an inspector that hid those would be hiding what is actually on the entity. They appear with their size and a note saying why there is
/// nothing to edit, which is the useful answer rather than an empty one.
/// </para>
/// <para>
/// Whether a component is expanded is remembered here and not in the control, so it survives the
/// capture that arrives a tenth of a second later.
/// </para>
/// </remarks>
public sealed class ComponentViewModel : ObservableObject, IFieldOwner
{
    private readonly IComponentHost _inspector;
    private readonly ObservableCollection<FieldViewModel> _fields = [];
    private readonly Dictionary<string, FieldViewModel> _byName = [];
    private readonly ObservableCollection<ChoiceViewModel> _choices = [];
    private readonly Dictionary<string, ChoiceViewModel> _choiceByPath = [];
    private readonly List<FieldListViewModel> _lists = [];
    private bool _listsRead;
    private bool _expanded = true;

    /// <summary>The paths of the fields Bevy works out inside it; see <see cref="IsComputedField"/>.</summary>
    private readonly IReadOnlyList<string> _computedFields;

    /// <summary>Whether what is at <paramref name="path"/> in it is shown as the Animation window's clip has it at the playhead.</summary>
    internal bool Animates(string path) => _inspector.Animated.Contains($"{Name}/{path}");

    /// <summary>What its items are called, in order, where it is a list whose items have names: a node's blend shapes.</summary>
    internal IReadOnlyList<string> ItemNames => _inspector.ItemNames(Name);

    internal ComponentViewModel(IComponentHost inspector, ComponentSnapshot component)
    {
        _inspector = inspector;
        Id = component.Id;
        Name = component.Name;
        Computed = component.Computed;
        _computedFields = component.ComputedFields ?? [];
        Fields = new ReadOnlyObservableCollection<FieldViewModel>(_fields);
        Choices = new ReadOnlyObservableCollection<ChoiceViewModel>(_choices);
        Push(component);
    }

    /// <summary>Which component.</summary>
    public ComponentId Id { get; }

    /// <summary>Its short name, from the engine.</summary>
    public string Name { get; }

    /// <summary>How many bytes it occupies.</summary>
    public int Size { get; private set; }

    /// <summary>Its fields, in the order the engine listed them.</summary>
    public ReadOnlyObservableCollection<FieldViewModel> Fields { get; }

    /// <summary>
    /// The enums it holds — <c>Visibility</c> is one, a light's color is one — which no field can
    /// describe, each chosen by name; see <see cref="ChoiceViewModel"/>.
    /// </summary>
    public ReadOnlyObservableCollection<ChoiceViewModel> Choices { get; }

    /// <summary>Whether it holds any enum.</summary>
    public bool HasChoices => _choices.Count > 0;

    /// <summary>The fixed lists it holds, each shown as one list with its size and its items; see <see cref="FieldListViewModel"/>.</summary>
    public IReadOnlyList<FieldListViewModel> Lists => _lists;

    /// <summary>The list whose count is the row <paramref name="row"/> names, or null.</summary>
    public FieldListViewModel? ListNamed(string row) => _lists.Find(list => list.Name == row);

    /// <summary>The list <paramref name="row"/> is an item of, or null for a row that is none's.</summary>
    public FieldListViewModel? ListHolding(FieldViewModel row) => _lists.Find(list => list.Holds(row));

    /// <summary>The row named <paramref name="name"/>, or null.</summary>
    internal FieldViewModel? RowNamed(string name) => _byName.GetValueOrDefault(name);

    /// <summary>Whether the panel is showing its fields.</summary>
    public bool Expanded
    {
        get => _expanded;
        set => Set(ref _expanded, value);
    }

    /// <summary>
    /// Whether Bevy or a plugin works it out for itself: its fields are shown and not edited.
    /// </summary>
    /// <remarks>
    /// An edit would be put back on the next frame, which looks like the editor failing rather than
    /// the truth about a value somebody else owns, so such a value is grayed out.
    /// </remarks>
    public bool Computed { get; }

    /// <summary>
    /// Whether a field inside it — a path its layout or its enums name — is one Bevy works out for
    /// itself, as a camera's <c>computed</c> values are; see <see cref="World.ComputedFieldsOf"/>.
    /// </summary>
    internal bool IsComputedField(string path)
    {
        foreach (string prefix in _computedFields)
        {
            if (path.StartsWith(prefix, StringComparison.Ordinal)
                && (path.Length == prefix.Length || path[prefix.Length] == '.'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the engine could say where its fields are.</summary>
    /// <remarks>
    /// Not a component that is an enum, like <c>Visibility</c>, which is shown through
    /// <see cref="Choices"/> instead, and not one holding only handles, which the inspector's normal
    /// view lists at the bottom by name rather than showing an empty section.
    /// </remarks>
    public bool Described { get; private set; }

    /// <summary>
    /// Whether another component on the entity requires it, so Bevy put it there along with that
    /// one. A marker that arrived this way is left out of the normal view: it came with something
    /// shown, and nobody sets it.
    /// </summary>
    public bool Required { get; private set; }

    /// <summary>
    /// Which of the entity's other components require it, by name: what would be left without it.
    /// </summary>
    public IReadOnlyList<string> RequiredBy { get; private set; } = [];

    /// <summary>Whether there is anything to edit.</summary>
    public bool HasFields => _fields.Count > 0;

    /// <summary>
    /// Whether no code declares it any more: what it holds is kept, shown and not edited, until
    /// something does; see <see cref="World.KeepMissing(ComponentId)"/>.
    /// </summary>
    /// <remarks>
    /// Read at every capture, since a component goes missing under the same id when a rebuilt game
    /// stops declaring it. An edit would change what is kept for a component nothing reads.
    /// </remarks>
    public bool Missing { get; private set; }

    /// <summary>
    /// What to say instead of fields, when there are none, or above them, for one that is
    /// <see cref="Missing"/>.
    /// </summary>
    public string Note { get; private set; } = string.Empty;

    /// <summary>
    /// What a plugin has the Inspector say above its fields, from what its entity is now, a line
    /// each; empty for nothing. See <see cref="Schedule.NoteInEditor{T}"/>.
    /// </summary>
    public string Said { get; private set; } = string.Empty;

    /// <summary>Brings the fields up to date with a capture.</summary>
    /// <remarks>
    /// <para>
    /// Fields are matched by name and updated in place. A component's layout cannot change while
    /// the world lives, so the collection is rebuilt only the first time — which is what keeps a
    /// half-typed number, an expanded group and the keyboard focus where they were.
    /// </para>
    /// <para>
    /// What the fields' attributes said is read then too, and only then, for the same reason: a
    /// component's hints are registered with it and cannot change either.
    /// </para>
    /// </remarks>
    internal void Push(ComponentSnapshot component)
    {
        Size = component.Size;
        Notify(nameof(Size));
        Described = component.Described;
        Required = component.Required;
        RequiredBy = component.RequiredBy ?? [];
        IReadOnlyList<FieldHint> hints = component.Hints ?? [];

        foreach (FieldSnapshot field in component.Fields)
        {
            if (field.Values.Count == 1)
            {
                (string row, string label) = (RowOf(field), Split(field.Name).Label);
                FieldViewModel target = Row(row, hints);
                if (!target.Update(label, field.Values[0]))
                {
                    // A field that is a row of its own has its tooltip on the row's name, and only
                    // there: on the label and not on the box.
                    ValueHints said = Own(HintsFor(hints, field.Name, field.Kind), hints, field.Name, component.List);
                    target.Add(label, field.Offset, field.Kind, field.Values[0], row == field.Name ? said with { Tooltip = null } : said);
                }

                if (field.Kind == FieldKind.Text)
                {
                    target.Labeled(label)?.Say(field.Text);
                }

                continue;
            }

            // An array field arrives whole rather than flattened, so its own name is the row and
            // the elements are numbered from it.
            int stride = field.Kind.SizeOf();
            FieldViewModel array = Row(field.Name, hints);
            for (int element = 0; element < field.Values.Count; element++)
            {
                string axis = Axis(element);
                if (!array.Update(axis, field.Values[element]))
                {
                    array.Add(
                        axis,
                        field.Offset + (element * stride),
                        field.Kind,
                        field.Values[element],
                        HintsFor(hints, $"{field.Name}.{axis}", field.Kind));
                }
            }
        }

        // Its fixed lists, read once as its rows are: a component's hints cannot change while the world lives.
        if (!_listsRead)
        {
            _listsRead = true;
            foreach (FieldHint hint in hints.Where(hint => hint.List > 0))
            {
                _lists.Add(new FieldListViewModel(this, hint.Field, hint.List, hint.Tooltip) { OfList = component.List });
            }
        }

        // A list's items come and go, and so do the rows of those it no longer holds.
        if (component.List)
        {
            Prune(component.Fields);
        }

        foreach (ChoiceSnapshot choice in component.Choices ?? [])
        {
            if (_choiceByPath.TryGetValue(choice.Choice.Path, out ChoiceViewModel? existing))
            {
                existing.Push(choice.Value);
                continue;
            }

            var created = new ChoiceViewModel(this, choice, hints);
            _choiceByPath[choice.Choice.Path] = created;
            _choices.Add(created);
        }

        if (Missing != component.Missing)
        {
            Missing = component.Missing;
            Notify(nameof(Missing));
        }

        Note = component switch
        {
            { Missing: true } => $"No code declares {Name} any more. What it holds is kept, and is its again once something does.",
            { Described: false } when _choices.Count > 0 => string.Empty,
            { Described: false } => $"{component.Size} bytes, which the engine cannot describe",
            { Readable: false } => "could not be read this frame",
            { Fields.Count: 0 } => $"{component.Size} bytes, no fields",
            { Computed: true } => "worked out rather than set, so not editable",
            _ => string.Empty,
        };

        Notify(nameof(Note));
        Notify(nameof(HasFields));

        if (Said != component.Said)
        {
            Said = component.Said;
            Notify(nameof(Said));
        }
    }

    /// <summary>Takes away every row none of <paramref name="fields"/> is in: a list's, past the items it holds now.</summary>
    private void Prune(IReadOnlyList<FieldSnapshot> fields)
    {
        var held = new HashSet<string>(StringComparer.Ordinal);
        foreach (FieldSnapshot field in fields)
        {
            held.Add(RowOf(field));
        }

        for (int at = _fields.Count - 1; at >= 0; at--)
        {
            if (!held.Contains(_fields[at].Name))
            {
                _byName.Remove(_fields[at].Name);
                _fields.RemoveAt(at);
            }
        }
    }

    void IFieldOwner.Edited(ValueEdit edit)
    {
        // The panel draws these disabled; this is the model refusing on its own account, so no
        // other panel built on it can write a value the next frame would take back, or one kept
        // for a component nothing declares.
        if (Computed || Missing)
        {
            return;
        }

        _inspector.Edited(Id, edit with { What = $"{Name}.{edit.What}" });
    }

    void IFieldOwner.Across(FieldViewModel row, Action<FieldViewModel> act) =>
        _inspector.Across(this, component =>
        {
            if (component._byName.GetValueOrDefault(row.Name) is { } same)
            {
                act(same);
            }
        });

    bool IFieldOwner.ReadOnly => Computed || Missing;

    IDisposable IFieldOwner.Together(string what) => Together($"{Name}.{what}");

    /// <summary>Gathers what is done in the component on every entity picked into one change called <paramref name="title"/>; see <see cref="InspectorViewModel.Together"/>.</summary>
    internal IDisposable Together(string title) => _inspector.Together(title);

    /// <summary>
    /// Does <paramref name="act"/> to the enum at <paramref name="path"/> and to the same enum on
    /// each other entity picked, as one change.
    /// </summary>
    internal void Across(string path, Action<ChoiceViewModel> act) =>
        _inspector.Across(this, component =>
        {
            if (component._choiceByPath.GetValueOrDefault(path) is { } same)
            {
                act(same);
            }
        });

    /// <summary>
    /// Says of each of its values whether the same component on the others picked holds another;
    /// see <see cref="InspectorViewModel"/>'s <c>Compare</c>.
    /// </summary>
    /// <param name="peers">The same component on each of the others picked; empty for one alone.</param>
    internal void Compare(IReadOnlyList<ComponentViewModel> peers)
    {
        foreach (FieldViewModel row in _fields)
        {
            row.Compare([.. peers.Select(peer => peer._byName.GetValueOrDefault(row.Name)).OfType<FieldViewModel>()]);
        }

        foreach (ChoiceViewModel choice in _choices)
        {
            choice.Compare([.. peers.Select(peer => peer._choiceByPath.GetValueOrDefault(choice.Path)).OfType<ChoiceViewModel>()]);
        }
    }

    /// <summary>Stops holding anything on this component. See <see cref="FieldValueViewModel.Release"/>.</summary>
    internal void Release()
    {
        foreach (FieldViewModel row in _fields)
        {
            row.Release();
        }

        foreach (ChoiceViewModel choice in _choices)
        {
            choice.Release();
        }
    }

    /// <summary>An enum this component holds, set to another value: passed up to become a change.</summary>
    internal void Chose(string path, string before, string after, string what)
    {
        // Refused on the model's own account, as a number is: the panel hides what Bevy works out.
        if (Computed || IsComputedField(path))
        {
            return;
        }

        _inspector.Chose(Id, path, before, after, what);

        // A UI element's corner given its radius across is given its radius down as Auto with it,
        // in the same change: round, as a corner of one length is (bevy_ui 0.20.1,
        // `src/geometry.rs:1339-1344`), where Bevy starts both at zero, which draws it square
        // (`src/ui_node.rs:2979-2985`).
        if (Name == NodeEditor.Component && Across(path) is { } down && _choiceByPath.GetValueOrDefault(down) is { } other)
        {
            other.Keep(Round, what);
        }
    }

    /// <summary>What a corner's radius down is kept as while its radius across is set: Auto, as Bevy writes it.</summary>
    private const string Round = "\"Auto\"";

    /// <summary>The path of a UI element's corner's radius down where <paramref name="path"/> is its radius across; null for any other.</summary>
    private static string? Across(string path) =>
        path.StartsWith("border_radius.", StringComparison.Ordinal) && path.EndsWith(".x", StringComparison.Ordinal)
            ? string.Concat(path.AsSpan(0, path.Length - 2), ".y")
            : null;

    /// <summary>Splits a flattened field name into the row it belongs on and its own label.</summary>
    /// <remarks>
    /// <c>translation.x</c> becomes the row <c>translation</c> and the label <c>x</c>;
    /// <c>enabled</c> is a row of its own. A name that ends in a dot, or begins with one, is left
    /// alone rather than split into an empty half — neither can come out of reflection, and
    /// guessing at one would be worse than showing the name as it is.
    /// </remarks>
    /// <summary>
    /// The row a field is shown in: a struct's numbers share one, named for the struct; an array is
    /// a row of its own, and so is a shared text, a box as a fixed text is.
    /// </summary>
    private static string RowOf(FieldSnapshot field) =>
        field.Values.Count == 1 && field.Kind != FieldKind.Text ? Split(field.Name).Row : field.Name;

    /// <summary>
    /// A C# quaternion's row as three angles in degrees, its numbers labeled X, Y, Z and W, where the
    /// Inspector shows the component; null elsewhere, which shows the numbers. See <see cref="FieldViewModel.Angles"/>.
    /// </summary>
    internal AnglesRow? AnglesOf(FieldViewModel field, FieldValueViewModel[] quaternion) =>
        _inspector is InspectorViewModel inspector ? new(field.Name, inspector, this, field, quaternion) : null;

    private static (string Row, string Label) Split(string name)
    {
        int dot = name.LastIndexOf('.');
        return dot <= 0 || dot == name.Length - 1 ? (name, name) : (name[..dot], name[(dot + 1)..]);
    }

    private static string Axis(int element) => element switch
    {
        0 => "x",
        1 => "y",
        2 => "z",
        3 => "w",
        _ => element.ToString(),
    };

    /// <summary>What a field's own hint and the hints of the structs it is inside say about it.</summary>
    /// <remarks>
    /// Hidden is inherited — hiding a struct hides what is in it — and the rest is the field's own:
    /// a tooltip on a struct is its row's, and a range is only ever on a number.
    /// </remarks>
    /// <summary>
    /// The slider's ends of an item of a list component its host gives the item: a node's blend
    /// shape's, -1 to 1 for one with in-betweens out to -1; otherwise what its field's <c>[Range]</c>
    /// says, <paramref name="said"/>.
    /// </summary>
    private ValueHints Own(ValueHints said, IReadOnlyList<FieldHint> hints, string name, bool list)
    {
        if (!list || said.Range is null)
        {
            return said;
        }

        foreach (FieldHint hint in hints)
        {
            int start = hint.Field.Length + 1;
            int end = name.IndexOf(']', Math.Min(start, name.Length));
            if (hint.List > 0
                && end > start
                && name.StartsWith(hint.Field + "[", StringComparison.Ordinal)
                && int.TryParse(name.AsSpan(start, end - start), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index)
                && _inspector.ItemRange(Name, index) is { } own)
            {
                return said with { Range = own };
            }
        }

        return said;
    }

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

    private FieldViewModel Row(string name, IReadOnlyList<FieldHint> hints)
    {
        if (_byName.TryGetValue(name, out FieldViewModel? existing))
        {
            // The names a plugin offers follow what they are now; a C# enum's never change.
            if (hints.FirstOrDefault(hint => hint.Field == name) is { Choices.Count: > 0 } offered)
            {
                existing.Rechoose(offered.Choices);
            }

            return existing;
        }

        string? tooltip = null;
        FieldAsset asset = FieldAsset.None;
        bool bus = false;
        bool layer = false;
        IReadOnlyList<FieldChoice> choices = [];
        bool flags = false;
        bool mask = false;
        bool matrix = false;
        bool text = false;
        string? dataType = null;
        bool entity = false;
        string? fileKind = null;
        FieldColor? color = null;
        bool localized = false;
        bool turn = false;
        foreach (FieldHint hint in hints)
        {
            if (hint.Field == name)
            {
                tooltip = hint.Tooltip;
                asset = hint.Asset;
                bus = hint.Bus;
                layer = hint.SortingLayer;
                choices = hint.Choices;
                flags = hint.Flags;
                mask = hint.LayerMask;
                matrix = hint.LayerMatrix;
                text = hint.Text;
                dataType = hint.DataType;
                entity = hint.Entity;
                fileKind = hint.FileKind;
                color = hint.Color;
                localized = hint.Localized;
                turn = hint.Turn;
            }
        }

        var created = new FieldViewModel(this, name, tooltip, IsComputedField(name), asset, bus, layer, choices, flags, mask, matrix, text, dataType, entity, fileKind, color, localized, turn);
        _byName[name] = created;
        _fields.Add(created);
        return created;
    }
}
