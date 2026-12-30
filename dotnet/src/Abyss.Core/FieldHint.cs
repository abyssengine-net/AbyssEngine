namespace Abyss.Core;

/// <summary>
/// What a component's author said about one of its fields: how it is shown (<c>[Range]</c>,
/// <c>[Tooltip]</c>, <c>[HideInInspector]</c>) and its former names (<c>[FormerlySerializedAs]</c>).
/// </summary>
/// <remarks>
/// <para>
/// Hints stay on the C# side; the engine has no use for them. <see cref="World"/> keeps them with their
/// component, an Inspector asks by component id (<see cref="World.HintsOf"/>), and a move between
/// builds of a component passes the former names to the engine (<see cref="World.MoveComponent"/>). A
/// Rust component's hints are on its type, and the engine reports them (<see cref="FromEngine"/>).
/// </para>
/// <para>
/// A hint names a field or part of one. The field table is flattened (<c>Linear.X</c>, <c>Linear.Y</c>),
/// so a hint on <c>Linear</c> applies to the row and one on <c>Linear.X</c> to that box; hiding
/// <c>Linear</c> hides both. Bevy's reflection lets a field's field carry attributes the same way
/// (bevy_reflect 0.20.1, <c>src/attributes.rs:12-37</c>), so a Rust component uses the same names:
/// <c>#[reflect(@Range(0.0, 10.0))]</c>, <c>@Tooltip("...")</c>, <c>@HideInInspector</c>,
/// <c>@FormerlySerializedAs("...")</c>.
/// </para>
/// <para>
/// Write them as attributes and let the generator behind <see cref="AbyssComponentAttribute"/> build the
/// table; a hand-written table is checked at registration, like the field table.
/// </para>
/// </remarks>
/// <param name="Field">The field's name in the table, or the part before one of its dots.</param>
public sealed record FieldHint(string Field)
{
    /// <summary>The slider's ends, from <see cref="RangeAttribute"/>; for a number only.</summary>
    public FieldRange? Range { get; init; }

    /// <summary>What to say when the pointer rests on it, from <see cref="TooltipAttribute"/>.</summary>
    public string? Tooltip { get; init; }

    /// <summary>Whether the normal view leaves it out, from <see cref="HideInInspectorAttribute"/>.</summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// What the field was called before, from <see cref="FormerlySerializedAsAttribute"/>: dotted
    /// names as the table would have named it then, so a field inside a struct reads
    /// <c>Linear.Y</c>, under the struct's name as it is now.
    /// </summary>
    public IReadOnlyList<string> FormerNames { get; init; } = [];

    /// <summary>How the color it holds is shown, from a Rust field's <c>@ColorUsage</c>; null where it says nothing.</summary>
    public FieldColor? Color { get; init; }

    /// <summary>
    /// Whether the field is a turn - a <c>System.Numerics.Quaternion</c>, its four numbers X, Y, Z
    /// and W - shown as its angles in degrees and animated as a turn, never a number of it alone.
    /// </summary>
    public bool Turn { get; init; }

    /// <summary>
    /// What kind of asset the field names, for a reference to one - a <see cref="PrefabRef"/>, or a
    /// Rust field of two numbers that says <c>@AssetRef("audio")</c> - shown as a slot a file is
    /// dropped on; <see cref="FieldAsset.None"/> for a field that is no reference.
    /// </summary>
    public FieldAsset Asset { get; init; }

    /// <summary>
    /// Whether the field names an entity - an <see cref="EntityRef"/>, one whole number, 0 for none -
    /// shown as a slot an entity is dropped on, saved by the entity's scene id and given the entity
    /// back on a load.
    /// </summary>
    public bool Entity { get; init; }

    /// <summary>
    /// Whether the field holds a number that means something only in this running copy of the game: one marked
    /// <see cref="ProcessLocalAttribute"/>, or of a type marked so - an <see cref="EntityRef"/>, a <see cref="SharedText"/> -
    /// or a fixed list of them. Whatever copies the component to another copy of the game translates it, as an entity and
    /// a text can be, or leaves it out.
    /// </summary>
    public bool ProcessLocal { get; init; }

    /// <summary>
    /// Whether the field names a bus of the game's mix by its identity - a Rust field of one number
    /// that says <c>@AudioBusRef</c>, an Audio Source's Output - shown as a list of the buses by
    /// their names.
    /// </summary>
    public bool Bus { get; init; }

    /// <summary>
    /// Whether the field names an input action of the game's by its identity, zero for none - a Rust
    /// field of one number that says <c>@InputActionRef</c>, a Look Control's Look Action - shown as
    /// a list of the actions by their paths.
    /// </summary>
    public bool Action { get; init; }

    /// <summary>
    /// Whether the field names a sorting layer of the game's by its identity - a Rust field of one
    /// number that says <c>@SortingLayerRef</c>, a sprite's Sorting Layer - shown as a list of the
    /// layers by their names.
    /// </summary>
    public bool SortingLayer { get; init; }

    /// <summary>
    /// Whether the field is a mask of the project's layers, a bit each - a Rust field of one number
    /// that says <c>@LayerMaskRef</c>, a camera's Culling Mask - shown as a list of the layers by
    /// their names to tick, under Nothing and Everything.
    /// </summary>
    public bool LayerMask { get; init; }

    /// <summary>
    /// Whether the field is a <see cref="Abyss.Core.LayerMatrix"/>, which layers meet which: its 32 values a
    /// row a layer, shown as a triangle of ticks by the layers' names.
    /// </summary>
    public bool LayerMatrix { get; init; }

    /// <summary>
    /// Whether the field is a fixed text - a <see cref="FixedText64"/> and the other sizes - its bytes the
    /// UTF-8 of what it holds and zeros after: shown as a box to type in, and written as its text.
    /// </summary>
    public bool Text { get; init; }

    /// <summary>
    /// Whether the field names a string of the game's - a <see cref="LocalizedString"/>, three whole
    /// numbers: its table's identity's halves and its entry's - shown as a slot the string is picked
    /// in, and written as its table, its entry and its name.
    /// </summary>
    public bool Localized { get; init; }

    /// <summary>
    /// For a field naming a data asset - an <see cref="AssetRef{T}"/>, its <see cref="Asset"/>
    /// <see cref="FieldAsset.Data"/> - the full name of the kind it names, which its slot takes only
    /// files of; null for any other field.
    /// </summary>
    public string? DataType { get; init; }

    /// <summary>
    /// For a field naming a file of a package's own kind - a <see cref="FileRef"/>, its <see cref="Asset"/>
    /// <see cref="FieldAsset.File"/> - the ending of the files its slot takes, its dot included, as
    /// <see cref="FileKindAttribute"/> says it; null for any file, and for any other field.
    /// </summary>
    public string? FileKind { get; init; }

    /// <summary>
    /// For a field that holds a C# enum, its values by name, in the order the enum declares them -
    /// shown as a list to pick from rather than as a number; empty for any other field. The field
    /// holds the enum's number, as the enum's underlying type is stored, and a scene writes that.
    /// </summary>
    public IReadOnlyList<FieldChoice> Choices { get; init; } = [];

    /// <summary>
    /// Whether the enum is <c>[Flags]</c>: its values are bits, any of them together, shown as a
    /// list of them to tick with Nothing and Everything above, rather than one to pick.
    /// </summary>
    public bool Flags { get; init; }

    /// <summary>
    /// For a field that is a fixed list - a <see cref="FixedList8{T}"/> and the sizes above - how
    /// many items it has room for; zero for any other. Its fields are <c>Points.Count</c> and each
    /// item, <c>Points[0]</c>, or <c>Points[0].X</c> and <c>Points[0].Y</c> for an item that is a
    /// struct; the inspector shows them as one list with its size, and the items it holds.
    /// </summary>
    public int List { get; init; }

    /// <summary>The name of a fixed list's count field: <c>Points.Count</c> for the list <paramref name="list"/>.</summary>
    public static string CountOf(string list) => list + ".Count";

    /// <summary>The name of a fixed list's item: <c>Points[3]</c> for the list <paramref name="list"/>.</summary>
    public static string ItemOf(string list, int index) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{list}[{index}]");

    /// <summary>Whether this hint is about <paramref name="name"/>: the same field, or a part of it.</summary>
    /// <param name="name">A field's dotted name.</param>
    public bool Covers(string name) =>
        name.StartsWith(Field, StringComparison.Ordinal)
        && (name.Length == Field.Length || name[Field.Length] is '.' or '[');

    /// <summary>
    /// The current name of a field formerly called <paramref name="name"/>, according to the component's
    /// former-name hints, or null if none claims that name.
    /// </summary>
    /// <remarks>
    /// Outermost first, so a renamed struct carries its contents, and a field inside it renamed too is
    /// found under the struct's new name: <c>Velocity.Y</c>, with <c>Velocity</c> now <c>Linear</c> and
    /// <c>Y</c> now <c>X</c>, becomes <c>Linear.Y</c> and then <c>Linear.X</c>. It looks only at the former
    /// names; whether the component still has a field with that name, which takes precedence, is for the
    /// caller to check (see <see cref="FormerlySerializedAsAttribute"/>).
    /// </remarks>
    /// <param name="hints">The component's hints, as registered.</param>
    /// <param name="name">A field's former dotted name.</param>
    public static string? Renamed(IReadOnlyList<FieldHint> hints, string name)
    {
        ArgumentNullException.ThrowIfNull(hints);
        ArgumentNullException.ThrowIfNull(name);

        string now = name;
        bool renamed = false;

        foreach (FieldHint hint in hints.Where(hint => hint.FormerNames.Count > 0).OrderBy(Depth))
        {
            foreach (string former in hint.FormerNames)
            {
                if (string.Equals(now, former, StringComparison.Ordinal))
                {
                    now = hint.Field;
                }
                else if (now.StartsWith(former, StringComparison.Ordinal) && now.Length > former.Length && now[former.Length] is '.' or '[')
                {
                    now = hint.Field + now[former.Length..];
                }
                else
                {
                    continue;
                }

                renamed = true;
                break;
            }
        }

        return renamed ? now : null;

        static int Depth(FieldHint hint) => hint.Field.Count(letter => letter == '.');
    }

    /// <summary>
    /// A Rust component's hints, from the engine's answer: a JSON array of
    /// <c>{"field", "range"?, "tooltip"?, "hidden"?, "was"?, "color"?, "asset"?, "bus"?, "sortingLayer"?, "layerMask"?, "entity"?}</c>,
    /// one a field that says anything, in the order its fields are declared; <c>"color"</c> is
    /// <c>{"alpha": true, "hdr": false}</c>, <c>"asset"</c> <c>"audio"</c> or <c>"prefab"</c>, and
    /// <c>"bus"</c>, <c>"sortingLayer"</c>, <c>"layerMask"</c> and <c>"entity"</c> <c>true</c>, the
    /// last a <c>u64</c> naming an entity as an <see cref="EntityRef"/> does.
    /// </summary>
    /// <remarks>
    /// The shape the generator makes for a C# component, so the inspector and <see cref="Renamed"/>
    /// read both by one rule. The engine has checked them already, as registration checks a C#
    /// component's (<c>abyss_core::hint</c>).
    /// </remarks>
    /// <param name="json">What <c>abyss_component_hints</c> wrote.</param>
    internal static FieldHint[] FromEngine(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);

        var hints = new List<FieldHint>();
        foreach (System.Text.Json.JsonElement entry in document.RootElement.EnumerateArray())
        {
            hints.Add(new FieldHint(entry.GetProperty("field").GetString() ?? string.Empty)
            {
                Range = entry.TryGetProperty("range", out System.Text.Json.JsonElement range)
                    ? new FieldRange(range[0].GetDouble(), range[1].GetDouble())
                    : null,
                Tooltip = entry.TryGetProperty("tooltip", out System.Text.Json.JsonElement tooltip) ? tooltip.GetString() : null,
                Hidden = entry.TryGetProperty("hidden", out System.Text.Json.JsonElement hidden) && hidden.GetBoolean(),
                FormerNames = entry.TryGetProperty("was", out System.Text.Json.JsonElement was) && was.GetString() is string name
                    ? [name]
                    : [],
                Color = entry.TryGetProperty("color", out System.Text.Json.JsonElement color)
                    ? new FieldColor(color.GetProperty("alpha").GetBoolean(), color.GetProperty("hdr").GetBoolean())
                    : null,
                Asset = entry.TryGetProperty("asset", out System.Text.Json.JsonElement asset)
                    ? asset.GetString() switch
                    {
                        "audio" => FieldAsset.Audio,
                        "prefab" => FieldAsset.Prefab,
                        "controller" => FieldAsset.Controller,
                        "ui" => FieldAsset.Ui,
                        "rendertexture" => FieldAsset.RenderTexture,
                        "video" => FieldAsset.Video,
                        "file" => FieldAsset.File,
                        _ => FieldAsset.None,
                    }
                    : FieldAsset.None,
                Bus = entry.TryGetProperty("bus", out System.Text.Json.JsonElement bus) && bus.GetBoolean(),
                Action = entry.TryGetProperty("action", out System.Text.Json.JsonElement action) && action.GetBoolean(),
                SortingLayer = entry.TryGetProperty("sortingLayer", out System.Text.Json.JsonElement layer) && layer.GetBoolean(),
                LayerMask = entry.TryGetProperty("layerMask", out System.Text.Json.JsonElement mask) && mask.GetBoolean(),
                Entity = entry.TryGetProperty("entity", out System.Text.Json.JsonElement entity) && entity.GetBoolean(),
                ProcessLocal = entry.TryGetProperty("entity", out System.Text.Json.JsonElement named) && named.GetBoolean(),
                FileKind = entry.TryGetProperty("fileKind", out System.Text.Json.JsonElement ending) ? ending.GetString() : null,
            });
        }

        return [.. hints];
    }
}

/// <summary>One value of an enum a field holds: its name as the enum declares it, and its number.</summary>
/// <param name="Name">The member's name: <c>Kinematic</c>.</param>
/// <param name="Value">Its number, as the field holds it; an unsigned enum's past <see cref="long.MaxValue"/> as its bits.</param>
public readonly record struct FieldChoice(string Name, long Value)
{
    private readonly IReadOnlyList<string>? _formerNames;

    /// <summary>
    /// The names the member had (<see cref="FormerlySerializedAsAttribute"/> on it), which a file written
    /// before it was renamed holds it by; empty for none.
    /// </summary>
    public IReadOnlyList<string> FormerNames
    {
        get => _formerNames ?? [];
        init => _formerNames = value;
    }

    /// <summary>Whether both are the same member: the same name, number and former names, in order.</summary>
    /// <param name="other">The other member.</param>
    public bool Equals(FieldChoice other) =>
        string.Equals(Name, other.Name, StringComparison.Ordinal) && Value == other.Value && FormerNames.SequenceEqual(other.FormerNames, StringComparer.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Name, Value);
}

/// <summary>The two ends of a slider.</summary>
/// <param name="Min">The smallest value it reaches.</param>
/// <param name="Max">The largest value it reaches.</param>
public readonly record struct FieldRange(double Min, double Max)
{
    /// <summary>Whether it can bound anything: two finite numbers, the smaller first.</summary>
    public bool IsValid => double.IsFinite(Min) && double.IsFinite(Max) && Min <= Max;

    /// <summary>What it becomes on a field of <paramref name="kind"/>.</summary>
    /// <remarks>
    /// The same range on a whole-number field is the whole numbers inside it, so a slider cannot
    /// rest where the field cannot, and a value held inside it stays inside once stored. Null when
    /// there are none, which registration refuses.
    /// </remarks>
    /// <param name="kind">The field's kind.</param>
    public FieldRange? For(FieldKind kind)
    {
        if (kind is FieldKind.F32 or FieldKind.F64)
        {
            return this;
        }

        double min = Math.Ceiling(Min);
        double max = Math.Floor(Max);
        return min <= max ? new FieldRange(min, max) : null;
    }

    /// <summary>The nearest value inside it.</summary>
    /// <param name="value">Any number.</param>
    public double Clamp(double value) => Math.Clamp(value, Min, Max);
}

/// <summary>
/// How a color is shown: <c>ColorUsage(showAlpha, hdr)</c>, which a Rust field says as
/// <c>#[reflect(@ColorUsage(true, true))]</c> on a field holding Bevy's <c>Color</c>.
/// </summary>
/// <remarks>
/// A C# component holds no color yet, so only the engine says one (<see cref="FieldHint.FromEngine"/>).
/// </remarks>
/// <param name="ShowAlpha">Whether its alpha is shown and picked.</param>
/// <param name="Hdr">Whether it is picked with an intensity, to take its light past 1.</param>
public readonly record struct FieldColor(bool ShowAlpha, bool Hdr);

/// <summary>What kind of asset a reference field names; see <see cref="FieldHint.Asset"/>.</summary>
public enum FieldAsset
{
    /// <summary>The field is no reference.</summary>
    None = 0,

    /// <summary>A prefab or a model, as a <see cref="PrefabRef"/> holds it.</summary>
    Prefab = 1,

    /// <summary>A sound clip: an Audio Source's clip, or what an <see cref="AudioClipRef"/> holds.</summary>
    Audio = 2,

    /// <summary>An animator controller: an Animator's Controller.</summary>
    Controller = 3,

    /// <summary>A UI document: a UI Document's document.</summary>
    Ui = 4,

    /// <summary>A data asset of one kind, as an <see cref="AssetRef{T}"/> holds it: the kind is the hint's <see cref="FieldHint.DataType"/>.</summary>
    Data = 5,

    /// <summary>A file of a package's own kind, as a <see cref="FileRef"/> holds it: which files is the hint's <see cref="FieldHint.FileKind"/>.</summary>
    File = 6,

    /// <summary>A scene, as a <see cref="SceneRef"/> holds it.</summary>
    Scene = 7,

    /// <summary>A render texture: a camera's Target Texture.</summary>
    RenderTexture = 8,

    /// <summary>A video: a Video Player's video.</summary>
    Video = 9,
}
