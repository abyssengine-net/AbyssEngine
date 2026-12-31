# SceneMaterial

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

A surface, in the part of PBR that is numbers: init properties for its twenty, each defaulting to Bevy's, so a file saying nothing of one means the default. See `MaterialSpec`.

```csharp
public record SceneMaterial
```

## Properties

### Red

```csharp
public float Red { get; init; }
```

Linear red, 0 to 1.

### Green

```csharp
public float Green { get; init; }
```

Linear green, 0 to 1.

### Blue

```csharp
public float Blue { get; init; }
```

Linear blue, 0 to 1.

### Alpha

```csharp
public float Alpha { get; init; }
```

Opacity, 0 to 1.

### EmissiveRed

```csharp
public float EmissiveRed { get; init; }
```

Linear red the surface emits regardless of lighting.

### EmissiveGreen

```csharp
public float EmissiveGreen { get; init; }
```

Linear green the surface emits regardless of lighting.

### EmissiveBlue

```csharp
public float EmissiveBlue { get; init; }
```

Linear blue the surface emits regardless of lighting.

### EmissiveAlpha

```csharp
public float EmissiveAlpha { get; init; }
```

Emissive alpha, which Bevy carries and does not blend with.

### Metallic

```csharp
public float Metallic { get; init; }
```

0 for a dielectric, 1 for a metal.

### Roughness

```csharp
public float Roughness { get; init; }
```

0 for a mirror, 1 for chalk.

### Reflectance

```csharp
public float Reflectance { get; init; }
```

How much light a non-metal reflects head on.

### AlphaCutoff

```csharp
public float AlphaCutoff { get; init; }
```

The threshold [`AlphaKind.Mask`](abyss.core.alphakind.md) compares against.

### TilingX

```csharp
public float TilingX { get; init; }
```

How many times every texture repeats across the mesh along U; 1 lays it once.

### TilingY

```csharp
public float TilingY { get; init; }
```

How many times every texture repeats across the mesh along V; 1 lays it once.

### OffsetX

```csharp
public float OffsetX { get; init; }
```

How far every texture is moved along U after tiling, in whole textures.

### OffsetY

```csharp
public float OffsetY { get; init; }
```

How far every texture is moved along V after tiling, in whole textures.

### Unlit

```csharp
public bool Unlit { get; init; }
```

Whether to ignore lighting entirely.

### DoubleSided

```csharp
public bool DoubleSided { get; init; }
```

Whether both faces of every triangle are drawn.

### FlipNormalMapY

```csharp
public bool FlipNormalMapY { get; init; }
```

Whether the normal map's green channel points the other way.

### Transparency

```csharp
public AlphaKind Transparency { get; init; }
```

Which transparency rule the surface is drawn under.

### Texture

```csharp
public string? Texture { get; init; }
```

The key of the image asset to tint by, or `null` for an untextured surface: a key, so materials sharing a texture share one load, as every slot below.

### EmissiveTexture

```csharp
public string? EmissiveTexture { get; init; }
```

The key of the image asset whose colors are emitted.

### MetallicRoughnessTexture

```csharp
public string? MetallicRoughnessTexture { get; init; }
```

The key of the image asset holding roughness and metalness.

### NormalMapTexture

```csharp
public string? NormalMapTexture { get; init; }
```

The key of the image asset holding tangent-space normals.

### OcclusionTexture

```csharp
public string? OcclusionTexture { get; init; }
```

The key of the image asset whose red channel darkens ambient light.

### Uv1Textures

```csharp
public StandardTextures Uv1Textures { get; init; }
```

The textures laid by the mesh's second UV set rather than its first; a mesh with no second set lays them by its first.
