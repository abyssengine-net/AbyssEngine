# PrefabMaking

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

An entity and everything under it written as a prefab: what dragging one from the hierarchy onto a folder makes.

```csharp
public static class PrefabMaking
```

## Remarks

The top entity goes at the origin, unrotated and unscaled, since an instance is placed wherever the instance is: the prefab says what its entities are and where each is relative to its top, and each instance says where the top is. The entity's own placement is returned, so the instance replacing it can be placed there.

An instance becomes a prefab of what it is now: it is unpacked while read, as Unpack does (each instance inside its prefab stays one, and the scene's overrides are kept), and packed again at once, so the world is unchanged. An instance nested under it stays an instance, a reference in the new prefab as in a scene. An instance of a variant is unpacked through its bases, so the top of the new prefab is not an instance of anything.

Alternatively it becomes a variant of its prefab ([`PrefabMaking.CaptureVariant`](abyss.core.scenes.prefabmaking.md#capturevariant)), written as a scene writes the instance, its top an instance of the prefab with its overrides, so it keeps following the prefab.

## Methods

### Capture

```csharp
public static MadePrefab Capture(World world, ulong root, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

What `root` and everything under it are, as a prefab's file says them, its top at the origin; and where it was.

**Parameters**

- `world`: The world it is in.
- `root`: The entity to make a prefab of.
- `database`: What every file under the asset root is called.
- `prefabs`: Where the prefabs it, or what is under it, is an instance of are read.
- `writing`: How the project writes its scenes, which its prefabs are written as.

**Exceptions**

- `AbyssException`: The entity is not there, or is in no scene.

### CaptureVariant

```csharp
public static MadePrefab CaptureVariant(World world, ulong root, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
```

The instance topped by `root` and everything under it, written as a variant of its prefab: its top an instance of that prefab with the instance's overrides and additions, at the origin; plus where it was.

**Parameters**

- `world`: The world it is in.
- `root`: The instance's top entity.
- `database`: The names of all files under the asset root.
- `prefabs`: Where its prefab, and the prefabs under it, are read from.
- `writing`: How the project writes its scenes, which its prefabs are written as.

**Exceptions**

- `ArgumentException`: `root` is not the top of an instance.
- `AbyssException`: The entity is gone, or in no scene.

Written as a scene writes an instance, against the prefab as built, so the variant holds only the differences and follows the prefab in everything else.

### NewVariant

```csharp
public static SceneDocument NewVariant(AssetGuid basis, string path)
```

A prefab's file, written of nothing but an instance of `basis`: a variant that changes nothing yet, as a new one is.

**Parameters**

- `basis`: The prefab it is a variant of.
- `path`: Where that prefab is, under the asset root.

### BaseOf

```csharp
public static AssetGuid? BaseOf(SceneDocument prefab)
```

The prefab `prefab` is a variant of - what its top entity is an instance of - or null for one that is no variant.

**Parameters**

- `prefab`
