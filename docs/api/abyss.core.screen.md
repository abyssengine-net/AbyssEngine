# Screen

Record struct in `Abyss.Core`, from `Abyss.Core`.

One screen the game can be shown on, as a settings screen offers it: [`GameDisplay.Screens`](abyss.core.gamedisplay.md#screens).

```csharp
public readonly record struct Screen
```

## Constructors

### Screen

```csharp
public Screen(string Name, int Width, int Height, float RefreshRate, bool IsPrimary)
```

One screen the game can be shown on, as a settings screen offers it: [`GameDisplay.Screens`](abyss.core.gamedisplay.md#screens).

**Parameters**

- `Name`: What the platform calls it: `\\.\DISPLAY1` on Windows, the monitor's model on macOS, its output on Linux; empty where it says nothing.
- `Width`: How wide, in its own pixels, at the resolution it shows now.
- `Height`: How high, in its own pixels.
- `RefreshRate`: How many times a second it refreshes now, in hertz; 0 where it is not known.
- `IsPrimary`: Whether it is the primary screen, the desktop's main one.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What the platform calls it: `\\.\DISPLAY1` on Windows, the monitor's model on macOS, its output on Linux; empty where it says nothing.

### Width

```csharp
public int Width { get; init; }
```

How wide, in its own pixels, at the resolution it shows now.

### Height

```csharp
public int Height { get; init; }
```

How high, in its own pixels.

### RefreshRate

```csharp
public float RefreshRate { get; init; }
```

How many times a second it refreshes now, in hertz; 0 where it is not known.

### IsPrimary

```csharp
public bool IsPrimary { get; init; }
```

Whether it is the primary screen, the desktop's main one.
