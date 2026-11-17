# PrefabExpansion

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Replacing every prefab instance in a document with the entities it stands for.

```csharp
public static class PrefabExpansion
```

## Remarks

Document to document: nothing here touches a world. Nesting is the same call one level down, since a prefab is a scene; what is guarded against is a prefab holding itself, directly or round a ring, and a chain past [`PrefabExpansion.MaximumDepth`](abyss.core.scenes.prefabexpansion.md#maximumdepth).

## Methods

### Expand

```csharp
public static SceneExpansion Expand(SceneDocument document, IPrefabSource prefabs)
```

Expands every instance in a document, recursively.

**Parameters**

- `document`: The scene to expand.
- `prefabs`: Where the documents instances refer to come from.

**Returns** The flattened scene, which of its entities are instance roots, and any notes.

### HasInstances

```csharp
public static bool HasInstances(SceneDocument document)
```

Whether a document refers to any prefab at all.

**Parameters**

- `document`: The scene to look at.

## Constants

### MaximumDepth

```csharp
public const int MaximumDepth = 16
```

How deep instances may nest before it is treated as a mistake: not the ring guard, which the stack of what is being expanded is, but one against an absurd chain; a real one is two or three deep.

### MeshName

```csharp
public const string MeshName = "Mesh3d"
```

What a file says it took off, when the mesh is: the component a mesh is drawn by; see [`SceneOverride.Removed`](abyss.core.scenes.sceneoverride.md#removed).

### MaterialName

```csharp
public const string MaterialName = "MeshMaterial3d"
```

What a file says it took off, when the material is: what the name of the component a material is drawn by starts with.
