# Lights

Lights shine on what a 3D camera draws. For 2D games, see [2D lights](../2d/lights-2d.md).

## Make a light

Choose **Entity ▸ Light** (also under the Hierarchy's **+**), then one of these:

| Item | Description |
| --- | --- |
| **Directional Light** | The sun. Shines one way everywhere. Made at a downward slant, casting shadows. |
| **Point Light** | A bulb. Shines in every direction out to its range. |
| **Spot Light** | A torch or stage light. Shines in a cone, made pointing down. |

A scene made from the **Basic** template already has a **Directional Light**. A directional light shines along its −Z, so only its rotation matters.

In the Scene panel, click a light's icon to select it. Drag the dots on a point light's sphere or a spot light's cone to change its **Range** or **Outer Angle**. Press Escape while dragging to cancel.

## How strong a light is

Light strength uses physical units. What you see also depends on the camera's **Exposure** (see [Cameras](cameras.md#camera)).

| Light | Strength | Default |
| --- | --- | --- |
| Directional | **Illuminance**, in lux | 10,000 |
| Point, spot | **Intensity**, in lumens | 1,000,000 |

As a guide, 2,000 lux is a bright day and 100 lux is moonlight.

## Directional Light

| Property | Description |
| --- | --- |
| **Color** | The light's color. |
| **Illuminance** | How strong it is, in lux. |
| **Shadow Maps Enabled** | Whether it casts shadows. On for a light made from the menu. |
| **Contact Shadows Enabled** | Whether it casts [contact shadows](#contact-shadows). |
| **Affects Lightmapped Mesh Diffuse** | Whether it lights meshes with a baked Bevy lightmap. Turn it off if the lightmap already holds this light. |
| **Shadow Depth Bias** and **Shadow Normal Bias** | How far shadows are pushed off the surfaces that cast them. See [Shadows](#shadows). |

### Cascade Shadow Config

A directional light draws its shadows into several maps, each covering ground farther from the camera. Near shadows are sharp, and far shadows still show.

| Property | Description |
| --- | --- |
| **Bounds** | Where each map ends, in meters from the camera. On a desktop, four maps reach 150 meters. |
| **Overlap Proportion** | How much each map overlaps the one before, so shadows don't jump between them. |
| **Minimum Distance** | Where the first map starts, in meters from the camera. |

In a browser, a directional light has one map that reaches 64 meters.

## Point Light

| Property | Description |
| --- | --- |
| **Color** | The light's color. |
| **Intensity** | How strong it is, in lumens. |
| **Range** | How far it reaches, in meters. Starts at 20. |
| **Radius** | The size of the bulb, in meters. Softens highlights. 0 is a point. |
| **Shadow Maps Enabled** | Whether it casts shadows. Off by default. |
| **Contact Shadows Enabled** | Whether it casts contact shadows. |
| **Affects Lightmapped Mesh Diffuse** | Whether it lights meshes with a baked Bevy lightmap. |
| **Shadow Depth Bias** and **Shadow Normal Bias** | How far shadows are pushed off the surfaces that cast them. |
| **Shadow Map Near Z** | How close to the light shadows start, in meters. |

## Spot Light

A spot light has a point light's properties and two more:

| Property | Description |
| --- | --- |
| **Outer Angle** | The angle from the middle of the cone to its edge, in radians. 0.785 (a quarter of pi) is 45 degrees, a 90-degree cone. |
| **Inner Angle** | The angle within which the light is at full strength, in radians. Starts at 0. |

The light fades between the two angles. **Inner Angle** can't be wider than **Outer Angle**.

## Shadows

A light casts shadows when **Shadow Maps Enabled** is on. Point and spot lights start with it off, because each shadow-casting light costs time every frame. A point light draws its shadows in six directions.

Each mesh chooses whether it casts and receives shadows, in its [Mesh 3D](meshes-and-materials.md#mesh-3d) component.

If a surface shows stripes or specks of shadow, raise **Shadow Depth Bias** or **Shadow Normal Bias**. If shadows look detached from their objects, lower them.

### Contact Shadows

**Add Component ▸ Contact Shadows** on a camera draws small shadows where things touch, such as a cup on a table, which shadow maps are too coarse to show. A light casts them when its **Contact Shadows Enabled** is on. They cost time on each camera that draws them.

## Ambient lighting

Ambient light lights everything a little, so places no light reaches aren't black. Every camera uses the world's ambient light, white at 80 candela per square meter, unless it has its own.

### Ambient Light

**Add Component ▸ Ambient Light** on a camera gives it its own ambient light:

| Property | Description |
| --- | --- |
| **Color** | The ambient light's color. |
| **Brightness** | How bright it is, in candela per square meter. About 500 for day, 50 for night. Starts at 80. |
| **Affects Lightmapped Meshes** | Whether it lights meshes that have a lightmap. |

A camera whose [Skybox](cameras.md#skybox) lights the scene uses the sky in place of the world's ambient light. An Ambient Light on the camera adds to the sky's light.

From code, `World.SetAmbientLight` sets a camera's ambient light, and null returns it to the world's. `AmbientLightOf` reads it, or returns null. The world's ambient light is Bevy's `GlobalAmbientLight` resource, which your game's [Rust](../concepts/rust.md) can change.

## Layers

A light lights every layer, whichever cameras draw it. A camera's **Culling Mask** only picks what it draws. See [Layers](../scripting/layers.md).

## Change lights from code

`World.SetLight` sets a light's color, in sRGB, and its strength, in lux for a directional light and lumens for the others. `LightOf` reads them back as a `SceneLight`, with its `Kind`. To turn a light, write its `Transform`.

Your code reaches a light by its entity. A system that reads Bevy's `DirectionalLight` finds the sun, and a flow changes it between frames. This plugin runs a day in two minutes:

```csharp
public sealed class DayPlugin : IPlugin
{
    private ulong _sun;
    private ulong _camera;

    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentLayout suns = world.LayoutOf("DirectionalLight");
        ComponentLayout cameras = world.LayoutOf("Camera3d");

        // Finds the sun and the camera.
        schedule.Add("Find the sun", [suns.Read()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                if (chunk.Entities.Length > 0) _sun = chunk.Entities[0];
            }
        });
        schedule.Add("Find the camera", [cameras.Read()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                if (chunk.Entities.Length > 0) _camera = chunk.Entities[0];
            }
        });

        // A day in two minutes: the sun turns, reddens and dims as it sets.
        schedule.AddFlow("Day", async flow =>
        {
            float time = 0f;
            while (true)
            {
                await flow.NextFrame();
                if (_sun == 0 || _camera == 0) continue;

                time += world.Time.DeltaTime / 120f;
                float angle = time * MathF.Tau;
                float height = MathF.Sin(angle);                       // 1 at noon, -1 at midnight
                float day = Math.Clamp(height * 4f, 0f, 1f);

                Quaternion turned = Quaternion.CreateFromYawPitchRoll(0.5f, -angle, 0f);
                world.WriteTransform(_sun, Transform.Identity with
                {
                    RotationX = turned.X, RotationY = turned.Y, RotationZ = turned.Z, RotationW = turned.W,
                });

                Vector3 color = Vector3.Lerp(new Vector3(1f, 0.55f, 0.3f), Vector3.One, day);
                world.SetLight(_sun, color, 2000f * day);
                world.SetAmbientLight(_camera, new AmbientLighting(new Vector3(0.6f, 0.7f, 1f), 50f + (450f * day)));
            }
        });
    }
}
```

These calls do nothing when the light is already as you set it, so you can call them every frame. An entity that isn't a light (or a camera, for ambient light) and a negative strength throw an `AbyssException`. `SetLight` can't change a light's kind.

To darken the sky with the day, see [Sky](cameras.md#sky).

## See also

- [Cameras](cameras.md)
- [Meshes and materials](meshes-and-materials.md)
- [2D lights](../2d/lights-2d.md)
- Scripting API: [World](../../api/abyss.core.world.md), [SceneLight](../../api/abyss.core.scenelight.md), [LightKind](../../api/abyss.core.lightkind.md), [AmbientLighting](../../api/abyss.core.ambientlighting.md)
