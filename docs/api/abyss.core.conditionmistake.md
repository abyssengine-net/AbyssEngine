# ConditionMistake

Record in `Abyss.Core`, from `Abyss.Core`.

A mistake in a condition, as the world finds it: what is wrong, and where, in characters into the text.

```csharp
public record ConditionMistake
```

## Constructors

### ConditionMistake

```csharp
public ConditionMistake(string Message, int At)
```

A mistake in a condition, as the world finds it: what is wrong, and where, in characters into the text.

**Parameters**

- `Message`: What is wrong, as a person reads it.
- `At`: Where, in characters into the text.

## Properties

### Message

```csharp
public string Message { get; init; }
```

What is wrong, as a person reads it.

### At

```csharp
public int At { get; init; }
```

Where, in characters into the text.
