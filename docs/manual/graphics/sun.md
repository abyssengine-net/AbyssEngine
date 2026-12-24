# Sun

A Sun on a directional light draws the sun in the sky: a glaring disk where the light comes from, as bright as the light. Hills and buildings hide it, and [clouds](clouds.md) and [volumetric fog](cameras.md#volumetric-fog) drift in front of it.

## Add the sun

1. Give the 3D camera a [Sky](cameras.md#sky).
2. Select the **Directional Light** and choose **Add Component ▸ Sun**.

A disk appears in the sky where the light comes from, behind the way the light shines. Turn the light to move it. Only a directional light can be a sun. A camera with a [Skybox](cameras.md#skybox) and no Sky draws no disk, because a skybox's picture has its own sun.

| Property | Description |
| --- | --- |
| **Disk Size** | How wide the disk is across, in degrees. The real sun is 0.53. |
| **Disk Brightness** | How bright the disk is, times the light's own brightness. 0 draws no disk. |
| **Glare** | How bright the glare around the disk is. 0 draws none. |
| **Through the Air** | Whether the light reddens near the horizon and is gone below it. On to start with. |

The glare is what makes a disk this small look like the sun. A brighter light glares a little wider. For a wider glow across the sky, raise the alpha of the Sky's **Sun Color**: the Sky glows toward every directional light, a sun or not.

## Sunset and night

With **Through the Air** on, the sun's light crosses the air as real sunlight does. The light's **Color** and **Illuminance** are the sun straight overhead, so a scene lit at noon looks as you set it. Turn the light toward the horizon and:

- the scene's light turns orange, then red, and is gone once the sun is below the horizon;
- the disk and its glare redden with it;
- the [Sky](cameras.md#sky)'s colors darken from the horizon up, stay lit longest where the sun went down, and are dark at night;
- the [clouds](clouds.md) stay lit a little after the ground is dark, high ones longest;
- the [Distance Fog](cameras.md#distance-fog) darkens with the Sky's horizon.

The ambient light stays as it is: lower it at night with `World.SetAmbientLight` (see [Ambient Light](lights.md#ambient-light)). Turn **Through the Air** off for a sun that keeps its color at any height.

## From code

`World.SetSun` makes a directional light a sun, and null makes it no sun. `SunOf` reads it back. You can call these every frame.

```csharp
world.SetSun(light, LightSun.Default with { DiskSize = 1.5f });
```

## See also

- [Lights](lights.md)
- [Cameras](cameras.md)
- [Clouds](clouds.md)
- Scripting API: [World](../../api/abyss.core.world.md), [LightSun](../../api/abyss.core.lightsun.md)
