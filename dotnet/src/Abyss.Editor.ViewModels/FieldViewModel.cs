using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One editable number, at one byte offset in one component.
/// </summary>
/// <remarks>
/// <para>
/// <b>The hard part of an inspector is not showing a value, it is not stealing one.</b> The world
/// is running: a spinning cube rewrites its rotation sixty times a second, and the panel re-reads
/// it ten times a second. Bind that naively and a person cannot type into the box at all - every
/// keystroke is overwritten before the next one lands.
/// </para>
/// <para>
/// <b>There are two holds, for the two halves of that sentence, and they are not the same
/// mechanism.</b> A box is frozen while somebody is <i>in</i> it, and a committed value is held
/// until the world reports it back. Having only the second is what "the editor is broken" looks
/// like: a value commits on losing focus, so while a person is still typing nothing has been
/// written yet, there is nothing to hold, and every capture wipes the half-typed number out of the
/// box.
/// </para>
/// <para>
/// <b>The first hold is <see cref="Editing"/>.</b> While a box has focus the world may not change
/// it - no timeout, because the person is right there and the only thing that ends it is them
/// leaving. What the world said meanwhile is remembered and applied the moment they do, so a box
/// somebody focused and thought better of is correct again immediately rather than at the next
/// capture.
/// </para>
/// <para>
/// <b>The second hold is the committed one.</b> Once a person writes a value, captures stop being
/// allowed to change it until the world reports that same value back, at which point the write has
/// visibly landed and the field goes back to following the world. If the world never reports it -
/// the engine refused the write, or a system overwrote it immediately - the hold expires after
/// <see cref="Patience"/> captures and the world wins. The panel corrects itself either way, and
/// nothing has to be undone. It outlives the focus deliberately: a person who types a number and
/// tabs away has to be able to watch it take effect.
/// </para>
/// <para>
/// "Reports that same value back" is exact rather than approximate: the held value is pushed
/// through the field's own kind and read out again before comparing, so a double typed into an
/// <c>f32</c> is checked against what an <c>f32</c> can actually hold. Comparing the raw numbers
/// would leave every float field held until its patience ran out.
/// </para>
/// </remarks>
public sealed class FieldValueViewModel : ObservableObject, ICopyable
{
    /// <summary>How many captures an unacknowledged edit is held for.</summary>
    /// <remarks>
    /// Three seconds at ten captures a second: long enough that a slow frame or a queued write
    /// does not yank the number away mid-thought, short enough that a refused write does not leave
    /// the panel quietly lying about what is in the world.
    /// </remarks>
    public const int Patience = 30;

    private readonly FieldViewModel _field;
    private FieldValue _value;
    private FieldValue? _held;
    private FieldValue? _missed;
    private int _patience;
    private bool _refused;
    private bool _editing;
    private bool _mixed;

    internal FieldValueViewModel(FieldViewModel field, string label, int offset, FieldKind kind, FieldValue value, ValueHints hints = default)
    {
        _field = field;
        Label = label;
        Offset = offset;
        Kind = kind;
        _value = value;
        Range = hints.Range;
        Tooltip = hints.Tooltip;
        Hidden = hints.Hidden;
    }

    /// <summary>What the box is labeled: <c>x</c>, <c>y</c>, an index, or the field's own name.</summary>
    public string Label { get; }

    /// <summary>
    /// The slider's ends, from the field's <c>[Range]</c>, or null for an ordinary number.
    /// </summary>
    /// <remarks>
    /// <b>What a person sets is held inside it</b>, dragged or typed: the bounds of its number box
    /// are the slider's. What the world holds is shown as it is: a system is free to go past the
    /// ends, and the panel is not the place to hide that. On a whole-number field it is the whole
    /// numbers inside the range.
    /// </remarks>
    public FieldRange? Range { get; }

    /// <summary>What this box says when the pointer rests on it, from its own <c>[Tooltip]</c>.</summary>
    /// <remarks>
    /// A box's own, where it is one of several on a row and its field in the source had one; the
    /// row's is <see cref="FieldViewModel.Tooltip"/>.
    /// </remarks>
    public string? Tooltip { get; }

    /// <summary>Whether the normal view leaves it out, by its own <c>[HideInInspector]</c> or its struct's.</summary>
    public bool Hidden { get; }

    /// <summary>Byte offset of this value from the start of the component.</summary>
    public int Offset { get; }

    /// <summary>What kind of value sits there.</summary>
    public FieldKind Kind { get; }

    /// <summary>Whether it should be shown as a toggle rather than a number.</summary>
    public bool IsFlag => Kind == FieldKind.Bool;

    /// <summary>Whether it holds whole numbers only: an integer of any width, or a byte.</summary>
    public bool IsWhole => CopiedText.IsWhole(Kind);

    /// <summary>Whether it holds an entity, shown by name and never set here (<see cref="FieldKind.Entity"/>).</summary>
    public bool IsEntity => Kind == FieldKind.Entity;

    /// <summary>Whether the box needs its own label, because it is one of several on the row.</summary>
    /// <remarks>
    /// A row with one number is labeled by the row; a row with three is labeled <c>x y z</c> per
    /// box. Asked of the value rather than computed in the view because the row is what knows, and
    /// reaching up through the visual tree for it would be a binding the compiler cannot check.
    /// </remarks>
    public bool ShowLabel => _field.IsVector;

    /// <summary>The number, as the panel shows it and as a person edits it.</summary>
    /// <remarks>
    /// Set, it is set on the same value of each other entity picked too, as one change, each
    /// keeping what it held for undo; see <see cref="IFieldOwner.Across"/>.
    /// </remarks>
    public double Value
    {
        get => _value.Number;
        set => Exact = value;
    }

    /// <summary>
    /// The value exactly: a whole number as every one of its digits, which <see cref="Value"/> is not
    /// past 2^53. What a whole-number box reads and sets; set, it is set as <see cref="Value"/> is.
    /// </summary>
    public FieldValue Exact
    {
        get => _value;
        set
        {
            string label = Label;
            _field.Across(row => row.Labeled(label)?.Write(value));
        }
    }

    /// <summary>
    /// Whether the others picked hold another number here, which the panel shows as a dash; false
    /// while one is picked.
    /// </summary>
    public bool Mixed
    {
        get => _mixed;
        private set => Set(ref _mixed, value);
    }

    /// <summary>Says whether any of <paramref name="peers"/>, the same value on the others picked, holds another number.</summary>
    internal void Compare(IEnumerable<FieldValueViewModel> peers) => Mixed = peers.Any(peer => peer._value != _value);

    /// <summary>
    /// What Copy puts on the clipboard: the number - <c>0.1</c>, <c>-3</c>, <c>True</c> - or for a
    /// shared text the string it says; null while the entities picked hold different ones.
    /// </summary>
    public string? Copied => _mixed ? null : Kind == FieldKind.Text ? Said : CopiedText.Number(_value, Kind);

    /// <summary>
    /// Why Paste cannot take <paramref name="text"/>, or null when it can: <c>True</c> or
    /// <c>False</c> for a switch, a whole number for a whole-number field, and any number for the
    /// rest; see <see cref="CopiedText.TryNumber"/>.
    /// </summary>
    public string? WhyNotPasted(string? text) =>
        _field.ReadOnly ? Copying.Unsettable
        : text is null ? Copying.NoText
        : Kind == FieldKind.Text ? _field.WhyNotText(text)
        : CopiedText.TryNumber(text, Kind, out _) ? null
        : IsFlag ? "The clipboard holds no True or False."
        : IsWhole ? "The clipboard holds no whole number."
        : "The clipboard holds no number.";

    /// <summary>Sets the number from <paramref name="text"/>, on every entity picked, held as a number typed is; a shared text says it.</summary>
    public bool Paste(string text)
    {
        if (Kind == FieldKind.Text)
        {
            return WhyNotPasted(text) is null && _field.UseText(text);
        }

        if (WhyNotPasted(text) is not null || !CopiedText.TryNumber(text, Kind, out FieldValue pasted))
        {
            return false;
        }

        Exact = pasted;
        return true;
    }

    /// <summary>For a shared text, the string its handle names; null for any other value, or a text gone.</summary>
    public string? Said { get; private set; }

    /// <summary>Offers what a shared text says, read from the world. Interface thread.</summary>
    internal void Say(string? text)
    {
        if (_held is null && !_editing && Said != text)
        {
            Said = text;
            Notify(nameof(Said));
        }
    }

    /// <summary>
    /// Has a shared text say <paramref name="text"/>, on the same value of each other entity picked
    /// too, as one change: the string goes to the engine, which makes the text and writes its handle.
    /// </summary>
    internal void SetText(string text)
    {
        string label = Label;
        _field.Across(row => row.Labeled(label)?.WriteText(text));
    }

    /// <summary>Sets this shared text alone; see <see cref="SetText"/>.</summary>
    private void WriteText(string text)
    {
        if (Kind != FieldKind.Text || Said == text)
        {
            return;
        }

        string? was = Said;
        Said = text;
        Notify(nameof(Said));
        _field.Edited(new ValueEdit(Offset, Kind, _value, _value, Describe()) { Text = text, PreviousText = was ?? string.Empty });
    }

    /// <summary>Sets this value alone; see <see cref="Value"/>.</summary>
    private void Write(FieldValue value)
    {
        // Inside its range a value is kept as it is, a whole one exactly; only one outside is moved.
        if (Range is { } range && range.Clamp(value.Number) != value.Number)
        {
            value = range.Clamp(value.Number);
        }

        // A whole-number field holds what it can store, dragged or typed: 5.3 is 5, 5.5 is 6,
        // and a byte set to 300 is 255. A fraction held on screen was a number the world had
        // already cut off, shown until the box was let go of.
        if (IsWhole)
        {
            value = Kind.Roundtrip(value.IsWhole ? value : Math.Round(value.Number, MidpointRounding.AwayFromZero));
        }

        // Read before the assignment, because it is what undo puts back: whatever this box
        // held the instant before, which is either what the world last said or the last thing
        // the same person typed.
        FieldValue was = _value;

        if (!Set(ref _value, value, nameof(Value)))
        {
            return;
        }

        Notify(nameof(Flag));
        Notify(nameof(Text));
        _held = value;
        _patience = Patience;
        _field.Edited(new ValueEdit(Offset, Kind, value, was, Describe()));
    }

    /// <summary>What this box is called, as far up as the row knows.</summary>
    /// <remarks>
    /// <c>translation.x</c> on a row of three, and <c>metallic</c> on a row of one - where the
    /// row's own name is already the whole of it and repeating the label would read
    /// <c>metallic.metallic</c>.
    /// </remarks>
    private string Describe() => _field.IsVector ? $"{_field.Name}.{Label}" : _field.Name;

    /// <summary>The number as a box shows it, and as a person types it.</summary>
    /// <remarks>
    /// <para>
    /// <b>Six significant figures, because the alternative is unreadable.</b> A float holding 6.3
    /// prints as 6.30000019073486 at full precision, and a row of those is a row nobody can scan -
    /// the digits that carry the meaning are lost among the digits that carry the representation.
    /// </para>
    /// <para>
    /// The rounding is in the display only. <see cref="Value"/> keeps what the world said, and an
    /// edit writes exactly what was typed; what a person sees is a shortened rendering of a number
    /// they did not choose, and what they type is the number they did.
    /// </para>
    /// <para>
    /// Text that is not a number is refused by restoring the box, which is what makes a
    /// half-finished edit - a lone minus sign, an empty box - harmless rather than a write of
    /// zero.
    /// </para>
    /// </remarks>
    public string Text
    {
        get => _value.IsWhole ? _value.ToString() : _value.Number.ToString("G6", CultureInfo.InvariantCulture);
        set
        {
            // A whole number typed into a whole-number box is taken as its digits, every one of them.
            if (IsWhole && CopiedText.TryNumber(value, Kind, out FieldValue whole))
            {
                _refused = false;
                Exact = whole;
                return;
            }

            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                _refused = false;
                Value = parsed;
                return;
            }

            // Announced here and again on the next capture, and the second one is the one that
            // works. A control is in the middle of pushing this very property when it arrives, and
            // a toolkit will ignore a notification raised from inside that push rather than risk a
            // loop - so the box would sit there showing text that is not a number, for a value
            // nothing else ever writes, indefinitely.
            _refused = true;
            Notify(nameof(Text));
        }
    }

    /// <summary>The value as a toggle, for a field whose kind is a boolean.</summary>
    public bool Flag
    {
        get => _value.Number != 0;
        set => Value = value ? 1 : 0;
    }

    /// <summary>Whether an edit is still waiting to be seen in the world.</summary>
    public bool Held => _held is not null;

    /// <summary>Whether somebody is in this box right now.</summary>
    /// <remarks>
    /// <para>
    /// Set by the panel from the control's focus, and the one thing in this layer that a view has
    /// to tell it rather than ask it. Focus is a fact about a window and this project has no
    /// toolkit in it, so there is nothing here that could find it out on its own.
    /// </para>
    /// <para>
    /// While it is true the world cannot change the value. Leaving applies whatever the world said
    /// in the meantime at once, rather than leaving a stale number sitting there until the next
    /// capture - which is a tenth of a second of the panel being wrong about something a person is
    /// looking straight at.
    /// </para>
    /// </remarks>
    public bool Editing
    {
        get => _editing;
        set
        {
            if (!Set(ref _editing, value) || _editing)
            {
                return;
            }

            if (_missed is { } latest)
            {
                _missed = null;
                Push(latest);
            }
        }
    }

    /// <summary>Stops holding whatever was written, because it is no longer what was asked for.</summary>
    /// <remarks>
    /// <b>What undo needs and nothing else does.</b> The committed hold exists to keep a number on
    /// screen until the world reports it back; an undo means the world is about to report
    /// something different on purpose, and a hold left in place would sit there refusing the
    /// correction until its patience ran out - three seconds of the panel showing a value that was
    /// deliberately taken away. The focus hold is untouched, because somebody being in the box is
    /// still true.
    /// </remarks>
    internal void Release()
    {
        _held = null;
        _missed = null;
        _patience = 0;
    }

    /// <summary>Offers a value read from the world. Interface thread.</summary>
    internal void Push(FieldValue value)
    {
        // Nothing moves a number under the cursor of the person typing it. Remembered rather than
        // dropped, so that leaving the box is what puts the world back rather than waiting for the
        // capture after it.
        if (_editing)
        {
            _missed = value;
            return;
        }

        if (_held is { } held)
        {
            if (Kind.Roundtrip(held) == value)
            {
                // The write landed. Following the world again from here.
                _held = null;
            }
            else if (--_patience > 0)
            {
                return;
            }
            else
            {
                // Nothing ever came back: either the engine refused the write, or something else
                // owns this value. Either way the world is right and the panel was not.
                _held = null;
            }
        }

        if (Set(ref _value, value, nameof(Value)))
        {
            Notify(nameof(Flag));
            Notify(nameof(Text));
        }
        else if (_refused)
        {
            // The box is still showing whatever was typed into it; put the world back.
            _refused = false;
            Notify(nameof(Text));
        }
    }
}

/// <summary>
/// One row of the inspector: a name, and the numbers that belong under it.
/// </summary>
/// <remarks>
/// <para>
/// <b>A row is not the same thing as a field.</b> Reflection flattens a vector, so a transform
/// arrives from the engine as ten separate scalars called <c>translation.x</c>,
/// <c>translation.y</c> and so on. Shown as they arrive, that is ten stacked boxes with long
/// names; grouped on the part before the last dot, it is three rows of <c>x y z</c> and one of
/// <c>x y z w</c>, which is what an inspector is supposed to look like.
/// </para>
/// <para>
/// The grouping is the only presentational decision in this layer, and it is a safe one because
/// <b>every value keeps its own offset</b>. Rows are how the numbers are arranged on screen;
/// offsets are how they are written back, and those never pass through the name.
/// </para>
/// </remarks>
public sealed class FieldViewModel : ICopyable
{
    /// <summary>What a vector's numbers are labeled, in order.</summary>
    private static readonly string[] Axes = ["x", "y", "z", "w"];

    private readonly IFieldOwner _owner;
    private readonly List<FieldValueViewModel> _values = [];
    private readonly List<FieldValueViewModel> _shown = [];
    private readonly Dictionary<string, FieldValueViewModel> _byLabel = [];
    private ColorViewModel? _color;
    private AnglesRow? _angles;

    /// <param name="owner">What the row's values are read from and written to.</param>
    /// <param name="name">The row's name.</param>
    /// <param name="hint">How the field asks to be shown; none where it asks nothing.</param>
    /// <param name="computed">Whether a system writes it every frame.</param>
    internal FieldViewModel(IFieldOwner owner, string name, FieldHint? hint = null, bool computed = false)
    {
        hint ??= new FieldHint(name);
        IsTurn = hint.Turn;
        NamesString = hint.Localized;
        ColorUsage = hint.Color;
        NamesEntity = hint.Entity;
        DataType = hint.DataType;
        FileKind = hint.FileKind;
        _fixedText = hint.Text;
        IsLayerMask = hint.LayerMask;
        IsLayerMatrix = hint.LayerMatrix;
        _owner = owner;
        Name = name;
        Tooltip = hint.Tooltip;
        Computed = computed;
        Asset = hint.Asset;
        IsBus = hint.Bus;
        IsSortingLayer = hint.SortingLayer;
        Choices = hint.Choices;
        IsFlags = hint.Flags && Choices.Count > 0;
    }

    /// <summary>
    /// For a row holding a C# enum, its values by name, which the inspector shows as a list to pick
    /// from - or, <see cref="IsFlags"/>, to tick - rather than as its number; or the names a plugin
    /// offers for it (<see cref="Schedule.ChoicesInEditor{T}"/>), as they are now; empty for any other row.
    /// </summary>
    public IReadOnlyList<FieldChoice> Choices { get; private set; }

    /// <summary>Takes the names a plugin offers for the row as they are now, where they changed.</summary>
    internal void Rechoose(IReadOnlyList<FieldChoice> choices)
    {
        if (!choices.SequenceEqual(Choices))
        {
            Choices = choices;
        }
    }

    /// <summary>Whether the enum the row holds is <c>[Flags]</c>: its values are bits, any of them together.</summary>
    public bool IsFlags { get; }

    /// <summary>How a <c>[ColorUsage]</c> row's color is shown - a C# component's Vector3 or Vector4 - or null for any other row.</summary>
    public FieldColor? ColorUsage { get; }

    /// <summary>Whether the row is a turn: a C# component's <c>Quaternion</c>, shown as <see cref="Angles"/>.</summary>
    public bool IsTurn { get; }

    /// <summary>
    /// For a turn of four numbers labeled X, Y, Z and W, the row as three angles in degrees, which the
    /// Inspector shows in place of the numbers, as a transform's rotation is; null for any other row.
    /// </summary>
    public AnglesRow? Angles
    {
        get
        {
            if (_angles is not null || !IsTurn || _owner is not ComponentViewModel component || _values.Count != 4 || _values.Any(value => value.Kind != FieldKind.F32))
            {
                return _angles;
            }

            FieldValueViewModel? Part(string axis) => _values.FirstOrDefault(value => string.Equals(value.Label, axis, StringComparison.OrdinalIgnoreCase));
            if (Part("x") is { } x && Part("y") is { } y && Part("z") is { } z && Part("w") is { } w)
            {
                _angles = component.AnglesOf(this, [x, y, z, w]);
            }

            return _angles;
        }
    }

    /// <summary>
    /// For a <c>[ColorUsage]</c> row of three or four numbers, the color they hold as one swatch and
    /// its picker, the numbers as a screen shows them - red, green, blue, then alpha - written back
    /// together as one change; null for any other row. It follows the numbers as they are read, but
    /// for while its picker is open.
    /// </summary>
    public ColorViewModel? Color
    {
        get
        {
            if (ColorUsage is not { } usage || _values.Count is not (3 or 4) || _values.Any(value => value.Kind != FieldKind.F32))
            {
                return null;
            }

            _color ??= new ColorViewModel(Name, HeldColor(), UseColor, usage.ShowAlpha && _values.Count == 4, usage.Hdr, Computed, Tooltip, editing =>
            {
                foreach (FieldValueViewModel value in _values)
                {
                    value.Editing = editing;
                }
            });
            Recolor();
            return _color;
        }
    }

    /// <summary>The color a <c>[ColorUsage]</c> row's numbers hold, as light adds up.</summary>
    private LinearColor HeldColor() => new(
        ColorSpace.ToLinear(_values[0].Value),
        ColorSpace.ToLinear(_values[1].Value),
        ColorSpace.ToLinear(_values[2].Value),
        _values.Count == 4 ? _values[3].Value : 1);

    /// <summary>Has the row's swatch show what its numbers hold now, but while its picker is open.</summary>
    private void Recolor()
    {
        if (_color is null)
        {
            return;
        }

        if (!_color.Editing)
        {
            _color.Update(HeldColor());
        }

        _color.Differs(_values.Any(value => value.Mixed));
    }

    /// <summary>
    /// The number an enum row holds, for a row that holds one; null for any other row, or while the
    /// entities picked hold different ones.
    /// </summary>
    public long? Choice => Choices.Count > 0 && _values.Count == 1 && !_values[0].Mixed
        ? Signed(_values[0].Kind) ? _values[0].Exact.ToInt64() : unchecked((long)_values[0].Exact.ToUInt64())
        : null;

    /// <summary>
    /// Puts <paramref name="value"/> in an enum row - one of its values, or for <c>[Flags]</c> any of
    /// them together - on every entity picked, as one change named for the row.
    /// </summary>
    /// <returns>Whether it was an enum row that could be set.</returns>
    public bool UseChoice(long value)
    {
        if (Choices.Count == 0 || _values.Count != 1 || ReadOnly)
        {
            return false;
        }

        _values[0].Exact = Signed(_values[0].Kind) ? FieldValue.Whole(value) : FieldValue.Whole(unchecked((ulong)value));
        return true;
    }

    /// <summary>Whether an enum of this kind is stored with a sign: one whose underlying type is <c>sbyte</c>, <c>short</c>, <c>int</c> or <c>long</c>.</summary>
    private static bool Signed(FieldKind kind) => kind is FieldKind.I8 or FieldKind.I16 or FieldKind.I32 or FieldKind.I64;

    /// <summary>
    /// What an enum row says it holds: the name of the value it holds, for <c>[Flags]</c> those of the
    /// bits it holds - Nothing, Everything, or each set one's - and the number where no name says it;
    /// null for any other row, or while the entities picked hold different ones.
    /// </summary>
    public string? ChoiceText
    {
        get
        {
            if (Choice is not { } held)
            {
                return null;
            }

            if (!IsFlags)
            {
                return Choices.FirstOrDefault(choice => choice.Value == held).Name is { } name ? Words.Of(name) : held.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            if (held == 0)
            {
                return "Nothing";
            }

            if (held == Everything)
            {
                return "Everything";
            }

            List<string> set = [.. Bits.Where(choice => (held & choice.Value) == choice.Value).Select(choice => Words.Of(choice.Name))];
            long named = Bits.Where(choice => (held & choice.Value) == choice.Value).Aggregate(0L, (all, choice) => all | choice.Value);
            return named == held && set.Count > 0 ? string.Join(", ", set) : held.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>For a <c>[Flags]</c> row, the values that are one bit each, which are ticked one at a time.</summary>
    public IEnumerable<FieldChoice> Bits => Choices.Where(choice => choice.Value != 0 && (choice.Value & (choice.Value - 1)) == 0);

    /// <summary>For a <c>[Flags]</c> row, every bit any of its values holds, together: what Everything sets.</summary>
    public long Everything => Choices.Aggregate(0L, (all, choice) => all | choice.Value);

    /// <summary>
    /// Whether the row names a sorting layer of the game's by its identity - a sprite's Sorting Layer -
    /// which the inspector shows as a list of the layers by their names, rather than as its number.
    /// </summary>
    public bool IsSortingLayer { get; }

    /// <summary>Whether it shows the Animation window's clip at the playhead, not the entity's own value; see <see cref="InspectorViewModel.Animated"/>.</summary>
    public bool Animated => _owner is ComponentViewModel component && component.Animates(Name);

    /// <summary>
    /// The sorting layer the row names, by its identity, for a row that names one; null for any other
    /// row, or while the entities picked name different ones.
    /// </summary>
    public uint? SortingLayer => IsSortingLayer && _values.Count == 1 && !_values[0].Mixed ? (uint)_values[0].Exact.ToUInt64() : null;

    /// <summary>Puts the sorting layer of identity <paramref name="layer"/> in a layer row, on every entity picked, as one change named for the row.</summary>
    /// <returns>Whether it was a layer row that could be set.</returns>
    public bool UseSortingLayer(uint layer)
    {
        if (!IsSortingLayer || _values.Count != 1 || ReadOnly)
        {
            return false;
        }

        _values[0].Exact = FieldValue.Whole((ulong)layer);
        return true;
    }

    /// <summary>
    /// Whether the row is a mask of the project's layers, a bit each - a camera's Culling Mask - which
    /// the inspector shows as a list of the layers by their names to tick, under Nothing and
    /// Everything, rather than as its number.
    /// </summary>
    public bool IsLayerMask { get; }

    /// <summary>
    /// The layers the row has, a bit each, for a row that is a mask of them; null for any other row,
    /// or while the entities picked have different ones.
    /// </summary>
    public uint? LayerMask => IsLayerMask && _values.Count == 1 && !_values[0].Mixed ? (uint)_values[0].Exact.ToUInt64() : null;

    /// <summary>Puts <paramref name="mask"/> in a mask row, on every entity picked, as one change named for the row.</summary>
    /// <returns>Whether it was a mask row that could be set.</returns>
    public bool UseLayerMask(uint mask)
    {
        if (!IsLayerMask || _values.Count != 1 || ReadOnly)
        {
            return false;
        }

        _values[0].Exact = FieldValue.Whole((ulong)mask);
        return true;
    }

    /// <summary>
    /// Whether the row names an entity - an <see cref="EntityRef"/>, a joint's Connected Body - which
    /// the inspector shows as a slot an entity is dragged onto from the Hierarchy or picked for,
    /// rather than as its number.
    /// </summary>
    public bool NamesEntity { get; }

    /// <summary>
    /// The entity an entity row names: 0 for none, and null for any other row, or while the entities
    /// picked name different ones.
    /// </summary>
    public ulong? Named => NamesEntity && _values.Count == 1 && !_values[0].Mixed ? _values[0].Exact.ToUInt64() : null;

    /// <summary>Puts <paramref name="entity"/> in an entity row - 0 to empty it - on every entity picked, as one change named for the row.</summary>
    /// <returns>Whether it was an entity row that could be set.</returns>
    public bool Point(ulong entity)
    {
        if (!NamesEntity || _values.Count != 1 || ReadOnly)
        {
            return false;
        }

        _values[0].Exact = FieldValue.Whole(entity);
        return true;
    }

    /// <summary>
    /// For a row naming a data asset - an <see cref="AssetRef{T}"/>, its <see cref="Asset"/>
    /// <see cref="FieldAsset.Data"/> - the full name of the kind it takes; null for any other row.
    /// </summary>
    public string? DataType { get; }

    /// <summary>
    /// For a row naming a file of a package's own kind - a <see cref="FileRef"/>, its <see cref="Asset"/>
    /// <see cref="FieldAsset.File"/> - the ending of the files it takes; null for any file, and for any other row.
    /// </summary>
    public string? FileKind { get; }


    /// <summary>
    /// Whether the row is a fixed text - a <see cref="FixedText64"/> - its values the bytes of the text
    /// it holds and zeros after, which the panel shows as a box to type in rather than as numbers.
    /// </summary>
    public bool IsText => _fixedText || IsSharedText;

    /// <summary>Whether the row is a <see cref="SharedText"/>, shown as a box to type in as a fixed text is, with no room to run out of.</summary>
    public bool IsSharedText => _values.Count == 1 && _values[0].Kind == FieldKind.Text;

    private readonly bool _fixedText;

    /// <summary>How long a shared text a row's box takes, in bytes of UTF-8.</summary>
    internal const int SharedTextRoom = 16384;

    /// <summary>The text a text row holds; null for any other row, or while the entities picked hold others.</summary>
    public string? TextValue
    {
        get
        {
            if (!IsText || _values.Any(value => value.Mixed))
            {
                return null;
            }

            if (IsSharedText)
            {
                return _values[0].Said;
            }

            byte[] bytes = [.. _values.Select(value => (byte)value.Exact.ToUInt64())];
            int end = Array.IndexOf(bytes, (byte)0);
            return System.Text.Encoding.UTF8.GetString(bytes, 0, end < 0 ? bytes.Length : end);
        }
    }

    /// <summary>How many bytes of UTF-8 a text row has room for; zero for any other row.</summary>
    public int TextRoom => IsSharedText ? SharedTextRoom : IsText ? _values.Count : 0;

    /// <summary>Why a text row cannot hold <paramref name="text"/> - too long, or a zero in it - or null where it can.</summary>
    public string? WhyNotText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return "Text cannot hold a null character";
        }

        int needed = System.Text.Encoding.UTF8.GetByteCount(text);
        return needed > TextRoom ? $"That takes {needed} bytes, and there is room for {TextRoom}" : null;
    }

    /// <summary>Puts <paramref name="text"/> in a text row, the rest of its room zero, on every entity picked, as one change named for the row.</summary>
    /// <returns>Whether it was a text row that could hold it.</returns>
    public bool UseText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!IsText || ReadOnly || WhyNotText(text) is not null)
        {
            return false;
        }

        if (IsSharedText)
        {
            _values[0].SetText(text);
            return true;
        }

        byte[] bytes = new byte[_values.Count];
        System.Text.Encoding.UTF8.GetBytes(text, bytes);
        using IDisposable together = _owner.Together(Name);
        for (int at = 0; at < bytes.Length; at++)
        {
            if (_values[at].Mixed || _values[at].Exact.ToUInt64() != bytes[at])
            {
                _values[at].Exact = FieldValue.Whole(bytes[at]);
            }
        }

        return true;
    }

    /// <summary>
    /// Whether the row is which layers meet which - a <see cref="Abyss.Core.LayerMatrix"/>, Physics
    /// 2D's collisions - its 32 values a row a layer, which the panel shows as a triangle of ticks by
    /// the layers' names rather than as 32 numbers.
    /// </summary>
    public bool IsLayerMatrix { get; }

    /// <summary>
    /// Whether layers <paramref name="layer"/> and <paramref name="other"/> meet, in a matrix row;
    /// null for any other row, or while the entities picked say otherwise of the pair.
    /// </summary>
    public bool? Meet(int layer, int other)
    {
        if (!IsLayerMatrix || _values.Count != LayerSettings.Count || (uint)layer >= LayerSettings.Count || (uint)other >= LayerSettings.Count
            || _values[layer].Mixed)
        {
            return null;
        }

        return ((uint)_values[layer].Exact.ToUInt64() & (1u << other)) != 0;
    }

    /// <summary>Has layers <paramref name="layer"/> and <paramref name="other"/> meet, or not, both ways, as one change named for the row.</summary>
    /// <returns>Whether it was a matrix row that could be set.</returns>
    public bool UseMeet(int layer, int other, bool meet)
    {
        if (!IsLayerMatrix || _values.Count != LayerSettings.Count || ReadOnly || (uint)layer >= LayerSettings.Count || (uint)other >= LayerSettings.Count)
        {
            return false;
        }

        using IDisposable together = _owner.Together(Name);
        Put(layer, other);
        if (other != layer)
        {
            Put(other, layer);
        }

        return true;

        void Put(int row, int bit)
        {
            uint held = (uint)_values[row].Exact.ToUInt64();
            uint now = meet ? held | (1u << bit) : held & ~(1u << bit);
            if (now != held)
            {
                _values[row].Exact = FieldValue.Whole((ulong)now);
            }
        }
    }

    /// <summary>
    /// Whether the row names a bus of the game's mix by its identity - an Audio Source's Output -
    /// which the inspector shows as a list of the buses by their names, rather than as its number.
    /// </summary>
    public bool IsBus { get; }

    /// <summary>
    /// The bus the row names, by its identity, for a row that names one; null for any other row, or
    /// while the entities picked name different ones.
    /// </summary>
    public ulong? Bus => IsBus && _values.Count == 1 && !_values[0].Mixed ? _values[0].Exact.ToUInt64() : null;

    /// <summary>Puts the bus of identity <paramref name="bus"/> in a bus row, on every entity picked, as one change named for the row.</summary>
    /// <returns>Whether it was a bus row that could be set.</returns>
    public bool UseBus(ulong bus)
    {
        if (!IsBus || _values.Count != 1 || ReadOnly)
        {
            return false;
        }

        _values[0].Exact = FieldValue.Whole(bus);
        return true;
    }

    /// <summary>
    /// What kind of asset the row names, for a field that is a reference to one - a
    /// <see cref="PrefabRef"/>, an Audio Source's clip - which the inspector shows as a slot a file is
    /// dropped on, rather than as its numbers; <see cref="FieldAsset.None"/> for any other row.
    /// </summary>
    public FieldAsset Asset { get; }

    /// <summary>
    /// The file the row names, for a reference to one: <see cref="AssetGuid.None"/> for none, and null
    /// for a row that is no reference, or while the entities picked name different ones.
    /// </summary>
    /// <remarks>
    /// Its two numbers are the identity's halves as a <see cref="PrefabRef"/> holds them, whatever
    /// kind of file it names.
    /// </remarks>
    public AssetGuid? Referenced =>
        Asset != FieldAsset.None && _values.Count == 2 && !_values.Exists(value => value.Mixed)
            ? AssetGuid.FromHalves(_values[0].Exact.ToUInt64(), _values[1].Exact.ToUInt64())
            : null;

    /// <summary>
    /// Puts the file of <paramref name="id"/> in a reference row - <see cref="AssetGuid.None"/> to
    /// empty it - on every entity picked, as one change named for the row.
    /// </summary>
    /// <returns>Whether it was a reference row that could be set.</returns>
    public bool Refer(AssetGuid id)
    {
        if (Asset == FieldAsset.None || _values.Count != 2 || ReadOnly)
        {
            return false;
        }

        var held = new PrefabRef(id);
        using IDisposable together = _owner.Together(Name);
        _values[0].Exact = FieldValue.Whole(held.Low);
        _values[1].Exact = FieldValue.Whole(held.High);
        return true;
    }

    /// <summary>
    /// Whether the row names a string of the game's - a <see cref="LocalizedString"/>, its three numbers
    /// its table's identity's halves and its entry's - which the inspector shows as a slot the string
    /// is picked in, rather than as its numbers.
    /// </summary>
    public bool NamesString { get; }

    /// <summary>The string the row names, for a row that names one: <see cref="LocalizedString.None"/> for none, and null for any other row, or while the entities picked name different ones.</summary>
    public LocalizedString? Said =>
        NamesString && _values.Count == 3 && !_values.Exists(value => value.Mixed)
            ? new LocalizedString(_values[0].Exact.ToUInt64(), _values[1].Exact.ToUInt64(), _values[2].Exact.ToUInt64())
            : null;

    /// <summary>Gives a row that names a string <paramref name="text"/> - <see cref="LocalizedString.None"/> to empty it - on every entity picked, as one change named for the row.</summary>
    /// <returns>Whether it was such a row that could be set.</returns>
    public bool Say(LocalizedString text)
    {
        if (!NamesString || _values.Count != 3 || ReadOnly)
        {
            return false;
        }

        using IDisposable together = _owner.Together(Name);
        _values[0].Exact = FieldValue.Whole(text.Low);
        _values[1].Exact = FieldValue.Whole(text.High);
        _values[2].Exact = FieldValue.Whole(text.IsNone ? 0u : text.Entry);
        return true;
    }

    /// <summary>The row's name: the field's, or the part before the last dot.</summary>
    public string Name { get; }

    /// <summary>
    /// Whether Bevy works this row out for itself, inside a component somebody sets: a camera's
    /// projection matrix beside its <c>is_active</c>. Shown and not edited, as a computed component
    /// is; see <see cref="ComponentViewModel.Computed"/>.
    /// </summary>
    public bool Computed { get; }

    /// <summary>
    /// What the row's name says when the pointer rests on it: the <c>[Tooltip]</c> on the field it
    /// stands for, which is the struct's on a row of several.
    /// </summary>
    public string? Tooltip { get; }

    /// <summary>The numbers on the row.</summary>
    /// <remarks>Every one, hidden or not: the Debug view shows everything. The normal view shows <see cref="Shown"/>.</remarks>
    public IReadOnlyList<FieldValueViewModel> Values => _values;

    /// <summary>The numbers the normal view shows: those no <c>[HideInInspector]</c> left out.</summary>
    public IReadOnlyList<FieldValueViewModel> Shown => _shown;

    /// <summary>Whether the normal view leaves the whole row out.</summary>
    public bool Hidden => _values.Count > 0 && _shown.Count == 0;

    /// <summary>How many numbers are on it.</summary>
    public int Count => _values.Count;

    /// <summary>Whether the row is a single toggle.</summary>
    public bool IsFlag => _values.Count == 1 && _values[0].IsFlag;

    /// <summary>Whether it holds an entity, shown by name and never set here (<see cref="FieldKind.Entity"/>).</summary>
    public bool IsEntity => _values.Count > 0 && _values[0].IsEntity;

    /// <summary>Whether the numbers need their own labels, because there is more than one.</summary>
    public bool IsVector => _values.Count > 1;

    /// <summary>
    /// Whether nothing on the row is set here: Bevy works it out, it is kept for a component nothing
    /// declares, or it is an entity, which is the engine's to set.
    /// </summary>
    public bool ReadOnly => Computed || _owner.ReadOnly || IsEntity;

    /// <summary>
    /// Whether the row has a text of its own on the clipboard: one number, or two to four labeled
    /// x, y, z and w, as a vector's are - Bevy's in small letters, a C# vector's capitals. Another
    /// row's numbers are copied one at a time.
    /// </summary>
    public bool HasText =>
        _values.Count == 1 || (_values.Count is >= 2 and <= 4 && _values.Select((value, at) => string.Equals(value.Label, Axes[at], StringComparison.OrdinalIgnoreCase)).All(same => same));

    /// <summary>
    /// Whether numbers of a row are read together, side by side: a vector's, a color's, a range's or
    /// an array's - labeled x, y, z, w, r, g, b, a, start, end, min, max, in small letters as Bevy's or
    /// capitals as a C# vector's, or numbered. A struct's other numbers fold out under its name, a row
    /// each: Color Grading's exposure and the rest.
    /// </summary>
    public static bool ReadTogether(IReadOnlyList<FieldValueViewModel> boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        return boxes.All(box => box.Label.ToLowerInvariant() is "x" or "y" or "z" or "w" or "r" or "g" or "b" or "a" or "start" or "end" or "min" or "max"
            || box.Label.All(char.IsAsciiDigit));
    }

    /// <summary>
    /// What Copy puts on the clipboard: the row's text - <c>Vector3(1,2,3)</c> for three
    /// numbers, the number for one - or null while the entities picked differ in any of them, or the
    /// row has no text (<see cref="HasText"/>).
    /// </summary>
    public string? Copied =>
        !HasText || _values.Any(value => value.Mixed) ? null
        : _values.Count == 1 ? _values[0].Copied
        : CopiedText.Vector([.. _values.Select(value => CopiedText.Number(value.Exact, value.Kind))]);

    /// <summary>
    /// Why Paste cannot take <paramref name="text"/>, or null when it can: a vector of as many
    /// numbers as the row has, or the number for a row of one. Four numbers take a quaternion too,
    /// since the engine's rotation is four of them, as the Debug view shows it.
    /// </summary>
    public string? WhyNotPasted(string? text)
    {
        if (_values.Count == 1)
        {
            return _values[0].WhyNotPasted(text);
        }

        return !HasText ? "Its numbers are copied and pasted one at a time."
            : ReadOnly ? Copying.Unsettable
            : text is null ? Copying.NoText
            : Read(text) is null ? $"The clipboard holds no Vector{Count}: it takes one as Vector{Count}({string.Join(',', Axes.Take(Count))})."
            : null;
    }

    /// <summary>
    /// Sets the row's numbers from <paramref name="text"/>, on every entity picked, as one change
    /// named for the row, each held as a number typed is.
    /// </summary>
    public bool Paste(string text)
    {
        if (_values.Count == 1)
        {
            return _values[0].Paste(text);
        }

        if (WhyNotPasted(text) is not null || Read(text) is not { } numbers)
        {
            return false;
        }

        using IDisposable together = _owner.Together(Name);

        for (int at = 0; at < numbers.Length; at++)
        {
            _values[at].Value = numbers[at];
        }

        return true;
    }

    /// <summary>Puts a color picked on a <c>[ColorUsage]</c> row, on every entity picked, as one change named for the row.</summary>
    private void UseColor(LinearColor color)
    {
        if (ReadOnly)
        {
            return;
        }

        using IDisposable together = _owner.Together(Name);
        _values[0].Value = ColorSpace.ToSrgb(color.R);
        _values[1].Value = ColorSpace.ToSrgb(color.G);
        _values[2].Value = ColorSpace.ToSrgb(color.B);
        if (_values.Count == 4)
        {
            _values[3].Value = color.A;
        }
    }

    private double[]? Read(string text) =>
        CopiedText.TryVector(text, Count, out double[] numbers) || (Count == 4 && CopiedText.TryQuaternion(text, out numbers)) ? numbers : null;

    /// <summary>Stops holding anything on this row. See <see cref="FieldValueViewModel.Release"/>.</summary>
    internal void Release()
    {
        foreach (FieldValueViewModel value in _values)
        {
            value.Release();
        }
    }

    /// <summary>Does <paramref name="act"/> to this row and the same row on each other entity picked; see <see cref="IFieldOwner.Across"/>.</summary>
    internal void Across(Action<FieldViewModel> act) => _owner.Across(this, act);

    /// <summary>The value with this label, or null.</summary>
    internal FieldValueViewModel? Labeled(string label) => _byLabel.GetValueOrDefault(label);

    /// <summary>Says of each value whether the same row on the others picked holds another number there.</summary>
    internal void Compare(IReadOnlyList<FieldViewModel> peers)
    {
        foreach (FieldValueViewModel value in _values)
        {
            value.Compare(peers.Select(peer => peer.Labeled(value.Label)).OfType<FieldValueViewModel>());
        }

        Recolor();
        _angles?.Compare([.. peers.Select(peer => peer.Angles).OfType<AnglesRow>()]);
    }

    /// <summary>Adds a value if the row has not seen it, or brings the existing one up to date.</summary>
    internal void Push(string label, int offset, FieldKind kind, FieldValue value)
    {
        if (!Update(label, value))
        {
            Add(label, offset, kind, value, default);
        }
    }

    /// <summary>Brings a value the row already has up to date; false if it has none by that label.</summary>
    internal bool Update(string label, FieldValue value)
    {
        if (!_byLabel.TryGetValue(label, out FieldValueViewModel? existing))
        {
            return false;
        }

        existing.Push(value);
        Recolor();
        _angles?.Refresh();
        return true;
    }

    /// <summary>Adds a value the row has not seen, with what its field's attributes said.</summary>
    internal void Add(string label, int offset, FieldKind kind, FieldValue value, ValueHints hints)
    {
        var created = new FieldValueViewModel(this, label, offset, kind, value, hints);
        _byLabel[label] = created;
        _values.Add(created);

        if (!created.Hidden)
        {
            _shown.Add(created);
        }
    }

    internal void Edited(ValueEdit edit)
    {
        // The panel draws the row disabled; this is the model refusing on its own account, so no
        // other panel built on it can write a value the next frame would take back.
        if (Computed)
        {
            return;
        }

        _owner.Edited(edit);
    }
}

/// <summary>What one value's field said about showing it, worked out once when the value is first seen.</summary>
/// <param name="Range">The slider's ends, already fitted to the field's kind.</param>
/// <param name="Tooltip">The field's own tooltip.</param>
/// <param name="Hidden">Whether it, or a struct it is inside, is hidden.</param>
internal readonly record struct ValueHints(FieldRange? Range, string? Tooltip, bool Hidden);
