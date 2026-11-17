# PrefabFolder

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Prefabs read out of the project folder, found by identity first and by path second.

```csharp
public sealed class PrefabFolder : IPrefabSource
```

## Remarks

As every asset reference resolves, so a prefab moved to another folder empties no scene; a reference with neither is a note.

**A model is a prefab too**: the one the editor made of its import, in the cache beside the asset root ([`ModelPrefab`](abyss.core.scenes.modelprefab.md)), found by the model's identity. A model not imported yet has none, and says so.

## Constructors

### PrefabFolder

```csharp
public PrefabFolder(AssetDatabase database, string? cache = null)
```

Reads prefabs from the folder a database describes.

**Parameters**

- `database`: What every file under the asset root is called.
- `cache`: Where the imports of its models are, its whole path; null for the cache folder beside the asset root, [`ModelImporter.CacheFolder`](abyss.core.modelimporter.md#cachefolder).

## Methods

### Open

```csharp
public SceneDocument? Open(AssetGuid id, string? path, out string why)
```

The document a reference names, or `null` with a reason it could not be read.

**Parameters**

- `id`: The prefab's identity, which wins where it is known.
- `path`: Where it was when the reference was written, which is the fallback.
- `why`: Why nothing came back, in words for a note. Empty on success.

**Each file is read once per source**, so twenty instances, and nested prefabs under each, are one read. A source is made per load, so an edited prefab is seen by the next load.
