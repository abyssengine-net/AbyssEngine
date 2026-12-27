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
| **Shafts** | How strong the light shafts around what hides the sun are. 0 draws none. |

The glare is what makes a disk this small look like the sun. A brighter light glares a little wider. For a wider glow across the sky, raise the alpha of the Sky's **Sun Color**: the Sky glows toward every directional light, a sun or not.

## Sunset and night

With **Through the Air** on, the sun's light crosses the air as real sunlight does. The light's **Color** and **Illuminance** are the sun straight overhead, so a scene lit at noon looks as you set it. Turn the light toward the horizon and:

- the scene's light turns orange, then red, dims as the disk sinks below the horizon, and is gone once all of it has;
- the disk reddens from its bottom up and sinks behind the horizon, and its glare reddens with it;
- the [Sky](cameras.md#sky)'s colors darken from the horizon up and stay lit longest where the sun went down, until they are the night the Sky's **Night** leaves of them;
- the stars come out as the sky gets dark, first away from the sunset, and turn with the sun as you turn it through the day;
- the [clouds](clouds.md) stay lit a little after the ground is dark, high ones longest;
- the [Distance Fog](cameras.md#distance-fog) darkens with the Sky's horizon, down to its night.

A wider **Disk Size** takes longer to set: the light lasts as long as any of the disk shows.

The ambient light stays as it is: lower it at night with `World.SetAmbientLight` (see [Ambient Light](lights.md#ambient-light)). Turn **Through the Air** off for a sun that keeps its color at any height. For a moon in the night sky, see [Moon](moon.md).

## Light shafts

Where hills, buildings or [clouds](clouds.md) hide part of the sky around the sun, its light fans out past their edges in shafts, toward you and across the picture. **Shafts** sets how strong they are, 1 to start with. They take the sun's color, and they are as bright as the sky looks around the sun: a sunset's shafts are dimmer, and a brighter **Sun Color** glow on the Sky makes them brighter. They need no fog. Under [volumetric fog](cameras.md#volumetric-fog) they come from the fog you see, not the clouds it hides.

The shafts are drawn for the light the clouds are lit by, the brightest sun or moon the camera sees, when it is a sun, and only while it is in view or near it: they fade out as it leaves the picture. When the camera turns toward the sun quickly, the shafts brighten over about a second instead of flashing on. An orthographic camera draws none, and neither does a web build for WebGL2 with MSAA on.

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
