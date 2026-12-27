# LightMoon

Record struct in `Abyss.Core`, from `Abyss.Core`.

A directional light seen in the sky as the moon: a disk where its light comes from, lit as the brightest sun lights it, in the sky of every 3D camera with a [`CameraSky`](abyss.core.camerasky.md) that sees the light.

```csharp
public readonly record struct LightMoon
```

## Remarks

The disk is drawn as the sky's colors are, not by the camera's exposure, and only where it is brighter than the sky: pale by day, bright at night, its dark part faint and hiding the stars. It is drawn in its own [`LightMoon.Color`](abyss.core.lightmoon.md#color); the light's color lights the scene alone, so a white moon may light the night blue. A moon opposite the brightest sun is full, one beside it new; with no sun it is full. The scene is lit by the light times how much of the moon is lit, so the light's brightness is the full moon's. Through the air, it reddens and dims near the horizon and is gone below it. A light is a sun or a moon, not both.

## Constructors

### LightMoon

```csharp
public LightMoon(float DiskSize, float DiskBrightness, Vector3 Color, bool ThroughTheAir)
```

A directional light seen in the sky as the moon: a disk where its light comes from, lit as the brightest sun lights it, in the sky of every 3D camera with a [`CameraSky`](abyss.core.camerasky.md) that sees the light.

**Parameters**

- `DiskSize`: How wide the disk is across, in degrees: above 0 and at most 90. The real moon is 0.52.
- `DiskBrightness`: How bright the disk's lit part is, in its `Color`, as the sky's colors are drawn: 0 or more, 0 drawing no disk.
- `Color`: The disk's color, sRGB: white for the real moon's.
- `ThroughTheAir`: Whether its light reddens near the horizon and is gone below it.

The disk is drawn as the sky's colors are, not by the camera's exposure, and only where it is brighter than the sky: pale by day, bright at night, its dark part faint and hiding the stars. It is drawn in its own [`LightMoon.Color`](abyss.core.lightmoon.md#color); the light's color lights the scene alone, so a white moon may light the night blue. A moon opposite the brightest sun is full, one beside it new; with no sun it is full. The scene is lit by the light times how much of the moon is lit, so the light's brightness is the full moon's. Through the air, it reddens and dims near the horizon and is gone below it. A light is a sun or a moon, not both.

## Properties

### DiskSize

```csharp
public float DiskSize { get; init; }
```

How wide the disk is across, in degrees: above 0 and at most 90. The real moon is 0.52.

### DiskBrightness

```csharp
public float DiskBrightness { get; init; }
```

How bright the disk's lit part is, in its `Color`, as the sky's colors are drawn: 0 or more, 0 drawing no disk.

### Color

```csharp
public Vector3 Color { get; init; }
```

The disk's color, sRGB: white for the real moon's.

### ThroughTheAir

```csharp
public bool ThroughTheAir { get; init; }
```

Whether its light reddens near the horizon and is gone below it.

### Default

```csharp
public static LightMoon Default { get; }
```

The moon a light is made in the editor: the real moon's size, white and twice as bright as white, through the air.
