# ImportedMeshData

Class in `Abyss.Core`, from `Abyss.Core`.

A mesh an importer makes ([`ImportContext.AddMesh`](abyss.core.importcontext.md#addmesh)): its corners, the triangles between them, and what else each corner holds - its normal, worked out where none is given, its texture coordinate and its color. Drawn with one material, as a model's mesh is.

```csharp
public sealed class ImportedMeshData
```

## Constructors

### ImportedMeshData

```csharp
public ImportedMeshData(Vector3[] positions, uint[] indices)
```

A mesh of `positions`, its triangles `indices`.

**Parameters**

- `positions`: Each corner, in the mesh's own space.
- `indices`: Each triangle's three corners, as places in `positions`, counter-clockwise seen from its front.

**Exceptions**

- `ArgumentException`: No corners, indices that are not whole triangles, or one naming no corner.

## Properties

### Positions

```csharp
public Vector3[] Positions { get; }
```

Each corner, as [`ImportedMeshData`](abyss.core.importedmeshdata.md#importedmeshdata) takes them.

### Indices

```csharp
public uint[] Indices { get; }
```

Each triangle's three corners.

### Normals

```csharp
public Vector3[]? Normals { get; set; }
```

Each corner's normal, as many as the corners; null to have them worked out, smoothed across edges flatter than 60 degrees.

### Uvs

```csharp
public Vector2[]? Uvs { get; set; }
```

Each corner's texture coordinate, as many as the corners; null for none.

### Colors

```csharp
public Vector4[]? Colors { get; set; }
```

Each corner's color, red, green, blue and alpha from 0 to 1, linear, as many as the corners; null for none. A material with [`ImportedMaterial.VertexColors`](abyss.core.importedmaterial.md#vertexcolors) multiplies its color by it.

### Triangles

```csharp
public int Triangles { get; }
```

How many triangles it has.
