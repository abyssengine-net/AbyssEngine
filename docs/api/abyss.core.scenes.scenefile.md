# SceneFile

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Turns a world into a [`SceneDocument`](abyss.core.scenes.scenedocument.md) and a document back into a world.

```csharp
public static class SceneFile
```

## Remarks

A file holds no number that only means something in the process that wrote it (an entity, component or asset id), only names, paths and the document's own keys. Which entities belong to a scene is a mark a load puts on each ([`SceneId`](abyss.core.sceneid.md)), so [`SceneFile.Capture`](abyss.core.scenes.scenefile.md#capture) asks the world: an entity a system spawned into the scene is saved, one that died is not.

## Methods

### Differences

```csharp
public static PrefabDifferences? Differences(World world, ulong entity, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

How `entity`, the top of an instance or a part a prefab supplied inside one, differs from its prefab: the fields a scene writes as the instance's overrides, compared with the prefab as built, and the components it has that the prefab does not give. Null for an entity no prefab supplied (one of the scene's own, or one added inside an instance).

**Parameters**

- `world`: The world it is in.
- `entity`: The entity.
- `database`: The names of all files under the asset root.
- `prefabs`: Where its prefab is read from.
- `writing`: How the project writes its scenes, which the overrides are written as.

The instance top's position is not a difference, since it is where the instance was placed, so its Transform's translation, rotation and scale are left out, as a prefab's top has none. A component the prefab lacks is the instance's own, every field of it, and is listed in [`PrefabDifferences.Added`](abyss.core.scenes.prefabdifferences.md#added) rather than as a change of the prefab's.

### OverridesOf

```csharp
public static IReadOnlyList<PrefabOverride>? OverridesOf(World world, ulong root, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

Everything the instance whose top is `root` did of its prefab, in the order its entities are listed: each component it changed and each it added, entity by entity, and each entity the scene put inside it, which is one line with all that is under it. Null for an entity that is the top of no instance.

**Parameters**

- `world`: The world it is in.
- `root`: The instance's top entity.
- `database`: What every file under the asset root is called.
- `prefabs`: Where its prefab is read.
- `writing`: How the project writes its scenes.

### Revert

```csharp
public static PrefabReverted? Revert(World world, ulong entity, string component, string field, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

Takes back what the instance `entity` is the top of, or is a part of, changed of its prefab in `component`'s `field`; see [`SceneFile.Revert`](abyss.core.scenes.scenefile.md#revert-1). Null where it changed nothing there, or is in no instance.

**Parameters**

- `world`: The world it is in.
- `entity`: The entity whose field it is.
- `component`: The component's name.
- `field`: The field's name, or what the names of several begin with before a dot.
- `database`: What every file under the asset root is called.
- `prefabs`: Where its prefab, and what it holds, are read.
- `writing`: How the project writes its scenes.

### Revert

```csharp
public static PrefabReverted? Revert(World world, ulong root, PrefabOverride? item, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

Takes back `item` of what the instance whose top is `root` did of its prefab - a change, a component added, which goes, or an entity added, which goes with all under it - or, for null, everything it did but where it was put: the instance written as a scene writes it, that left out, and built again of that in its place. Null where there was nothing to take back, or `root` is the top of no instance.

**Parameters**

- `world`: The world it is in.
- `root`: The instance's top entity.
- `item`: What to take back, or null for everything.
- `database`: What every file under the asset root is called.
- `prefabs`: Where its prefab, and what it holds, are read.
- `writing`: How the project writes its scenes.

### ApplicableTo

```csharp
public static IReadOnlyList<AssetGuid> ApplicableTo(World world, ulong root, AssetDatabase database, IPrefabSource prefabs)
```

The prefabs what the instance whose top is `root` did can be applied to: its own first, then the one that is a variant of, and so on down to one that is no variant. None for a model's instance, whose prefab its import makes, nor beyond a prefab that cannot be read.

**Parameters**

- `world`
- `root`
- `database`
- `prefabs`

### ApplyTo

```csharp
public static PrefabApplied? ApplyTo(World world, ulong root, PrefabOverride? item, AssetGuid into, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

Applies `item` of the overrides of the instance whose top is `root` (null for all of them except its placement) to `into`, its prefab or one it is a variant of: the prefab's file as it would be written had the change been made with the prefab open. Nothing is written; the file's before and after are returned, with the instance unchanged. Null when `into` is not in [`SceneFile.ApplicableTo`](abyss.core.scenes.scenefile.md#applicableto), lacks what the item refers to (an entity a variant added, applied to its base), or there is nothing to apply.

**Parameters**

- `world`: The world it is in.
- `root`: The instance's top entity.
- `item`: What to apply, or null for everything.
- `into`: The prefab to apply it to.
- `database`: The names of all files under the asset root.
- `prefabs`: Where its prefabs are read from.
- `writing`: How the project writes its scenes, which its prefabs are written as.

It builds an instance of the prefab with only that change in a scene of its own, unpacks it once (so a variant's top becomes an instance of its base), restores the prefab's names for its entities, and writes it as a scene, so a change inside a nested instance or a variant's base lands where saving the prefab would put it. The scene is removed afterward.

### Capture

```csharp
public static SceneCapture Capture(World world, SceneId scene)
```

Writes everything in a scene into a document, as the engine says the scene holds, in a stable order: two captures of an unchanged scene agree. [`Capture`](abyss.core.scenes.scenefile.md#capture-2) keeps the caller's order.

**Parameters**

- `world`: The world to read.
- `scene`: Which scene to save.

### Capture

```csharp
public static SceneCapture Capture(World world, SceneId scene, AssetDatabase database)
```

Writes a scene into a document, naming its files by identity as well as by path.

**Parameters**

- `world`: The world to read.
- `scene`: Which scene.
- `database`: What every file under the asset root is called.

### Capture

```csharp
public static SceneCapture Capture(World world, ReadOnlySpan<ulong> entities)
```

Writes what the named entities hold into a document.

**Parameters**

- `world`: The world to read.
- `entities`: The entities that belong to this scene, in the order they are written. What they refer to outside the list, a parent say, is dropped with a note.

### Capture

```csharp
public static SceneCapture Capture(World world, ReadOnlySpan<ulong> entities, AssetDatabase database)
```

Writes what the named entities hold into a document.

**Parameters**

- `world`: The world to read.
- `entities`: The entities that belong to this scene, in order.
- `database`: What every file under the asset root is called, so an asset from a file is written with its identity as well as its path; [`AssetDatabase.Empty`](abyss.core.assetdatabase.md#empty) writes paths alone.

### Capture

```csharp
public static SceneCapture Capture(World world, ReadOnlySpan<ulong> entities, AssetDatabase database, IPrefabSource prefabs)
```

Writes what the named entities hold, folding instances back into references.

**Parameters**

- `world`: The world to read.
- `entities`: The entities that belong to this scene, in order.
- `database`: What every file under the asset root is called.
- `prefabs`: Where the prefabs this scene instances come from, so an instance is written as a reference and what differs from it. Without one, every value of an instance is written as an override: it opens the same, but stops following the prefab.

### Capture

```csharp
public static SceneCapture Capture(World world, ReadOnlySpan<ulong> entities, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

Writes what the named entities hold, as a project says scenes are written.

**Parameters**

- `world`: The world to read.
- `entities`: The entities that belong to this scene, in order.
- `database`: What every file under the asset root is called.
- `prefabs`: Where the prefabs this scene instances come from.
- `writing`: Whether every field is written, or only what a load would not give back ([`Given`](abyss.core.world.md#given)); a component marked [`SerializeAllFieldsAttribute`](abyss.core.serializeallfieldsattribute.md) is written whole either way. See [`SceneWriting`](abyss.core.scenes.scenewriting.md).

### Copied

```csharp
public static void Copied(World world, IReadOnlyList<ulong> copies)
```

Takes off copies of a scene's entities the name a file knows each original by, which the next save gives each afresh, as two entities under one name are one to whatever names it.

**Parameters**

- `world`: The world the copies are in.
- `copies`: The copies, each after the one it is under; see [`World.PutBackEntities`](abyss.core.world.md#putbackentities).

Below a copied instance's root a part keeps the prefab's name, which is how a save tells the prefab's parts from what the scene added; what the scene added inside it is named afresh. A prefab's part copied on its own loses the part's mark as well ([`PrefabPart`](abyss.core.scenes.prefabpart.md)).

### PrefabOf

```csharp
public static AssetGuid? PrefabOf(World world, ulong entity)
```

The prefab an entity is the top of an instance of, or null for one that is none: what the editor's Open Prefab opens. See [`PrefabInstance`](abyss.core.scenes.prefabinstance.md).

**Parameters**

- `world`
- `entity`

### EntitiesIn

```csharp
public static ulong[] EntitiesIn(World world, SceneId scene)
```

Every entity in a scene, by entity id, in the order the hierarchy lists them.

**Parameters**

- `world`: The world to ask.
- `scene`: The scene to look for.

**Exceptions**

- `AbyssException`: The scene is not one, or has been unloaded.

### NameOf

```csharp
public static string NameOf(string path)
```

What a scene read from `path` is called: the file's name, its extension off.

**Parameters**

- `path`

`scenes/orbit.scene` is called `orbit`.

### Apply

```csharp
public static SceneLoad Apply(World world, SceneDocument document)
```

Builds the document's entities in a world, and returns what became of them. Nothing existing is removed: a camera, a light or another scene is not the file's business.

**Parameters**

- `world`: The world to build in.
- `document`: What to build.

### Apply

```csharp
public static SceneLoad Apply(World world, SceneDocument document, AssetDatabase database)
```

Builds the document's entities, finding its files by identity where it can.

**Parameters**

- `world`: The world to build in.
- `document`: What to build.
- `database`: What every file under the asset root is called.

### Apply

```csharp
public static SceneLoad Apply(World world, SceneDocument document, SceneId scene)
```

Builds the document's entities as part of a scene that already exists, which the file cannot say, a [`SceneId`](abyss.core.sceneid.md) being an entity of one run; it is how the scene is found and unloaded later.

**Parameters**

- `world`: The world to build in.
- `document`: What to build.
- `scene`: The scene every entity is put in.

### Apply

```csharp
public static SceneLoad Apply(World world, SceneDocument document, SceneId scene, AssetDatabase database)
```

Builds the document's entities as part of a scene that already exists.

**Parameters**

- `world`: The world to build in.
- `document`: What to build.
- `scene`: The scene every entity is put in.
- `database`: What every file under the asset root is called, so a reference whose file moved still finds it; [`AssetDatabase.Empty`](abyss.core.assetdatabase.md#empty) follows the paths alone.

### Apply

```csharp
public static SceneLoad Apply(World world, SceneDocument document, SceneId scene, AssetDatabase database, IPrefabSource prefabs)
```

Builds the document's entities, building any prefabs it instances too: instances are expanded into a document with none before anything is spawned ([`PrefabExpansion`](abyss.core.scenes.prefabexpansion.md)).

**Parameters**

- `world`: The world to build in.
- `document`: What to build.
- `scene`: The scene every entity is put in.
- `database`: What every file under the asset root is called.
- `prefabs`: Where the prefabs this scene instances come from.

### Save

```csharp
public static SceneCapture Save(World world, SceneId scene, string path)
```

Captures a scene and writes it to a file.

**Parameters**

- `world`: The world to read.
- `scene`: Which scene to save.
- `path`: Where to write, on the ordinary filesystem.

### Save

```csharp
public static SceneCapture Save(World world, SceneId scene, string path, AssetDatabase database)
```

Captures a scene and writes it to a file, naming its assets by identity too.

**Parameters**

- `world`: The world to read.
- `scene`: Which scene.
- `path`: Where to write, on the ordinary filesystem.
- `database`: What every file under the asset root is called.

### Save

```csharp
public static SceneCapture Save(World world, ReadOnlySpan<ulong> entities, string path)
```

Captures the entities and writes them to a file. The path is not held to the asset root, which guards a running game from a path a player typed, not a tool from where somebody chose to save.

**Parameters**

- `world`: The world to read.
- `entities`: The entities that belong to this scene.
- `path`: Where to write, on the ordinary filesystem.

### Save

```csharp
public static SceneCapture Save(World world, ReadOnlySpan<ulong> entities, string path, AssetDatabase database)
```

Captures the entities and writes them to a file.

**Parameters**

- `world`: The world to read.
- `entities`: The entities that belong to this scene.
- `path`: Where to write, on the ordinary filesystem.
- `database`: What every file under the asset root is called.

### Save

```csharp
public static SceneCapture Save(World world, ReadOnlySpan<ulong> entities, string path, AssetDatabase database, IPrefabSource prefabs)
```

Captures the entities and writes them to a file, instances included.

**Parameters**

- `world`: The world to read.
- `entities`: The entities that belong to this scene.
- `path`: Where to write, on the ordinary filesystem.
- `database`: What every file under the asset root is called.
- `prefabs`: Where the prefabs this scene instances come from.

### Save

```csharp
public static SceneCapture Save(World world, ReadOnlySpan<ulong> entities, string path, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

Captures the entities and writes them to a file, as a project says scenes are written.

**Parameters**

- `world`: The world to read.
- `entities`: The entities that belong to this scene.
- `path`: Where to write, on the ordinary filesystem.
- `database`: What every file under the asset root is called.
- `prefabs`: Where the prefabs this scene instances come from.
- `writing`: Whether every field is written; see [`SceneWriting`](abyss.core.scenes.scenewriting.md).

### Open

```csharp
public static SceneLoad Open(World world, string path)
```

Reads a scene from a file and applies it to the world.

**Parameters**

- `world`: The world to build in.
- `path`: Where to read from.

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The file is not a scene this build reads.

### Open

```csharp
public static SceneLoad Open(World world, string path, AssetDatabase database)
```

Reads a scene from a file and applies it, finding its files by identity.

**Parameters**

- `world`: The world to build in.
- `path`: Where to read from.
- `database`: What every file under the asset root is called.

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The file is not a scene this build reads.

### Open

```csharp
public static SceneLoad Open(World world, string path, AssetDatabase database, IPrefabSource prefabs)
```

Reads a scene from a file and applies it, building the prefabs it instances.

**Parameters**

- `world`: The world to build in.
- `path`: Where to read from.
- `database`: What every file under the asset root is called.
- `prefabs`: Where the prefabs this scene instances come from.

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The file is not a scene this build reads.

### Read

```csharp
public static SceneDocument Read(string path)
```

Reads the scene a file holds without building any of it, so that a caller replacing what it has open can find the file refused while what it has open is still there.

**Parameters**

- `path`: Where to read from.

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The file is not a scene this build reads: not one at all, or of a version it does not.

### Open

```csharp
public static SceneLoad Open(World world, SceneDocument document, string path, AssetDatabase database, IPrefabSource prefabs)
```

Builds a scene [`SceneFile.Read`](abyss.core.scenes.scenefile.md#read) read from `path`, in a scene of the world's named after the file, building the prefabs it instances.

**Parameters**

- `world`: The world to build in.
- `document`: What was read.
- `path`: Where it was read from.
- `database`: What every file under the asset root is called.
- `prefabs`: Where the prefabs this scene instances come from.

**Exceptions**

- [`SceneFormatException`](abyss.core.scenes.sceneformatexception.md): The document is not a version this build applies.

### Apply

```csharp
public static SceneLoad Apply(World world, SceneImage image, SceneId scene, AssetDatabase database)
```

Builds an image's entities as part of a scene that already exists, all at once.

**Parameters**

- `world`: The world to build in.
- `image`: What to build.
- `scene`: The scene every entity is put in.
- `database`: What every file under the asset root is called, so a file that moved is found.

### ListItemField

```csharp
public static string ListItemField(int index, string field)
```

The name a list's item's field has in a scene: `[2].Wait` for the third's `Wait`.

**Parameters**

- `index`
- `field`

### TryListItemField

```csharp
public static bool TryListItemField(string name, out int index, out string field)
```

The item and the field of the item a list's field in a scene names - 2 and `Wait` for `[2].Wait` - or false for a name that is no item's.

**Parameters**

- `name`
- `index`
- `field`

## Constants

### SceneExtension

```csharp
public const string SceneExtension = ".scene"
```

What a scene file's name ends with: one that opens in place of the scene that is open.

### PrefabExtension

```csharp
public const string PrefabExtension = ".prefab"
```

What a prefab file's name ends with; inside it is the same document a scene is.

### ListCount

```csharp
public const string ListCount = "Count"
```

The field a list's scene holds how many items it has in.

### MaximumListItems

```csharp
public const long MaximumListItems = 1048576
```

The most items a scene gives a list: more is a file written wrong, not a list.
