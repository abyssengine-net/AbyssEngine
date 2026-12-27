# LightSun

Record struct in `Abyss.Core`, from `Abyss.Core`.

A directional light seen in the sky as the sun: a glaring disk where its light comes from, in the sky of every 3D camera with a [`CameraSky`](abyss.core.camerasky.md) that sees the light.

```csharp
public readonly record struct LightSun
```

## Remarks

Hills and buildings hide the disk and its glare, and clouds and volumetric fog cover them. The disk is as bright as the light, far brighter than the sky. A camera with a skybox and no Sky draws none. Through the air, the sun reddens and dims near the horizon and is gone below it, and the scene's light, the sky, the clouds and the fog follow it; the light's color and brightness are the sun's straight overhead. Shafts of its light fan out through gaps in the clouds and around hills and buildings in front of it. A light is a sun or a [moon](abyss.core.lightmoon.md), not both. Laid out as `abyss_core::sun::LightSun`, 20 bytes.

## Constructors

### LightSun

```csharp
public LightSun(float DiskSize, float DiskBrightness, float Glare, bool ThroughTheAir, float Shafts)
```

A directional light seen in the sky as the sun: a glaring disk where its light comes from, in the sky of every 3D camera with a [`CameraSky`](abyss.core.camerasky.md) that sees the light.

**Parameters**

- `DiskSize`: How wide the disk is across, in degrees: above 0 and at most 90. The real sun is 0.53.
- `DiskBrightness`: How bright the disk is, times the light's own brightness: 0 or more, 0 drawing no disk.
- `Glare`: How bright the glare around the disk is, times the disk's light: 0 or more, 0 drawing none.
- `ThroughTheAir`: Whether its light reddens near the horizon and is gone below it.
- `Shafts`: How strong the light shafts around what hides the sun are: 0 or more, 0 drawing none.

Hills and buildings hide the disk and its glare, and clouds and volumetric fog cover them. The disk is as bright as the light, far brighter than the sky. A camera with a skybox and no Sky draws none. Through the air, the sun reddens and dims near the horizon and is gone below it, and the scene's light, the sky, the clouds and the fog follow it; the light's color and brightness are the sun's straight overhead. Shafts of its light fan out through gaps in the clouds and around hills and buildings in front of it. A light is a sun or a [moon](abyss.core.lightmoon.md), not both. Laid out as `abyss_core::sun::LightSun`, 20 bytes.

## Properties

### DiskSize

```csharp
public float DiskSize { get; init; }
```

How wide the disk is across, in degrees: above 0 and at most 90. The real sun is 0.53.

### DiskBrightness

```csharp
public float DiskBrightness { get; init; }
```

How bright the disk is, times the light's own brightness: 0 or more, 0 drawing no disk.

### Glare

```csharp
public float Glare { get; init; }
```

How bright the glare around the disk is, times the disk's light: 0 or more, 0 drawing none.

### ThroughTheAir

```csharp
public bool ThroughTheAir { get; init; }
```

Whether its light reddens near the horizon and is gone below it.

### Shafts

```csharp
public float Shafts { get; init; }
```

How strong the light shafts around what hides the sun are: 0 or more, 0 drawing none.

### Default

```csharp
public static LightSun Default { get; }
```

The sun a light is made in the editor: the real sun's size, as bright as its light, glaring, through the air, with shafts.
