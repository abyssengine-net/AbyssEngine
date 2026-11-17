# MeshGeometry

Record in `Abyss.Core`, from `Abyss.Core`.

A mesh's corners and the triangles between them, as the engine holds the mesh: what a collider of it is made of. See [`World.MeshGeometry`](abyss.core.world.md#meshgeometry).

```csharp
public record MeshGeometry
```

## Constructors

### MeshGeometry

```csharp
public MeshGeometry(Vector3[] Positions, uint[] Indices)
```

A mesh's corners and the triangles between them, as the engine holds the mesh: what a collider of it is made of. See [`World.MeshGeometry`](abyss.core.world.md#meshgeometry).

**Parameters**

- `Positions`: Each corner, in the mesh's own space.
- `Indices`: Each triangle's three corners, as indices into `Positions`, three a triangle.

## Properties

### Positions

```csharp
public Vector3[] Positions { get; init; }
```

Each corner, in the mesh's own space.

### Indices

```csharp
public uint[] Indices { get; init; }
```

Each triangle's three corners, as indices into `Positions`, three a triangle.

### Triangles

```csharp
public int Triangles { get; }
```

How many triangles there are.
