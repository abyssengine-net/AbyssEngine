# FieldAsset

Enum in `Abyss.Core`, from `Abyss.Core`.

What kind of asset a reference field names; see [`FieldHint.Asset`](abyss.core.fieldhint.md#asset).

```csharp
public enum FieldAsset
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | The field is no reference. |
| `Prefab` | 1 | A prefab or a model, as a [`PrefabRef`](abyss.core.prefabref.md) holds it. |
| `Audio` | 2 | A sound clip: an Audio Source's clip, or what an [`AudioClipRef`](abyss.core.audioclipref.md) holds. |
| `Controller` | 3 | An animator controller: an Animator's Controller. |
| `Ui` | 4 | A UI document: a UI Document's document. |
| `Data` | 5 | A data asset of one kind, as an [`AssetRef<T>`](abyss.core.assetref-1.md) holds it: the kind is the hint's [`FieldHint.DataType`](abyss.core.fieldhint.md#datatype). |
| `File` | 6 | A file of a package's own kind, as a [`FileRef`](abyss.core.fileref.md) holds it: which files is the hint's [`FieldHint.FileKind`](abyss.core.fieldhint.md#filekind). |
| `Scene` | 7 | A scene, as a [`SceneRef`](abyss.core.sceneref.md) holds it. |
| `RenderTexture` | 8 | A render texture: a camera's Target Texture. |
| `Video` | 9 | A video: a Video Player's video. |
