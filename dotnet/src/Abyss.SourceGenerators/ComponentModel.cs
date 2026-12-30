using System;
using System.Collections.Immutable;
using System.Linq;

namespace Abyss.SourceGenerators;

/// <summary>One value the generated table will describe.</summary>
/// <param name="Name">Dotted name as an inspector shows it, e.g. <c>Velocity.X</c>.</param>
/// <param name="Path">The C# expression suffix that reaches it, e.g. <c>Velocity.X</c>.</param>
/// <param name="Kind">The <c>FieldKind</c> member to emit.</param>
/// <param name="TypeName">The field's CLR type, needed for the reinterpretation.</param>
/// <remarks>
/// <see cref="Name"/> and <see cref="Path"/> are the same string today and are kept apart because
/// they answer different questions: one is for a person reading a panel, the other is code. A
/// field named with something C# cannot spell - or a name mapped through an attribute - would
/// separate them, and discovering that after the fact means rewriting the emitter.
/// </remarks>
internal readonly struct DescribedField : IEquatable<DescribedField>
{
    internal DescribedField(string name, string path, string kind, string typeName, int count = 1)
    {
        Name = name;
        Path = path;
        Kind = kind;
        TypeName = typeName;
        Count = count;
    }

    internal string Name { get; }

    internal string Path { get; }

    internal string Kind { get; }

    internal string TypeName { get; }

    /// <summary>How many values of <see cref="Kind"/> it holds: one, or two for a reference to an asset.</summary>
    internal int Count { get; }

    public bool Equals(DescribedField other) =>
        Name == other.Name && Path == other.Path && Kind == other.Kind && TypeName == other.TypeName && Count == other.Count;

    public override bool Equals(object? obj) => obj is DescribedField other && Equals(other);

    public override int GetHashCode()
    {
        int hash = Name.GetHashCode();
        hash = (hash * 31) + Path.GetHashCode();
        hash = (hash * 31) + Kind.GetHashCode();
        hash = (hash * 31) + Count;
        return (hash * 31) + TypeName.GetHashCode();
    }
}

/// <summary>
/// What one field's attributes said about it: <c>[Range]</c>, <c>[Tooltip]</c>,
/// <c>[HideInInspector]</c>, <c>[FormerlySerializedAs]</c> and <c>[ColorUsage]</c>, already checked.
/// </summary>
/// <param name="Name">The dotted name of the field it is on, which may hold a struct.</param>
/// <param name="Range">The slider's ends, or null.</param>
/// <param name="Tooltip">The words to show, or null.</param>
/// <param name="Hidden">Whether the normal view leaves it out.</param>
/// <param name="FormerNames">What it was called before, as dotted names under its struct's name now.</param>
/// <param name="Asset">The kind of asset a reference field names - <c>Prefab</c> - or null for a field that is no reference.</param>
/// <summary>How a field's type alone says it is shown; <see cref="Plain"/> for one shown as its kind.</summary>
internal enum FieldShown
{
    /// <summary>As its kind says: a number, a toggle, a vector.</summary>
    Plain,

    /// <summary>A <c>LayerMask</c>, as the layers to tick.</summary>
    LayerMask,

    /// <summary>A <c>LayerMatrix</c>, as a triangle of ticks.</summary>
    LayerMatrix,

    /// <summary>A fixed text, as a box to type in.</summary>
    Text,

    /// <summary>An <c>EntityRef</c>, as a slot an entity is dropped on.</summary>
    Entity,

    /// <summary>A <c>LocalizedString</c>, as a slot a string of the game's is picked in.</summary>
    Localized,

    /// <summary>A <c>Quaternion</c>, shown and animated as a turn.</summary>
    Turn,
}

internal readonly struct DescribedHint : IEquatable<DescribedHint>
{
    internal DescribedHint(
        string name,
        (double Min, double Max)? range,
        string? tooltip,
        bool hidden,
        ImmutableArray<string> formerNames,
        string? asset = null,
        ImmutableArray<(string Name, long Value, ImmutableArray<string> Was)> choices = default,
        bool flags = false,
        int list = 0,
        string? dataType = null,
        string? fileKind = null,
        (bool Alpha, bool Hdr)? color = null,
        FieldShown shown = FieldShown.Plain,
        bool processLocal = false)
    {
        ProcessLocal = processLocal;
        Shown = shown;
        Color = color;
        FileKind = fileKind;
        DataType = dataType;
        List = list;
        Name = name;
        Range = range;
        Tooltip = tooltip;
        Hidden = hidden;
        FormerNames = formerNames;
        Asset = asset;
        Choices = choices.IsDefault ? ImmutableArray<(string Name, long Value, ImmutableArray<string> Was)>.Empty : choices;
        Flags = flags;
    }

    internal string Name { get; }

    internal (double Min, double Max)? Range { get; }

    internal string? Tooltip { get; }

    internal bool Hidden { get; }

    internal ImmutableArray<string> FormerNames { get; }

    internal string? Asset { get; }

    /// <summary>
    /// For a field holding an enum, its members by name and number, in the order it declares them, each with the
    /// names it had (<c>[FormerlySerializedAs]</c>); empty for any other.
    /// </summary>
    internal ImmutableArray<(string Name, long Value, ImmutableArray<string> Was)> Choices { get; }

    /// <summary>Whether that enum is <c>[Flags]</c>.</summary>
    internal bool Flags { get; }

    /// <summary>For a fixed list, how many items it has room for; zero for any other field.</summary>
    internal int List { get; }

    /// <summary>Whether the field is a <c>LayerMask</c>, shown as the layers to tick.</summary>
    internal bool LayerMask => Shown == FieldShown.LayerMask;

    /// <summary>Whether the field is a <c>LayerMatrix</c>, shown as a triangle of ticks.</summary>
    internal bool LayerMatrix => Shown == FieldShown.LayerMatrix;

    /// <summary>Whether the field is a fixed text, shown as a box to type in.</summary>
    internal bool Text => Shown == FieldShown.Text;

    /// <summary>For a reference to a data asset, the full name of the kind it names; null for any other field.</summary>
    internal string? DataType { get; }

    /// <summary>Whether the field is an <c>EntityRef</c>, shown as a slot an entity is dropped on.</summary>
    internal bool Entity => Shown == FieldShown.Entity;

    /// <summary>For a reference to a file of a package's own kind, the ending its slot takes; null for any file, and for any other field.</summary>
    internal string? FileKind { get; }

    /// <summary>For a <c>[ColorUsage]</c> vector, whether its alpha is shown and whether it is HDR; null for any other field.</summary>
    internal (bool Alpha, bool Hdr)? Color { get; }

    /// <summary>Whether the field is a <c>LocalizedString</c>, shown as a slot a string of the game's is picked in.</summary>
    internal bool Localized => Shown == FieldShown.Localized;

    /// <summary>Whether the field is a <c>Quaternion</c>, shown and animated as a turn.</summary>
    internal bool Turn => Shown == FieldShown.Turn;

    /// <summary>How its type says it is shown.</summary>
    internal FieldShown Shown { get; }

    /// <summary>Whether it holds a number that means something only in this running copy of the game: marked <c>[ProcessLocal]</c>, of a type marked so, or a fixed list of one.</summary>
    internal bool ProcessLocal { get; }

    public bool Equals(DescribedHint other) =>
        Name == other.Name && Range == other.Range && Tooltip == other.Tooltip && Hidden == other.Hidden
        && FormerNames.SequenceEqual(other.FormerNames) && Asset == other.Asset
        && SameChoices(Choices, other.Choices) && Flags == other.Flags && List == other.List
        && Shown == other.Shown && DataType == other.DataType && FileKind == other.FileKind && Color == other.Color
        && ProcessLocal == other.ProcessLocal;

    public override bool Equals(object? obj) => obj is DescribedHint other && Equals(other);

    /// <summary>Whether two enums' members are the same, the names each had too, which an <see cref="ImmutableArray{T}"/> in a tuple compares by reference.</summary>
    private static bool SameChoices(ImmutableArray<(string Name, long Value, ImmutableArray<string> Was)> one, ImmutableArray<(string Name, long Value, ImmutableArray<string> Was)> other) =>
        one.Length == other.Length
        && one.Zip(other, (first, second) => first.Name == second.Name && first.Value == second.Value && first.Was.SequenceEqual(second.Was)).All(same => same);

    public override int GetHashCode()
    {
        int hash = Name.GetHashCode();
        hash = (hash * 31) + Range.GetHashCode();
        hash = (hash * 31) + (Tooltip?.GetHashCode() ?? 0);
        hash = (hash * 31) + FormerNames.Length;
        hash = (hash * 31) + (Asset?.GetHashCode() ?? 0);
        return (hash * 31) + Hidden.GetHashCode();
    }
}

/// <summary>
/// Everything the generator needs to write one component's field table.
/// </summary>
/// <remarks>
/// Equality is written out rather than left to the record, for the same reason
/// <see cref="SystemModel"/> does it: an incremental generator caches on this value, and
/// <see cref="ImmutableArray{T}"/> compares by reference, so a record's generated equality would
/// report every rebuild as a change and defeat the caching entirely.
/// </remarks>
/// <summary>What a described struct is registered as, by the attribute it carries.</summary>
internal enum DescribedKind
{
    /// <summary>A component: <c>[AbyssComponent]</c>.</summary>
    Component,

    /// <summary>A list's item, registered as the list: <c>[AbyssList]</c>.</summary>
    List,

    /// <summary>An animation event's struct: <c>[AnimationEvent]</c>.</summary>
    Event,

    /// <summary>A project's settings: <c>[ProjectSettings]</c>.</summary>
    Settings,

    /// <summary>A kind of data asset: <c>[DataAsset]</c>.</summary>
    Data,

    /// <summary>An editor window's state: <c>[WindowState]</c>.</summary>
    WindowState,

    /// <summary>An importer's settings: <c>[ImportSettings]</c>.</summary>
    ImportSettings,
}

internal sealed class ComponentModel : IEquatable<ComponentModel>
{
    internal ComponentModel(
        string? containingNamespace,
        ImmutableArray<TypeNest> typeNesting,
        string typeName,
        string componentName,
        ImmutableArray<DescribedField> fields,
        ImmutableArray<DescribedHint> hints,
        DescribedKind kind = DescribedKind.Component,
        bool named = false,
        bool needsConstructor = false,
        string? settingsTitle = null,
        string? settingsFile = null,
        string? settingsParent = null,
        string? dataTitle = null,
        string? dataMenu = null)
    {
        Kind = kind;
        DataTitle = dataTitle;
        DataMenu = dataMenu;
        SettingsTitle = settingsTitle;
        SettingsFile = settingsFile;
        SettingsParent = settingsParent;
        ContainingNamespace = containingNamespace;
        NeedsConstructor = needsConstructor;
        TypeNesting = typeNesting;
        TypeName = typeName;
        ComponentName = componentName;
        Named = named;
        Fields = fields;
        Hints = hints;
    }

    /// <summary>The namespace the struct lives in, or <see langword="null"/> for the global one.</summary>
    internal string? ContainingNamespace { get; }

    /// <summary>The chain of types to reopen, outermost first, the struct itself last.</summary>
    internal ImmutableArray<TypeNest> TypeNesting { get; }

    /// <summary>The struct's own name.</summary>
    internal string TypeName { get; }

    /// <summary>What the engine should call it outside a game: its attribute's name, or its own.</summary>
    internal string ComponentName { get; }

    /// <summary>Whether its attribute names it, which a game's does too.</summary>
    internal bool Named { get; }

    /// <summary>
    /// Its name in a game, where its namespace keeps it from a package's of the same name: its
    /// attribute's, or its namespace, the types it is in and its own, joined by dots -
    /// <c>Abyss.Orbit.Wobble</c>.
    /// </summary>
    internal string GameName => Named
        ? ComponentName
        : string.Join(".", new[] { ContainingNamespace }.Concat(TypeNesting.Select(nest => nest.Name)).Where(part => part is { Length: > 0 }));

    /// <summary>The fields to describe, in layout-independent declaration order.</summary>
    internal ImmutableArray<DescribedField> Fields { get; }

    /// <summary>What the fields' attributes said about showing them, in declaration order.</summary>
    internal ImmutableArray<DescribedHint> Hints { get; }

    /// <summary>Whether it is an animation event's struct rather than a component's.</summary>
    internal bool IsEvent => Kind == DescribedKind.Event;

    /// <summary>What it is registered as.</summary>
    internal DescribedKind Kind { get; }

    /// <summary>For a project's settings, their page's title; null for a component or an event.</summary>
    internal string? SettingsTitle { get; }

    /// <summary>For a project's settings, their file under <c>settings</c>, without <c>.json</c>.</summary>
    internal string? SettingsFile { get; }

    /// <summary>For a project's settings, the file of the settings whose page theirs is under; null for none.</summary>
    internal string? SettingsParent { get; }

    /// <summary>Whether it is a project's settings rather than a component or an event.</summary>
    internal bool IsSettings => Kind == DescribedKind.Settings;

    /// <summary>For a kind of data asset, its title, which Create offers; null for anything else.</summary>
    internal string? DataTitle { get; }

    /// <summary>For a kind of data asset, where Create offers it; empty for Create itself.</summary>
    internal string? DataMenu { get; }

    /// <summary>Whether it is a kind of data asset.</summary>
    internal bool IsData => Kind == DescribedKind.Data;

    /// <summary>Whether it is an editor window's state.</summary>
    internal bool IsWindowState => Kind == DescribedKind.WindowState;

    /// <summary>Whether it is an importer's settings.</summary>
    internal bool IsImportSettings => Kind == DescribedKind.ImportSettings;

    /// <summary>Whether it is a list's item, registered as the list.</summary>
    internal bool IsList => Kind == DescribedKind.List;

    /// <summary>
    /// Whether the generated part declares the constructor C# needs before a struct's field
    /// initializers run: the struct gives one and declares none of its own.
    /// </summary>
    internal bool NeedsConstructor { get; }

    /// <inheritdoc/>
    public bool Equals(ComponentModel? other) =>
        other is not null
        && ContainingNamespace == other.ContainingNamespace
        && TypeName == other.TypeName
        && ComponentName == other.ComponentName
        && Named == other.Named
        && Kind == other.Kind
        && SettingsTitle == other.SettingsTitle
        && SettingsFile == other.SettingsFile
        && SettingsParent == other.SettingsParent
        && DataTitle == other.DataTitle
        && DataMenu == other.DataMenu
        && NeedsConstructor == other.NeedsConstructor
        && TypeNesting.SequenceEqual(other.TypeNesting)
        && Fields.SequenceEqual(other.Fields)
        && Hints.SequenceEqual(other.Hints);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ComponentModel other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        int hash = ContainingNamespace?.GetHashCode() ?? 0;
        hash = (hash * 31) + TypeName.GetHashCode();
        hash = (hash * 31) + ComponentName.GetHashCode();
        hash = (hash * 31) + Fields.Length;
        return hash;
    }
}
