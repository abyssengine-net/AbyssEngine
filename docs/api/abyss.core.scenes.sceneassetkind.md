# SceneAssetKind

Enum in `Abyss.Core.Scenes`, from `Abyss.Core`.

What kind of thing a [`SceneAsset`](abyss.core.scenes.sceneasset.md) is.

```csharp
public enum SceneAssetKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Image` | 0 | A file under the asset root, which the engine loads by path. |
| `Material` | 1 | A surface, written out in full because all of it is numbers. |
| `Mesh` | 2 | Geometry, by a path when it came from a file and by name alone when it did not. |
| `Prefab` | 3 | Another scene, built inside this one: a prefab is a scene file and nothing else, so nesting needs nothing more. |
