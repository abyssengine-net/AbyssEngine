# ComponentFieldSpec

Record struct in `Abyss.Core`, from `Abyss.Core`.

One field of a component C\# declares, on its way to the engine.

```csharp
public readonly record struct ComponentFieldSpec
```

## Remarks

The mirror of [`ComponentField`](abyss.core.componentfield.md), which is what the engine says of its components; no [`ComponentId`](abyss.core.componentid.md), as it is handed over at registration, before there is one.

**Do not write an offset by hand.** The generator behind [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md) measures each from a real value; a typed number goes wrong once a field is added above it, and the engine can check only that it fits.

## Constructors

### ComponentFieldSpec

```csharp
public ComponentFieldSpec(string Name, int Offset, FieldKind Kind, int Count)
```

One field of a component C\# declares, on its way to the engine.

**Parameters**

- `Name`: The field's name, as an inspector should show it.
- `Offset`: Byte offset from the start of the component.
- `Kind`: What kind of value it holds.
- `Count`: How many: 1 for a scalar, N for an array.

The mirror of [`ComponentField`](abyss.core.componentfield.md), which is what the engine says of its components; no [`ComponentId`](abyss.core.componentid.md), as it is handed over at registration, before there is one.

**Do not write an offset by hand.** The generator behind [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md) measures each from a real value; a typed number goes wrong once a field is added above it, and the engine can check only that it fits.

## Properties

### Name

```csharp
public string Name { get; init; }
```

The field's name, as an inspector should show it.

### Offset

```csharp
public int Offset { get; init; }
```

Byte offset from the start of the component.

### Kind

```csharp
public FieldKind Kind { get; init; }
```

What kind of value it holds.

### Count

```csharp
public int Count { get; init; }
```

How many: 1 for a scalar, N for an array.

### Size

```csharp
public int Size { get; }
```

Total size of the field in bytes.
