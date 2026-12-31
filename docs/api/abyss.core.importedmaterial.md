# ImportedMaterial

Class in `Abyss.Core`, from `Abyss.Core`.

A material an importer makes ([`ImportContext.AddMaterial`](abyss.core.importcontext.md#addmaterial)): what a material file can be - Bevy's own surface, the standard material, or one running a game's or a package's shader - with its values set by their keys and its textures by the images' paths, an image the same import made among them.

```csharp
public sealed class ImportedMaterial
```

## Constructors

### ImportedMaterial

```csharp
public ImportedMaterial()
```

A material of Bevy's own surface, the standard material, white as it starts.

### ImportedMaterial

```csharp
public ImportedMaterial(ShaderAddress shader)
```

A material running `shader`, a game's or a package's, its values as the shader starts them.

**Parameters**

- `shader`: The shader's key: `Shaders.Voxel`.

## Properties

### Shader

```csharp
public string Shader { get; }
```

The shader it runs, as a material file names it: `standard`, or `shaders/voxel.wesl`.

### VertexColors

```csharp
public bool VertexColors { get; set; }
```

Whether the standard material's color is multiplied by the vertex colors of a mesh drawn with it - an [`ImportedMeshData`](abyss.core.importedmeshdata.md)'s [`ImportedMeshData.Colors`](abyss.core.importedmeshdata.md#colors). False as it starts.

**Exceptions**

- `InvalidOperationException`: Set on one running a shader of its own, which reads a mesh's colors as its shader says.

## Methods

### Set\<T\>

```csharp
public void Set<T>(ShaderParameter<T> value, T to) where T : unmanaged
```

Sets one of its values: `Shaders.Standard.Color` of the standard material, or one of its shader's, `Shaders.Voxel.Tint`.

**Type parameters**

- `T`: What it holds: a `float`, `int`, `uint`, a `Vector2`, `Vector3` or `Vector4` of floats, or a [`Color`](abyss.core.color.md).

**Parameters**

- `value`: Its key.
- `to`: What it is.

**Exceptions**

- `NotSupportedException`: `T` is none of those.

### SetTexture

```csharp
public void SetTexture(StandardTexture texture, string image)
```

Fills a texture slot of the standard material with the image at `image`.

**Parameters**

- `texture`: The slot.
- `image`: The image, by its path under the assets - `textures/stone.png` - or one an import made, `rocks.vox#Atlas`.

**Exceptions**

- `InvalidOperationException`: It runs a shader of its own, whose textures are its shader's.

### SetTexture

```csharp
public void SetTexture(ShaderTexture texture, string image)
```

Fills one of its shader's textures, `Shaders.Voxel.Palette`, with the image at `image`.

**Parameters**

- `texture`: The texture's key.
- `image`: The image, by its path under the assets, or one an import made, `rocks.vox#Atlas`.
