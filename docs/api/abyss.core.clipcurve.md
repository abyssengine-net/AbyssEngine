# ClipCurve

Record in `Abyss.Core`, from `Abyss.Core`.

One curve on a clip: a field of a component on the animator — `Footing.Plant` — or on what is under it that its [`ClipCurve.Path`](abyss.core.clipcurve.md#path) names — a UI element's `BackgroundColor.a` — that the engine writes with the curve's value at the clip's time at every frame the clip plays, and, while clips fade, with their curves for it weighed by how much of each is drawn.

```csharp
public record ClipCurve
```

## Constructors

### ClipCurve

```csharp
public ClipCurve(string Field, bool Smooth, IReadOnlyList<CurveKey> Keys)
```

One curve on a clip: a field of a component on the animator — `Footing.Plant` — or on what is under it that its [`ClipCurve.Path`](abyss.core.clipcurve.md#path) names — a UI element's `BackgroundColor.a` — that the engine writes with the curve's value at the clip's time at every frame the clip plays, and, while clips fade, with their curves for it weighed by how much of each is drawn.

**Parameters**

- `Field`: The field: the component's name, a dot, and where in it — a field's name, or the names down to a number, a color's part (`r`, `g`, `b`, `a`), a length or an angle in degrees.
- `Smooth`: Whether it is smooth between its keys rather than straight.
- `Keys`: Its keys, in the order of their times.

## Properties

### Field

```csharp
public string Field { get; init; }
```

The field: the component's name, a dot, and where in it — a field's name, or the names down to a number, a color's part (`r`, `g`, `b`, `a`), a length or an angle in degrees.

### Smooth

```csharp
public bool Smooth { get; init; }
```

Whether it is smooth between its keys rather than straight.

### Keys

```csharp
public IReadOnlyList<CurveKey> Keys { get; init; }
```

Its keys, in the order of their times.

### Path

```csharp
public string Path { get; init; }
```

What it writes on: the names from the animator down to it with a `/` between them — `Panel/Title` — as a model's clips name its nodes; empty for the animator itself.

### Unit

```csharp
public LengthUnit Unit { get; init; }
```

The unit a length it writes is in.

## Methods

### EaseOf

```csharp
public KeyEase EaseOf(CurveKey key)
```

How the curve goes on from a key: as the key says, or, where it says nothing, as the curve does.

**Parameters**

- `key`

### AutoSlope

```csharp
public float AutoSlope(int at)
```

The slope the curve has at key `at` where none is set, as the engine works it out: the slope between the keys either side of it — at an end, the slope to its one neighbor; nothing for a curve of one key.

**Parameters**

- `at`

### SlopesOf

```csharp
public (float In, float Out) SlopesOf(int at)
```

The slopes key `at` comes in and goes out at: each as it is set, its [`ClipCurve.AutoSlope`](abyss.core.clipcurve.md#autoslope) where not.

**Parameters**

- `at`

### Sample

```csharp
public float Sample(float time)
```

The curve's value at `time`, as the engine works it out: its first key's before it and its last's after it, and between two keys as the first of them goes on ([`ClipCurve.EaseOf`](abyss.core.clipcurve.md#easeof)): its value held, a straight line, or a cubic through them, leaving the first at its slope out and coming into the second at its slope in ([`ClipCurve.SlopesOf`](abyss.core.clipcurve.md#slopesof)).

**Parameters**

- `time`: Seconds from the clip's start.

### Equals

```csharp
public bool Equals(ClipCurve? other)
```

Whether two say the same: the same path, field, unit and smoothness, and the same keys.

**Parameters**

- `other`

### GetHashCode

```csharp
public override int GetHashCode()
```
