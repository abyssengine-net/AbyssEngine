# FieldHint

Record in `Abyss.Core`, from `Abyss.Core`.

What a component's author said about one of its fields: how it is shown (`[Range]`, `[Tooltip]`, `[HideInInspector]`) and its former names (`[FormerlySerializedAs]`).

```csharp
public record FieldHint
```

## Remarks

Hints stay on the C\# side; the engine has no use for them. [`World`](abyss.core.world.md) keeps them with their component, an Inspector asks by component id ([`World.HintsOf`](abyss.core.world.md#hintsof)), and a move between builds of a component passes the former names to the engine ([`World.MoveComponent`](abyss.core.world.md#movecomponent)). A Rust component's hints are on its type, and the engine reports them ([`FieldHint.FromEngine`](abyss.core.fieldhint.md)).

A hint names a field or part of one. The field table is flattened (`Linear.X`, `Linear.Y`), so a hint on `Linear` applies to the row and one on `Linear.X` to that box; hiding `Linear` hides both. Bevy's reflection lets a field's field carry attributes the same way (bevy\_reflect 0.20.1, `src/attributes.rs:12-37`), so a Rust component uses the same names: `#[reflect(@Range(0.0, 10.0))]`, `@Tooltip("...")`, `@HideInInspector`, `@FormerlySerializedAs("...")`.

Write them as attributes and let the generator behind [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md) build the table; a hand-written table is checked at registration, like the field table.

## Constructors

### FieldHint

```csharp
public FieldHint(string Field)
```

What a component's author said about one of its fields: how it is shown (`[Range]`, `[Tooltip]`, `[HideInInspector]`) and its former names (`[FormerlySerializedAs]`).

**Parameters**

- `Field`: The field's name in the table, or the part before one of its dots.

Hints stay on the C\# side; the engine has no use for them. [`World`](abyss.core.world.md) keeps them with their component, an Inspector asks by component id ([`World.HintsOf`](abyss.core.world.md#hintsof)), and a move between builds of a component passes the former names to the engine ([`World.MoveComponent`](abyss.core.world.md#movecomponent)). A Rust component's hints are on its type, and the engine reports them ([`FieldHint.FromEngine`](abyss.core.fieldhint.md)).

A hint names a field or part of one. The field table is flattened (`Linear.X`, `Linear.Y`), so a hint on `Linear` applies to the row and one on `Linear.X` to that box; hiding `Linear` hides both. Bevy's reflection lets a field's field carry attributes the same way (bevy\_reflect 0.20.1, `src/attributes.rs:12-37`), so a Rust component uses the same names: `#[reflect(@Range(0.0, 10.0))]`, `@Tooltip("...")`, `@HideInInspector`, `@FormerlySerializedAs("...")`.

Write them as attributes and let the generator behind [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md) build the table; a hand-written table is checked at registration, like the field table.

## Properties

### Field

```csharp
public string Field { get; init; }
```

The field's name in the table, or the part before one of its dots.

### Range

```csharp
public FieldRange? Range { get; init; }
```

The slider's ends, from [`RangeAttribute`](abyss.core.rangeattribute.md); for a number only.

### Tooltip

```csharp
public string? Tooltip { get; init; }
```

What to say when the pointer rests on it, from [`TooltipAttribute`](abyss.core.tooltipattribute.md).

### Hidden

```csharp
public bool Hidden { get; init; }
```

Whether the normal view leaves it out, from [`HideInInspectorAttribute`](abyss.core.hideininspectorattribute.md).

### FormerNames

```csharp
public IReadOnlyList<string> FormerNames { get; init; }
```

What the field was called before, from [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md): dotted names as the table would have named it then, so a field inside a struct reads `Linear.Y`, under the struct's name as it is now.

### Color

```csharp
public FieldColor? Color { get; init; }
```

How the color it holds is shown, from a Rust field's `@ColorUsage`; null where it says nothing.

### Turn

```csharp
public bool Turn { get; init; }
```

Whether the field is a turn - a `System.Numerics.Quaternion`, its four numbers X, Y, Z and W - shown as its angles in degrees and animated as a turn, never a number of it alone.

### Asset

```csharp
public FieldAsset Asset { get; init; }
```

What kind of asset the field names, for a reference to one - a [`PrefabRef`](abyss.core.prefabref.md), or a Rust field of two numbers that says `@AssetRef("audio")` - shown as a slot a file is dropped on; [`FieldAsset.None`](abyss.core.fieldasset.md) for a field that is no reference.

### Entity

```csharp
public bool Entity { get; init; }
```

Whether the field names an entity - an [`EntityRef`](abyss.core.entityref.md), one whole number, 0 for none - shown as a slot an entity is dropped on, saved by the entity's scene id and given the entity back on a load.

### ProcessLocal

```csharp
public bool ProcessLocal { get; init; }
```

Whether the field holds a number that means something only in this running copy of the game: one marked [`ProcessLocalAttribute`](abyss.core.processlocalattribute.md), or of a type marked so - an [`EntityRef`](abyss.core.entityref.md), a [`SharedText`](abyss.core.sharedtext.md) - or a fixed list of them. Whatever copies the component to another copy of the game translates it, as an entity and a text can be, or leaves it out.

### Bus

```csharp
public bool Bus { get; init; }
```

Whether the field names a bus of the game's mix by its identity - a Rust field of one number that says `@AudioBusRef`, an Audio Source's Output - shown as a list of the buses by their names.

### Action

```csharp
public bool Action { get; init; }
```

Whether the field names an input action of the game's by its identity, zero for none - a Rust field of one number that says `@InputActionRef`, a Look Control's Look Action - shown as a list of the actions by their paths.

### SortingLayer

```csharp
public bool SortingLayer { get; init; }
```

Whether the field names a sorting layer of the game's by its identity - a Rust field of one number that says `@SortingLayerRef`, a sprite's Sorting Layer - shown as a list of the layers by their names.

### LayerMask

```csharp
public bool LayerMask { get; init; }
```

Whether the field is a mask of the project's layers, a bit each - a Rust field of one number that says `@LayerMaskRef`, a camera's Culling Mask - shown as a list of the layers by their names to tick, under Nothing and Everything.

### LayerMatrix

```csharp
public bool LayerMatrix { get; init; }
```

Whether the field is a [`LayerMatrix`](abyss.core.layermatrix.md), which layers meet which: its 32 values a row a layer, shown as a triangle of ticks by the layers' names.

### Text

```csharp
public bool Text { get; init; }
```

Whether the field is a fixed text - a [`FixedText64`](abyss.core.fixedtext64.md) and the other sizes - its bytes the UTF-8 of what it holds and zeros after: shown as a box to type in, and written as its text.

### Localized

```csharp
public bool Localized { get; init; }
```

Whether the field names a string of the game's - a [`LocalizedString`](abyss.core.localizedstring.md), three whole numbers: its table's identity's halves and its entry's - shown as a slot the string is picked in, and written as its table, its entry and its name.

### DataType

```csharp
public string? DataType { get; init; }
```

For a field naming a data asset - an [`AssetRef<T>`](abyss.core.assetref-1.md), its [`FieldHint.Asset`](abyss.core.fieldhint.md#asset) [`FieldAsset.Data`](abyss.core.fieldasset.md) - the full name of the kind it names, which its slot takes only files of; null for any other field.

### FileKind

```csharp
public string? FileKind { get; init; }
```

For a field naming a file of a package's own kind - a [`FileRef`](abyss.core.fileref.md), its [`FieldHint.Asset`](abyss.core.fieldhint.md#asset) [`FieldAsset.File`](abyss.core.fieldasset.md) - the ending of the files its slot takes, its dot included, as [`FileKindAttribute`](abyss.core.filekindattribute.md) says it; null for any file, and for any other field.

### Choices

```csharp
public IReadOnlyList<FieldChoice> Choices { get; init; }
```

For a field that holds a C\# enum, its values by name, in the order the enum declares them - shown as a list to pick from rather than as a number; empty for any other field. The field holds the enum's number, as the enum's underlying type is stored, and a scene writes that.

### Flags

```csharp
public bool Flags { get; init; }
```

Whether the enum is `[Flags]`: its values are bits, any of them together, shown as a list of them to tick with Nothing and Everything above, rather than one to pick.

### List

```csharp
public int List { get; init; }
```

For a field that is a fixed list - a [`FixedList8<T>`](abyss.core.fixedlist8-1.md) and the sizes above - how many items it has room for; zero for any other. Its fields are `Points.Count` and each item, `Points[0]`, or `Points[0].X` and `Points[0].Y` for an item that is a struct; the inspector shows them as one list with its size, and the items it holds.

## Methods

### CountOf

```csharp
public static string CountOf(string list)
```

The name of a fixed list's count field: `Points.Count` for the list `list`.

**Parameters**

- `list`

### ItemOf

```csharp
public static string ItemOf(string list, int index)
```

The name of a fixed list's item: `Points[3]` for the list `list`.

**Parameters**

- `list`
- `index`

### Covers

```csharp
public bool Covers(string name)
```

Whether this hint is about `name`: the same field, or a part of it.

**Parameters**

- `name`: A field's dotted name.

### Renamed

```csharp
public static string? Renamed(IReadOnlyList<FieldHint> hints, string name)
```

The current name of a field formerly called `name`, according to the component's former-name hints, or null if none claims that name.

**Parameters**

- `hints`: The component's hints, as registered.
- `name`: A field's former dotted name.

Outermost first, so a renamed struct carries its contents, and a field inside it renamed too is found under the struct's new name: `Velocity.Y`, with `Velocity` now `Linear` and `Y` now `X`, becomes `Linear.Y` and then `Linear.X`. It looks only at the former names; whether the component still has a field with that name, which takes precedence, is for the caller to check (see [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md)).
