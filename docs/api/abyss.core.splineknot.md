# SplineKnot

Record struct in `Abyss.Core`, from `Abyss.Core`.

One place a spline goes through, in its entity's space, and how it turns there.

```csharp
public readonly record struct SplineKnot
```

## Constructors

### SplineKnot

```csharp
public SplineKnot(Vector3 Position, KnotMode Mode, Vector3 HandleIn, Vector3 HandleOut)
```

One place a spline goes through, in its entity's space, and how it turns there.

**Parameters**

- `Position`: Where it is, in its spline's entity's space.
- `Mode`: How the spline turns at it.
- `HandleIn`: Its In handle, from it toward where the spline comes from: what [`KnotMode.Broken`](abyss.core.knotmode.md) curves by.
- `HandleOut`: Its Out handle, from it toward where the spline goes: what [`KnotMode.Mirrored`](abyss.core.knotmode.md) and [`KnotMode.Broken`](abyss.core.knotmode.md) curve by.

### SplineKnot

```csharp
public SplineKnot(Vector3 position)
```

An [`KnotMode.Auto`](abyss.core.knotmode.md) knot at `position`, smooth through its neighbors.

**Parameters**

- `position`

## Properties

### Position

```csharp
public Vector3 Position { get; init; }
```

Where it is, in its spline's entity's space.

### Mode

```csharp
public KnotMode Mode { get; init; }
```

How the spline turns at it.

### HandleIn

```csharp
public Vector3 HandleIn { get; init; }
```

Its In handle, from it toward where the spline comes from: what [`KnotMode.Broken`](abyss.core.knotmode.md) curves by.

### HandleOut

```csharp
public Vector3 HandleOut { get; init; }
```

Its Out handle, from it toward where the spline goes: what [`KnotMode.Mirrored`](abyss.core.knotmode.md) and [`KnotMode.Broken`](abyss.core.knotmode.md) curve by.
