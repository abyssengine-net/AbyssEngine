# IPrefabSource

Interface in `Abyss.Core.Scenes`, from `Abyss.Core`.

Where a prefab reference gets the document it names.

```csharp
public interface IPrefabSource
```

## Remarks

A seam, not a file read, so a test describes a prefab in a few lines instead of writing one to a folder, and an editor refresh can stand already-built prefabs in for the files.

## Methods

### Open

```csharp
SceneDocument? Open(AssetGuid id, string? path, out string why)
```

The document a reference names, or `null` with a reason it could not be read.

**Parameters**

- `id`: The prefab's identity, which wins where it is known.
- `path`: Where it was when the reference was written, which is the fallback.
- `why`: Why nothing came back, in words for a note. Empty on success.
