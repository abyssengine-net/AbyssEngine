# Render textures

A render texture is a picture a camera draws into instead of the screen. A material, a sprite or a UI image shows it like any other image. Use one for a security monitor, a minimap, a mirror or a character portrait.

## Make a render texture

1. In the **Project** panel, choose **+ ▸ Texture ▸ Render Texture**.
2. Select a camera, choose **Add Component ▸ Target Texture**, and drop the render texture on its **Texture** slot.
3. Drop the render texture on a material's texture slot, a sprite's image or a UI image.

The camera now draws into the picture rather than the screen, in the editor too, and whatever shows the picture shows what the camera sees. Select the render texture to see its picture at the foot of the **Inspector** as the camera draws it. A `.rtex` file keeps only the settings. Its pixels are made on the GPU and never saved, so a build packs just the settings.

## Settings

| Setting | Description |
| --- | --- |
| **Size** | **Fixed** is a set number of pixels. **Screen** is a share of the screen, made again when the window or the Game view changes size. |
| **Width**, **Height** | Fixed only. Pixels across and down, up to 8192. |
| **Scale** | Screen only. 1 is the whole screen, 0.5 is half across and half down. |
| **HDR** | Holds colors brighter than white, 16 bits a channel, for a material that glows or a bloom afterwards. |
| **Mipmaps** | Smaller copies of the picture, made again each time the camera draws, so it looks smooth instead of grainy when it's shown small or far away. Holds 16 bits a channel. A device that can't make them, such as a browser using WebGL2, draws it without. |
| **Filter** | **Linear** blends pixels when the picture is drawn larger or smaller. **Nearest** keeps each pixel square, for pixel art. |

## A camera that draws into a texture

- It doesn't draw the screen. The Game view and a built game's window show the other cameras.
- Until its render texture is ready, it draws nothing.
- A UI document with no camera of its own is drawn by a camera that draws the screen. A document on the texture camera itself is drawn into its picture, for an in-game screen with a menu.
- Sound isn't heard from it.
- To have the picture ready in the same frame, give the texture camera a lower **Order** than the cameras that show it.
- A camera that sees its own picture, such as a monitor showing the room it's in, sees the picture as it drew it a frame before, like a mirror facing a mirror.

### Every frame, or once

By default the camera draws at every frame. Turn off **Every Frame** on its **Target Texture** for a picture that doesn't change: a backdrop, a portrait, a photo the player takes. The camera then draws when it gets its picture and when the picture is made again, such as a screen-sized one after a resize, and keeps it between. In the editor it also draws when you press Play, so the game starts with a fresh picture as a built game does, and when you press Stop, to show the scene again. It draws for a few frames until the shaders of what it sees are ready, so the picture is complete. To draw it again, call `world.Cameras.Redraw`:

```csharp
// After the level has loaded what the portrait shows, or when the player takes a photo.
world.Cameras.Redraw(photoCamera);
```

## Render textures from code

`World.CreateRenderTexture` makes a render texture with no file, and `world.Cameras.SetTexture` points a camera at it. Code sizes this kind itself, so use it for split screen or a picture sized at runtime. `SetTexture(camera, null)` points the camera at the screen again.

```csharp
ImageId portrait = world.CreateRenderTexture(256, 256, mipmaps: true);
world.Cameras.SetTexture(portraitCamera, portrait, everyFrame: false);
// A material running your own shader, by the name the shader gives its texture.
world.Assets.SetTexture(frameMaterial, "picture", portrait);
```

A texture from a `.rtex` file loads like an image, `world.LoadImage("screens/monitor.rtex")`, so code can point a camera at that too. Code's texture replaces the camera's **Target Texture**.

## See also

- [Cameras](cameras.md)
- [Meshes and materials](meshes-and-materials.md)
- [Textures](textures.md)
- Scripting API: [RenderTextureFile](../../api/abyss.core.rendertexturefile.md), [WorldCameras](../../api/abyss.core.worldcameras.md), [World](../../api/abyss.core.world.md)
