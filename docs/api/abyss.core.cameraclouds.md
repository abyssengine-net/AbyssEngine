# CameraClouds

Record struct in `Abyss.Core`, from `Abyss.Core`.

A band of volumetric clouds a 3D camera sees in its sky, between two altitudes over a world as curved as the Earth: from below, inside or above, lit by the brightest directional light it sees and by the sky around them, drifting with the wind.

```csharp
public readonly record struct CameraClouds
```

## Remarks

The textures the clouds are made of are kept as they are: a camera's own 3D noise or weather texture is chosen in the Inspector. The color is sRGB. Laid out as `abyss_core::clouds::CameraClouds`, 72 bytes.

## Constructors

### CameraClouds

```csharp
public CameraClouds(float Coverage, float Density, float CloudType, float Bottom, float Top, Vector2 Wind, float ShapeSize, float DetailSize, float Erosion, float WeatherSize, Vector3 Color, float SilverLining, float ShadowStrength, float FadeDistance, CloudQuality Quality)
```

A band of volumetric clouds a 3D camera sees in its sky, between two altitudes over a world as curved as the Earth: from below, inside or above, lit by the brightest directional light it sees and by the sky around them, drifting with the wind.

**Parameters**

- `Coverage`: How much of the sky is cloud, from 0 (clear) to 1 (overcast).
- `Density`: How thick each cloud is: 1 a fair-weather cloud, higher hiding more of what is behind it; above 0.
- `CloudType`: What the clouds are like, from 0 (flat sheets) to 1 (towering heaps).
- `Bottom`: The band's bottom, in meters above the world's zero; 0 or more.
- `Top`: The band's top, in meters above the world's zero: above the bottom, and at most 100,000.
- `Wind`: Where the wind blows the clouds, in meters a second along X and Z.
- `ShapeSize`: How large the billows are, in meters before the shape noise repeats; above 0.
- `DetailSize`: How large the frayed edges are, in meters before the detail noise repeats; above 0.
- `Erosion`: How much the detail noise frays the edges, from 0 (smooth) to 1.
- `WeatherSize`: How far the weather reaches before it repeats, in meters: where clouds gather and where the sky is clear; above 0.
- `Color`: The clouds' color, tinting the light they scatter.
- `SilverLining`: How brightly their edges glow looking toward the sun, from 0 to 1.
- `ShadowStrength`: How dark their shadows on the ground are, from 0 (none) to 1 (as dark as the cloud above is thick).
- `FadeDistance`: How far away the clouds have thinned out into the sky, in meters; above 0.
- `Quality`: How many pixels and steps they are drawn with.

The textures the clouds are made of are kept as they are: a camera's own 3D noise or weather texture is chosen in the Inspector. The color is sRGB. Laid out as `abyss_core::clouds::CameraClouds`, 72 bytes.

## Properties

### Coverage

```csharp
public float Coverage { get; init; }
```

How much of the sky is cloud, from 0 (clear) to 1 (overcast).

### Density

```csharp
public float Density { get; init; }
```

How thick each cloud is: 1 a fair-weather cloud, higher hiding more of what is behind it; above 0.

### CloudType

```csharp
public float CloudType { get; init; }
```

What the clouds are like, from 0 (flat sheets) to 1 (towering heaps).

### Bottom

```csharp
public float Bottom { get; init; }
```

The band's bottom, in meters above the world's zero; 0 or more.

### Top

```csharp
public float Top { get; init; }
```

The band's top, in meters above the world's zero: above the bottom, and at most 100,000.

### Wind

```csharp
public Vector2 Wind { get; init; }
```

Where the wind blows the clouds, in meters a second along X and Z.

### ShapeSize

```csharp
public float ShapeSize { get; init; }
```

How large the billows are, in meters before the shape noise repeats; above 0.

### DetailSize

```csharp
public float DetailSize { get; init; }
```

How large the frayed edges are, in meters before the detail noise repeats; above 0.

### Erosion

```csharp
public float Erosion { get; init; }
```

How much the detail noise frays the edges, from 0 (smooth) to 1.

### WeatherSize

```csharp
public float WeatherSize { get; init; }
```

How far the weather reaches before it repeats, in meters: where clouds gather and where the sky is clear; above 0.

### Color

```csharp
public Vector3 Color { get; init; }
```

The clouds' color, tinting the light they scatter.

### SilverLining

```csharp
public float SilverLining { get; init; }
```

How brightly their edges glow looking toward the sun, from 0 to 1.

### ShadowStrength

```csharp
public float ShadowStrength { get; init; }
```

How dark their shadows on the ground are, from 0 (none) to 1 (as dark as the cloud above is thick).

### FadeDistance

```csharp
public float FadeDistance { get; init; }
```

How far away the clouds have thinned out into the sky, in meters; above 0.

### Quality

```csharp
public CloudQuality Quality { get; init; }
```

How many pixels and steps they are drawn with.

### Default

```csharp
public static CameraClouds Default { get; }
```

The clouds a camera is given in the editor: fair-weather heaps from 1,500 to 4,000 meters, a little under half the sky.
