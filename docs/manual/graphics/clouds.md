# Clouds

Clouds fill a 3D camera's sky with a band of volumetric clouds. The band curves down with a round world, so it meets the horizon far away. The camera can see it from below, fly through it, or look down on it from above. A mountain that rises into the band stands in front of its clouds.

## Add clouds

1. Select the 3D camera and choose **Add Component ▸ Clouds**.
2. Give the camera a [Sky](cameras.md#sky), or a [Skybox](cameras.md#skybox) with **Lights the Scene** on. The clouds take the light around them from it.
3. Add a **Directional Light** for the sun. The clouds are lit by the brightest [Sun](sun.md) or [Moon](moon.md) the camera sees at their height, so a sun that has set gives way to a moon still up. With neither, the brightest directional light lights them.

The clouds start as fair weather between 1,500 and 4,000 meters, covering a little under half the sky. Only 3D cameras draw clouds.

## Clouds

| Property | Description |
| --- | --- |
| **Coverage** | How much of the sky is cloud, from 0 (clear) to 1 (overcast). |
| **Density** | How thick each cloud is. Higher hides more of what is behind it. |
| **Cloud Type** | From 0 for flat sheets to 1 for towering heaps. |
| **Bottom**, **Top** | Where the band lies, in meters above the world's zero. At most 100,000. |
| **Wind** | Where the wind blows the clouds, in meters a second along X and Z. Their shapes change as they drift. |
| **Shape Size** | How large the billows are, in meters. |
| **Shape Texture** | A [3D texture](textures.md#3d-textures) the billows are made of, from its red. **Built-in** uses the engine's own noise. |
| **Detail Size** | How large the frayed edges are, in meters. |
| **Erosion** | How much the detail frays the edges, from 0 (smooth) to 1. |
| **Detail Texture** | A 3D texture that frays the edges, from its red. **Built-in** uses the engine's own noise. |
| **Weather Size** | How far the weather reaches before it repeats, in meters. |
| **Weather Texture** | An image that says where clouds gather: its red times **Coverage**, stretched over **Weather Size**. **Built-in** varies coverage across the sky by itself. |
| **Color** | Tints the light the clouds scatter. |
| **Silver Lining** | How brightly their edges glow when you look toward the sun. |
| **Shadow Strength** | How dark their shadows on the ground are, from 0 (none) to 1. See [Shadows](#shadows). |
| **Fade Distance** | How far away the clouds have thinned out into the sky, in meters. |
| **Quality** | **Low** marches a sixteenth of the pixels with few steps, a quarter of them each frame in turn, for phones. **Medium** marches a quarter. **High** marches a quarter with twice the steps. |

Each frame marches part of the work and blends it with the frames before. Clouds settle over a few frames after a jump cut, and a change to their settings eases in over a few frames.

To make your own textures, see [Noise textures](textures.md#noise-textures): **Perlin-Cellular** with **Texture Shape** set to **3D** makes billows, and **Cellular** makes detail.

## Light and fog

The sun lights the clouds at its color and **Illuminance**, as it lights the scene. Under a Sky, the clouds' tops take the Sky's **Top** color and their bases its **Horizon** color. Under a Skybox that lights the scene, they take the Skybox's light instead.

A [Sun](sun.md) going **Through the Air** reddens the clouds as it sets, and they stay lit a little after the ground is dark, their tops longest. The Sky's colors around them darken with it (see [Sunset and night](sun.md#sunset-and-night)). Its light shines through the gaps between the clouds in shafts (see [Light shafts](sun.md#light-shafts)).

[Volumetric Fog](cameras.md#volumetric-fog) and transparent objects are drawn over the clouds.

A WebGL2 build draws clouds only where nothing else was drawn when the camera's **MSAA** is on, so a mountain far behind the clouds hides them too, and they cast no shadows. With **MSAA** off, it draws them as everywhere else.

In the editor, the Scene view's **Sky** switch draws the game camera's clouds in the perspective view (see [The sky](../editor/scene-view.md#the-sky)).

## Shadows

The clouds cast shadows on the ground under them. A thick cloud's shadow is darker than a thin one's, and **Shadow Strength** sets how dark a thick one gets. The shadows drift with the clouds. They reach about 10 kilometers around the camera and fade out toward there. They also fade out as the sun sinks toward the horizon, and there are none with no sun.

A shadow darkens all the light on a surface, not only the sun's, so its light from the sky and from other lights dims too. A surface up inside the band is shaded only by the cloud above it. Water, glass and other transparent objects get no shadow. **Quality** also sets how finely the shadows are worked out.

## From code

`World.SetClouds` gives a camera clouds, and `CloudsOf` reads them. Null takes them off. The color is sRGB. `SetClouds` keeps the textures the clouds have, and writes nothing when the clouds are the same, so you can call it every frame.

```csharp
world.SetClouds(camera, CameraClouds.Default with { Coverage = 0.8f, Wind = new Vector2(20f, 4f) });
```

To change the weather over time, tween `Fields.Clouds.Coverage`, `Density`, `CloudType`, `Wind` or `Color`.

```csharp
world.Tween(camera, Fields.Clouds.Coverage, to: 0.95f, seconds: 30f, ease: Ease.InOutSine);
```

A game's executable has clouds only when a scene or prefab it packs has Clouds, or its code calls `SetClouds` (see [Build](../getting-started/build.md)).

## See also

- [Cameras](cameras.md)
- [Lights](lights.md)
- [Textures](textures.md)
- Scripting API: [World](../../api/abyss.core.world.md), [CameraClouds](../../api/abyss.core.cameraclouds.md), [CloudQuality](../../api/abyss.core.cloudquality.md), [Fields.Clouds](../../api/abyss.core.fields.clouds.md)
