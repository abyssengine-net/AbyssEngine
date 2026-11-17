# UiMatch

Record in `Abyss.Core`, from `Abyss.Core`.

A rule of a document's sheets applying to elements drawn on the canvas.

```csharp
public record UiMatch
```

## Constructors

### UiMatch

```csharp
public UiMatch(string Sheet, int Line, IReadOnlyList<ulong> Elements)
```

A rule of a document's sheets applying to elements drawn on the canvas.

**Parameters**

- `Sheet`: The sheet the rule is in, by its path under the assets.
- `Line`: The line the rule begins on, from one.
- `Elements`: The elements of the draft it applies to.

## Properties

### Sheet

```csharp
public string Sheet { get; init; }
```

The sheet the rule is in, by its path under the assets.

### Line

```csharp
public int Line { get; init; }
```

The line the rule begins on, from one.

### Elements

```csharp
public IReadOnlyList<ulong> Elements { get; init; }
```

The elements of the draft it applies to.
