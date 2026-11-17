# NavMeshBakeLink3D

Record struct in `Abyss.Navigation`, from `Abyss.Navigation`.

A way across that a navmesh is baked with, a link: from `Start` to `End`, in world space, a gap to jump or a ledge to drop off, which a path crosses as it would a floor of its `Area`.

```csharp
public readonly record struct NavMeshBakeLink3D
```

## Constructors

### NavMeshBakeLink3D

```csharp
public NavMeshBakeLink3D(Vector3 Start, Vector3 End, float Radius, int Area = 0, bool BothWays = true, uint Id = 0)
```

A way across that a navmesh is baked with, a link: from `Start` to `End`, in world space, a gap to jump or a ledge to drop off, which a path crosses as it would a floor of its `Area`.

**Parameters**

- `Start`: Where it starts, on or near the navmesh.
- `End`: Where it ends.
- `Radius`: How far across from each end the navmesh is looked for, in meters.
- `Area`: The area it counts as, by its place: Walkable, or one of the project's own.
- `BothWays`: Whether it is crossed from its end too.
- `Id`: What says which link it is.

## Properties

### Start

```csharp
public Vector3 Start { get; init; }
```

Where it starts, on or near the navmesh.

### End

```csharp
public Vector3 End { get; init; }
```

Where it ends.

### Radius

```csharp
public float Radius { get; init; }
```

How far across from each end the navmesh is looked for, in meters.

### Area

```csharp
public int Area { get; init; }
```

The area it counts as, by its place: Walkable, or one of the project's own.

### BothWays

```csharp
public bool BothWays { get; init; }
```

Whether it is crossed from its end too.

### Id

```csharp
public uint Id { get; init; }
```

What says which link it is.
