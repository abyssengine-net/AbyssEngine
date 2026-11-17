# SceneOverride

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

One thing a scene changed, or added, below the root of a prefab instance.

```csharp
public sealed class SceneOverride
```

## Remarks

Without a [`SceneOverride.Parent`](abyss.core.scenes.sceneoverride.md#parent), a change to the entity the prefab has under that [`SceneOverride.Id`](abyss.core.scenes.sceneoverride.md#id); with one, a new entity hung under the entity it names, resolved against the same ids. One naming nothing is a note: the scene opens without it, as a prefab edited elsewhere may lose an entity.

## Properties

### Id

```csharp
public required ulong Id { get; init; }
```

Which entity of the instance this is about ([`SceneEntity.Id`](abyss.core.scenes.sceneentity.md#id)): the prefab's id for a change, one this scene minted for an addition, which a later addition hangs under.

### Parent

```csharp
public ulong? Parent { get; init; }
```

The id of the entity this one hangs from, which makes it an addition; `null` for a change. One naming nothing is a note, and the entity hangs off the instance's root rather than being lost.

### Name

```csharp
public string? Name { get; init; }
```

What to call it, or `null` to leave the prefab's name alone.

### Mesh

```csharp
public string? Mesh { get; init; }
```

The mesh asset's key in this document, or `null` to follow the prefab.

### Material

```csharp
public string? Material { get; init; }
```

The material asset's key in this document, or `null` to follow the prefab.

### Components

```csharp
public List<SceneComponent> Components { get; init; }
```

The fields that differ, merged over the prefab's the way the root's are.

### Prefab

```csharp
public string? Prefab { get; init; }
```

For an addition that is an instance of a prefab, the prefab asset's key in this document; `null` for a change, and for an entity of the scene's own.

Built of its prefab as an instance in the scene is: [`SceneOverride.Name`](abyss.core.scenes.sceneoverride.md#name), [`SceneOverride.Mesh`](abyss.core.scenes.sceneoverride.md#mesh), [`SceneOverride.Material`](abyss.core.scenes.sceneoverride.md#material) and [`SceneOverride.Components`](abyss.core.scenes.sceneoverride.md#components) change its root, [`SceneOverride.Overrides`](abyss.core.scenes.sceneoverride.md#overrides) what is below. The scene's own instance, unpacked, moved and deleted as one. Version 10 and later.

### Overrides

```csharp
public List<SceneOverride> Overrides { get; init; }
```

For an added instance, what this scene changed or added below its root, or empty; see [`SceneEntity.Overrides`](abyss.core.scenes.sceneentity.md#overrides).

### Removed

```csharp
public List<string> Removed { get; init; }
```

For a change, the components the prefab gives the entity that the scene took off, by name, or empty; for an added instance, those of its prefab's root.

Taken off before [`SceneOverride.Components`](abyss.core.scenes.sceneoverride.md#components) is merged, so one taken off and put on again is the scene's own. The mesh and material are taken off as `Mesh3d` and `MeshMaterial3d`. Version 12 and later.
