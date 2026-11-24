# WindowSize

Record struct in `Abyss.Core`, from `Abyss.Core`.

A window's size, in logical pixels: [`GameDisplay.WindowSize`](abyss.core.gamedisplay.md#windowsize).

```csharp
public readonly record struct WindowSize
```

## Constructors

### WindowSize

```csharp
public WindowSize(int Width, int Height)
```

A window's size, in logical pixels: [`GameDisplay.WindowSize`](abyss.core.gamedisplay.md#windowsize).

**Parameters**

- `Width`: How wide.
- `Height`: How high.

## Properties

### Width

```csharp
public int Width { get; init; }
```

How wide.

### Height

```csharp
public int Height { get; init; }
```

How high.
