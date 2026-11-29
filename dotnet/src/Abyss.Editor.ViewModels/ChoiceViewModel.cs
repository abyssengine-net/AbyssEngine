using System.Collections.ObjectModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One enum a component holds, as a person chooses it: which variant, and the numbers the variant
/// holds.
/// </summary>
/// <remarks>
/// <para>
/// <b>A list of its variants</b>, which is what a person expects of a field that is one of several
/// things - <c>Visibility</c> is Inherited, Hidden or Visible - and under it, the numbers of the
/// variant chosen, as the generic editor shows any other numbers: a light's color in sRGB is red,
/// green, blue and alpha.
/// </para>
/// <para>
/// <b>Everything is written as a whole value, by name.</b> An enum has no offsets anybody can
/// trust - its variants' fields sit wherever the variant puts them - so choosing a variant writes
/// the value the engine said it starts as, and changing a number writes the value it was with that
/// number changed. Both are JSON as Bevy's reflection writes it; see <see cref="ComponentChoice"/>.
/// That is also what makes undo plain data here, as it is for a number: the value before and the
/// value after.
/// </para>
/// <para>
/// Held the way every value the panel shows is held: while the list is open nothing the world says
/// moves it, and a value somebody chose stays on screen until the world reports it back or has
/// disagreed for long enough. The world is agreeing when it reports the same value, not the same
/// text - the engine writes <c>1.0</c> where this wrote <c>1</c>.
/// </para>
/// </remarks>
public sealed class ChoiceViewModel : ObservableObject, IFieldOwner, ICopyable
{
    private readonly ComponentViewModel _component;
    private readonly Held<string> _value;
    private readonly ObservableCollection<FieldViewModel> _fields = [];
    private readonly Dictionary<string, FieldViewModel> _byName = [];
    private readonly List<Leaf> _leaves = [];

    /// <summary>
    /// The color spaces of Bevy's <c>Color</c> a swatch reads and writes: sRGB, as a color a person
    /// picks is kept, and linear, as <c>Color::WHITE</c> is (bevy_color 0.19.1, <c>src/color.rs:503</c>).
    /// </summary>
    private static readonly string[] Spaces = ["Srgba", "LinearRgba"];

    /// <summary>A color's four numbers, as each of <see cref="Spaces"/> names them.</summary>
    private static readonly string[] ColorChannels = ["red", "green", "blue", "alpha"];

    /// <summary>The variant the rows were laid out for.</summary>
    private string? _laidOut;

    /// <summary>How a color in it is shown, as its field's <c>@ColorUsage</c> says.</summary>
    private readonly FieldColor? _usage;

    /// <summary>Whether the list of variants is open; see <see cref="Editing"/>.</summary>
    private bool _listOpen;

    /// <summary>Whether its color's picker is open, which holds it as the list open does.</summary>
    private bool _picking;

    private bool _mixed;

    /// <summary>Where the color in it is, and the space it is kept in; see <see cref="Color"/>.</summary>
    private (string? Variant, string Space)? _colorAt;

    internal ChoiceViewModel(ComponentViewModel component, ChoiceSnapshot snapshot, IReadOnlyList<FieldHint>? hints = null)
    {
        _component = component;
        Path = snapshot.Choice.Path;
        Name = Path.Length == 0 ? component.Name : Path;
        Computed = component.Computed || component.IsComputedField(Path);
        Variants = snapshot.Choice.Variants;

        // As a number's: hidden with the struct it is inside, and its own tooltip. Only a Rust
        // component holds an enum, and its fields say these with Bevy's attributes.
        foreach (FieldHint hint in hints ?? [])
        {
            if (Path.Length == 0 || !hint.Covers(Path))
            {
                continue;
            }

            Hidden |= hint.Hidden;
            if (hint.Field.Length == Path.Length)
            {
                Tooltip = hint.Tooltip;
                _usage = hint.Color;
            }
        }

        _optional = IsOptionalNumber(Variants);
        Units = UnitsOf(Variants, _optional);
        AsWords = Units is null && WordRows.Contains((component.Name, Path)) && Variants.All(variant => CanChoose(variant) && IsUnit(variant.Value!));
        _value = new Held<string>(snapshot.Value ?? string.Empty, JsonText.Same);
        Fields = new ReadOnlyObservableCollection<FieldViewModel>(_fields);
        Lay();
    }

    /// <summary>The enums of a UI element's layout shown as words side by side, one lit: few, short, and changed often.</summary>
    private static readonly HashSet<(string Component, string Path)> WordRows =
    [
        ("Node", "display"),
        ("Node", "box_sizing"),
        ("Node", "position_type"),
        ("Node", "overflow.x"),
        ("Node", "overflow.y"),
        ("Node", "direction"),
        ("ImageNode", "visual_box"),
    ];

    /// <summary>
    /// Whether it is an optional number - Rust's <c>Option</c> of one - which Bevy writes as the
    /// number or <c>null</c>, with no variant's name; its variants are read off what it holds.
    /// </summary>
    private readonly bool _optional;

    /// <summary>
    /// Its units, where it is a length: every variant a unit holding nothing or one number, and one
    /// at least holding a number - Bevy's <c>Val</c>, a text's <c>FontSize</c>, <c>LineHeight</c> and
    /// <c>LetterSpacing</c> - or an optional number, auto where it holds none. Shown as its number
    /// and its unit on one row. Null for any other enum.
    /// </summary>
    public IReadOnlyList<UnitChoice>? Units { get; }

    /// <summary>Whether <paramref name="unit"/> can be chosen: any of an optional number's, whose none the engine makes no value of; a variant the engine can make one of otherwise.</summary>
    public bool CanChooseUnit(UnitChoice unit) =>
        _optional || Variants.FirstOrDefault(variant => variant.Name == unit.Variant) is { } found && CanChoose(found);

    /// <summary>The unit it holds, as one of <see cref="Units"/>; null where it is no length.</summary>
    public UnitChoice? Unit => Units?.FirstOrDefault(unit => unit.Variant == Variant);

    /// <summary>
    /// Whether it is shown as its variants' words side by side, the one it holds lit, rather than
    /// a list: a UI element's Display, Position Type, Overflow and Box Sizing.
    /// </summary>
    public bool AsWords { get; }

    /// <summary>
    /// Gives it the unit <paramref name="variant"/>, keeping the number it holds where the unit holds
    /// one - zero where it held none - and with several picked, each of them, as one change.
    /// </summary>
    /// <returns>Whether anything was asked of the world: not for the unit it holds already.</returns>
    public bool ChooseUnit(string variant)
    {
        bool chosen = false;
        _component.Across(Path, choice => chosen |= choice.ChooseUnitHere(variant));
        return chosen;
    }

    /// <summary>
    /// Gives it <paramref name="number"/> in the unit it holds, or, where that holds none - auto - in
    /// the first that does; and with several picked, each of them in its own, as one change.
    /// </summary>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool SetNumber(double number)
    {
        if (!double.IsFinite(number))
        {
            return false;
        }

        bool set = false;
        _component.Across(Path, choice => set |= choice.SetNumberHere(number));
        return set;
    }

    /// <summary>The whole length, as Copy and Paste reach it: its number and its unit, <c>320px</c>, or the unit alone, <c>auto</c>; null for an enum that is no length.</summary>
    public ICopyable? LengthCopy => Units is null ? null : new Length(this);

    private bool ChooseUnitHere(string variant)
    {
        if (Units?.FirstOrDefault(unit => unit.Variant == variant) is not { } unit || variant == Variant)
        {
            return false;
        }

        return Commit(Written(unit, NumberHeld() ?? 0d), $"{What()} to {unit.Label}");
    }

    private bool SetNumberHere(double number)
    {
        if (Units is not { } units)
        {
            return false;
        }

        UnitChoice? unit = Unit is { Holds: true } held ? held : units.FirstOrDefault(each => each.Holds);
        return unit is not null && Commit(Written(unit, number), $"{What()} to {number.ToString(System.Globalization.CultureInfo.InvariantCulture)}{unit.Label}");
    }

    /// <summary>The number it holds, where its unit holds one.</summary>
    internal double? NumberHeld() => Leaves(_value.Value) is [var only] ? only.Value : null;

    /// <summary>The value a unit and a number are, as Bevy's reflection writes them.</summary>
    private string Written(UnitChoice unit, double number)
    {
        if (_optional)
        {
            return unit.Holds ? JsonValue.Create(number).ToJsonString() : "null";
        }

        return unit.Holds
            ? new JsonObject { [unit.Variant] = number }.ToJsonString()
            : JsonValue.Create(unit.Variant).ToJsonString();
    }

    /// <summary>Whether a variant's value is a unit holding nothing: its name, written as text.</summary>
    private static bool IsUnit(string value) => value.Length > 1 && value[0] == '"';

    /// <summary>Whether the variants are an optional number's: none, written as nothing, and some, as a number.</summary>
    private static bool IsOptionalNumber(IReadOnlyList<ChoiceVariant> variants) =>
        variants is [{ Name: "None", Value: null or "null" }, { Name: "Some", Value: { } some }]
        && double.TryParse(some, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _);

    /// <summary>The units of a length, or null for an enum that is none; see <see cref="Units"/>.</summary>
    private static IReadOnlyList<UnitChoice>? UnitsOf(IReadOnlyList<ChoiceVariant> variants, bool optional)
    {
        if (optional)
        {
            return [new UnitChoice("None", "auto", false), new UnitChoice("Some", "number", true)];
        }

        if (variants.Count == 0)
        {
            return null;
        }

        var units = new List<UnitChoice>(variants.Count);
        foreach (ChoiceVariant variant in variants)
        {
            if (variant.Value is not { } value)
            {
                return null;
            }

            if (IsUnit(value))
            {
                units.Add(new UnitChoice(variant.Name, UnitChoice.LabelOf(variant.Name), false));
                continue;
            }

            if (!HoldsOneNumber(variant.Name, value))
            {
                return null;
            }

            units.Add(new UnitChoice(variant.Name, UnitChoice.LabelOf(variant.Name), true));
        }

        return units.Any(unit => unit.Holds) ? units : null;
    }

    /// <summary>Whether a variant's value is it holding one number and nothing else: <c>{"Px":0.0}</c>.</summary>
    private static bool HoldsOneNumber(string variant, string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            int count = 0;
            bool number = false;
            foreach (JsonProperty property in root.EnumerateObject())
            {
                count++;
                number = property.Name == variant && property.Value.ValueKind == JsonValueKind.Number;
            }

            return count == 1 && number;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>A length as Copy and Paste reach it; see <see cref="LengthCopy"/>.</summary>
    private sealed class Length(ChoiceViewModel choice) : ICopyable
    {
        public string? Copied
        {
            get
            {
                if (choice.Mixed || choice.Unit is not { } unit)
                {
                    return null;
                }

                return unit.Holds && choice.NumberHeld() is { } number
                    ? CopiedText.Number(number, FieldKind.F32) + (unit.Holds && choice._optional ? string.Empty : unit.Label)
                    : unit.Label;
            }
        }

        public string? WhyNotPasted(string? text) =>
            choice.Computed ? Copying.Unsettable
            : text is null ? Copying.NoText
            : Read(text) is not null ? null
            : $"The clipboard holds no length: it takes one as 320px, 50%, a number alone, or {choice.Units!.FirstOrDefault(unit => !unit.Holds)?.Label ?? "a unit"}.";

        public bool Paste(string text)
        {
            if (WhyNotPasted(text) is not null || Read(text) is not { } pasted)
            {
                return false;
            }

            return pasted.Unit is { } unit
                ? choice.ChooseUnitAndNumber(unit, pasted.Number)
                : pasted.Number is { } number && choice.SetNumber(number);
        }

        /// <summary>A unit and a number pasted: <c>320px</c>, <c>auto</c>, or a number alone, which keeps the unit.</summary>
        private (UnitChoice? Unit, double? Number)? Read(string text)
        {
            string trimmed = text.Trim();
            foreach (UnitChoice unit in choice.Units!.Where(unit => unit.Label.Length > 0).OrderByDescending(unit => unit.Label.Length))
            {
                if (!trimmed.EndsWith(unit.Label, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string number = trimmed[..(trimmed.Length - unit.Label.Length)].Trim();
                if (!unit.Holds)
                {
                    return number.Length == 0 ? (unit, null) : null;
                }

                return CopiedText.TryNumber(number, FieldKind.F64, out FieldValue value) ? (unit, value.Number) : null;
            }

            return CopiedText.TryNumber(trimmed, FieldKind.F64, out FieldValue alone) ? (null, alone.Number) : null;
        }
    }

    /// <summary>Gives it a unit and a number at once, as one change; see <see cref="Length"/>.</summary>
    private bool ChooseUnitAndNumber(UnitChoice unit, double? number)
    {
        bool set = false;
        _component.Across(Path, choice => set |= choice.Commit(choice.Written(unit, number ?? choice.NumberHeld() ?? 0d), $"{choice.What()} to {unit.Label}"));
        return set;
    }

    /// <summary>Where the enum is in its component: a dotted path, or empty for a component that is one.</summary>
    public string Path { get; }

    /// <summary>Whether it shows the Animation window's clip at the playhead, not the entity's own value; see <see cref="InspectorViewModel.Animated"/>.</summary>
    public bool Animated => _component.Animates(Path);

    /// <summary>What the row is called: the field's path, or the component's name where the component is the enum.</summary>
    public string Name { get; }

    /// <summary>
    /// Whether Bevy works it out for itself - a camera's <c>computed.target_info</c> - so it is
    /// shown and not chosen; see <see cref="FieldViewModel.Computed"/>.
    /// </summary>
    public bool Computed { get; }

    /// <summary>What it can be, in the order the enum declares them.</summary>
    public IReadOnlyList<ChoiceVariant> Variants { get; }

    /// <summary>What to say when the pointer rests on its name, as a number's <see cref="FieldViewModel.Tooltip"/>.</summary>
    public string? Tooltip { get; }

    /// <summary>Whether the Normal view leaves it out, as a number's <see cref="FieldViewModel.Hidden"/>; Debug still shows it.</summary>
    public bool Hidden { get; }

    /// <summary>Its value, as JSON as Bevy's reflection writes it; empty where the engine could not write it out.</summary>
    public string Value => _value.Value;

    /// <summary>The variant it holds, or null where the value says nothing; an optional number's, None or Some, by what it holds.</summary>
    public string? Variant => _optional ? (Value is "null" ? "None" : Value.Length > 0 ? "Some" : null) : ComponentChoice.VariantOf(Value);

    /// <summary>The numbers the variant holds, as rows, laid out the way a component's are.</summary>
    /// <remarks>
    /// A nested value is flattened with dotted names and grouped on the part before the last dot,
    /// as any component's fields are. What is not a number - text, a variant inside a variant with
    /// nothing in it - is not shown, and is kept as it is when a number beside it changes.
    /// </remarks>
    public ReadOnlyObservableCollection<FieldViewModel> Fields { get; }

    /// <summary>
    /// The color it is or holds, as one swatch: a Bevy <c>Color</c> kept as <c>Srgba</c> or
    /// <c>LinearRgba</c>, or a variant whose one field is one - a camera's
    /// <c>ClearColorConfig::Custom</c>. Null for anything else, a color kept in another of Bevy's
    /// spaces included, whose numbers are shown as they are.
    /// </summary>
    /// <remarks>
    /// Its numbers are still <see cref="Fields"/>, for the Debug view, which shows the enum as the
    /// engine keeps it. A color picked is written in the space it was kept in, so what Bevy holds
    /// does not change kind under a person picking a color.
    /// </remarks>
    public ColorViewModel? Color { get; private set; }

    /// <summary>Whether the enum is the color itself, so its variants are color spaces and not a choice a person makes.</summary>
    public bool IsColor => _colorAt is { Variant: null };

    /// <summary>Whether the list of variants is open.</summary>
    /// <remarks>
    /// Set by the panel, as <see cref="FieldValueViewModel.Editing"/> is. While it is true the world
    /// cannot move the choice under the person making it; closing puts back what it said meanwhile.
    /// Its color's picker open holds it the same way.
    /// </remarks>
    public bool Editing
    {
        get => _listOpen;
        set
        {
            if (_listOpen == value)
            {
                return;
            }

            _listOpen = value;
            Hold();
        }
    }

    /// <summary>Whether a variant can be chosen: the engine could make a value holding it.</summary>
    /// <param name="variant">One of <see cref="Variants"/>.</param>
    public static bool CanChoose(ChoiceVariant variant) => variant.Value is not null;

    /// <summary>
    /// Whether the others picked hold another variant here, which the panel shows as a dash and
    /// shows none of the variant's numbers under. False while one is picked.
    /// </summary>
    public bool Mixed
    {
        get => _mixed;
        private set => Set(ref _mixed, value);
    }

    /// <summary>
    /// Says whether any of <paramref name="peers"/>, the same enum on the others picked, holds
    /// another variant, and, where none does, which of the variant's numbers differ.
    /// </summary>
    internal void Compare(IReadOnlyList<ChoiceViewModel> peers)
    {
        Mixed = peers.Any(peer => peer.Variant != Variant);
        IReadOnlyList<ChoiceViewModel> alike = Mixed ? [] : [.. peers.Where(peer => peer._laidOut == _laidOut)];

        foreach (FieldViewModel row in _fields)
        {
            row.Compare([.. alike.Select(peer => peer._byName.GetValueOrDefault(row.Name)).OfType<FieldViewModel>()]);
        }

        // A color by the color it is, whichever space each keeps it in.
        Color?.Compare(peers.Where(peer => peer._colorAt?.Variant == _colorAt?.Variant).Select(peer => peer.Color).OfType<ColorViewModel>());
    }

    /// <summary>
    /// Chooses a variant, which gives it the value the engine said it starts as, and with several
    /// picked, gives it to each of them that holds another, as one change.
    /// </summary>
    /// <param name="variant">The variant's name.</param>
    /// <returns>Whether anything was asked of the world: not for the variant already chosen, or one that cannot be.</returns>
    public bool Choose(string variant)
    {
        bool chosen = false;
        _component.Across(Path, choice => chosen |= choice.ChooseHere(variant));
        return chosen;
    }

    /// <summary>The engine's name for the component it is in: <c>Text</c>.</summary>
    public string ComponentName => _component.Name;

    /// <summary>The component it is in, by the engine's number for it.</summary>
    public ComponentId ComponentId => _component.Id;

    /// <summary>The component it is in, on its entity: what tells one picked from another.</summary>
    internal ComponentViewModel Owner => _component;

    /// <summary>
    /// The text it holds, where it holds text alone - an element's <c>Text</c>, its classes, a text
    /// field's value, the name a direction goes to - which is typed in where it is shown; null where
    /// it holds anything else.
    /// </summary>
    public string? Text => Variants.Count == 0 ? TextOf(Value) : null;

    /// <summary>
    /// Gives it <paramref name="text"/> to hold, and with several picked, gives it to each that holds
    /// other text, as one change.
    /// </summary>
    /// <returns>Whether anything was asked of the world: not for what it holds already, nor for one that holds no text.</returns>
    public bool SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        bool set = false;
        _component.Across(Path, choice => set |= choice.SetTextHere(text));
        return set;
    }

    /// <summary>Gives this entity alone <paramref name="text"/>; see <see cref="SetText"/>.</summary>
    internal bool SetTextHere(string text) =>
        Text is not null && Commit($"\"{JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"", $"{What()} to \"{text}\"");

    /// <summary>The text a value written as JSON is, or null for a value that is not a string.</summary>
    private static string? TextOf(string value)
    {
        if (value.Length < 2 || value[0] != '"')
        {
            return null;
        }

        try
        {
            using JsonDocument parsed = JsonDocument.Parse(value);
            return parsed.RootElement.ValueKind == JsonValueKind.String ? parsed.RootElement.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Chooses a variant the engine makes no value of, starting as <paramref name="starting"/> - an
    /// image's 9-slice, whose slicer has no default - and with several picked, gives it to each of them
    /// that holds another, as one change.
    /// </summary>
    /// <param name="variant">The variant's name.</param>
    /// <param name="starting">Its value, as JSON as Bevy's reflection writes it.</param>
    /// <returns>Whether anything was asked of the world.</returns>
    internal bool ChooseWith(string variant, string starting)
    {
        bool chosen = false;
        _component.Across(Path, choice => chosen |= choice.Variant != variant && choice.Commit(starting, $"{choice.What()} to {variant}"));
        return chosen;
    }

    /// <summary>Does <paramref name="act"/> to it and to the same enum on each other entity picked, each by its own value.</summary>
    internal void Picked(Action<ChoiceViewModel> act) => _component.Across(Path, act);

    /// <summary>Chooses a variant for this entity alone; see <see cref="Choose"/>.</summary>
    internal bool ChooseHere(string variant)
    {
        ChoiceVariant? found = Variants.FirstOrDefault(each => each.Name == variant);
        if (found?.Value is not string starting || variant == Variant)
        {
            return false;
        }

        return Commit(starting, $"{What()} to {variant}");
    }

    /// <summary>
    /// Sets a whole value made some other way than the list and the rows here make one: an editor's
    /// row, which shows the enum its own way (<see cref="ProjectionRow"/>).
    /// </summary>
    /// <param name="after">The value, as JSON as Bevy's reflection writes it.</param>
    /// <param name="what">What an undo menu calls it.</param>
    /// <returns>Whether anything was asked of the world: not for the value it already holds.</returns>
    internal bool Write(string after, string what) => Commit(after, what);

    /// <summary>Offers what the world says the value is now. Interface thread.</summary>
    internal void Push(string? value)
    {
        if (value is null)
        {
            return;
        }

        if (_value.Push(value))
        {
            Notify(nameof(Value));
            Notify(nameof(Variant));
        }

        Refresh();
    }

    /// <summary>Stops holding what was chosen; see <see cref="FieldValueViewModel.Release"/>.</summary>
    internal void Release()
    {
        _value.Release();

        foreach (FieldViewModel row in _fields)
        {
            row.Release();
        }
    }

    /// <remarks>
    /// The same row is the row of that name on the same enum of another entity picked holding the
    /// same variant; the number is set in each one's own value, the rest of which it keeps.
    /// </remarks>
    void IFieldOwner.Across(FieldViewModel row, Action<FieldViewModel> act) =>
        _component.Across(Path, choice =>
        {
            if (choice._laidOut == _laidOut && choice._byName.GetValueOrDefault(row.Name) is { } same)
            {
                act(same);
            }
        });

    bool IFieldOwner.ReadOnly => Computed;

    IDisposable IFieldOwner.Together(string what) => _component.Together($"{What()}.{what}");

    /// <summary>
    /// What Copy puts on the clipboard: <c>Enum:</c> and the variant as the list shows it; null while
    /// the entities picked hold different ones.
    /// </summary>
    public string? Copied => Mixed || Variant is not { } variant ? null : CopiedText.Enum(Words.Of(variant));

    /// <summary>
    /// Why Paste cannot choose what <paramref name="text"/> names, or null when it can: a variant
    /// named as the list shows it, or as the code names it, as the Debug view shows it; and one that
    /// can be chosen.
    /// </summary>
    public string? WhyNotPasted(string? text)
    {
        if (Computed)
        {
            return Copying.Unsettable;
        }

        if (!CopiedText.TryEnum(text, out string name))
        {
            return $"The clipboard holds none of its variants: it takes one as {CopiedText.Enum(Words.Of(Variants.FirstOrDefault()?.Name ?? "Name"))}.";
        }

        return Named(name) switch
        {
            null => $"{name} is not one of its variants.",
            { } found when !CanChoose(found) => $"{Words.Of(found.Name)} cannot be chosen: a field of it has no value to start from.",
            _ => null,
        };
    }

    /// <summary>Chooses the variant <paramref name="text"/> names, on every entity picked; see <see cref="WhyNotPasted"/>.</summary>
    public bool Paste(string text)
    {
        if (WhyNotPasted(text) is not null || !CopiedText.TryEnum(text, out string name) || Named(name) is not { } found)
        {
            return false;
        }

        Choose(found.Name);
        return true;
    }

    /// <summary>The variant a pasted name names: as the list shows it, or as the code does.</summary>
    private ChoiceVariant? Named(string name) =>
        Variants.FirstOrDefault(variant => Words.Of(variant.Name) == name) ?? Variants.FirstOrDefault(variant => variant.Name == name);

    void IFieldOwner.Edited(ValueEdit edit)
    {
        // A value's offset here is which of the variant's numbers it is; see Lay.
        if (edit.Offset < 0 || edit.Offset >= _leaves.Count || !double.IsFinite(edit.Value.Number))
        {
            return;
        }

        Leaf leaf = _leaves[edit.Offset];

        if (_optional)
        {
            Commit(JsonValue.Create(edit.Value.Number).ToJsonString(), $"{What()}.{leaf.Name}");
            return;
        }

        if (JsonNode.Parse(_value.Value) is not JsonObject root || root.Count != 1)
        {
            return;
        }

        string variant = root.First().Key;
        JsonNode number = leaf.Kind switch
        {
            FieldKind.Bool => JsonValue.Create(edit.Value.Number != 0),
            FieldKind.I64 => JsonValue.Create(edit.Value.IsWhole ? edit.Value.ToInt64() : (long)Math.Round(edit.Value.Number)),
            _ => JsonValue.Create(edit.Value.Number),
        };

        if (leaf.Path.Length == 0)
        {
            root[variant] = number;
        }
        else if (!Set(root[variant], leaf.Path, number))
        {
            return;
        }

        Commit(root.ToJsonString(), $"{What()}.{leaf.Name}");
    }

    /// <summary>Holds the value against the world while the list or the color's picker is open, and lets go when neither is.</summary>
    private void Hold()
    {
        bool held = _listOpen || _picking;
        if (_value.Editing == held)
        {
            return;
        }

        _value.Editing = held;
        Refresh();
    }

    /// <summary>Writes a color picked, in the space and the place the color was kept.</summary>
    internal void Pick(LinearColor color)
    {
        if (_colorAt is not ({ } at) || JsonNode.Parse(_value.Value) is not JsonObject root || root.Count != 1)
        {
            return;
        }

        bool srgb = at.Space == "Srgba";
        double Stored(double channel) => srgb ? ColorSpace.ToSrgb(channel) : channel;

        // As the engine's 32-bit numbers, so the text is the text the engine writes back for them
        // and a color put back as it was is the same value to the last digit.
        var channels = new JsonObject
        {
            ["red"] = (float)Stored(color.R),
            ["green"] = (float)Stored(color.G),
            ["blue"] = (float)Stored(color.B),
            ["alpha"] = (float)color.A,
        };
        var picked = new JsonObject { [at.Space] = channels };

        string after;
        if (at.Variant is { } variant)
        {
            root[variant] = picked;
            after = root.ToJsonString();
        }
        else
        {
            after = picked.ToJsonString();
        }

        Commit(after, What());
    }

    /// <summary>Makes the color's swatch afresh, or brings it up to date, for the value shown.</summary>
    private void Swatch()
    {
        (string? Variant, string Space, LinearColor Value)? found = ColorIn(_value.Value);

        if (found is not { } color)
        {
            if (Color is not null)
            {
                Color = null;
                _colorAt = null;
                Notify(nameof(Color));
                Notify(nameof(IsColor));
            }

            return;
        }

        if (Color is not null && _colorAt == (color.Variant, color.Space))
        {
            Color.Update(color.Value);
            return;
        }

        _colorAt = (color.Variant, color.Space);
        Color = new ColorViewModel(
            color.Variant ?? Name,
            color.Value,
            color => _component.Across(Path, choice => choice.Pick(color)),
            alpha: _usage?.ShowAlpha ?? true,
            hdr: _usage?.Hdr ?? false,
            computed: Computed,
            tooltip: Tooltip,
            held: picking =>
            {
                _picking = picking;
                Hold();
            });
        Notify(nameof(Color));
        Notify(nameof(IsColor));
    }

    /// <summary>
    /// The color a value is or holds, and where: the value itself, <c>{"Srgba": {...}}</c>, or its
    /// variant's one field, <c>{"Custom": {"Srgba": {...}}}</c>.
    /// </summary>
    private static (string? Variant, string Space, LinearColor Value)? ColorIn(string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            if (!One(document.RootElement, out JsonProperty outer))
            {
                return null;
            }

            if (Channels(outer) is { } whole)
            {
                return (null, outer.Name, whole);
            }

            return One(outer.Value, out JsonProperty inner) && Channels(inner) is { } held
                ? (outer.Name, inner.Name, held)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }

        static bool One(JsonElement element, out JsonProperty only)
        {
            only = default;
            if (element.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            int count = 0;
            foreach (JsonProperty property in element.EnumerateObject())
            {
                only = property;
                count++;
            }

            return count == 1;
        }

        // A space's four numbers, as light adds up.
        static LinearColor? Channels(JsonProperty space)
        {
            if (!Spaces.Contains(space.Name) || space.Value.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            double[] read = new double[4];
            int count = 0;

            foreach (JsonProperty channel in space.Value.EnumerateObject())
            {
                int at = Array.IndexOf(ColorChannels, channel.Name);
                if (at < 0 || channel.Value.ValueKind != JsonValueKind.Number)
                {
                    return null;
                }

                read[at] = channel.Value.GetDouble();
                count++;
            }

            if (count != ColorChannels.Length)
            {
                return null;
            }

            return space.Name == "Srgba"
                ? new LinearColor(ColorSpace.ToLinear(read[0]), ColorSpace.ToLinear(read[1]), ColorSpace.ToLinear(read[2]), read[3])
                : new LinearColor(read[0], read[1], read[2], read[3]);
        }
    }

    /// <summary>Gives it <paramref name="value"/>, as Bevy's reflection writes one, called <paramref name="what"/>, as a change of its own: what another's change brings with it.</summary>
    /// <returns>Whether anything was asked of the world: not where it holds that already.</returns>
    internal bool Keep(string value, string what) => Commit(value, what);

    /// <summary>Holds a value the person set, lays the rows out for it and asks the world for it.</summary>
    private bool Commit(string after, string what)
    {
        string before = _value.Value;
        if (JsonText.Same.Equals(before, after))
        {
            return false;
        }

        _value.Commit(after);
        Notify(nameof(Value));
        Notify(nameof(Variant));
        Refresh();

        _component.Chose(Path, before, after, what);
        return true;
    }

    /// <summary>
    /// Whether Bevy works out a row of the variant laid out: a projection's aspect ratio, which the
    /// engine names <c>Perspective.aspect_ratio</c> - the enum's path, the variant, then the row.
    /// The row grays it, and refuses an edit on its own account (<see cref="FieldViewModel.Computed"/>).
    /// </summary>
    private bool IsComputed(string row) =>
        Computed
        || (_laidOut is string variant
            && _component.IsComputedField(Path.Length == 0 ? $"{variant}.{row}" : $"{Path}.{variant}.{row}"));

    /// <summary>What an undo menu calls it: the component and the path.</summary>
    internal string What() => Path.Length == 0 ? _component.Name : $"{_component.Name}.{Path}";

    /// <summary>Brings the rows up to date with what is shown: laid out again for another variant, or given the numbers.</summary>
    private void Refresh()
    {
        if (Variant != _laidOut)
        {
            Lay();
            return;
        }

        foreach ((Leaf leaf, double value) in Leaves(_value.Value))
        {
            (string row, string label) = Split(leaf.Name);
            if (_byName.TryGetValue(row, out FieldViewModel? existing))
            {
                existing.Update(label, value);
            }
        }

        Swatch();
    }

    /// <summary>Lays the rows out afresh for the variant shown.</summary>
    private void Lay()
    {
        _fields.Clear();
        _byName.Clear();
        _leaves.Clear();
        _laidOut = Variant;

        foreach ((Leaf leaf, double value) in Leaves(_value.Value))
        {
            (string name, string label) = Split(leaf.Name);

            if (!_byName.TryGetValue(name, out FieldViewModel? row))
            {
                row = new FieldViewModel(this, name, computed: IsComputed(name));
                _byName[name] = row;
                _fields.Add(row);
            }

            // The offset is which number this is, which is how an edit finds its way back here.
            row.Add(label, _leaves.Count, leaf.Kind, value, default);
            _leaves.Add(leaf);
        }

        Swatch();
    }

    /// <summary>Every number a value holds, in the order it holds them, with where each is.</summary>
    private static List<(Leaf Leaf, double Value)> Leaves(string value)
    {
        var found = new List<(Leaf, double)>();

        try
        {
            using var document = JsonDocument.Parse(value);
            JsonElement root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty variant in root.EnumerateObject())
                {
                    Walk(variant.Value, variant.Name, string.Empty, [], found);
                    break;
                }
            }
            else if (root.ValueKind == JsonValueKind.Number)
            {
                // An optional number holding one, which Bevy writes bare.
                Walk(root, "Some", string.Empty, [], found);
            }
        }
        catch (JsonException)
        {
            // Nothing the engine wrote; a value nobody can read holds no numbers to show.
        }

        return found;
    }

    private static void Walk(JsonElement element, string variant, string name, object[] path, List<(Leaf, double)> found)
    {
        string named = name.Length == 0 ? variant : name;

        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                // The engine writes a float with a point in it - 1.0 - and a whole number without.
                string raw = element.GetRawText();
                FieldKind kind = raw.IndexOfAny(['.', 'e', 'E']) >= 0 ? FieldKind.F64 : FieldKind.I64;
                found.Add((new Leaf(named, path, kind), element.GetDouble()));
                break;

            case JsonValueKind.True:
            case JsonValueKind.False:
                found.Add((new Leaf(named, path, FieldKind.Bool), element.GetBoolean() ? 1 : 0));
                break;

            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    Walk(property.Value, variant, Join(name, property.Name), [.. path, property.Name], found);
                }

                break;

            case JsonValueKind.Array:
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Walk(item, variant, Join(name, index.ToString(System.Globalization.CultureInfo.InvariantCulture)), [.. path, index], found);
                    index++;
                }

                break;

            default:
                break;
        }
    }

    /// <summary>Puts a number where a path through objects and arrays says.</summary>
    private static bool Set(JsonNode? node, object[] path, JsonNode number)
    {
        for (int at = 0; at < path.Length - 1; at++)
        {
            node = path[at] switch
            {
                string key when node is JsonObject named => named[key],
                int index when node is JsonArray listed && index < listed.Count => listed[index],
                _ => null,
            };
        }

        switch (path[^1])
        {
            case string key when node is JsonObject named:
                named[key] = number;
                return true;

            case int index when node is JsonArray listed && index < listed.Count:
                listed[index] = number;
                return true;

            default:
                return false;
        }
    }

    private static string Join(string name, string part) => name.Length == 0 ? part : $"{name}.{part}";

    /// <summary>A leaf's name as a row and a label, as a component's fields are split.</summary>
    private static (string Row, string Label) Split(string name)
    {
        int dot = name.LastIndexOf('.');
        return dot <= 0 || dot == name.Length - 1 ? (name, name) : (name[..dot], name[(dot + 1)..]);
    }

    /// <summary>One number in a value: what it is called, how to reach it, and what kind of number it is.</summary>
    /// <param name="Name">Its dotted name inside the variant, or the variant's own for a variant that is one number.</param>
    /// <param name="Path">The keys and indices from the variant's content to it; empty where the content is the number.</param>
    /// <param name="Kind">A float, a whole number, or a switch.</param>
    private readonly record struct Leaf(string Name, object[] Path, FieldKind Kind);
}

/// <summary>One unit of a length: the variant it is, what it is shown as, and whether it holds a number.</summary>
/// <param name="Variant">The variant's name: <c>Px</c>.</param>
/// <param name="Label">What it is shown as: <c>px</c>.</param>
/// <param name="Holds">Whether it holds a number: <c>Px</c> does, <c>Auto</c> does not.</param>
public sealed record UnitChoice(string Variant, string Label, bool Holds)
{
    /// <summary>The units a length is written in, as CSS writes them; what is not among them, its name in small letters.</summary>
    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        ["Auto"] = "auto",
        ["Px"] = "px",
        ["Percent"] = "%",
        ["Vw"] = "vw",
        ["Vh"] = "vh",
        ["VMin"] = "vmin",
        ["VMax"] = "vmax",
        ["Rem"] = "rem",
        ["RelativeToFont"] = "×",
    };

    /// <summary>What a variant is shown as: <c>%</c> for <c>Percent</c>.</summary>
    public static string LabelOf(string variant) =>
        Labels.TryGetValue(variant, out string? label) ? label : Words.Of(variant).ToLowerInvariant();
}

/// <summary>Whether two pieces of JSON are the same value, whatever their spacing and however their numbers are written.</summary>
internal sealed class JsonText : IEqualityComparer<string>
{
    /// <summary>The one there is.</summary>
    internal static JsonText Same { get; } = new();

    public bool Equals(string? x, string? y)
    {
        if (string.Equals(x, y, StringComparison.Ordinal))
        {
            return true;
        }

        if (x is null || y is null)
        {
            return false;
        }

        try
        {
            using var left = JsonDocument.Parse(x);
            using var right = JsonDocument.Parse(y);
            return JsonElement.DeepEquals(left.RootElement, right.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public int GetHashCode(string obj) => 0;
}
