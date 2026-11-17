# SceneDocument

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

A scene as it exists in a file: entities, what each one carries, and what they are drawn with.

```csharp
public sealed class SceneDocument
```

## Remarks

A document, not a world: it holds no entity, component or asset id, each meaningful only in the process that made it, only names, paths and keys of its own. [`SceneFile`](abyss.core.scenes.scenefile.md) translates both ways, so a document can be built and compared in a test with no world.

## Properties

### Derived

```csharp
public static IReadOnlySet<string> Derived { get; }
```

The components a scene leaves for the engine to recompute: `GlobalTransform`, derived every frame from the transforms. A load brings it back with the transform, which requires it (bevy\_transform 0.19.1, `src/components/transform.rs:75`).

### Assigned

```csharp
public static IReadOnlySet<string> Assigned { get; }
```

The components a load supplies itself, and a capture therefore leaves out.

`InScene`, a scene entity meaningless outside its run, which the load gives every entity it builds; `PrefabInstance`, `SceneEntityId` and `UiTemplate`, which the file already says as [`SceneEntity.Prefab`](abyss.core.scenes.sceneentity.md#prefab) and [`SceneEntity.Id`](abyss.core.scenes.sceneentity.md#id).

### Version

```csharp
public int Version { get; init; }
```

The format version this document was written at.

### NamesThrough

```csharp
public bool NamesThrough { get; set; }
```

Whether an instance's overrides in it name a part through an instance that holds it, which a build before version 11 would find nothing of: set by a capture that names one so, and by reading a file of version 11; see [`SceneDocument.WrittenAt`](abyss.core.scenes.scenedocument.md#writtenat).

### UiClass

```csharp
public string? UiClass { get; set; }
```

For a UI document, the name of the class the build makes of it — `MainMenu` — kept in the file so the class keeps its name as the file is renamed; null for a scene or a prefab.

### Assets

```csharp
public List<SceneAsset> Assets { get; }
```

Everything the entities refer to, by the keys they refer to it with.

### Entities

```csharp
public List<SceneEntity> Entities { get; }
```

The entities, in the order they were captured.

## Methods

### Reads

```csharp
public static bool Reads(int version)
```

Whether this build reads a file written at `version`.

**Parameters**

- `version`: The version the file says it was written at.

### WrittenAt

```csharp
public static int WrittenAt(SceneDocument document)
```

The version `document` is written at: the oldest that holds all it says, 9 at least, so a file opens in an older build where it can and a project's files are not rewritten for a change none of them uses. See [`SceneDocument.CurrentVersion`](abyss.core.scenes.scenedocument.md#currentversion).

**Parameters**

- `document`: The document about to be written.

### ResolveReferences

```csharp
public void ResolveReferences(AssetDatabase database)
```

Gives every field that names a file ([`SceneField.Reference`](abyss.core.scenes.scenefield.md#reference)) the identity the file has now: its own where `database` knows it, otherwise that of the file at the path written beside it, so a file given a new identity is still found. What neither finds keeps its identity.

**Parameters**

- `database`

## Constants

### CurrentVersion

```csharp
public const int CurrentVersion = 13
```

The newest format version this build writes, and reads; a later file is refused, not half read.

7: an entity's transform and visibility as fields of its own, no `GlobalTransform`, and no component another brings back as it is. 8: no field holding what a load starts it as. 9: an enum written as what differs of it. 10: an instance added inside another ([`SceneOverride.Prefab`](abyss.core.scenes.sceneoverride.md#prefab)). 11: a part named through the instance holding it ([`SceneDocument.NamesThrough`](abyss.core.scenes.scenedocument.md#namesthrough)). 12: components an instance took off ([`SceneEntity.Removed`](abyss.core.scenes.sceneentity.md#removed)). 13: a UI corner's two radii and a generic font family as Bevy 0.20 holds them ([`SceneJson`](abyss.core.scenes.scenejson.md)). A file is written at the oldest that holds it ([`SceneDocument.WrittenAt`](abyss.core.scenes.scenedocument.md#writtenat)).

### OldestReadable

```csharp
public const int OldestReadable = 6
```

The oldest format version this build still reads: 6 and 7 hold nothing 8 cannot, and 8's enums, written whole, read as 9's naming all of their variant's fields.
