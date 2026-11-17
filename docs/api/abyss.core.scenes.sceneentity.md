# SceneEntity

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

One entity, and everything about it a file can hold.

```csharp
public sealed class SceneEntity
```

## Properties

### Id

```csharp
public ulong? Id { get; init; }
```

What this entity is called inside this document, for something else to refer to.

A number the document owns, minted when the entity is first written and carried back into the world, so a scene instancing this one as a prefab names the same entity after it is edited, reordered or added to. Forty-eight random bits: two documents edited apart do not collide, and every JSON reader, one parsing numbers as doubles too, holds it exactly. `null` for a document from before ids, or one built by hand: such an entity cannot be overridden.

### Name

```csharp
public string? Name { get; init; }
```

What the entity is called, or `null` if nothing named it.

### Parent

```csharp
public int? Parent { get; init; }
```

The index in [`SceneDocument.Entities`](abyss.core.scenes.scenedocument.md#entities) of this one's parent: a position in the file's own array, self-contained as a glTF accessor index is.

### Mesh

```csharp
public string? Mesh { get; init; }
```

The key of the mesh asset this entity is drawn with, if any.

### Material

```csharp
public string? Material { get; init; }
```

The key of the material asset this entity is drawn with, if any.

### Prefab

```csharp
public string? Prefab { get; init; }
```

The key of the prefab this entity is an instance of, or `null` for an ordinary entity.

One entity in the file and a subtree in the world: the prefab is built and this entity put in its root's place, so changing the prefab changes every instance. What it says overrides the root's: its [`SceneEntity.Components`](abyss.core.scenes.sceneentity.md#components) merged field by field, its [`SceneEntity.Name`](abyss.core.scenes.sceneentity.md#name), [`SceneEntity.Mesh`](abyss.core.scenes.sceneentity.md#mesh) and [`SceneEntity.Material`](abyss.core.scenes.sceneentity.md#material) where set. Deeper changes are in [`SceneEntity.Overrides`](abyss.core.scenes.sceneentity.md#overrides), by [`SceneEntity.Id`](abyss.core.scenes.sceneentity.md#id).

### Overrides

```csharp
public List<SceneOverride> Overrides { get; init; }
```

What this scene changed or added below the root of the instance, or empty; dropped where [`SceneEntity.Prefab`](abyss.core.scenes.sceneentity.md#prefab) is not set. See [`SceneOverride`](abyss.core.scenes.sceneoverride.md).

### Components

```csharp
public List<SceneComponent> Components { get; init; }
```

What the entity carries, in name order.

### Removed

```csharp
public List<string> Removed { get; init; }
```

For an instance, the components of its prefab's root it took off, by name, or empty; see [`SceneOverride.Removed`](abyss.core.scenes.sceneoverride.md#removed).
