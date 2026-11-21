# Cameras

A camera is an entity that draws the scene from where it is. A sky, fog and effects such as bloom are components you add to the same entity.

## Make a camera

Choose **Entity ▸ Camera**, then one of these:

| Item | Description |
| --- | --- |
| **Camera** | A 3D perspective camera that looks along its −Z. |
| **Camera 2D** | A 2D orthographic camera that shows ten units from bottom to top. |
| **Camera Bounds 2D** | A box a following 2D camera stays inside. See [2D cameras](../2d/cameras-2d.md). |

A scene made from the **Basic** template of **File ▸ New Scene...** already has a **Main Camera**, one unit up and ten back along +Z, looking at the origin. The **2D** template's Main Camera is a 2D camera at the origin. Both carry an Audio Listener (see [Audio sources](../audio/sources.md)).

Move and turn a camera with its Transform. In the Scene panel, click a camera's icon to select it. Drag the dots on its outline to change the field of view, or the size of an orthographic camera. The **Game** panel shows **No cameras rendering** when no camera draws.

To make an existing entity a camera, choose **Add Component ▸ Camera** or **Camera 2D**. An entity can only be one camera.

## Camera

| Property | Description |
| --- | --- |
| **Projection** | **Perspective** draws farther things smaller. **Orthographic** keeps their size. |
| **Field of View** | Perspective only. The view from top to bottom, in degrees, up to 179. Starts at 45. |
| **Size** | Orthographic only. Half the view's height, in world units. Starts at 5. |
| **Clipping Planes** | Where drawing starts (**Near**) and stops (**Far**), in world units from the camera. |
| **Exposure** | Exposure as EV100. Higher is darker. Starts at 9.7. |
| **Culling Mask** | The layers the camera draws. See [Layers](../scripting/layers.md). |
| **Order** | A camera with a higher order draws later, on top. |
| **Is Active** | Whether the camera draws. |
| **Clear Color** | What fills the picture first: **Default** (the game's clear color), **Custom**, or **None** to draw over the camera before it. |
| **MSAA** | Anti-aliasing: **Off**, **Sample 2**, **Sample 4** (the default) or **Sample 8**. |
| **Tonemapping** | How light maps to screen colors. Starts at **Tony Mc Mapface**. |
| **Deband Dither** | **Enabled** adds faint noise that hides banding in gradients. |
| **Color Grading** | 3D only. Exposure, temperature, tint, hue, saturation, contrast, gamma, gain and lift. |

The other **Tonemapping** choices are **None**, **Reinhard**, **Reinhard Luminance**, **ACES Fitted**, **Ag X**, **Somewhat Boring Display Transform**, **Blender Filmic** and **Khronos Pbr Neutral**.

The rest of the section shows Bevy's other camera fields. Grayed fields, such as the aspect ratio, follow the window and aren't saved (see [What a scene saves](../concepts/scenes-and-prefabs.md#what-a-scene-saves-and-what-it-leaves-out)). For a camera that follows a character, see [2D cameras](../2d/cameras-2d.md).

### Several cameras

Cameras draw in **Order**, lowest first. To draw one camera over another, for a minimap or a view model:

1. Give the top camera a higher **Order**.
2. Set its **Clear Color** to **None**.

Lights light every layer, whichever camera draws it.

### Projection from code

`World.SetProjection` sets a camera's projection and `ProjectionOf` reads it. A field of view of 0 makes it orthographic, `Across` world units along the view's shorter side.

```csharp
world.SetProjection(camera, SceneProjection.Perspective(70f, near: 0.05f, far: 1000f));
float degrees = world.ProjectionOf(camera).FieldOfViewDegrees;

world.SetProjection(camera, new SceneProjection(FieldOfView: 0f, Near: -100f, Far: 100f, Across: 20f));
```

A field of view outside 0 to 180, a perspective near plane at or behind the camera, or a far plane that isn't past the near one throws an `AbyssException`. To get `camera`, see [Cameras from code](#cameras-from-code).

## Sky

**Add Component ▸ Sky** draws a sky behind everything the camera sees. It blends three colors by height and can glow toward the sun.

| Property | Description |
| --- | --- |
| **Top** | The color straight up. |
| **Horizon** | The color at the horizon. Give the fog this color to fade the distance into the sky. |
| **Bottom** | The color straight down. |
| **Horizon Reach** | How far the horizon color reaches up and down, from 1 to 90 degrees. |
| **Sun Color** | The glow toward a directional light. Alpha is its strength. |
| **Sun Exponent** | How tight the glow is. Higher is smaller. |

The glow faces each of the first four directional lights. The sky is tonemapped like materials, so it matches a fog of the horizon color.

From code, `World.SetSky` sets the sky and `SkyOf` reads it. Null removes it. Colors are sRGB.

```csharp
world.SetSky(camera, CameraSky.Gradient(
    top: new Vector3(0.25f, 0.47f, 0.86f),
    horizon: new Vector3(0.68f, 0.81f, 0.95f),
    bottom: new Vector3(0.32f, 0.34f, 0.38f)));
```

`CameraSky.Gradient` has no glow. The full `CameraSky` adds `SunColor` and `SunExponent`.

## Skybox

**Add Component ▸ Skybox** draws a cubemap behind everything the camera sees, and can light the scene with it. First set the image's **Texture Type** to **Cubemap** (see [Cubemaps](textures.md#cubemaps)).

| Property | Description |
| --- | --- |
| **Image** | The cubemap. |
| **Brightness** | How bright the sky is, in candela per square meter. About 1,000 for a clear day. |
| **Turn** | Rotation about the up axis, in degrees. |
| **Lights the Scene** | Lights and reflects the sky on surfaces. On by default. |
| **Light Intensity** | How strong that light is, in candela per square meter. About 900 beside a sky at 1,000. |

With **Lights the Scene** on, the sky's light replaces the world's ambient light for this camera. It casts no shadows, so add a **Directional Light** turned to match the sun.

A camera can have a Sky or a Skybox, but not both. Only 3D cameras draw them. The Scene view shows the sky while its **Sky** button is on (see [The sky](../editor/scene-view.md#the-sky)).

From code, `LoadCubemap` loads a file as a cubemap, with its own id. `World.SetSkybox` sets the skybox and `SkyboxOf` reads it. Null removes it.

```csharp
ImageId day = flow.Assets.LoadCubemap(Addresses.Skies.Day);
world.SetSkybox(camera, new CameraSkybox(day, Brightness: 1000f, Turn: 30f, LightsScene: true, LightIntensity: 900f));
```

A cubemap only your code loads must be addressable to be in a build (see [Addresses and labels](../concepts/assets.md#addresses-and-labels)).

## Distance Fog

**Add Component ▸ Distance Fog** fades what the camera draws toward a color with distance, for haze, water, or to hide where the world ends.

| Property | Description |
| --- | --- |
| **Color** | The fog color. Alpha is how thick it gets. |
| **Directional Light Color** | A glow toward a directional light. Clear for none. |
| **Directional Light Exponent** | How tight the glow is. Higher is smaller. |
| **Falloff** | **Linear**, **Exponential**, **Exponential Squared** or **Atmospheric**. |

**Linear** fog goes from **Start** to full at **End**, in meters. **Exponential** thickens by a **Density**, for haze. **Exponential Squared** stays clear near the camera, for mist and water. **Atmospheric** uses Bevy's extinction and inscattering colors.

From code, use `World.SetFog` and `FogOf`. Null clears the fog. Colors are sRGB, so a sky and a fog with the same numbers match.

```csharp
var haze = new Vector4(0.68f, 0.81f, 0.95f, 1f);
var water = new Vector4(0.1f, 0.3f, 0.5f, 1f);

world.SetFog(camera, CameraFog.Linear(haze, start: 75f, end: 124f));
world.SetFog(camera, CameraFog.Exponential(water, density: 0.15f, squared: true));   // under water
world.SetFog(camera, null);                                                          // no fog
```

The full `CameraFog` also takes `SunColor` and `SunExponent`.

To set the game's clear color, call `world.SetClearColor(r, g, b)` with sRGB values from 0 to 1.

## Effects after the scene

Each post-processing effect is a component you add to the camera with **Add Component**.

### HDR

**HDR** makes the camera draw in high dynamic range, where a pixel can be brighter than white. Bloom and Auto Exposure add it for you. Removing them leaves HDR on.

### Bloom

Bright areas glow, as in a lens. In HDR with a **Threshold** of 1, only what is brighter than white glows.

| Property | Description |
| --- | --- |
| **Intensity** | How strong the glow is. Starts at 0.15. |
| **Low Frequency Boost** | Extra glow on the widest spread. |
| **Low Frequency Boost Curvature** | How fast that boost falls off. |
| **High Pass Frequency** | How much of the narrowest spread to keep, from 0 to 1. |
| **Prefilter** | **Threshold**, how bright a pixel must be to glow, and **Threshold Softness**. |
| **Composite Mode** | **Energy Conserving** or **Additive**. |
| **Max Mip Dimension** | The largest size the glow spreads over, in pixels. Larger costs more. |
| **Scale** | How far it spreads across and up. Wider across makes a lens streak. |

From code, use `World.SetBloom` and `BloomOf`. `CameraBloom` has Bevy's presets `Natural` (the default), `OldSchool`, `Anamorphic` and `ScreenBlur`, which blurs the game behind a menu. Null removes the bloom.

```csharp
world.SetBloom(camera, CameraBloom.Natural with { Threshold = 1f, ThresholdSoftness = 0.2f, Intensity = 0.3f });
```

### Depth Of Field

Things at the focal distance are sharp and the rest blurs. A lower f-number blurs more. It works on perspective cameras.

| Property | Description |
| --- | --- |
| **Mode** | **Gaussian** (the default) or **Bokeh**, which turns bright points into discs and costs more. |
| **Focal Distance** | The distance that is sharp, in meters. |
| **Sensor Height** | The sensor height in meters, which sets the focal length. |
| **Aperture F Stops** | The lens f-number. |
| **Max Circle Of Confusion Diameter** | The widest blur, in pixels. |
| **Max Depth** | The farthest distance, in meters. Starts at infinity. |

From code, use `World.SetDepthOfField` and `DepthOfFieldOf`. Set it every frame to follow what the player looks at.

```csharp
world.SetDepthOfField(camera, CameraDepthOfField.Focused(distance: 6f, fStops: 0.5f, mode: DepthOfFieldMode.Bokeh));
```

### Motion Blur

Blurs what moves across the picture.

| Property | Description |
| --- | --- |
| **Shutter Angle** | How much of a frame the shutter is open. Starts at 0.5. Lower blurs less. |
| **Samples** | How many steps make up the blur. |

### Chromatic Aberration

Splits colors apart toward the edges of the picture.

| Property | Description |
| --- | --- |
| **Intensity** | The size of the color fringes, as a fraction of the window. |
| **Max Samples** | The most samples taken. More is smoother and slower. |

### Vignette

Darkens the picture toward its edges.

| Property | Description |
| --- | --- |
| **Intensity** | How dark it gets, from 0 to 1. |
| **Radius** | The size of the clear middle. |
| **Smoothness** | How soft the edge is. |
| **Roundness** | The shape. 1 is a circle. |
| **Center** | Where the middle is, from 0 to 1 on each axis. |
| **Edge Compensation** | How closely the shape fits the screen, from 0 to 1. |
| **Color** | The color it darkens to. |

### Auto Exposure

Brightens and darkens the picture as an eye adjusts. **Speed Brighten** and **Speed Darken** set how fast, in f-stops per second. It needs HDR and adds it.

## Cameras from code

Your code reaches a camera by its entity. A system that reads Bevy's `Camera3d`, or `Camera2d` in a 2D game, finds it. Setting a sky, fog or effect can add a component, so do it from a flow (see [Code that is not a system](../concepts/csharp.md#code-that-is-not-a-system)):

```csharp
public sealed class WeatherPlugin : IPlugin
{
    private ulong _camera;

    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentLayout cameras = world.LayoutOf("Camera3d");

        // Finds the scene's camera.
        schedule.Add("Find the camera", [cameras.Read()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                if (chunk.Entities.Length > 0)
                {
                    _camera = chunk.Entities[0];
                }
            }
        });

        // Changes it between frames.
        schedule.AddFlow("Weather", async flow =>
        {
            var haze = new Vector4(0.68f, 0.81f, 0.95f, 1f);
            while (true)
            {
                await flow.NextFrame();
                if (_camera != 0)
                {
                    world.SetFog(_camera, CameraFog.Linear(haze, start: 60f, end: 120f));
                    world.SetBloom(_camera, CameraBloom.Natural);
                }
            }
        });
    }
}
```

Each setter does nothing when the camera already has what you give it, so you can call it every frame. A value it can't take, such as a negative intensity, throws an `AbyssException`.

### Shake a camera

`world.Cameras.Shake` shakes a camera up to `strength` world units, fading over `seconds` (0.4 by default):

```csharp
world.Cameras.Shake(camera, strength: 0.3f, seconds: 0.3f);
```

The shake moves along world X and Y, so it suits a 2D camera or a 3D one looking along Z. A stronger shake replaces a running one. A Pixel Perfect Camera shakes by whole art pixels (see [2D cameras](../2d/cameras-2d.md)).

### What is under the pointer

`world.ScreenRay(camera, point)` gives the `Ray3D` through a screen point, in logical pixels from the top left, as `context.Input.Pointer` gives it. Cast it into the world to find what is under the pointer, here with [Physics 3D](../physics-3d/queries.md#raycasts):

```csharp
if (context.Input.Pointer is Vector2 pointer
    && world.ScreenRay(camera, pointer) is { } ray
    && world.Services.Get<Physics3D>().Raycast(ray.Origin, ray.Direction, 100f) is { } hit)
{
    // hit.Entity is the body under the pointer
}
```

`ScreenRay` is null where the camera sees nothing through the point, or hasn't drawn yet. `world.WorldToScreen(camera, point)` goes the other way, for a label that follows something.

## Notes

- Without HDR, fog is tonemapped but the clear color isn't, so a fog of the clear color looks darker than the background. Use a [Sky](#sky) of that color, or set **Tonemapping** to **None**.
- A Skybox draws nothing until its cubemap has imported. The log says why.
- Depth of Field and Auto Exposure aren't drawn in the WebGL2 version of a web build (see [Build for the web](../getting-started/build.md#build-for-the-web)).
- Bevy's Lens Distortion isn't in **Add Component**. Your game's Rust can add it.

## See also

- [Lights](lights.md)
- [Textures](textures.md)
- [2D cameras](../2d/cameras-2d.md)
- Scripting API: [World](../../api/abyss.core.world.md), [SceneProjection](../../api/abyss.core.sceneprojection.md), [CameraSky](../../api/abyss.core.camerasky.md), [CameraSkybox](../../api/abyss.core.cameraskybox.md), [CameraFog](../../api/abyss.core.camerafog.md), [FogFalloff](../../api/abyss.core.fogfalloff.md), [CameraBloom](../../api/abyss.core.camerabloom.md), [BloomComposite](../../api/abyss.core.bloomcomposite.md), [CameraDepthOfField](../../api/abyss.core.cameradepthoffield.md), [DepthOfFieldMode](../../api/abyss.core.depthoffieldmode.md), [WorldCameras](../../api/abyss.core.worldcameras.md), [LayerMask](../../api/abyss.core.layermask.md), [Ray3D](../../api/abyss.core.ray3d.md)
