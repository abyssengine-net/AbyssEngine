# ModelPrefab

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

A model's prefab: what an import says of its nodes, materials and textures, made into a prefab document that the editor keeps beside the import ([`ModelImporter.PrefabOf`](abyss.core.modelimporter.md#prefabof)) and [`PrefabFolder`](abyss.core.scenes.prefabfolder.md) reads when a scene instances the model.

```csharp
public static class ModelPrefab
```

## Remarks

Each node is an entity with the node's transform. A mesh of one primitive is drawn by its node; one of several gets a child per primitive, named as Bevy's loader names them, since an entity draws one mesh with one material. The root is named after the file: a file's single top node is the root, with its transform, and a file with several, or set to Preserve Hierarchy, gets its own root above them.

An entity's id is the model's identity plus the path of node names to it, a second sibling with the same name told apart by being second. So a reimport (another Scale Factor, a moved node) keeps each node's id and the scene's changes to an instance; the Preserve Hierarchy root is not in the path, so toggling it keeps them too. A node renamed in the file counts as removed.

Its materials are written in as the values Bevy's loader makes of the file's, their textures naming the images the import made (the model's identity and `#Textures/Bark`) or the project file beside the model.

## Methods

### Build

```csharp
public static SceneDocument Build(ModelDescription model, string path, AssetGuid id, bool keepHierarchy, Func<string, AssetGuid> identify, List<string> notes)
```

Makes a model's prefab.

**Parameters**

- `model`: What its import says of it.
- `path`: The model, by its path under the asset root.
- `id`: The model's identity, which its meshes and the images it carries are named by.
- `keepHierarchy`: Whether the prefab keeps a root of its own above a file's one node at the top.
- `identify`: The identity of a file under the asset root, by its path there; for an image beside the model.
- `notes`: What could not be made, in words.

### Build

```csharp
public static SceneDocument Build(ModelDescription model, string path, AssetGuid id, bool keepHierarchy, Func<string, AssetGuid> identify, List<string> notes, Func<string, RemappedMaterial?>? remapped, bool castShadows = true, bool receiveShadows = true)
```

Makes a model's prefab, each of its materials given a file drawn as that file.

**Parameters**

- `model`: What its import says of it.
- `path`: The model, by its path under the asset root.
- `id`: The model's identity, which its meshes and the images it carries are named by.
- `keepHierarchy`: Whether the prefab keeps a root of its own above a file's one node at the top.
- `identify`: The identity of a file under the asset root, by its path there; for an image beside the model.
- `notes`: What could not be made, in words.
- `remapped`: The material file a material is drawn as, by its name ([`ModelPrefab.NameOf`](abyss.core.scenes.modelprefab.md#nameof)), with where it is now; null for the model's own. See [`MaterialRemap`](abyss.core.materialremap.md).
- `castShadows`: Whether its meshes cast shadows: Cast Shadows. Off, each carries [`ModelPrefab.NoShadowCast`](abyss.core.scenes.modelprefab.md#noshadowcast).
- `receiveShadows`: Whether shadows fall on its meshes: Receive Shadows. Off, each carries [`ModelPrefab.NoShadowReceived`](abyss.core.scenes.modelprefab.md#noshadowreceived).

### Surface

```csharp
public static SceneMaterial? Surface(ModelDescription model, string path, AssetGuid id, string label, Func<string, AssetGuid> identify, SceneDocument document, List<string> notes)
```

One of a model's materials as a material of `document`'s own: its surface, and each image it draws with (one the model carries, `models/x.gltf#Textures/Bark`, or the file beside it) added to the document's assets. Null for a label the model has no material by.

**Parameters**

- `model`: What its import says of it.
- `path`: The model, by its path under the asset root.
- `id`: The model's identity, which the images it carries are named by.
- `label`: The material, as a path names it: `Materials/Stone`.
- `identify`: The identity of a file under the asset root, by its path there.
- `document`: The document the images go into.
- `notes`: What could not be made, in words.

What a scene naming `models/x.gltf#Materials/Stone` is packed with, as a built game has no glTF to read it from; the same material the model's prefab draws with.

### NameOf

```csharp
public static string NameOf(ModelMaterial material)
```

What a model's material is known by to what is given in its place ([`MaterialRemap`](abyss.core.materialremap.md)): its name in the file, or its label's, `Material0` of `Materials/Material0`, for one the file names nothing.

**Parameters**

- `material`

### BesideOf

```csharp
public static string? BesideOf(string model, string file)
```

A file a model names relative to itself - a texture's image in a file of its own - by its path under the asset root, or null for one outside it.

**Parameters**

- `model`: The model, by its path under the asset root.
- `file`: The file, as the model's import names it, relative to the model.

## Constants

### Version

```csharp
public const uint Version = 1
```

What [`Build`](abyss.core.scenes.modelprefab.md#build-1) is: a prefab made by any other is made again.

Raised whenever what it makes of the same description changes.

### NoShadowCast

```csharp
public const string NoShadowCast = "NotShadowCaster"
```

Bevy's marker of a mesh that casts no shadow, which Cast Shadows off puts on each of a model's meshes.

### NoShadowReceived

```csharp
public const string NoShadowReceived = "NotShadowReceiver"
```

Bevy's marker of a mesh no shadow falls on, which Receive Shadows off puts on each of a model's meshes.

### Animator

```csharp
public const string Animator = "Animator"
```

What plays a model's clips: the engine's component, on the prefab's root.
