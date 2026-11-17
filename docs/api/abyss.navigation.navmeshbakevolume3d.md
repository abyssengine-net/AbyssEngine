# NavMeshBakeVolume3D

Record struct in `Abyss.Navigation`, from `Abyss.Navigation`.

A box a navmesh is baked with that makes the floor within it an area: `Size` across, about `Center`, turned by `Rotation`, in world space.

```csharp
public readonly record struct NavMeshBakeVolume3D
```

## Constructors

### NavMeshBakeVolume3D

```csharp
public NavMeshBakeVolume3D(Vector3 Center, Vector3 Size, Quaternion Rotation, int Area)
```

A box a navmesh is baked with that makes the floor within it an area: `Size` across, about `Center`, turned by `Rotation`, in world space.

**Parameters**

- `Center`: Its middle.
- `Size`: How big it is along each of its own axes.
- `Rotation`: How it is turned.
- `Area`: The area the floor within it is, by its place: Not Walkable cuts it out.

## Properties

### Center

```csharp
public Vector3 Center { get; init; }
```

Its middle.

### Size

```csharp
public Vector3 Size { get; init; }
```

How big it is along each of its own axes.

### Rotation

```csharp
public Quaternion Rotation { get; init; }
```

How it is turned.

### Area

```csharp
public int Area { get; init; }
```

The area the floor within it is, by its place: Not Walkable cuts it out.
