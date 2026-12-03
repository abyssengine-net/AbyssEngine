# MaterialField

Record struct in `Abyss.Core`, from `Abyss.Core`.

One editable number in a [`MaterialSpec`](abyss.core.materialspec.md), at the offset the compiler chose.

```csharp
public readonly record struct MaterialField
```

## Remarks

Shaped as a [`ComponentField`](abyss.core.componentfield.md), so the Inspector draws materials and components with one piece of code. The flags, the transparency rule and the texture slots are not here: none is a number typed, so what shows them names them, which one material type can afford.

## Constructors

### MaterialField

```csharp
public MaterialField(string Name, int Offset, FieldKind Kind, int Count)
```

One editable number in a [`MaterialSpec`](abyss.core.materialspec.md), at the offset the compiler chose.

**Parameters**

- `Name`: The field's name in the engine, so it can be grepped for.
- `Offset`: Byte offset from the start of the spec.
- `Kind`: What kind of value it holds.
- `Count`: How many of them sit there: one for a scalar, four for a color.

Shaped as a [`ComponentField`](abyss.core.componentfield.md), so the Inspector draws materials and components with one piece of code. The flags, the transparency rule and the texture slots are not here: none is a number typed, so what shows them names them, which one material type can afford.

## Properties

### Name

```csharp
public string Name { get; init; }
```

The field's name in the engine, so it can be grepped for.

### Offset

```csharp
public int Offset { get; init; }
```

Byte offset from the start of the spec.

### Kind

```csharp
public FieldKind Kind { get; init; }
```

What kind of value it holds.

### Count

```csharp
public int Count { get; init; }
```

How many of them sit there: one for a scalar, four for a color.

### Size

```csharp
public int Size { get; }
```

Total size of the field in bytes.

### Range

```csharp
public FieldRange? Range { get; init; }
```

The two ends an editor's slider for it goes between, as a shader value's `@range` and a field's `[Range]` say; null for a number typed alone.
