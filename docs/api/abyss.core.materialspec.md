# MaterialSpec

Struct in `Abyss.Core`, from `Abyss.Core`.

How a surface should look, in the part of PBR the engine can write down.

```csharp
public struct MaterialSpec
```

## Remarks

Only numbers and asset ids, so a file holds a material in full; wide enough for what a glTF material says: two colors, the metal and roughness scalars, the transparency rule, five texture slots, where they are laid and by which of a mesh's two UV sets. Clearcoat, transmission, index of refraction, anisotropy and turned UVs are left out until a file can round-trip them.

Start from [`MaterialSpec.Default`](abyss.core.materialspec.md#default), not `default`, which is black and fully transparent.

## Properties

### Default

```csharp
public static MaterialSpec Default { get; }
```

White, dielectric, fairly rough - Bevy's own default material.

### Fields

```csharp
public static IReadOnlyList<MaterialField> Fields { get; }
```

Where every number a person can edit sits, measured, not written down.

Each offset is the distance from a real instance to its field, so it is what this build's compiler chose. The struct is `LayoutKind.Sequential` against a `#[repr(C)]` twin, and the size is asserted on both sides, so a field added to one alone fails a test.

### Transparency

```csharp
public AlphaKind Transparency { readonly get; set; }
```

Which transparency rule this surface is drawn under.

## Methods

### Read

```csharp
public readonly double Read(MaterialField field, int element)
```

One element of one field, as a number.

**Parameters**

- `field`: Which field, from [`MaterialSpec.Fields`](abyss.core.materialspec.md#fields).
- `element`: Which of its values: 0 for a scalar, 0..3 for a color.

### With

```csharp
public readonly MaterialSpec With(int offset, FieldKind kind, double value)
```

The same material with one number, at one offset, changed.

**Parameters**

- `offset`: Byte offset from the start of the spec.
- `kind`: What kind of value sits there.
- `value`: The number to store.

**Exceptions**

- `ArgumentOutOfRangeException`: The range is not inside the spec.

A copy, as a spec is what crosses to the engine and a half-applied one is no surface anybody meant. An offset and a kind, the same values a component edit carries.

### Matches

```csharp
public readonly bool Matches(MaterialSpec other)
```

Whether two specs describe the same surface, byte for byte.

**Parameters**

- `other`: The spec to compare against.

Bytes, which is what crosses and cannot fall behind a new field. An editor compares what it wrote against what came back, so a float rounded on the way is a different surface.

### WithTexture

```csharp
public readonly MaterialSpec WithTexture(ulong image)
```

The same material with an image on it.

**Parameters**

- `image`

### Colored

```csharp
public static MaterialSpec Colored(float red, float green, float blue, float alpha = 1)
```

The same material in a different color.

**Parameters**

- `red`
- `green`
- `blue`
- `alpha`

## Fields

### Red

```csharp
public float Red
```

Linear red, 0..1.

### Green

```csharp
public float Green
```

Linear green, 0..1.

### Blue

```csharp
public float Blue
```

Linear blue, 0..1.

### Alpha

```csharp
public float Alpha
```

Alpha, 0..1.

### EmissiveRed

```csharp
public float EmissiveRed
```

Linear red the surface emits regardless of lighting.

### EmissiveGreen

```csharp
public float EmissiveGreen
```

Linear green the surface emits regardless of lighting.

### EmissiveBlue

```csharp
public float EmissiveBlue
```

Linear blue the surface emits regardless of lighting.

### EmissiveAlpha

```csharp
public float EmissiveAlpha
```

Emissive alpha, which Bevy carries and does not blend with.

### Metallic

```csharp
public float Metallic
```

0 for a dielectric, 1 for a metal.

### PerceptualRoughness

```csharp
public float PerceptualRoughness
```

0 for a mirror, 1 for chalk.

### Reflectance

```csharp
public float Reflectance
```

How much light a non-metal reflects head on. Bevy's default of 0.5 is about 4%.

### AlphaCutoff

```csharp
public float AlphaCutoff
```

The threshold [`AlphaKind.Mask`](abyss.core.alphakind.md) compares against; ignored by every other rule.

### TilingX

```csharp
public float TilingX
```

How many times every texture repeats across the mesh along U, in both its UV sets; 1 lays it once.

### TilingY

```csharp
public float TilingY
```

How many times every texture repeats across the mesh along V, in both its UV sets; 1 lays it once.

### OffsetX

```csharp
public float OffsetX
```

How far every texture is moved along U after tiling, in whole textures.

### OffsetY

```csharp
public float OffsetY
```

How far every texture is moved along V after tiling, in whole textures.

### Unlit

```csharp
public uint Unlit
```

Non-zero to ignore lighting entirely, which is how a scene with no light is still visible.

### DoubleSided

```csharp
public uint DoubleSided
```

Non-zero to draw both faces of every triangle rather than culling the back one.

### FlipNormalMapY

```csharp
public uint FlipNormalMapY
```

Non-zero if the normal map's green channel points the other way, as some exporters write it.

### AlphaMode

```csharp
public uint AlphaMode
```

Which [`AlphaKind`](abyss.core.alphakind.md) this surface is drawn under.

### BaseColorTexture

```csharp
public ulong BaseColorTexture
```

An image id to tint by, or [`Assets.None`](abyss.core.assets.md#none).

A texture still loading is fine here, as in every slot: the material holds the handle and Bevy draws a fallback until the bytes arrive, so a scene assembled on its first frame is right once the file lands.

### EmissiveTexture

```csharp
public ulong EmissiveTexture
```

An image id whose colors are emitted, multiplied by the emissive color.

### MetallicRoughnessTexture

```csharp
public ulong MetallicRoughnessTexture
```

An image id holding roughness in green and metalness in blue, as glTF packs them.

### NormalMapTexture

```csharp
public ulong NormalMapTexture
```

An image id holding tangent-space normals.

### OcclusionTexture

```csharp
public ulong OcclusionTexture
```

An image id whose red channel darkens ambient light, as glTF bakes it.

### Uv1Textures

```csharp
public StandardTextures Uv1Textures
```

The texture slots laid by the mesh's second UV set rather than its first; a mesh with no second set lays them by its first.
