# LightSun

Record struct in `Abyss.Core`, from `Abyss.Core`.

A directional light seen in the sky as the sun: a glaring disk where its light comes from, in the sky of every 3D camera with a [`CameraSky`](abyss.core.camerasky.md) that sees the light.

```csharp
public readonly record struct LightSun
```

## Remarks

Hills and buildings hide the disk and its glare, and clouds and volumetric fog cover them. The disk is as bright as the light, far brighter than the sky. A camera with a skybox and no Sky draws none. Laid out as `abyss_core::sun::LightSun`, 12 bytes.

## Constructors

### LightSun

```csharp
public LightSun(float DiskSize, float DiskBrightness, float Glare)
```

A directional light seen in the sky as the sun: a glaring disk where its light comes from, in the sky of every 3D camera with a [`CameraSky`](abyss.core.camerasky.md) that sees the light.

**Parameters**

- `DiskSize`: How wide the disk is across, in degrees: above 0 and at most 90. The real sun is 0.53.
- `DiskBrightness`: How bright the disk is, times the light's own brightness: 0 or more, 0 drawing no disk.
- `Glare`: How bright the glare around the disk is, times the disk's light: 0 or more, 0 drawing none.

Hills and buildings hide the disk and its glare, and clouds and volumetric fog cover them. The disk is as bright as the light, far brighter than the sky. A camera with a skybox and no Sky draws none. Laid out as `abyss_core::sun::LightSun`, 12 bytes.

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

### Default

```csharp
public static LightSun Default { get; }
```

The sun a light is made in the editor: the real sun's size, as bright as its light, glaring.
