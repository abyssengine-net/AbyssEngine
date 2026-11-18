# SafeArea

Record struct in `Abyss.Core`, from `Abyss.Core`.

The part of the screen nothing covers, as how far in from each edge it starts, in the screen's logical pixels, an iPhone's points: [`GameDisplay.SafeArea`](abyss.core.gamedisplay.md#safearea).

```csharp
public readonly record struct SafeArea
```

## Constructors

### SafeArea

```csharp
public SafeArea(float Top, float Right, float Bottom, float Left)
```

The part of the screen nothing covers, as how far in from each edge it starts, in the screen's logical pixels, an iPhone's points: [`GameDisplay.SafeArea`](abyss.core.gamedisplay.md#safearea).

**Parameters**

- `Top`: From the top edge: a phone's notch or camera, held upright.
- `Right`: From the right edge.
- `Bottom`: From the bottom edge: a phone's home bar.
- `Left`: From the left edge.

## Properties

### Top

```csharp
public float Top { get; init; }
```

From the top edge: a phone's notch or camera, held upright.

### Right

```csharp
public float Right { get; init; }
```

From the right edge.

### Bottom

```csharp
public float Bottom { get; init; }
```

From the bottom edge: a phone's home bar.

### Left

```csharp
public float Left { get; init; }
```

From the left edge.

### None

```csharp
public static SafeArea None { get; }
```

A screen nothing covers any of, as a desktop's.
