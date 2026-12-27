# Moon

A Moon on a directional light draws the moon in the sky: a disk where the light comes from, lit by the sun. Hills and buildings hide it, and [clouds](clouds.md) drift in front of it.

## Add the moon

1. Give the 3D camera a [Sky](cameras.md#sky).
2. Add a second **Directional Light** for the moon, and choose **Add Component ▸ Moon** on it.

A disk appears in the sky where the light comes from, behind the way the light shines. Turn the light to move it. Only a directional light can be a moon, and a light is a [Sun](sun.md) or a Moon, not both.

| Property | Description |
| --- | --- |
| **Disk Size** | How wide the disk is across, in degrees. The real moon is 0.52. |
| **Disk Brightness** | How bright the lit part is, in its **Color**. 0 draws no disk. |
| **Color** | The disk's color, white to start with. The light's own **Color** lights the scene, so a white moon can light the night blue. |
| **Through the Air** | Whether the light reddens near the horizon and is gone below it. On to start with. |

The disk is drawn as the Sky's colors are, so it shows at any exposure: pale against the blue by day, bright at night. Its dark part shows the sky behind it and hides the stars there. Clouds in front of it hide it as they hide the sky.

Its surface has darker seas and craters, which turn as the light turns. Near the line between light and dark, the craters' rims cast shadows.

## Phases

The brightest sun lights the moon, even from below the horizon, and every camera shows the same phase. A moon opposite the sun is full, one at a right angle to it is half lit, and one toward the sun is new. With no sun, it is full.

The moon lights the scene by its light's **Illuminance** times how much of it is lit, so set **Illuminance** for a full moon. Once the sun is down, the [clouds](clouds.md) are lit by the moon.

## From code

`World.SetMoon` makes a directional light a moon. Null makes it none.

```csharp
world.SetMoon(moonLight, LightMoon.Default with { DiskSize = 1f, Color = new Vector3(1f, 0.95f, 0.85f) });
```
