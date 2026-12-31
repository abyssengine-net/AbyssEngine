# MeshData

Struct in `Abyss.Core`, from `Abyss.Core`.

The vertex data of a mesh, as spans over the caller's own memory, crossing in one call.

```csharp
public readonly ref struct MeshData
```

## Remarks

[`MeshData.Normals`](abyss.core.meshdata.md#normals), [`MeshData.Uvs`](abyss.core.meshdata.md#uvs) and the colors may be empty; [`MeshData.Positions`](abyss.core.meshdata.md#positions) may not, and every non-empty attribute must be as long. The engine checks, as otherwise wgpu panics frames later naming nothing of the caller's.

## Properties

### Positions

```csharp
public required ReadOnlySpan<float> Positions { get; init; }
```

One position per vertex, as x, y, z triples.

### Normals

```csharp
public ReadOnlySpan<float> Normals { get; init; }
```

One normal per vertex, as x, y, z triples, or empty.

### Uvs

```csharp
public ReadOnlySpan<float> Uvs { get; init; }
```

One texture coordinate per vertex, as u, v pairs, or empty.

### Colors

```csharp
public ReadOnlySpan<float> Colors { get; init; }
```

One color per vertex, as r, g, b, a quadruples from 0 to 1, linear, or empty: what a block world's corner shading and light levels are. A material with [`MaterialSpec.VertexColors`](abyss.core.materialspec.md#vertexcolors) multiplies its color by them, and a shader reads them as it likes. Given here or as [`MeshData.Colors32`](abyss.core.meshdata.md#colors32), not both.

### Colors32

```csharp
public ReadOnlySpan<uint> Colors32 { get; init; }
```

One color per vertex in four bytes, red first in memory - `0xAABBGGRR` as a number - each from 0 to 255, linear, or empty: a quarter of [`MeshData.Colors`](abyss.core.meshdata.md#colors)' size for a game that keeps them so. The engine makes them floats, which is what the GPU is given. Given here or as [`MeshData.Colors`](abyss.core.meshdata.md#colors), not both.

### Indices

```csharp
public required ReadOnlySpan<uint> Indices { get; init; }
```

Triangle indices, three per triangle.
