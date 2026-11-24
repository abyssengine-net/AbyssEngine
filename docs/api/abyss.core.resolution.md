# Resolution

Record struct in `Abyss.Core`, from `Abyss.Core`.

One way the screen can be shown, as a settings screen offers it: [`GameDisplay.Resolutions`](abyss.core.gamedisplay.md#resolutions).

```csharp
public readonly record struct Resolution
```

## Constructors

### Resolution

```csharp
public Resolution(int Width, int Height, float RefreshRate)
```

One way the screen can be shown, as a settings screen offers it: [`GameDisplay.Resolutions`](abyss.core.gamedisplay.md#resolutions).

**Parameters**

- `Width`: How wide, in the screen's own pixels.
- `Height`: How high, in the screen's own pixels.
- `RefreshRate`: How many times a second it refreshes, in hertz; 0 for the fastest it shows at that size.

## Properties

### Width

```csharp
public int Width { get; init; }
```

How wide, in the screen's own pixels.

### Height

```csharp
public int Height { get; init; }
```

How high, in the screen's own pixels.

### RefreshRate

```csharp
public float RefreshRate { get; init; }
```

How many times a second it refreshes, in hertz; 0 for the fastest it shows at that size.
