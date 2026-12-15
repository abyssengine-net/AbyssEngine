# 2D cameras

These components work with a 2D camera. Use them for pixel art, a camera that follows the player, and backgrounds that move slower than the level. To make a 2D camera, see [The 2D camera](sprites.md#the-2d-camera).

## Pixel Perfect Camera

A **Pixel Perfect Camera** on a 2D camera keeps every art pixel the same size on screen. The camera's own **Size** no longer applies.

| Property | Description |
| --- | --- |
| **Pixels Per Unit** | Set it to the **Pixels Per Unit** of your images. The default is 100. |
| **Reference Resolution** | How many art pixels the camera shows, across and up. The default is 640 by 360. |
| **Fit** | **Bars**, **More Of The Level** or **Stretch**, for a window the picture doesn't fit a whole number of times. |
| **Glide** | Moves the camera smoothly. Off, it moves one art pixel at a time. |

## Camera Follow 2D

A **Camera Follow 2D** on a camera makes it follow an entity during Play.

| Property | Description |
| --- | --- |
| **Target** | The entity to follow. |
| **Dead Zone** | A box in the middle of the view, in units, the target moves in without moving the camera. |
| **Smoothing** | About how long it takes to catch up, in seconds. |
| **Look Ahead** | How far it leads the target across, in units. |
| **Offset** | Where it aims, relative to the target, in units. |
| **Vertical** | **Settle On Landing** changes height only when the target stops moving up or down, or leaves the dead zone. **Follow** follows it up and down. |

### Camera Bounds 2D

A **Camera Bounds 2D** is a box that a following camera stays inside, such as a room. **Entity ▸ Camera ▸ Camera Bounds 2D** makes one.

| Property | Description |
| --- | --- |
| **Size** | The box size in units, centered on its entity. |

Where boxes overlap, the smallest one wins. When the target leaves every box, the camera keeps to the last one. A perspective camera ignores bounds.

## Parallax 2D

A **Parallax 2D** on an entity draws it and its children shifted as the camera moves, such as far hills that move slower than the level.

| Property | Description |
| --- | --- |
| **Speed** | How much it moves with the camera, across and up. 0 stays with the camera, and 1 moves with the level. |
| **Repeat** | How many units apart it repeats, across and up. 0 doesn't repeat. |
| **Drift** | How many units a second it moves on its own during Play, such as clouds. |

1. Make an entity with a Parallax 2D for each background layer, each with its own Speed.
2. Put the layer's sprites or Tilemaps under it.
3. Order the layers with **Sorting Layer** and **Order in Layer**.

Only the drawing moves, and the Transform keeps what you set. Give a far background [Unlit 2D](sprites.md#unlit-2d) to keep it out of the level's darkness.

## From code

`World.ScreenToWorld(camera, point)` returns the point on the world's XY plane under a screen point, in logical pixels from the top left of the camera's view. `World.WorldToScreen` goes the other way. `world.Cameras.Shake` shakes a 2D camera by up to `strength` units, and a 3D one by turning it up to `strength` degrees, fading out over `seconds`. A stronger shake replaces the current one. These work for any camera.

```csharp
// In a flow. camera: the camera's entity.
Vector2? under = flow.World.Input.Pointer is Vector2 pointer ? flow.World.ScreenToWorld(camera, pointer) : null;
flow.World.Cameras.Shake(camera, strength: 0.3f, seconds: 0.5f);
```

Set the components on this page from C# with `World.LayoutOf` and its field views (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)). In Rust they're `abyss_ffi::PixelPerfectCamera`, `abyss_ffi::CameraFollow2D`, `abyss_ffi::CameraBounds2D` and `abyss_ffi::Parallax2D`, and `abyss_ffi::shake(world, camera, strength, seconds)` shakes a camera.

## In the Scripting API

- [WorldCameras](../../api/abyss.core.worldcameras.md): camera shake, through [World.Cameras](../../api/abyss.core.world.md#cameras).
- [World.ScreenToWorld](../../api/abyss.core.world.md#screentoworld) and [World.WorldToScreen](../../api/abyss.core.world.md#worldtoscreen): screen and world points.

## See also

- [Sprites](sprites.md)
- [2D lights](lights-2d.md)
- [Cameras](../graphics/cameras.md)
