# FogVolume

Record struct in `Abyss.Core`, from `Abyss.Core`.

A box of fog one unit across, placed, rotated and sized by its entity's transform, which a camera with [`CameraVolumetricFog`](abyss.core.cameravolumetricfog.md) draws: uniformly thick, or thicker where a 3D texture's red is brighter. Colors are sRGB with alpha.

```csharp
public readonly record struct FogVolume
```

## Remarks

Laid out as `abyss_core::volumetric::FogVolumeSettings`, 72 bytes.

## Constructors

### FogVolume

```csharp
public FogVolume(Vector4 Color, float Density, float Absorption, float Scattering, float ScatteringAsymmetry, Vector4 LightTint, float LightIntensity, Vector3 DensityTextureOffset = default, ImageId DensityTexture = default)
```

A box of fog one unit across, placed, rotated and sized by its entity's transform, which a camera with [`CameraVolumetricFog`](abyss.core.cameravolumetricfog.md) draws: uniformly thick, or thicker where a 3D texture's red is brighter. Colors are sRGB with alpha.

**Parameters**

- `Color`: The fog's color, visible only where light falls on it.
- `Density`: How thick it is, from 0.
- `Absorption`: How much light it absorbs, 0 to 1: more is darker.
- `Scattering`: How much light it scatters, 0 to 1.
- `ScatteringAsymmetry`: How much of the scattered light continues toward the camera, -1 to 1: more makes shafts brighter when looking toward the light.
- `LightTint`: A tint applied to the light.
- `LightIntensity`: A multiplier for the light, from 0; 1 leaves it unchanged.
- `DensityTextureOffset`: How far `DensityTexture` is shifted through the box, in box units (one per side): change it each frame for fog drifting in the wind.
- `DensityTexture`: The 3D texture whose red scales `Density` at each point of the box, stretched across it, as [`World.LoadVolume`](abyss.core.world.md#loadvolume) returns it; none for uniform fog.

Laid out as `abyss_core::volumetric::FogVolumeSettings`, 72 bytes.

## Properties

### Color

```csharp
public Vector4 Color { get; init; }
```

The fog's color, visible only where light falls on it.

### Density

```csharp
public float Density { get; init; }
```

How thick it is, from 0.

### Absorption

```csharp
public float Absorption { get; init; }
```

How much light it absorbs, 0 to 1: more is darker.

### Scattering

```csharp
public float Scattering { get; init; }
```

How much light it scatters, 0 to 1.

### ScatteringAsymmetry

```csharp
public float ScatteringAsymmetry { get; init; }
```

How much of the scattered light continues toward the camera, -1 to 1: more makes shafts brighter when looking toward the light.

### LightTint

```csharp
public Vector4 LightTint { get; init; }
```

A tint applied to the light.

### LightIntensity

```csharp
public float LightIntensity { get; init; }
```

A multiplier for the light, from 0; 1 leaves it unchanged.

### DensityTextureOffset

```csharp
public Vector3 DensityTextureOffset { get; init; }
```

How far `DensityTexture` is shifted through the box, in box units (one per side): change it each frame for fog drifting in the wind.

### DensityTexture

```csharp
public ImageId DensityTexture { get; init; }
```

The 3D texture whose red scales `Density` at each point of the box, stretched across it, as [`World.LoadVolume`](abyss.core.world.md#loadvolume) returns it; none for uniform fog.

### Default

```csharp
public static FogVolume Default { get; }
```

Bevy's own: white, a density of 0.1, absorption and scattering 0.3, asymmetry 0.5, the light untinted.
