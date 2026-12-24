# Lights

Lights shine on what a 3D camera draws. For 2D games, see [2D lights](../2d/lights-2d.md).

## Make a light

Choose **Entity ▸ Light**, then **Directional Light** for the sun, **Point Light** for a bulb that shines in every direction, or **Spot Light** for a cone. A directional light shines along its −Z, so only its rotation matters.

Light strength uses physical units. As a guide, 2,000 lux is a bright day and 100 lux is moonlight. What you see also depends on the camera's **Exposure** (see [Cameras](cameras.md#camera)). A light lights every layer, whichever cameras draw it.

## Directional Light

| Property | Description |
| --- | --- |
| **Color** | The light's color. |
| **Illuminance** | How strong it is, in lux. Starts at 10,000. |
| **Shadow Maps Enabled** | Whether it casts shadows. On for a light made from the menu. |
| **Contact Shadows Enabled** | Whether it casts [contact shadows](#contact-shadows). |
| **Affects Lightmapped Mesh Diffuse** | Whether it lights meshes with a baked Bevy lightmap. |
| **Shadow Depth Bias** and **Shadow Normal Bias** | How far shadows are pushed off the surfaces that cast them. See [Shadows](#shadows). |
| **Volumetric** | Whether it lights [volumetric fog](cameras.md#volumetric-fog). |

To see the sun in the sky, add a [Sun](sun.md) to the light.

### Cascade Shadow Config

A directional light draws its shadows into several maps, each covering ground farther from the camera.

| Property | Description |
| --- | --- |
| **Bounds** | Where each map ends, in meters from the camera. On a desktop, four maps reach 150 meters. In a browser, one map reaches 64 meters. |
| **Overlap Proportion** | How much each map overlaps the one before, so shadows don't jump between them. |
| **Minimum Distance** | Where the first map starts, in meters from the camera. |

## Point Light

A point light has a directional light's properties, with **Intensity** in place of **Illuminance**, and these:

| Property | Description |
| --- | --- |
| **Intensity** | How strong it is, in lumens. Starts at 1,000,000. |
| **Range** | How far it reaches, in meters. Starts at 20. |
| **Radius** | The size of the bulb, in meters. Softens highlights. 0 is a point. |
| **Shadow Map Near Z** | How close to the light shadows start, in meters. |

## Spot Light

A spot light has a point light's properties and two more. The light fades between the two angles.

| Property | Description |
| --- | --- |
| **Outer Angle** | The angle from the middle of the cone to its edge, in radians. 0.785 is a 90-degree cone. |
| **Inner Angle** | The angle within which the light is at full strength, in radians. |

## Shadows

Point and spot lights start with **Shadow Maps Enabled** off, because each shadow-casting light costs time every frame. Each mesh chooses whether it casts and receives shadows, in its [Mesh 3D](meshes-and-materials.md#mesh-3d) component.

If a surface shows stripes or specks of shadow, raise **Shadow Depth Bias** or **Shadow Normal Bias**. If shadows look detached from their objects, lower them.

### Contact Shadows

**Add Component ▸ Contact Shadows** on a camera draws small shadows where things touch, such as a cup on a table. A light casts them when its **Contact Shadows Enabled** is on.

## Ambient Light

Ambient light lights everything a little, so places no light reaches aren't black. Every camera uses the world's ambient light, white at 80 candela per square meter. **Add Component ▸ Ambient Light** on a camera gives it its own.

| Property | Description |
| --- | --- |
| **Color** | The ambient light's color. |
| **Brightness** | How bright it is, in candela per square meter. About 500 for day, 50 for night. |
| **Affects Lightmapped Meshes** | Whether it lights meshes that have a lightmap. |

A camera whose [Skybox](cameras.md#skybox) lights the scene uses the sky in place of the world's ambient light, and its Ambient Light adds to it.

## Change lights from code

Find a light's entity as you find a camera (see [Cameras from code](cameras.md#cameras-from-code)), with Bevy's `DirectionalLight` for the sun. `World.SetLight` sets a light's sRGB color and its strength, and `LightOf` reads them. To turn a light, write its `Transform`. `World.SetAmbientLight` sets a camera's ambient light, and null returns it to the world's. You can call these every frame from a flow.

```csharp
world.SetLight(sun, new Vector3(1f, 0.55f, 0.3f), 2000f);
world.SetAmbientLight(camera, new AmbientLighting(new Vector3(0.6f, 0.7f, 1f), 50f));
```

## See also

- [Cameras](cameras.md)
- [Sun](sun.md)
- [Meshes and materials](meshes-and-materials.md)
- [2D lights](../2d/lights-2d.md)
- Scripting API: [World](../../api/abyss.core.world.md), [SceneLight](../../api/abyss.core.scenelight.md), [LightKind](../../api/abyss.core.lightkind.md), [AmbientLighting](../../api/abyss.core.ambientlighting.md)
