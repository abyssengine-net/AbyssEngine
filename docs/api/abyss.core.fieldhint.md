# FieldHint

Record in `Abyss.Core`, from `Abyss.Core`.

What a component's author said about one of its fields: how it is shown (`[Range]`, `[Tooltip]`, `[HideInInspector]`) and what it was called before (`[FormerlySerializedAs]`).

```csharp
public record FieldHint
```

## Remarks

**Kept on this side, never sent to the engine**, which has no use for it. [`World`](abyss.core.world.md) keeps them with their component; an Inspector asks by the component's id ([`World.HintsOf`](abyss.core.world.md#hintsof)), and a move between builds of a component tells the engine the old names ([`World.MoveComponent`](abyss.core.world.md#movecomponent)). A Rust component's are on its type, and the engine says them ([`FieldHint.FromEngine`](abyss.core.fieldhint.md)).

**A hint names a field or a part of one.** The field table is flattened (`Linear.X`, `Linear.Y`), and a hint on `Linear` is the row's, one on `Linear.X` that box's; hiding `Linear` hides both. Bevy's reflection gives a field of a field attributes of its own the same way (bevy\_reflect 0.19.1, `src/attributes.rs:11-35`), so a Rust component says the same by the same names: `#[reflect(@Range(0.0, 10.0))]`, `@Tooltip("...")`, `@HideInInspector`, `@FormerlySerializedAs("...")`.

Write them as attributes and let the generator behind [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md) make the table. A hand-written table is checked when registered, as the field table is.

## Constructors

### FieldHint

```csharp
public FieldHint(string Field)
```

What a component's author said about one of its fields: how it is shown (`[Range]`, `[Tooltip]`, `[HideInInspector]`) and what it was called before (`[FormerlySerializedAs]`).

**Parameters**

- `Field`: The field's name as the table names it, or the part before one of its dots.

**Kept on this side, never sent to the engine**, which has no use for it. [`World`](abyss.core.world.md) keeps them with their component; an Inspector asks by the component's id ([`World.HintsOf`](abyss.core.world.md#hintsof)), and a move between builds of a component tells the engine the old names ([`World.MoveComponent`](abyss.core.world.md#movecomponent)). A Rust component's are on its type, and the engine says them ([`FieldHint.FromEngine`](abyss.core.fieldhint.md)).

**A hint names a field or a part of one.** The field table is flattened (`Linear.X`, `Linear.Y`), and a hint on `Linear` is the row's, one on `Linear.X` that box's; hiding `Linear` hides both. Bevy's reflection gives a field of a field attributes of its own the same way (bevy\_reflect 0.19.1, `src/attributes.rs:11-35`), so a Rust component says the same by the same names: `#[reflect(@Range(0.0, 10.0))]`, `@Tooltip("...")`, `@HideInInspector`, `@FormerlySerializedAs("...")`.

Write them as attributes and let the generator behind [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md) make the table. A hand-written table is checked when registered, as the field table is.

## Properties

### Field

```csharp
public string Field { get; init; }
```

The field's name as the table names it, or the part before one of its dots.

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

Whether the field is a turn — a `System.Numerics.Quaternion`, its four numbers X, Y, Z and W — shown as its angles in degrees and animated as a turn, never a number of it alone.

### Asset

```csharp
public FieldAsset Asset { get; init; }
```

What kind of asset the field names, for a reference to one — a [`PrefabRef`](abyss.core.prefabref.md), or a Rust field of two numbers that says `@AssetRef("audio")` — shown as a slot a file is dropped on; [`FieldAsset.None`](abyss.core.fieldasset.md) for a field that is no reference.

### Entity

```csharp
public bool Entity { get; init; }
```

Whether the field names an entity — an [`EntityRef`](abyss.core.entityref.md), one whole number, 0 for none — shown as a slot an entity is dropped on, saved by the entity's scene id and given the entity back on a load.

### Bus

```csharp
public bool Bus { get; init; }
```

Whether the field names a bus of the game's mix by its identity — a Rust field of one number that says `@AudioBusRef`, an Audio Source's Output — shown as a list of the buses by their names.

### SortingLayer

```csharp
public bool SortingLayer { get; init; }
```

Whether the field names a sorting layer of the game's by its identity — a Rust field of one number that says `@SortingLayerRef`, a sprite's Sorting Layer — shown as a list of the layers by their names.

### LayerMask

```csharp
public bool LayerMask { get; init; }
```

Whether the field is a mask of the project's layers, a bit each — a Rust field of one number that says `@LayerMaskRef`, a camera's Culling Mask — shown as a list of the layers by their names to tick, under Nothing and Everything.

### LayerMatrix

```csharp
public bool LayerMatrix { get; init; }
```

Whether the field is a [`LayerMatrix`](abyss.core.layermatrix.md), which layers meet which: its 32 values a row a layer, shown as a triangle of ticks by the layers' names.

### Text

```csharp
public bool Text { get; init; }
```

Whether the field is a fixed text — a [`FixedText64`](abyss.core.fixedtext64.md) and the other sizes — its bytes the UTF-8 of what it holds and zeros after: shown as a box to type in, and written as its text.

### Localized

```csharp
public bool Localized { get; init; }
```

Whether the field names a string of the game's — a [`LocalizedString`](abyss.core.localizedstring.md), three whole numbers: its table's identity's halves and its entry's — shown as a slot the string is picked in, and written as its table, its entry and its name.

### DataType

```csharp
public string? DataType { get; init; }
```

For a field naming a data asset — an [`AssetRef<T>`](abyss.core.assetref-1.md), its [`FieldHint.Asset`](abyss.core.fieldhint.md#asset) [`FieldAsset.Data`](abyss.core.fieldasset.md) — the full name of the kind it names, which its slot takes only files of; null for any other field.

### FileKind

```csharp
public string? FileKind { get; init; }
```

For a field naming a file of a package's own kind — a [`FileRef`](abyss.core.fileref.md), its [`FieldHint.Asset`](abyss.core.fieldhint.md#asset) [`FieldAsset.File`](abyss.core.fieldasset.md) — the ending of the files its slot takes, its dot included, as [`FileKindAttribute`](abyss.core.filekindattribute.md) says it; null for any file, and for any other field.

### Choices

```csharp
public IReadOnlyList<FieldChoice> Choices { get; init; }
```

For a field that holds a C\# enum, its values by name, in the order the enum declares them — shown as a list to pick from rather than as a number; empty for any other field. The field holds the enum's number, as the enum's underlying type is stored, and a scene writes that.

### Flags

```csharp
public bool Flags { get; init; }
```

Whether the enum is `[Flags]`: its values are bits, any of them together, shown as a list of them to tick with Nothing and Everything above, rather than one to pick.

### List

```csharp
public int List { get; init; }
```

For a field that is a fixed list — a [`FixedList8<T>`](abyss.core.fixedlist8-1.md) and the sizes above — how many items it has room for; zero for any other. Its fields are `Points.Count` and each item, `Points[0]`, or `Points[0].X` and `Points[0].Y` for an item that is a struct; the inspector shows them as one list with its size, and the items it holds.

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

What a field that had `name` is called now, by what the component's fields say they were called before — or null if none of them says it had that name.

**Parameters**

- `hints`: The component's hints, as registered.
- `name`: A field's dotted name as it was.

Outermost first, so a struct renamed carries what is inside it and a field inside it renamed too is found under the struct's new name: `Velocity.Y`, with `Velocity` now `Linear` and `Y` now `X`, is `Linear.Y` and then `Linear.X`.

Only what the old names say. Whether the component still has a field by that name — which comes first — is the caller's to ask; see [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md).
