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

Whether this build reads a file written at `version`: the current one alone.

**Parameters**

- `version`: The version the file says it was written at.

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
public const int CurrentVersion = 14
```

The format version this build writes and reads; a file of any other is refused, not half read.
