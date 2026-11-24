# FogVolume

Record struct in `Abyss.Core`, from `Abyss.Core`.

A box of fog a unit across, placed, turned and sized by its entity's transform, which a camera with [`CameraVolumetricFog`](abyss.core.cameravolumetricfog.md) draws: as thick everywhere, or thicker where a 3D texture's red is brighter. Colors are sRGB with alpha.

```csharp
public readonly record struct FogVolume
```

## Remarks

Laid out as `abyss_core::volumetric::FogVolumeSettings` is, 72 bytes.

## Constructors

### FogVolume

```csharp
public FogVolume(Vector4 Color, float Density, float Absorption, float Scattering, float ScatteringAsymmetry, Vector4 LightTint, float LightIntensity, Vector3 DensityTextureOffset = default, ImageId DensityTexture = default)
```

A box of fog a unit across, placed, turned and sized by its entity's transform, which a camera with [`CameraVolumetricFog`](abyss.core.cameravolumetricfog.md) draws: as thick everywhere, or thicker where a 3D texture's red is brighter. Colors are sRGB with alpha.

**Parameters**

- `Color`: The fog's color, which it shows only where light falls on it.
- `Density`: How thick it is, from 0.
- `Absorption`: How much of the light it absorbs, from 0 to 1: more is darker.
- `Scattering`: How much of the light it scatters, from 0 to 1.
- `ScatteringAsymmetry`: How much of what it scatters goes on toward the camera, between -1 and 1: more makes shafts brighter looking toward the light.
- `LightTint`: A color the light is tinted.
- `LightIntensity`: How much brighter the light is made, from 0; 1 leaves it as it is.
- `DensityTextureOffset`: How far `DensityTexture` is moved through the box, in the box's own units, a side one across: change it each frame for fog drifting on the wind.
- `DensityTexture`: The 3D texture whose red scales `Density` at each point of the box, stretched across it, as [`World.LoadVolume`](abyss.core.world.md#loadvolume) gives it; none for fog as thick everywhere.

Laid out as `abyss_core::volumetric::FogVolumeSettings` is, 72 bytes.

## Properties

### Color

```csharp
public Vector4 Color { get; init; }
```

The fog's color, which it shows only where light falls on it.

### Density

```csharp
public float Density { get; init; }
```

How thick it is, from 0.

### Absorption

```csharp
public float Absorption { get; init; }
```

How much of the light it absorbs, from 0 to 1: more is darker.

### Scattering

```csharp
public float Scattering { get; init; }
```

How much of the light it scatters, from 0 to 1.

### ScatteringAsymmetry

```csharp
public float ScatteringAsymmetry { get; init; }
```

How much of what it scatters goes on toward the camera, between -1 and 1: more makes shafts brighter looking toward the light.

### LightTint

```csharp
public Vector4 LightTint { get; init; }
```

A color the light is tinted.

### LightIntensity

```csharp
public float LightIntensity { get; init; }
```

How much brighter the light is made, from 0; 1 leaves it as it is.

### DensityTextureOffset

```csharp
public Vector3 DensityTextureOffset { get; init; }
```

How far `DensityTexture` is moved through the box, in the box's own units, a side one across: change it each frame for fog drifting on the wind.

### DensityTexture

```csharp
public ImageId DensityTexture { get; init; }
```

The 3D texture whose red scales `Density` at each point of the box, stretched across it, as [`World.LoadVolume`](abyss.core.world.md#loadvolume) gives it; none for fog as thick everywhere.

### Default

```csharp
public static FogVolume Default { get; }
```

Bevy's own: white, a density of 0.1, absorption and scattering 0.3, asymmetry 0.5, the light untinted.
