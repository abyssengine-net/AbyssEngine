# Cameras

A camera is an entity that draws the scene from where it is. A sky, fog and effects such as bloom are components you add to the same entity.

## Make a camera

Choose **Entity ▸ Camera**, then **Camera** for a 3D perspective camera that looks along its −Z, or **Camera 2D** for a 2D orthographic camera that shows ten units from bottom to top. A scene made from the **Basic** or **2D** template already has a **Main Camera**. For first-person and third-person views and cameras that move between shots, see [Camera shots](camera-shots.md). For **Camera Bounds 2D** and following cameras, see [2D cameras](../2d/cameras-2d.md).

To make an existing entity a camera, choose **Add Component ▸ Camera** or **Camera 2D**. An entity can only be one camera.

## Camera

| Property | Description |
| --- | --- |
| **Projection** | **Perspective** draws farther things smaller. **Orthographic** keeps their size. |
| **Field of View** | Perspective only. The view's height, in degrees. |
| **Size** | Orthographic only. Half the view's height, in world units. |
| **Clipping Planes** | Where drawing starts (**Near**) and stops (**Far**), in world units. |
| **Exposure** | Exposure as EV100. Higher is darker. |
| **Culling Mask** | The layers the camera draws. See [Layers](../scripting/layers.md). |
| **Order** | A camera with a higher order draws later, on top. |
| **Is Active** | Whether the camera draws. |
| **Clear Color** | What fills the picture first. **None** draws over the camera before it. |
| **MSAA** | Anti-aliasing samples. |
| **Tonemapping** | How light maps to screen colors. |
| **Deband Dither** | Adds faint noise that hides banding in gradients. |
| **Color Grading** | 3D only. Exposure, temperature, tint, hue, saturation, contrast, gamma, gain and lift. |

### Several cameras

To draw one camera over another, for a minimap or a view model:

1. Give the top camera a higher **Order**.
2. Set its **Clear Color** to **None**.

To draw a camera into a picture that a material or a UI image shows, such as a security monitor, see [Render textures](render-textures.md).

### Projection from code

`World.SetProjection` sets a camera's projection and `ProjectionOf` reads it. A field of view of 0 makes it orthographic, `Across` world units along the view's shorter side. To get `camera`, see [Cameras from code](#cameras-from-code).

```csharp
world.SetProjection(camera, SceneProjection.Perspective(70f, near: 0.05f, far: 1000f));
```

## Sky

**Add Component ▸ Sky** draws a sky of three colors behind everything the camera sees.

| Property | Description |
| --- | --- |
| **Top**, **Horizon**, **Bottom** | The colors straight up, at the horizon and straight down. |
| **Horizon Reach** | How far the horizon color reaches up and down, in degrees. |
| **Sun Color** | The glow toward a directional light. Alpha is its strength. |
| **Sun Exponent** | How tight the glow is. Higher is smaller. |
| **Night** | How much of the colors is left at night, when no sunlight reaches the air. Black for a black night. |
| **Stars** | How bright the stars are at night. 0 draws none. |

To draw the sun's disk in the sky, add a [Sun](sun.md) to the directional light. Pick the colors for a high sun: a Sun going **Through the Air** darkens and warms them as it sets, down to the colors times **Night** (see [Sunset and night](sun.md#sunset-and-night)).

From code, `World.SetSky` sets the sky, in sRGB colors. Null removes it.

```csharp
world.SetSky(camera, CameraSky.Gradient(top: new Vector3(0.25f, 0.47f, 0.86f), horizon: new Vector3(0.68f, 0.81f, 0.95f), bottom: new Vector3(0.32f, 0.34f, 0.38f)));
```

## Skybox

**Add Component ▸ Skybox** draws a cubemap behind everything the camera sees, and can light the scene with it. First set the image's **Texture Type** to **Cubemap** (see [Cubemaps](textures.md#cubemaps)).

| Property | Description |
| --- | --- |
| **Image** | The cubemap. |
| **Brightness** | How bright the sky is, in candela per square meter. About 1,000 for a clear day. |
| **Turn** | Rotation about the up axis, in degrees. |
| **Lights the Scene** | Lights and reflects the sky on surfaces, in place of the world's ambient light. |
| **Light Intensity** | How strong that light is. |

The sky's light casts no shadows, so add a **Directional Light** turned to match the sun. A camera can have a Sky or a Skybox, but not both. Only 3D cameras draw them.

For clouds in either sky, add [Clouds](clouds.md) to the camera.

From code, `LoadCubemap` loads a cubemap and `World.SetSkybox` sets the skybox. A cubemap only your code loads must be addressable to be in a build (see [Addresses and labels](../concepts/assets.md#addresses-and-labels)).

```csharp
ImageId day = flow.Assets.LoadCubemap(Addresses.Skies.Day);
world.SetSkybox(camera, new CameraSkybox(day, Brightness: 1000f, Turn: 30f, LightsScene: true, LightIntensity: 900f));
```

## Distance Fog

**Add Component ▸ Distance Fog** fades what the camera draws toward a color with distance, for haze, water, or to hide where the world ends.

| Property | Description |
| --- | --- |
| **Color** | The fog color. Alpha is how thick it gets. |
| **Directional Light Color** | A glow toward a directional light. Clear for none. |
| **Directional Light Exponent** | How tight the glow is. Higher is smaller. |
| **Falloff** | **Linear** from **Start** to **End**, **Exponential** by a **Density**, **Exponential Squared** for mist and water, or **Atmospheric**. |

Under a [Sky](#sky) whose sun sets through the air, the fog's color darkens as the Sky's horizon does (see [Sunset and night](sun.md#sunset-and-night)).

Without HDR, a fog of the clear color looks darker than the background, so use a [Sky](#sky) of that color. To set the clear color, call `world.SetClearColor(r, g, b)`.

From code, use `World.SetFog` and `FogOf`. Null clears the fog. Colors are sRGB.

```csharp
world.SetFog(camera, CameraFog.Linear(new Vector4(0.68f, 0.81f, 0.95f, 1f), start: 75f, end: 124f));
```

## Volumetric Fog

**Add Component ▸ Volumetric Fog** makes a 3D camera draw fog that has depth: thick inside [fog volumes](#fog-volume), and lit in shafts by the lights you choose. It costs more than Distance Fog.

1. Add **Volumetric Fog** to the camera.
2. Choose **Entity ▸ Effects ▸ Fog Volume**, and scale the box to the area the fog fills.
3. Turn on **Volumetric** on the Directional Light. A light made from the menu already has **Shadow Maps Enabled**.

| Property | Description |
| --- | --- |
| **Ambient Color** | The color of the light that lights the fog from all around. |
| **Ambient Intensity** | How bright that light is. Raise it for fog that shows in the shade. |
| **Jitter** | How far each ray starts off at random, in meters. With temporal antialiasing, it smooths banding. |
| **Step Count** | How many steps each ray takes through the fog, 64 to start. More is smoother and slower. |

A web build draws volumetric fog only with WebGPU. A WebGL2 build draws none.

### Fog Volume

A Fog Volume is a box of fog. Its size is its scale, so a scale of 10 makes a box 10 meters across. The Scene view draws its edges when you select it.

| Property | Description |
| --- | --- |
| **Fog Color** | The fog's color. It shows only where light falls on the fog. |
| **Density Factor** | How thick the fog is. |
| **Density Texture** | A [3D texture](textures.md#3d-textures), stretched across the box. The fog is thicker where its red is brighter. |
| **Density Texture Offset** | Moves the texture through the box, in the box's own units. Change it every frame to make the fog drift. |
| **Absorption** | How much light the fog absorbs, from 0 to 1. Higher is darker. |
| **Scattering** | How much light the fog scatters, from 0 to 1. |
| **Scattering Asymmetry** | From -1 to 1. Higher makes shafts brighter when you look toward the light. |
| **Light Tint** | A color for the light in the fog. |
| **Light Intensity** | Makes the light in the fog brighter or darker. 1 leaves it as it is. |

### Volumetric lights

**Volumetric** on a Directional, Point or Spot Light makes it light the fog. With **Shadow Maps Enabled**, its light falls in shafts where its shadows fall. The fog shows only while at least one light is volumetric. From code, add Bevy's `VolumetricLight` component to the light.

From code, use `World.SetVolumetricFog` and `VolumetricFogOf` for a camera, and `World.SetFogVolume` and `FogVolumeOf` for a box of fog. Null takes it off. Colors are sRGB. `World.LoadVolume` loads a 3D texture for **Density Texture**.

```csharp
world.SetVolumetricFog(camera, CameraVolumetricFog.Default with { StepCount = 96 });
ImageId smoke = world.LoadVolume("volumes/smoke.png");
world.SetFogVolume(mist, FogVolume.Default with { Density = 0.4f, DensityTexture = smoke });
```

## Effects after the scene

Add each post-processing effect to the camera with **Add Component**.

### HDR

**HDR** makes the camera draw in high dynamic range, where a pixel can be brighter than white. Bloom and Auto Exposure add it for you.

### Bloom

Bright areas glow, as in a lens.

| Property | Description |
| --- | --- |
| **Intensity** | How strong the glow is. |
| **Low Frequency Boost** | Extra glow on the widest spread, and its **Curvature**. |
| **High Pass Frequency** | How much of the narrowest spread to keep, from 0 to 1. |
| **Prefilter** | **Threshold**, how bright a pixel must be to glow, and **Threshold Softness**. |
| **Composite Mode** | **Energy Conserving** or **Additive**. |
| **Max Mip Dimension** | The largest size the glow spreads over, in pixels. |
| **Scale** | How far it spreads across and up. Wider across makes a lens streak. |

From code, use `World.SetBloom`. Bevy's presets include `CameraBloom.Natural` and `CameraBloom.ScreenBlur`, which blurs the game behind a menu.

```csharp
world.SetBloom(camera, CameraBloom.Natural with { Threshold = 1f, Intensity = 0.3f });
```

### Depth Of Field

Things at the focal distance are sharp and the rest blurs. It works on perspective cameras.

| Property | Description |
| --- | --- |
| **Mode** | **Gaussian**, or **Bokeh**, which turns bright points into discs. |
| **Focal Distance** | The distance that is sharp, in meters. |
| **Sensor Height** | In meters. It sets the focal length. |
| **Aperture F Stops** | The lens f-number. Lower blurs more. |
| **Max Circle Of Confusion Diameter** | The widest blur, in pixels. |
| **Max Depth** | The farthest distance, in meters. |

From code, use `World.SetDepthOfField`, every frame to follow what the player looks at.

```csharp
world.SetDepthOfField(camera, CameraDepthOfField.Focused(distance: 6f, fStops: 0.5f, mode: DepthOfFieldMode.Bokeh));
```

### Motion Blur

Blurs what moves across the picture. A lower **Shutter Angle** blurs less. **Samples** is how many steps make up the blur.

### Chromatic Aberration

Splits colors apart toward the edges of the picture. **Intensity** is the size of the fringes, as a fraction of the window, and **Max Samples** caps the samples taken.

### Vignette

Darkens the picture toward its edges, to its **Color**. **Intensity** is how dark it gets, from 0 to 1. **Radius** is the size of the clear middle and **Smoothness** how soft its edge is. **Roundness** of 1 is a circle. **Center** places the middle, from 0 to 1 on each axis. **Edge Compensation** is how closely the shape fits the screen.

### Auto Exposure

Brightens and darkens the picture as an eye adjusts. **Speed Brighten** and **Speed Darken** set how fast, in f-stops per second.

## Cameras from code

A system that reads Bevy's `Camera3d`, or `Camera2d` in a 2D game, finds a camera's entity. Set a sky, fog or effect from a flow (see [Code that is not a system](../concepts/csharp.md#code-that-is-not-a-system)). Turning one on or off adds or removes a component, which would make a system's chunks stale; changing one that's already on doesn't. You can call each setter every frame.

```csharp
// In your plugin's Build, with a field ulong _camera:
World world = schedule.World;
ComponentLayout cameras = world.LayoutOf("Camera3d");
schedule.Add("Find the camera", [cameras.Read()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        if (chunk.Entities.Length > 0) _camera = chunk.Entities[0];
    }
});
schedule.AddFlow("Weather", async flow =>
{
    while (true)
    {
        await flow.NextFrame();
        if (_camera != 0) world.SetBloom(_camera, CameraBloom.Natural);
    }
});
```

### Shake a camera

`world.Cameras.Shake` shakes a perspective camera by turning it up to `strength` degrees and moving it a little, and an orthographic one by up to `strength` units along world X and Y. It fades out over `seconds`:

```csharp
world.Cameras.Shake(camera, strength: 2f, seconds: 0.3f);
```

### What is under the pointer

`world.ScreenRay(camera, point)` gives the `Ray3D` through a screen point, such as `context.Input.Pointer`, to cast into the world with [Physics 3D](../physics-3d/queries.md#raycasts):

```csharp
if (context.Input.Pointer is Vector2 pointer
    && world.ScreenRay(camera, pointer) is { } ray
    && world.Services.Get<Physics3D>().Raycast(ray.Origin, ray.Direction, 100f) is { } hit)
{
    // hit.Entity is the body under the pointer
}
```

`world.WorldToScreen(camera, point)` goes the other way, for a label that follows something.

## See also

- [Camera shots](camera-shots.md)
- [Clouds](clouds.md)
- [Lights](lights.md)
- [Textures](textures.md)
- [Render textures](render-textures.md)
- [2D cameras](../2d/cameras-2d.md)
- Scripting API: [World](../../api/abyss.core.world.md), [SceneProjection](../../api/abyss.core.sceneprojection.md), [CameraSky](../../api/abyss.core.camerasky.md), [CameraSkybox](../../api/abyss.core.cameraskybox.md), [CameraFog](../../api/abyss.core.camerafog.md), [CameraVolumetricFog](../../api/abyss.core.cameravolumetricfog.md), [FogVolume](../../api/abyss.core.fogvolume.md), [CameraBloom](../../api/abyss.core.camerabloom.md), [CameraDepthOfField](../../api/abyss.core.cameradepthoffield.md), [DepthOfFieldMode](../../api/abyss.core.depthoffieldmode.md), [WorldCameras](../../api/abyss.core.worldcameras.md), [Ray3D](../../api/abyss.core.ray3d.md)
