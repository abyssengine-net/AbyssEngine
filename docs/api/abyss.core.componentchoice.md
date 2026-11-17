# ComponentChoice

Record in `Abyss.Core`, from `Abyss.Core`.

One enum a component holds: where it is, and what it can be.

```csharp
public record ComponentChoice
```

## Remarks

Read and written whole, by name, as JSON as Bevy's reflection writes it (`"Hidden"`, `{"Srgba":{...}}`), never at an offset: where Rust keeps a discriminant and each variant's fields is the compiler's business. At the empty path for a component that is an enum, and at the dotted path of each enum in its structs; never one that can hold an entity.

## Constructors

### ComponentChoice

```csharp
public ComponentChoice(string Path, IReadOnlyList<ChoiceVariant> Variants)
```

One enum a component holds: where it is, and what it can be.

**Parameters**

- `Path`: Where it is: a dotted path, or empty for a component that is an enum.
- `Variants`: What it can be, in the order the enum declares them.

Read and written whole, by name, as JSON as Bevy's reflection writes it (`"Hidden"`, `{"Srgba":{...}}`), never at an offset: where Rust keeps a discriminant and each variant's fields is the compiler's business. At the empty path for a component that is an enum, and at the dotted path of each enum in its structs; never one that can hold an entity.

## Properties

### Path

```csharp
public string Path { get; init; }
```

Where it is: a dotted path, or empty for a component that is an enum.

### Variants

```csharp
public IReadOnlyList<ChoiceVariant> Variants { get; init; }
```

What it can be, in the order the enum declares them.

## Methods

### VariantOf

```csharp
public static string? VariantOf(string value)
```

The variant a value holds: its only key, `{"Srgba":{...}}`, or itself for a variant with nothing in it, `"Hidden"`.

**Parameters**

- `value`: A value, as JSON.

**Returns** The variant's name, or null for text that is neither.
