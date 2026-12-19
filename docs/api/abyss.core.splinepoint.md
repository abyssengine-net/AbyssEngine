# SplinePoint

Record struct in `Abyss.Core`, from `Abyss.Core`.

A place on a spline, and the way it goes there, in the world.

```csharp
public readonly record struct SplinePoint
```

## Constructors

### SplinePoint

```csharp
public SplinePoint(Vector3 Position, Vector3 Direction)
```

A place on a spline, and the way it goes there, in the world.

**Parameters**

- `Position`: Where it is.
- `Direction`: The way the spline goes there, a unit long; zero on a spline with no length.

## Properties

### Position

```csharp
public Vector3 Position { get; init; }
```

Where it is.

### Direction

```csharp
public Vector3 Direction { get; init; }
```

The way the spline goes there, a unit long; zero on a spline with no length.
