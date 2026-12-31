# ImportContext

Class in `Abyss.Core`, from `Abyss.Core`.

What an importer is given of the file it imports, and what it makes of it: where the file is, what it reads beside it, and the assets it makes, each under a label of the file's (`font.fnt#Font`). The first it makes is the file's own: what the file's path names, and the kind of its key.

```csharp
public sealed class ImportContext
```

## Properties

### Path

```csharp
public string Path { get; }
```

The file's path, as the project names its assets: `fonts/Titans.fnt`.

### FullPath

```csharp
public string FullPath { get; }
```

The file's whole path on the disk.

### Name

```csharp
public string Name { get; }
```

The file's name without its extension: `Titans`.

## Methods

### ReadText

```csharp
public string ReadText()
```

The file's text, as UTF-8.

### ReadBytes

```csharp
public byte[] ReadBytes()
```

The file's bytes.

### ReadImage

```csharp
public ImportedImage ReadImage(string fullPath)
```

The picture file at `fullPath` - a PNG, JPEG, TGA, BMP or WebP - as an image of its pixels, for [`ImportContext.AddImage`](abyss.core.importcontext.md#addimage): the file imported ([`ImportContext.FullPath`](abyss.core.importcontext.md#fullpath)), or one beside it through [`ImportContext.Beside`](abyss.core.importcontext.md#beside), so a change to it imports the file again.

**Parameters**

- `fullPath`

**Exceptions**

- `AbyssException`: It cannot be read, or is no picture.

### Beside

```csharp
public string Beside(string relative)
```

The whole path of the file `relative` names beside the one imported - a bitmap font's page, `Titans_0.png` - which the import reads: a change to it, or its being made where it is missing, imports the file again.

**Parameters**

- `relative`: Its path from the imported file's folder.

### AddFont

```csharp
public void AddFont(string label, ImageFont font)
```

Makes a font of `font`'s letters, named `file#label`: the file's first is what a sheet's `@font-face` naming the file reads, `url("/fonts/Titans.fnt")`.

**Parameters**

- `label`: What it is called among what the file makes: letters, digits, dashes and underscores.
- `font`: Its letters.

**Exceptions**

- `ArgumentException`: The label is not one, or the file makes one of that label already.

### AddImage

```csharp
public void AddImage(string label, ImportedImage image)
```

Makes an image of `image`, named `file#label`: a texture as any image file is, imported as its settings say, and where it is sliced a sprite sheet whose every slice a sprite can draw. The file's first is what the file's path names.

**Parameters**

- `label`: What it is called among what the file makes: letters, digits, dashes and underscores.
- `image`: Its pixels, its settings and its slices, as they are when the import ends.

**Exceptions**

- `ArgumentException`: The label is not one, or the file makes one of that label already.

### AddMesh

```csharp
public void AddMesh(string label, ImportedMeshData mesh)
```

Makes a mesh of `mesh`, named `file#label`: drawn as a model's mesh is, with one material, which an entity's Mesh slot takes. The file's first is what the file's path names.

**Parameters**

- `label`: What it is called among what the file makes: letters, digits, dashes and underscores.
- `mesh`: Its corners, triangles, and what each corner holds, as they are when the import ends.

**Exceptions**

- `ArgumentException`: The label is not one, or the file makes one of that label already.

### AddMaterial

```csharp
public void AddMaterial(string label, ImportedMaterial material)
```

Makes a material of `material`, named `file#label`: what a material file says, which an entity's Material slot takes. The file's first is what the file's path names.

**Parameters**

- `label`: What it is called among what the file makes: letters, digits, dashes and underscores.
- `material`: Its shader, values and textures, as they are when the import ends.

**Exceptions**

- `ArgumentException`: The label is not one, or the file makes one of that label already.

### AddSound

```csharp
public void AddSound(string label, ImportedSound sound)
```

Makes a sound of `sound`, named `file#label`: a clip as any sound file is, which a sound's slot takes and a game plays; kept and played as its settings say. The file's first is what the file's path names.

**Parameters**

- `label`: What it is called among what the file makes: letters, digits, dashes and underscores.
- `sound`: Its samples or the file it was read from, and its settings, as they are when the import ends.

**Exceptions**

- `ArgumentException`: The label is not one, or the file makes one of that label already.

### AddData\<T\>

```csharp
public void AddData<T>(string label, in T data) where T : unmanaged
```

Makes a data asset of `data`, named `file#label`: one as a `.asset` file of `T` is, which an [`AssetRef<T>`](abyss.core.assetref-1.md) slot takes and [`World.Data`](abyss.core.world.md#datat) reads. The file's first is what the file's path names.

**Type parameters**

- `T`: The kind of data asset: a struct marked [`DataAssetAttribute`](abyss.core.dataassetattribute.md); the import fails for any other.

**Parameters**

- `label`: What it is called among what the file makes: letters, digits, dashes and underscores.
- `data`: Its fields, as they are when it is added.

**Exceptions**

- `ArgumentException`: The label is not one, or the file makes one of that label already.

### AddClip

```csharp
public void AddClip(string label, AnimationClipDocument clip)
```

Makes an animation clip of `clip`, named `file#label`: what a clip file says - a sprite's frames, curves on fields, rotations, events and sync markers - played as any clip is, by an animator's state or from code. The file's first is what the file's path names.

**Parameters**

- `label`: What it is called among what the file makes: letters, digits, dashes and underscores.
- `clip`: The clip, as it is when it is added; a frame of an image this import makes is given by [`ImportContext.Frame`](abyss.core.importcontext.md#frame).

**Exceptions**

- `ArgumentException`: The label is not one, or the file makes one of that label already.

### Frame

```csharp
public ClipFrame Frame(float time, string image, string? slice = null)
```

A clip's frame showing an image this import makes, or one of its slices: what [`AnimationClipDocument.Frames`](abyss.core.animationclipdocument.md#frames) takes.

**Parameters**

- `time`: When it is shown from, in seconds from the clip's start.
- `image`: The image's label.
- `slice`: The slice's name, as [`ImportedImage.Slice`](abyss.core.importedimage.md#slice) named it; null for the whole image.

### AddPrefab

```csharp
public void AddPrefab(string label, ImportedPrefab prefab)
```

Makes a prefab of `prefab`, named `file#label`: built by the editor as the import lands, then instanced by a scene and loaded by a game as any prefab is. The file's first is what the file's path names, so the file dragged into a scene is an instance of it.

**Parameters**

- `label`: What it is called among what the file makes: letters, digits, dashes and underscores.
- `prefab`: Its entities, as they are when the import ends.

**Exceptions**

- `ArgumentException`: The label is not one, or the file makes one of that label already.

### Warn

```csharp
public void Warn(string problem)
```

Says something of the file the import goes on past, in the editor's logs and its Inspector: a page with no letters.

**Parameters**

- `problem`
