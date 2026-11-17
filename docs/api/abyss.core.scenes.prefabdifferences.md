# PrefabDifferences

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

What of an entity a prefab supplied differs from what the prefab says; see [`SceneFile.Differences`](abyss.core.scenes.scenefile.md#differences).

```csharp
public record PrefabDifferences
```

## Constructors

### PrefabDifferences

```csharp
public PrefabDifferences(AssetGuid Prefab, IReadOnlyList<SceneComponent> Changed, IReadOnlyList<string> Added, IReadOnlyList<string> Removed)
```

What of an entity a prefab supplied differs from what the prefab says; see [`SceneFile.Differences`](abyss.core.scenes.scenefile.md#differences).

**Parameters**

- `Prefab`: The prefab of the instance it is the top of, or is in.
- `Changed`: Each of the prefab's components it holds otherwise, with the fields that differ, at its own values.
- `Added`: Each component it carries that the prefab does not give it, by name: the instance's own.
- `Removed`: Each component the prefab gives it that it no longer carries, by name, as a scene says it took it off; see [`SceneOverride.Removed`](abyss.core.scenes.sceneoverride.md#removed).

## Properties

### Prefab

```csharp
public AssetGuid Prefab { get; init; }
```

The prefab of the instance it is the top of, or is in.

### Changed

```csharp
public IReadOnlyList<SceneComponent> Changed { get; init; }
```

Each of the prefab's components it holds otherwise, with the fields that differ, at its own values.

### Added

```csharp
public IReadOnlyList<string> Added { get; init; }
```

Each component it carries that the prefab does not give it, by name: the instance's own.

### Removed

```csharp
public IReadOnlyList<string> Removed { get; init; }
```

Each component the prefab gives it that it no longer carries, by name, as a scene says it took it off; see [`SceneOverride.Removed`](abyss.core.scenes.sceneoverride.md#removed).
