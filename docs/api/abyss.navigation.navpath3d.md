# NavPath3D

Record in `Abyss.Navigation`, from `Abyss.Navigation`.

A path along a navmesh: the corners to walk, the start first and the end last.

```csharp
public record NavPath3D
```

## Constructors

### NavPath3D

```csharp
public NavPath3D(IReadOnlyList<Vector3> Corners, bool Partial)
```

A path along a navmesh: the corners to walk, the start first and the end last.

**Parameters**

- `Corners`: Its corners, empty where no path was found.
- `Partial`: Whether the end could not be reached, and the path ends where it gets closest.

## Properties

### Corners

```csharp
public IReadOnlyList<Vector3> Corners { get; init; }
```

Its corners, empty where no path was found.

### Partial

```csharp
public bool Partial { get; init; }
```

Whether the end could not be reached, and the path ends where it gets closest.

### None

```csharp
public static NavPath3D None { get; }
```

No path: an end was not on the navmesh.

### Found

```csharp
public bool Found { get; }
```

Whether a path was found, all the way or part of it.
