# Render textures

A render texture is a picture a camera draws into each frame instead of the screen. A material, a sprite or a UI image shows it like any other image. Use one for a security monitor, a minimap, a mirror or a character portrait.

## Make a render texture

1. In the **Project** panel, choose **+ ▸ Render Texture**.
2. Select a camera, choose **Add Component ▸ Target Texture**, and drop the render texture on its **Texture** slot.
3. Drop the render texture on a material's texture slot, a sprite's image or a UI image.

The camera now draws into the picture rather than the screen, in the editor too, and whatever shows the picture shows what the camera sees. A `.rtex` file keeps only the settings. Its pixels are made on the GPU and never saved, so a build packs just the settings.

## Settings

| Setting | Description |
| --- | --- |
| **Size** | **Fixed** is a set number of pixels. **Screen** is a share of the screen, made again when the window or the Game view changes size. |
| **Width**, **Height** | Fixed only. Pixels across and down, up to 8192. |
| **Scale** | Screen only. 1 is the whole screen, 0.5 is half across and half down. |
| **HDR** | Holds colors brighter than white, 16 bits a channel, for a material that glows or a bloom afterwards. |
| **Filter** | **Linear** blends pixels when the picture is drawn larger or smaller. **Nearest** keeps each pixel square, for pixel art. |

## A camera that draws into a texture

- It doesn't draw the screen. The Game view and a built game's window show the other cameras.
- A UI document with no camera of its own is drawn by a camera that draws the screen. A document on the texture camera itself is drawn into the picture, for an in-game screen with a menu.
- Sound isn't heard from it.
- A camera can't see a material that shows its own picture. Keep the monitor on a layer the camera's **Culling Mask** leaves out.
- To have the picture ready in the same frame, give the texture camera a lower **Order** than the cameras that show it.

## Render textures from code

`World.CreateRenderTexture` makes a render texture with no file, and `world.Cameras.SetTexture` points a camera at it. Code sizes this kind itself, so use it for split screen or a picture sized at runtime. `SetTexture(camera, null)` points the camera at the screen again.

```csharp
ImageId portrait = world.CreateRenderTexture(256, 256);
world.Cameras.SetTexture(portraitCamera, portrait);
// A material running your own shader, by the name the shader gives its texture.
world.Assets.SetTexture(frameMaterial, "picture", portrait);
```

A texture from a `.rtex` file loads like an image, `world.LoadImage("screens/monitor.rtex")`, so code can point a camera at that too. Code's texture replaces the camera's **Target Texture**.

## See also

- [Cameras](cameras.md)
- [Meshes and materials](meshes-and-materials.md)
- [Textures](textures.md)
- Scripting API: [RenderTextureFile](../../api/abyss.core.rendertexturefile.md), [WorldCameras](../../api/abyss.core.worldcameras.md), [World](../../api/abyss.core.world.md)
