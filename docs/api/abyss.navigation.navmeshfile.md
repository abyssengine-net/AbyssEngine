# NavMeshFile

Class in `Abyss.Navigation`, from `Abyss.Navigation`.

A baked navmesh as stored in its `.abynav` file: what a [`NavMeshSurface3D`](abyss.navigation.navmeshsurface3d.md)'s [`NavMeshSurface3D.Baked`](abyss.navigation.navmeshsurface3d.md#baked) names, which a game reads when the surface appears.

```csharp
public static class NavMeshFile
```

## Remarks

It is little-endian: `ABYNAV`, the file version (16 bits), Recast's version as a length (16 bits) and text, the agent it was baked for (radius, height, step and slope, 4 floats), and then the bake as [`Bake`](abyss.navigation.navmesh3d.md#bake) made it: its tiles' floor layers, which Detour's tile cache builds into a navmesh and obstacles cut into during play. The layers are Detour's, each with its own version, so a navmesh baked by a version that cannot be read is reported as needing a rebake, as is a version 1 file, a single-tile navmesh.

## Methods

### Write

```csharp
public static byte[] Write(in NavAgentType3D agent, ReadOnlySpan<byte> data)
```

A navmesh's file, of `data` baked for `agent`.

**Parameters**

- `agent`
- `data`

### Read

```csharp
public static NavMesh3D Read(ReadOnlySpan<byte> file)
```

The navmesh a file holds, loaded.

**Parameters**

- `file`

**Exceptions**

- `InvalidDataException`: It is no navmesh's file, one of a newer version, or one Detour cannot read.

## Constants

### Extension

```csharp
public const string Extension = ".abynav"
```

The ending of a navmesh's file.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes and reads.
