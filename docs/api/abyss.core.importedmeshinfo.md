# ImportedMeshInfo

Record in `Abyss.Core`, from `Abyss.Core`.

What the editor keeps of a mesh an importer made, beside it in the cache: what its Inspector row says.

```csharp
public record ImportedMeshInfo
```

## Constructors

### ImportedMeshInfo

```csharp
public ImportedMeshInfo(int Vertices, int Triangles)
```

What the editor keeps of a mesh an importer made, beside it in the cache: what its Inspector row says.

**Parameters**

- `Vertices`: How many corners it has, its normals worked out.
- `Triangles`: How many triangles.

## Properties

### Vertices

```csharp
public int Vertices { get; init; }
```

How many corners it has, its normals worked out.

### Triangles

```csharp
public int Triangles { get; init; }
```

How many triangles.

## Methods

### ToJson

```csharp
public string ToJson()
```

It as JSON, as [`ImportedMeshInfo.Read`](abyss.core.importedmeshinfo.md#read) reads it.

### Read

```csharp
public static ImportedMeshInfo? Read(string json)
```

What [`ImportedMeshInfo.ToJson`](abyss.core.importedmeshinfo.md#tojson) wrote, or null where `json` is not that.

**Parameters**

- `json`
