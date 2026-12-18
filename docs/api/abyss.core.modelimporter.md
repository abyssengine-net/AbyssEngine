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
public static string TextureOf(string artifact, string label)
```

Where an import keeps a texture the model carries: beside it, `<id>.Texture0.ktx2`.

**Parameters**

- `artifact`
- `label`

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

### Import

```csharp
public static ImportedModel Import(string source, ImportSettings settings, string artifact, ClipSettings? clips = null, string? root = null)
```

Imports the meshes of `source` as `settings` say, into `artifact`; and beside it, what the file says of its nodes, materials and textures ([`ModelImporter.DescriptionOf`](abyss.core.modelimporter.md#descriptionof)) and each texture it carries ([`ModelImporter.TextureOf`](abyss.core.modelimporter.md#textureof)).

**Parameters**

- `source`: The model's file - glTF, FBX or OBJ - its whole path.
- `settings`: How it is imported.
- `artifact`: The `.abymesh` file to write, its whole path; written whole, its folder made.
- `clips`: How its clips are imported, beside its meshes as an `.abyanim` file ([`ModelImporter.AnimationOf`](abyss.core.modelimporter.md#animationof)); null for the defaults.
- `root`: The asset root, its whole path: where an image whose roughness or metalness the import packs is found by its name nearest the model when it is neither where the file says nor beside the model, as [`ModelImages`](abyss.core.scenes.modelimages.md) finds one; null to look nowhere else.

**Returns** What it made.

**Exceptions**

- `AbyssException`: The source cannot be read or is not a model, or the artifact cannot be written; the message says which and why.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### ExtractImages

```csharp
public static int ExtractImages(string source, string folder, string? root = null)
```

Writes each image `source` carries inside it into `folder`, as it carries it - a PNG as a PNG, a JPEG as a JPEG, a TGA as the PNG it is read as - named by its texture's label, `Texture0.png`: what Extract Materials writes out beside the material files it makes. Reads the whole file, so any thread but not every frame.

**Parameters**

- `source`: The model's file, its whole path.
- `folder`: Where the images go, its whole path; made if it is not there.
- `root`: The asset root, its whole path, as for [`ModelImporter.Import`](abyss.core.modelimporter.md#import); null to look nowhere else.

**Returns** How many it wrote.

**Exceptions**

- `AbyssException`: The source cannot be read, or an image cannot be written.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### ImportTextures

```csharp
public static (int Made, int Refused) ImportTextures(string source, ImportTarget target, string artifact, string? root = null)
```

Imports each texture the model file `source` carries inside it again, for the GPUs `target` names, beside `artifact` where [`ModelImporter.TextureOf`](abyss.core.modelimporter.md#textureof) puts them: the textures a game built for a phone ships of a model, whose meshes are the same for every GPU and are not made again.

**Parameters**

- `source`: The model file, its whole path.
- `target`: What its textures are imported for.
- `artifact`: Where a mesh of this import would be, its whole path; its textures go beside it.
- `root`: The asset root, its whole path, as for [`ModelImporter.Import`](abyss.core.modelimporter.md#import); null to look nowhere else.

**Returns** How many were imported, and how many could not be.

**Exceptions**

- `AbyssException`: The source cannot be read.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### ClipFileOf

```csharp
public static string ClipFileOf(string artifact, string clip)
```

The clip `clip` of the model imported as `artifact` as the text of a clip file of its own, to save beside the model: each bone's position and scale as curves, its rotation as orientations, each blend shape's weight as a curve, and the clip's events, curves, sync markers, loop and root motion; the keys its neighbors make to within a tenth of a millimeter, or a twentieth of a degree, left out. It plays as the model's clip does, and a model imported again never reaches it.

**Parameters**

- `artifact`
- `clip`

**Exceptions**

- `AbyssException`: The model's clips cannot be read, or it has no clip of that name.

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

Tells `world` of a model's import and of each texture it carries, under the model's path and its label, `models/crate.gltf#Texture0`: what a world draws a model from, since a model is never read from its source.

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
