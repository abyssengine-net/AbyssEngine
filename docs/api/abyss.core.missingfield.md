# MissingField

Record in `Abyss.Core`, from `Abyss.Core`.

A field of a component no code declares, as a scene holds it; see [`KeepMissing`](abyss.core.world.md#keepmissing-1).

```csharp
public record MissingField
```

## Constructors

### MissingField

```csharp
public MissingField(string Name, int Count)
```

A field of a component no code declares, as a scene holds it; see [`KeepMissing`](abyss.core.world.md#keepmissing-1).

**Parameters**

- `Name`: The field's name.
- `Count`: How many values it holds.

## Properties

### Name

```csharp
public string Name { get; init; }
```

The field's name.

### Count

```csharp
public int Count { get; init; }
```

How many values it holds.

### Text

```csharp
public bool Text { get; init; }
```

Whether it is a text, kept as a [`SharedText`](abyss.core.sharedtext.md).

### Hint

```csharp
public FieldHint? Hint { get; init; }
```

What it names, where the scene wrote it as a file ([`FieldHint.Asset`](abyss.core.fieldhint.md#asset)), a string of the game's ([`FieldHint.Localized`](abyss.core.fieldhint.md#localized)) or an entity ([`FieldHint.Entity`](abyss.core.fieldhint.md#entity)): kept as whole numbers, every bit, and written as it was read. Null for a number or a text.
