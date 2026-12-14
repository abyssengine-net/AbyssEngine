# SceneImage

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

A scene as a built game reads it: the components of each group of entities a column at a time, in the engine's own bytes, with what cannot be bytes alongside.

```csharp
public sealed class SceneImage
```

## Remarks

Entities with the same components form a group, and each byte-based component ([`ComponentTraits.PlainData`](abyss.core.componenttraits.md)) is one column of the group: every entity's value in a row, laid out as a spawn lays it out. A load spawns a group a few entities at a time and copies each column into the spawn as one block, where a scene file is written field by field. What is not bytes sits beside the columns: each entity's name, parent and what it draws, the values of components Bevy or a plugin creates, which are added with defaults and overwritten, and the enums a file sets in a byte-based component, which its layout does not describe, set once its column has spawned it.

Each component's layout (size, and its fields' names, kinds, offsets and counts) is stored with a hash. A component with the same layout as when the image was written is copied whole; one that changed since, as a game's components change between a build and a patch, is copied field by field by name, with a renamed field found by its former name, an added field starting as a new one does, and a removed one reported in a note.

It is written from the scene's file, with prefab instances built in and every mark a load adds (an entity's name in its file, its prefab), so loading the image gives the same scene as loading the file. See [`Write`](abyss.core.scenes.sceneimage.md#write) and [`SceneFile.Apply`](abyss.core.scenes.scenefile.md#apply-5); [`SceneLoader`](abyss.core.scenes.sceneloader.md) reads either.

The file is little-endian: a 64-byte header (`ABYSCENE`, the version, the counts of entities, components, assets, groups, value records and strings, each section's offset, and the file length); then the components, each with its name, whether it is plain data, its size, field count and layout hash, then its fields; the assets, each with its kind, name, path, identity and, for a material, its description; the entities, sixteen bytes each (name, parent, mesh, material); the groups, each with its components, its members and a column per plain-data component, aligned to eight bytes; the value records, each an entity, a component, its field values and its enums; and the strings, each zero-terminated.

## Properties

### EntityCount

```csharp
public int EntityCount { get; }
```

How many entities it builds.

## Methods

### Is

```csharp
public static bool Is(ReadOnlySpan<byte> start)
```

Whether these bytes start as an image does: what tells one from a scene's text.

**Parameters**

- `start`

### Write

```csharp
public static SceneImageWritten Write(World world, SceneDocument document, IPrefabSource prefabs, Stream output, Action<SceneDocument>? packing = null)
```

Writes a scene's image: its prefab instances built, each entity planned as a load in `world` would plan it, and its components laid out as that world lays them out.

**Parameters**

- `world`: The world whose components the image lays out.
- `document`: The scene, as its file holds it.
- `prefabs`: Where the prefabs it instances are read from.
- `output`: Where the image goes.
- `packing`: What a pack does to the scene after its prefab instances are built in and before layout: renaming its assets as the pack names them, making a model's material the scene's own. The document passed is the scene's and its instances', and the caller may change it.

**Returns** How many entities it holds, and what could not be written exactly.

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The document is not a version this build applies.

The world is the one whose components the image will hold: a game's, with its components registered, as the editor's is. Nothing is spawned in it; components a scene names that nothing declares are kept there, as a load keeps them.

### Read

```csharp
public static SceneImage Read(Stream stream)
```

Reads an image from a stream, all of it.

**Parameters**

- `stream`

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The bytes are not an image this build reads.

### Read

```csharp
public static SceneImage Read(byte[] bytes)
```

Reads an image from its bytes, which it keeps.

**Parameters**

- `bytes`

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The bytes are not an image this build reads.

## Constants

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The image version this build writes and reads; an image of any other is refused.
