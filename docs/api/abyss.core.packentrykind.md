# PackEntryKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What an entry of a pack holds.

```csharp
public enum PackEntryKind : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | The pack holds nothing under the path. |
| `Image` | 1 | An image, as its KTX2 import with the settings it was imported with. |
| `Mesh` | 2 | A model's meshes, as its `.abymesh` import. |
| `Material` | 3 | A material, as an `.abymat`. |
| `Shader` | 4 | A game's shader: its layout as part 0, and each compiled variant a part after it. |
| `Scene` | 5 | A scene, as its column image; see [`SceneImage`](abyss.core.scenes.sceneimage.md). |
| `Prefab` | 6 | A prefab, as the column image of its document. |
| `Settings` | 7 | The build's settings: its name, its window and its scenes; see [`BuildSettings`](abyss.core.buildsettings.md). |
| `Catalog` | 8 | What the pack holds, by path and identity, and the address and labels of each addressable asset; see [`AssetCatalog`](abyss.core.assetcatalog.md). |
| `Animation` | 9 | A model's skins and clips, as its `.abyanim` import; see [`ModelImporter.AnimationOf`](abyss.core.modelimporter.md#animationof). |
| `Audio` | 10 | A sound clip: the settings it is played with, then its file's bytes, never compressed. |
| `Controller` | 11 | An animator controller, as [`World.PackController`](abyss.core.world.md#packcontroller) makes it. |
| `SpriteSheet` | 12 | An image's slices, as [`SpriteSheet.EngineJson`](abyss.core.spritesheet.md#enginejson) writes them: part 1 of the image, named its path and `#slices`. |
| `AnimationClip` | 13 | A clip file, as [`World.PackAnimationClip`](abyss.core.world.md#packanimationclip) gives it. |
| `StyleSheet` | 14 | A stylesheet, its CSS as it is: what the engine's asset server reads in place of the file. |
| `ModelDescription` | 15 | A model's description, as its import wrote it, named its path and [`Pack.ModelDescriptionLabel`](abyss.core.pack.md#modeldescriptionlabel): what a built game reads one of its own materials from. |
| `DataAsset` | 16 | A data asset declared in code: its struct's bytes and the field table they were written by, which [`World.Data`](abyss.core.world.md#datat) reads. |
| `Baked` | 17 | What a package worked out of a model's meshes as the editor imported it, named its path, `#Baked/` and the baker: what [`World.Baked`](abyss.core.world.md#baked) reads. |
| `Font` | 18 | A font a stylesheet names, its file as it is: what the engine's asset server reads in place of the file; see [`FontFiles`](abyss.core.fontfiles.md). |
| `File` | 19 | A file of a package's own kind a scene's [`FileRef`](abyss.core.fileref.md) names, as it is: what [`World.ReadFile`](abyss.core.world.md#readfile) reads. |
| `Strings` | 20 | One language's strings of every string table, packed as [`Pack`](abyss.core.stringtable.md#pack) packs them, named `strings/` and the language's code: what a game hands its [`Localization`](abyss.core.localization.md). |
| `Localized` | 21 | A localized asset's file, JSON naming its default and each language's file by their paths, as [`LocalizedAsset.ToJson`](abyss.core.localizedasset.md#tojson) writes it with no identities. |
| `RenderTexture` | 22 | A render texture's file as it is, JSON of its size and how it is drawn, as [`RenderTextureFile.ToJson`](abyss.core.rendertexturefile.md#tojson) writes it: what the engine makes its picture by. |
| `Video` | 23 | A video: its MP4 as it is, never compressed, which the platform's decoder reads from where it is in the pack, never whole. |
| `Alias` | 24 | Another entry's path, as UTF-8: what a file a package's importer reads is named by, standing for the first thing its import made - `art/hero.ase` for `art/hero.ase#Idle`. The pack finds that entry by it, so it is read as nothing of its own. |
