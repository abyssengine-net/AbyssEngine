# PrefabRefresh

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Updates a scene's instances to prefabs that changed since they were built, keeping the scene's overrides in each.

```csharp
public static class PrefabRefresh
```

## Remarks

Each instance is captured and rebuilt. Its overrides are read against the prefab version it was built from, the only way to tell the scene's changes from the prefab's, and it is rebuilt from the current prefab with those overrides, at its old place among its siblings and under its old id. Its parts keep their ids too, since they are the prefab's, so each surviving entity is reported as both its old and new entity, which an editor's undo and selection follow.

An instance of a prefab that contains the changed one is rebuilt too, since what it contains is part of it, and an instance inside a rebuilt instance is rebuilt with it. Entities are identified by their names from the instance's root down, not by their own names alone, since a prefab placed inside an instance of itself names its parts as the outer instance names its own.

## Methods

### Refresh

```csharp
public static PrefabRefreshed Refresh(World world, SceneId scene, IReadOnlyCollection<AssetGuid> changed, IPrefabSource before, IPrefabSource now, AssetDatabase database)
```

Builds again every instance in a scene of a prefab that changed, or of one holding one.

**Parameters**

- `world`: The world the scene is in.
- `scene`: The scene.
- `changed`: The prefabs that changed.
- `before`: The prefabs as the instances were built of them; see [`BuiltPrefabs.Before`](abyss.core.scenes.builtprefabs.md#before).
- `now`: The prefabs as they are now.
- `database`: What every file under the asset root is called.

### Rebuild

```csharp
public static PrefabRefreshed Rebuild(World world, ulong root, SceneDocument instance, AssetDatabase database, IPrefabSource prefabs)
```

Builds the instance whose top is `root` again, as `instance` says it - a scene's file of it alone, its top first - in its place among its siblings, each of its entities still there told as the entity it was and the one it is now: what taking back one change of an instance does, and putting it back.

**Parameters**

- `world`: The world it is in.
- `root`: The instance's top entity.
- `instance`: What it is built again as.
- `database`: What every file under the asset root is called.
- `prefabs`: Where its prefab, and what it holds, are read.
