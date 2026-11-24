# FogVolume

Record struct in `Abyss.Core`, from `Abyss.Core`.

A box of fog a unit across, placed, turned and sized by its entity's transform, which a camera with [`CameraVolumetricFog`](abyss.core.cameravolumetricfog.md) draws. Colors are sRGB with alpha.

```csharp
public readonly record struct FogVolume
```

## Remarks

Laid out as `abyss_core::volumetric::FogVolumeSettings` is, 52 bytes.

## Constructors

### FogVolume

```csharp
public FogVolume(Vector4 Color, float Density, float Absorption, float Scattering, float ScatteringAsymmetry, Vector4 LightTint, float LightIntensity)
```

A box of fog a unit across, placed, turned and sized by its entity's transform, which a camera with [`CameraVolumetricFog`](abyss.core.cameravolumetricfog.md) draws. Colors are sRGB with alpha.

**Parameters**

- `Color`: The fog's color, which it shows only where light falls on it.
- `Density`: How thick it is, from 0.
- `Absorption`: How much of the light it absorbs, from 0 to 1: more is darker.
- `Scattering`: How much of the light it scatters, from 0 to 1.
- `ScatteringAsymmetry`: How much of what it scatters goes on toward the camera, between -1 and 1: more makes shafts brighter looking toward the light.
- `LightTint`: A color the light is tinted.
- `LightIntensity`: How much brighter the light is made, from 0; 1 leaves it as it is.

Laid out as `abyss_core::volumetric::FogVolumeSettings` is, 52 bytes.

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

### Default

```csharp
public static FogVolume Default { get; }
```

Bevy's own: white, a density of 0.1, absorption and scattering 0.3, asymmetry 0.5, the light untinted.
