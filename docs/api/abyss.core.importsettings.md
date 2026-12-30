# ImportSettings

Record struct in `Abyss.Core`, from `Abyss.Core`.

How one file should be imported, as twenty-five numbers.

```csharp
public readonly record struct ImportSettings
```

## Remarks

These belong to the file, not to whoever loads it: a glTF is +Z forward, and a PNG may hold a color or a number a shader reads without saying which. Each has one answer for every load, by a game, the editor or a scene years later, so it is stored beside the file.

Zero means "not set" in every field; [`ImportSettings.NothingSaid`](abyss.core.importsettings.md#nothingsaid) is a file nobody configured. For a model that means the file's scale, the index size each mesh needs, its own normals and tangents (generated where missing), and 60 degrees for calculated normals. For an image: box-filtered mipmaps, at most [`ImportSettings.DefaultMaxSize`](abyss.core.importsettings.md#defaultmaxsize), bilinear, tiling, compressed at normal quality. The engine fills these in, so a sidecar holds only what was chosen.

It matches the engine's `ImportSettings`: twenty-five `uint`s in this order, a hundred bytes, passed by value as a [`MaterialSpec`](abyss.core.materialspec.md) is, since Bevy's loader settings are Rust types of options and strings C\# cannot write.

## Constructors

### ImportSettings

```csharp
public ImportSettings(ImportAxes Axes, ImportColor Color, ImportFilter Filter, ImportWrap Wrap, ImportMipmaps Mipmaps = Default, ImportMipFilter MipFilter = Default, uint MaxSize = 0, uint Aniso = 0, ImportTextureType TextureType = Default, ImportCompression Compression = Default, uint Scale = 0, ImportIndexFormat IndexFormat = Auto, ImportNormals Normals = Default, uint SmoothingAngle = 0, ImportTangents Tangents = Default, uint PreserveHierarchy = 0, uint BlendShapes = 0, ImportShapeNormals BlendShapeNormals = Default, uint CastShadows = 0, uint ReceiveShadows = 0, uint ImportCameras = 0, ImportShape Shape = Flat, uint Columns = 0, uint Rows = 0, ImportWrap WrapV = Default)
```

How one file should be imported, as twenty-five numbers.

**Parameters**

- `Axes`: How to handle a model's axes. Models only.
- `Color`: What an image's values mean. Images only.
- `Filter`: How an image is sampled. Images only.
- `Wrap`: What an image does past its left and right edges, and a 3D texture past its first and last slices; past its top and bottom too, unless `WrapV` says otherwise. Images only.
- `Mipmaps`: Whether an imported image has mipmaps. Images only.
- `MipFilter`: How each mipmap is made. Images only.
- `MaxSize`: The longest side an imported image may have, a power of two from 32 to 8192, or zero for [`ImportSettings.DefaultMaxSize`](abyss.core.importsettings.md#defaultmaxsize). Images only.
- `Aniso`: How many samples a slanted surface may take, 1 to 16, or zero for one. Images only.
- `TextureType`: What an image is for. Images only.
- `Compression`: Whether an imported image is block-compressed, and at what quality. Images only.
- `Scale`: The Scale Factor applied to a model's positions, as the bits of a positive `float`, or zero for one; see [`ImportSettings.ScaleFactor`](abyss.core.importsettings.md#scalefactor). Models only.
- `IndexFormat`: The size of each index in an imported mesh's index buffer. Models only.
- `Normals`: Where an imported mesh's normals come from. Models only.
- `SmoothingAngle`: The Smoothing Angle for calculated normals, as whole degrees plus one so that zero means 60 degrees; see [`ImportSettings.SmoothingDegrees`](abyss.core.importsettings.md#smoothingdegrees). Models only.
- `Tangents`: Where an imported mesh's tangents come from. Models only.
- `PreserveHierarchy`: Whether a model's prefab keeps its own root, named after the file, above the file's single top node (one) or makes that node its root (zero); see [`ImportSettings.KeepsHierarchy`](abyss.core.importsettings.md#keepshierarchy). Models only, read by the prefab, not the mesh import.
- `BlendShapes`: Whether a model's blend shapes (glTF morph targets) are imported (zero or one) or left out (two); see [`ImportSettings.ImportsBlendShapes`](abyss.core.importsettings.md#importsblendshapes). Models only.
- `BlendShapeNormals`: Where the normal offsets of a model's blend shapes come from. Models only.
- `CastShadows`: Whether a model's meshes cast shadows (zero or one) or not ([`ImportSettings.Off`](abyss.core.importsettings.md#off)); see [`ImportSettings.CastsShadows`](abyss.core.importsettings.md#castsshadows). Models only, read by the prefab, not the mesh import.
- `ReceiveShadows`: Whether shadows fall on a model's meshes (zero or one) or not ([`ImportSettings.Off`](abyss.core.importsettings.md#off)); see [`ImportSettings.ReceivesShadows`](abyss.core.importsettings.md#receivesshadows). Models only, read by the prefab, not the mesh import.
- `ImportCameras`: Whether a model's cameras are imported (zero or one) or left out ([`ImportSettings.Off`](abyss.core.importsettings.md#off)); see [`ImportSettings.ImportsCameras`](abyss.core.importsettings.md#importscameras). Models only.
- `Shape`: Whether an image is imported flat or as a 3D texture. Images only.
- `Columns`: How many slices across a 3D texture's image holds, 1 to [`ImportSettings.MostSlicesAcross`](abyss.core.importsettings.md#mostslicesacross), or zero for one. Images only.
- `Rows`: How many rows of slices a 3D texture's image holds, 1 to [`ImportSettings.MostSlicesAcross`](abyss.core.importsettings.md#mostslicesacross), or zero for one. Images only.
- `WrapV`: What an image does past its top and bottom edges, or [`ImportWrap.Default`](abyss.core.importwrap.md) for what `Wrap` says. Images only.

These belong to the file, not to whoever loads it: a glTF is +Z forward, and a PNG may hold a color or a number a shader reads without saying which. Each has one answer for every load, by a game, the editor or a scene years later, so it is stored beside the file.

Zero means "not set" in every field; [`ImportSettings.NothingSaid`](abyss.core.importsettings.md#nothingsaid) is a file nobody configured. For a model that means the file's scale, the index size each mesh needs, its own normals and tangents (generated where missing), and 60 degrees for calculated normals. For an image: box-filtered mipmaps, at most [`ImportSettings.DefaultMaxSize`](abyss.core.importsettings.md#defaultmaxsize), bilinear, tiling, compressed at normal quality. The engine fills these in, so a sidecar holds only what was chosen.

It matches the engine's `ImportSettings`: twenty-five `uint`s in this order, a hundred bytes, passed by value as a [`MaterialSpec`](abyss.core.materialspec.md) is, since Bevy's loader settings are Rust types of options and strings C\# cannot write.

## Properties

### Axes

```csharp
public ImportAxes Axes { get; init; }
```

How to handle a model's axes. Models only.

### Color

```csharp
public ImportColor Color { get; init; }
```

What an image's values mean. Images only.

### Filter

```csharp
public ImportFilter Filter { get; init; }
```

How an image is sampled. Images only.

### Wrap

```csharp
public ImportWrap Wrap { get; init; }
```

What an image does past its left and right edges, and a 3D texture past its first and last slices; past its top and bottom too, unless `WrapV` says otherwise. Images only.

### Mipmaps

```csharp
public ImportMipmaps Mipmaps { get; init; }
```

Whether an imported image has mipmaps. Images only.

### MipFilter

```csharp
public ImportMipFilter MipFilter { get; init; }
```

How each mipmap is made. Images only.

### MaxSize

```csharp
public uint MaxSize { get; init; }
```

The longest side an imported image may have, a power of two from 32 to 8192, or zero for [`ImportSettings.DefaultMaxSize`](abyss.core.importsettings.md#defaultmaxsize). Images only.

### Aniso

```csharp
public uint Aniso { get; init; }
```

How many samples a slanted surface may take, 1 to 16, or zero for one. Images only.

### TextureType

```csharp
public ImportTextureType TextureType { get; init; }
```

What an image is for. Images only.

### Compression

```csharp
public ImportCompression Compression { get; init; }
```

Whether an imported image is block-compressed, and at what quality. Images only.

### Scale

```csharp
public uint Scale { get; init; }
```

The Scale Factor applied to a model's positions, as the bits of a positive `float`, or zero for one; see [`ImportSettings.ScaleFactor`](abyss.core.importsettings.md#scalefactor). Models only.

### IndexFormat

```csharp
public ImportIndexFormat IndexFormat { get; init; }
```

The size of each index in an imported mesh's index buffer. Models only.

### Normals

```csharp
public ImportNormals Normals { get; init; }
```

Where an imported mesh's normals come from. Models only.

### SmoothingAngle

```csharp
public uint SmoothingAngle { get; init; }
```

The Smoothing Angle for calculated normals, as whole degrees plus one so that zero means 60 degrees; see [`ImportSettings.SmoothingDegrees`](abyss.core.importsettings.md#smoothingdegrees). Models only.

### Tangents

```csharp
public ImportTangents Tangents { get; init; }
```

Where an imported mesh's tangents come from. Models only.

### PreserveHierarchy

```csharp
public uint PreserveHierarchy { get; init; }
```

Whether a model's prefab keeps its own root, named after the file, above the file's single top node (one) or makes that node its root (zero); see [`ImportSettings.KeepsHierarchy`](abyss.core.importsettings.md#keepshierarchy). Models only, read by the prefab, not the mesh import.

### BlendShapes

```csharp
public uint BlendShapes { get; init; }
```

Whether a model's blend shapes (glTF morph targets) are imported (zero or one) or left out (two); see [`ImportSettings.ImportsBlendShapes`](abyss.core.importsettings.md#importsblendshapes). Models only.

### BlendShapeNormals

```csharp
public ImportShapeNormals BlendShapeNormals { get; init; }
```

Where the normal offsets of a model's blend shapes come from. Models only.

### CastShadows

```csharp
public uint CastShadows { get; init; }
```

Whether a model's meshes cast shadows (zero or one) or not ([`ImportSettings.Off`](abyss.core.importsettings.md#off)); see [`ImportSettings.CastsShadows`](abyss.core.importsettings.md#castsshadows). Models only, read by the prefab, not the mesh import.

### ReceiveShadows

```csharp
public uint ReceiveShadows { get; init; }
```

Whether shadows fall on a model's meshes (zero or one) or not ([`ImportSettings.Off`](abyss.core.importsettings.md#off)); see [`ImportSettings.ReceivesShadows`](abyss.core.importsettings.md#receivesshadows). Models only, read by the prefab, not the mesh import.

### ImportCameras

```csharp
public uint ImportCameras { get; init; }
```

Whether a model's cameras are imported (zero or one) or left out ([`ImportSettings.Off`](abyss.core.importsettings.md#off)); see [`ImportSettings.ImportsCameras`](abyss.core.importsettings.md#importscameras). Models only.

### Shape

```csharp
public ImportShape Shape { get; init; }
```

Whether an image is imported flat or as a 3D texture. Images only.

### Columns

```csharp
public uint Columns { get; init; }
```

How many slices across a 3D texture's image holds, 1 to [`ImportSettings.MostSlicesAcross`](abyss.core.importsettings.md#mostslicesacross), or zero for one. Images only.

### Rows

```csharp
public uint Rows { get; init; }
```

How many rows of slices a 3D texture's image holds, 1 to [`ImportSettings.MostSlicesAcross`](abyss.core.importsettings.md#mostslicesacross), or zero for one. Images only.

### WrapV

```csharp
public ImportWrap WrapV { get; init; }
```

What an image does past its top and bottom edges, or [`ImportWrap.Default`](abyss.core.importwrap.md) for what `Wrap` says. Images only.

### ScaleFactor

```csharp
public float ScaleFactor { get; }
```

What a model's positions are multiplied by, what was not said filled in.

### SmoothingDegrees

```csharp
public uint SmoothingDegrees { get; }
```

The angle, in whole degrees, normals are smoothed up to, what was not said filled in.

### MaxSizes

```csharp
public static IReadOnlyList<uint> MaxSizes { get; }
```

The Max Sizes a texture can be imported at, smallest first.

### NothingSaid

```csharp
public static ImportSettings NothingSaid { get; }
```

The settings of a file nobody has configured.

### SaysNothing

```csharp
public bool SaysNothing { get; }
```

Whether these settings say anything at all.

### KeepsHierarchy

```csharp
public bool KeepsHierarchy { get; }
```

Whether a model's prefab keeps a root of its own above the one node at the top of its file.

### ImportsBlendShapes

```csharp
public bool ImportsBlendShapes { get; }
```

Whether a model's meshes' blend shapes are imported: unless they are left out.

### CastsShadows

```csharp
public bool CastsShadows { get; }
```

Whether a model's meshes cast shadows: unless Cast Shadows is off, which its prefab says.

### ReceivesShadows

```csharp
public bool ReceivesShadows { get; }
```

Whether shadows fall on a model's meshes: unless Receive Shadows is off, which its prefab says.

### ImportsCameras

```csharp
public bool ImportsCameras { get; }
```

Whether a model's cameras are imported: unless they are left out.

### TouchesModels

```csharp
public bool TouchesModels { get; }
```

Whether anything here has anything to do with a model.

### TouchesImages

```csharp
public bool TouchesImages { get; }
```

Whether anything here has anything to do with an image.

### Srgb

```csharp
public bool Srgb { get; }
```

Whether an imported image's colors are sRGB-encoded: everything but numbers.

A normal map and a single channel are numbers whatever their color setting says.

### HasMipmaps

```csharp
public bool HasMipmaps { get; }
```

Whether an imported image has its mipmaps.

### LongestSide

```csharp
public uint LongestSide { get; }
```

The longest side an imported image may have, what was not said filled in.

### IsCompressed

```csharp
public bool IsCompressed { get; }
```

Whether an imported image is block-compressed.

### IsVolume

```csharp
public bool IsVolume { get; }
```

Whether an image is imported as a 3D texture.

### SlicesAcross

```csharp
public uint SlicesAcross { get; }
```

How many slices across a 3D texture's image holds, what was not said filled in.

### SliceRows

```csharp
public uint SliceRows { get; }
```

How many rows of slices a 3D texture's image holds, what was not said filled in.

## Methods

### ScaleOf

```csharp
public static uint ScaleOf(float factor)
```

A Scale Factor as [`ImportSettings.Scale`](abyss.core.importsettings.md#scale) holds it: one is nothing said.

**Parameters**

- `factor`

### SmoothingOf

```csharp
public static uint SmoothingOf(uint degrees)
```

A Smoothing Angle in whole degrees as [`ImportSettings.SmoothingAngle`](abyss.core.importsettings.md#smoothingangle) holds it: 60 degrees is nothing said.

**Parameters**

- `degrees`

### MeshSettings

```csharp
public ImportSettings MeshSettings()
```

The settings that change a model's imported meshes, defaults spelled out, so two that differ only in how they say it are one import.

The angle counts unless normals are left out: a mesh whose file has none gets them calculated with it.

### PixelSettings

```csharp
public ImportSettings PixelSettings()
```

The settings that change an imported image's pixels, so two that differ only in filtering share one import, drawn two ways.

- The wraps count while there are mipmaps, since each level is made wrapping at its edges as the texture does, so a tiling texture's smaller levels still tile; down is said only where it differs from across.
- Normal map counts once compressed (two channels, where linear color has three), and compression only where it picks a different format: low quality is currently normal quality, and high quality is BC7 for color only.
- A cubemap's are its own: always RGB9E5 whatever its compression, and sampled across face edges whatever its wrap.
- A 3D texture's are its grid, its type and whether it is sRGB: it is never scaled, compressed or given mipmaps.

### PixelSettings

```csharp
public ImportSettings PixelSettings(ImportTarget target)
```

The settings that change an imported image's pixels on the GPUs `target` names: a desktop's as [`ImportSettings.PixelSettings`](abyss.core.importsettings.md#pixelsettings) says; on a phone's those, and what picks the ASTC block it takes besides - its compression at every quality, and whether it is a sprite or a normal map, or is drawn by its nearest texel, each of which keeps its size at normal quality.

**Parameters**

- `target`: What it is imported for.

## Constants

### Off

```csharp
public const uint Off = 2
```

What [`ImportSettings.CastShadows`](abyss.core.importsettings.md#castshadows), [`ImportSettings.ReceiveShadows`](abyss.core.importsettings.md#receiveshadows) and [`ImportSettings.ImportCameras`](abyss.core.importsettings.md#importcameras) hold when they are off.

### LeaveOutBlendShapes

```csharp
public const uint LeaveOutBlendShapes = 2
```

What [`ImportSettings.BlendShapes`](abyss.core.importsettings.md#blendshapes) holds for a model whose blend shapes are left out.

### DefaultMaxSize

```csharp
public const uint DefaultMaxSize = 2048
```

The longest side an image is imported at when nothing was said.

### MostSlicesAcross

```csharp
public const uint MostSlicesAcross = 256
```

The most columns, or rows, of slices a 3D texture's image may hold.

### DefaultSmoothingDegrees

```csharp
public const uint DefaultSmoothingDegrees = 60
```

The angle normals are smoothed up to when nothing was said.
