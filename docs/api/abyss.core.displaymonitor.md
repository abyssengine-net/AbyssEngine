# DisplayMonitor

Struct in `Abyss.Core`, from `Abyss.Core`.

One display, in the desktop's physical pixels.

```csharp
public readonly struct DisplayMonitor
```

## Remarks

Laid out as `abyss_core::window::MonitorRow` is. Not `Monitor`, which C\# already means something else by.

## Properties

### IsPrimary

```csharp
public bool IsPrimary { get; }
```

Whether this is the primary monitor.

## Fields

### X

```csharp
public readonly int X
```

Left edge, from the left of the primary monitor.

### Y

```csharp
public readonly int Y
```

Top edge, from the top of the primary monitor.

### Width

```csharp
public readonly uint Width
```

Width.

### Height

```csharp
public readonly uint Height
```

Height.

### Scale

```csharp
public readonly float Scale
```

How many physical pixels one logical pixel is on it.
