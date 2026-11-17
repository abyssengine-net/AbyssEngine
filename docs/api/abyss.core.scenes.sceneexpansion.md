# SceneExpansion

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

What an expansion produced: a document with no instances left in it.

```csharp
public record SceneExpansion
```

## Constructors

### SceneExpansion

```csharp
public SceneExpansion(SceneDocument Document, IReadOnlyDictionary<int, AssetGuid> Instances, IReadOnlyList<string> Notes, IReadOnlyDictionary<int, AssetGuid> Supplied, IReadOnlyDictionary<int, AssetGuid> Templates)
```

What an expansion produced: a document with no instances left in it.

**Parameters**

- `Document`: The same scene with every instance replaced by the entities it stands for.
- `Instances`: Which entities of `Document` are an instance's root, and of what: the load marks each with a [`PrefabInstance`](abyss.core.scenes.prefabinstance.md), so a capture writes a reference back instead of a subtree.
- `Notes`: What could not be expanded, in words.
- `Supplied`: Which entities a prefab supplied inside an instance, and which prefab's file holds each: the load marks each with a [`PrefabPart`](abyss.core.scenes.prefabpart.md), which tells an editor what it may move.
- `Templates`: Which entities are the top of a UI document's instance a prefab's own file placed, not among `Instances`, and of which: the load marks each with a [`UiTemplate`](abyss.core.scenes.uitemplate.md).

## Properties

### Document

```csharp
public SceneDocument Document { get; init; }
```

The same scene with every instance replaced by the entities it stands for.

### Instances

```csharp
public IReadOnlyDictionary<int, AssetGuid> Instances { get; init; }
```

Which entities of `Document` are an instance's root, and of what: the load marks each with a [`PrefabInstance`](abyss.core.scenes.prefabinstance.md), so a capture writes a reference back instead of a subtree.

### Notes

```csharp
public IReadOnlyList<string> Notes { get; init; }
```

What could not be expanded, in words.

### Supplied

```csharp
public IReadOnlyDictionary<int, AssetGuid> Supplied { get; init; }
```

Which entities a prefab supplied inside an instance, and which prefab's file holds each: the load marks each with a [`PrefabPart`](abyss.core.scenes.prefabpart.md), which tells an editor what it may move.

### Templates

```csharp
public IReadOnlyDictionary<int, AssetGuid> Templates { get; init; }
```

Which entities are the top of a UI document's instance a prefab's own file placed, not among `Instances`, and of which: the load marks each with a [`UiTemplate`](abyss.core.scenes.uitemplate.md).
