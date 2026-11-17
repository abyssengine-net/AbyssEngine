# WindowState

Struct in `Abyss.Core`, from `Abyss.Core`.

A window's client area on the desktop, in physical pixels, and what it is doing.

```csharp
public readonly struct WindowState
```

## Remarks

Laid out as `abyss_core::window::WindowState` is. The client area, not the frame, as that is where drawing lands and a cursor is mapped to.

## Properties

### Created

```csharp
public bool Created { get; }
```

Whether the platform's window exists yet.

### Focused

```csharp
public bool Focused { get; }
```

Whether it has the keyboard.

### Minimized

```csharp
public bool Minimized { get; }
```

Whether it is minimized.

### Hovered

```csharp
public bool Hovered { get; }
```

Whether the cursor is over it.

### CloseRequested

```csharp
public bool CloseRequested { get; }
```

Whether the platform asked for it to close since the last time anybody looked.

### Maximized

```csharp
public bool Maximized { get; }
```

Whether it is maximized.

### FullScreen

```csharp
public bool FullScreen { get; }
```

Whether it is full screen, or going into it or coming out.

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

Width of the client area.

### Height

```csharp
public readonly uint Height
```

Height of the client area.

### Scale

```csharp
public readonly float Scale
```

How many physical pixels one logical pixel is on the window's monitor.

### Flags

```csharp
public readonly WindowStateFlags Flags
```

What it is doing.
