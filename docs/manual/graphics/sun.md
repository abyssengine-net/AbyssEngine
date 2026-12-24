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

The glare is what makes a disk this small look like the sun. A brighter light glares a little wider. For a wider glow across the sky, raise the alpha of the Sky's **Sun Color**: the Sky glows toward every directional light, a sun or not.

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
