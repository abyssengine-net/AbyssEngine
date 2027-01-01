# ModelImporter

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's model importer: a model's file - glTF, FBX or OBJ - and its settings in, an `.abymesh` file of its meshes out, each as Bevy keeps it, its normals and tangents made once; and what such a file holds.

```csharp
public static class ModelImporter
```

## Remarks

**No world, and any thread**, as [`TextureImporter`](abyss.core.textureimporter.md): the editor runs as many at once as it has threads to spare and tells the world of each as it lands ([`World.UseImportedModel`](abyss.core.world.md#useimportedmodel)). A game built from the project never imports anything.

## Properties

### Extensions

```csharp
public static IReadOnlyList<string> Extensions { get; }
```

The kinds of file the importer reads: glTF, as text or binary, and FBX and OBJ, which ufbx reads.

### Version

```csharp
public static uint Version { get; }
```

The importer's version: a model imported by any other is imported again.

## Methods

### IsModel

```csharp
public static bool IsModel(string path)
```

Whether a file under the asset root is a model this importer reads.

**Parameters**

- `path`

### ArtifactOf

```csharp
public static string ArtifactOf(string cache, AssetGuid id)
```

Where a model's import is kept in a cache: `models/b6/<id>.abymesh`.

**Parameters**

- `cache`: The cache folder, its whole path.
- `id`: The model's identity.

### DescriptionOf

```csharp
public static string DescriptionOf(string artifact)
```

Where an import's description of the model is: beside it, `<id>.json`.

**Parameters**

- `artifact`

### TextureOf

```csharp
public static string TextureOf(string artifact, int at)
```

Where an import keeps a texture the model carries, the one at `at` in its description: beside it, `<id>.Texture0.ktx2`.

**Parameters**

- `artifact`
- `at`

### PrefabOf

```csharp
public static string PrefabOf(string artifact)
```

Where the editor keeps the model's prefab, made of the description: beside it, `<id>.prefab`.

**Parameters**

- `artifact`

### AnimationOf

```csharp
public static string AnimationOf(string artifact)
```

Where an import keeps the model's skins and clips: beside it, `<id>.abyanim`; there only for a model with either.

**Parameters**

- `artifact`

### BakedOf

```csharp
public static string BakedOf(string artifact, string baker)
```

What `baker` baked of an import's meshes, beside it: `....abyss.physics3d.bake`; see [`Schedule.BakeInEditor`](abyss.core.schedule.md#bakeineditor).

**Parameters**

- `artifact`
- `baker`

### Contents

```csharp
public static IReadOnlyList<ImportedMesh> Contents(string artifact)
```

What an imported model holds, its meshes in the file's order, read from its tables alone.

**Parameters**

- `artifact`

**Exceptions**

- `AbyssException`: The file cannot be read, or is not one this build writes.

### GeometryOf

```csharp
public static MeshGeometry? GeometryOf(string artifact, string label)
```

The corners and triangles of the mesh labeled `label` in an imported model, as [`World.MeshGeometry`](abyss.core.world.md#meshgeometry) gives a loaded mesh's; null for one not a list of triangles. What a package bakes of a model as it is imported.

**Parameters**

- `artifact`
- `label`

**Exceptions**

- `AbyssException`: The file cannot be read, or has no such mesh.

### Use

```csharp
public static void Use(World world, string path, string artifact)
```

Tells `world` of a model's import and of each texture it carries, under the model's path and its label, `models/crate.gltf#Textures/Planks`: what a world draws a model from, since a model is never read from its source.

**Parameters**

- `world`: The world to tell.
- `path`: The model, by its path under the asset root.
- `artifact`: Its import, its whole path.

**Exceptions**

- `AbyssException`: The import's tables, or a texture's import, cannot be read.
- `IOException`: Its description cannot be read.
- `InvalidDataException`: Its description is not one this build reads.

### UseCache

```csharp
public static IReadOnlyList<string> UseCache(World world, AssetDatabase database, string cache)
```

Tells `world` of every model under `database`'s root that `cache` holds an import of (see [`ModelImporter.Use`](abyss.core.modelimporter.md#use)): what a game played from its folders draws its models from, the imports the editor made.

**Parameters**

- `world`: The world to tell.
- `database`: What every file under the asset root is called.
- `cache`: The cache the imports are in, its whole path.

**Returns** What could not be used, in words: each model with no import there, or one that cannot be read, which is not drawn.

## Constants

### Extension

```csharp
public const string Extension = ".abymesh"
```

The extension an imported model's file has.

### CacheFolder

```csharp
public const string CacheFolder = "cache"
```

The folder beside a project's assets its imports are kept in.
