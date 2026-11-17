# CompositePart

Record struct in `Abyss.Core`, from `Abyss.Core`.

One part of a composite binding: `up` of four keys, `negative` of two.

```csharp
public readonly record struct CompositePart
```

## Constructors

### CompositePart

```csharp
public CompositePart(string Name, BindingSource Source)
```

One part of a composite binding: `up` of four keys, `negative` of two.

**Parameters**

- `Name`: Which part: `negative` or `positive` of an axis, `up`, `down`, `left` or `right` of a vector.
- `Source`: What drives it: something pressed.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Which part: `negative` or `positive` of an axis, `up`, `down`, `left` or `right` of a vector.

### Source

```csharp
public BindingSource Source { get; init; }
```

What drives it: something pressed.
