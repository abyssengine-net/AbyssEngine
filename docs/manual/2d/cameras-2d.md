# 2D cameras

These components work with a 2D camera. Use them for pixel art, a camera that follows the player, and backgrounds that move slower than the level.

**Entity ▸ Camera ▸ Camera 2D** makes a 2D camera, and the **2D** scene template starts with one. See [The 2D camera](sprites.md#the-2d-camera), and [Cameras](../graphics/cameras.md) for the camera settings.

## Pixel Perfect Camera

**Add Component ▸ Pixel Perfect Camera** on a 2D camera keeps every art pixel the same size on screen. The camera draws the level into a small picture, one pixel per art pixel, and enlarges it to fill the window.

| Property | Description |
| --- | --- |
| **Pixels Per Unit** | Set it to the **Pixels Per Unit** of your images. The default is 100. |
| **Reference Resolution** | How many art pixels the camera shows, across and up. The default, 640 by 360, fits a whole number of times into 720p, 1080p, 1440p and 4K. |
| **Fit** | For a window the picture doesn't fit a whole number of times. **Bars**, the default, leaves a dark border. **More Of The Level** shows more of the level there. **Stretch** fills the window, keeping the shape, with uneven pixels. |
| **Glide** | On, the default, the camera moves smoothly. Off, it moves one art pixel at a time. |

At 640 by 360 and 32 pixels per unit, the camera shows 20 by 11.25 units. The camera's own **Size** no longer applies.

Everything the camera draws stays on the art's grid, including turned sprites and [2D lights](lights-2d.md#lights-in-pixel-art). The camera ignores **MSAA**. The game's UI is drawn at screen resolution, so text stays sharp.

In the Inspector's Debug view, **Scale** shows how many screen pixels each art pixel takes.

### Points on the screen

`World.ScreenToWorld(camera, point)` returns the point on the world's XY plane under a screen point. Screen points are in logical pixels from the top left of the camera's view, as `world.Input.Pointer` measures. `World.WorldToScreen(camera, point)` goes the other way. Both work for any camera:

```csharp
// In a flow: what is under the pointer. camera: the camera's entity.
Vector2? under = flow.World.Input.Pointer is Vector2 pointer ? flow.World.ScreenToWorld(camera, pointer) : null;
```

## Camera Follow 2D

**Add Component ▸ Camera Follow 2D** on a camera makes it follow an entity during Play.

| Property | Description |
| --- | --- |
| **Target** | The entity to follow. Drag it here from the **Hierarchy**. |
| **Dead Zone** | A box in the middle of the view, in units, that the target moves in without moving the camera. The default is 2 by 3. 0 keeps the camera on the target. |
| **Smoothing** | About how long the camera takes to catch up, in seconds. The default is 0.2. 0 doesn't smooth. |
| **Look Ahead** | How far the camera leads the target in the direction it last moved across, in units. |
| **Offset** | Where the camera aims, relative to the target, in units. |
| **Vertical** | **Settle On Landing**, the default, changes height only when the target stops moving up or down, or leaves the dead zone. A jump leaves the camera still. **Follow** follows up and down as it does across. |

While you edit, the camera stays where you placed it. When Play starts, it jumps to its target.

### Camera Bounds 2D

A **Camera Bounds 2D** is a box that a following camera stays inside, such as a room. **Entity ▸ Camera ▸ Camera Bounds 2D** makes one, or add the component to any entity.

| Property | Description |
| --- | --- |
| **Size** | The box size in units, centered on its entity and multiplied by its scale. The default is 20 by 12. |

While the target is inside a box, the camera shows nothing outside it. Where boxes overlap, the smallest one wins, so an arena inside a room holds the camera. When the target leaves every box, the camera keeps to the last one. Moving between rooms, the camera glides across.

Bounds work with a Pixel Perfect Camera or an orthographic camera. A perspective camera ignores them. In the Scene panel, drag the dots on a picked box to resize it.

### Shake a camera

`world.Cameras.Shake` shakes any camera:

```csharp
// camera: the camera's entity. Shakes by up to 0.3 units, fading out over half a second.
flow.World.Cameras.Shake(camera, strength: 0.3f, seconds: 0.5f);
```

`strength` is the most the camera moves, in units. `seconds` is how long the shake takes to fade out, 0.4 by default. A stronger shake replaces the current one, and a weaker one does nothing. Shakes only move the camera during Play.

From a Rust system that takes the world, call `abyss_ffi::shake(world, camera, strength, seconds)`.

## Parallax 2D

**Add Component ▸ Parallax 2D** on an entity draws it and its children shifted as the camera moves. Use it for far hills that move slower than the level, or for things in front that move faster.

| Property | Description |
| --- | --- |
| **Speed** | How much it moves with the camera, across and up. 0 stays with the camera, like a sky. 1 moves with the level. Above 1 looks nearer. The default is 0.5. |
| **Repeat** | How many units apart it repeats, across and up. Use the picture width over its Pixels Per Unit. 0 doesn't repeat. |
| **Drift** | How many units a second it moves on its own during Play, such as clouds. With a Repeat, it wraps around. |

1. Make an entity with a Parallax 2D for each background layer, each with its own Speed.
2. Put the layer's sprites or Tilemaps under it.
3. Order the layers with Sorting Layer and Order in Layer, or put them under a [Sorting Group](sprites.md#sorting-group) with a low order.

A far background is often [Unlit 2D](sprites.md#unlit-2d), so the level's darkness doesn't reach it.

Only the drawing moves, and the Transform keeps what you set. For a 426-pixel picture at 32 pixels per unit, use a Repeat of 13.3125 across. Repeated copies are drawn up to 32 times each way. They don't collide, cast shadows or run systems.

## From code

Set these components from C# with `World.LayoutOf` and its field views (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)). In Rust they're `abyss_ffi::PixelPerfectCamera`, `abyss_ffi::CameraFollow2D`, `abyss_ffi::CameraBounds2D` and `abyss_ffi::Parallax2D`. A Camera Follow 2D `target` in Rust is a `u64` from `Entity::to_bits()`, or 0 for none.

## Notes

- Parallax 2D follows the active 2D camera with the lowest order, or the active camera with the lowest order if there's no 2D camera.
- A Parallax 2D layer under another one moves with that one alone.
- `Shake` throws an `AbyssException` for an entity that isn't a camera, or with no strength or no time.

## In the Scripting API

- [WorldCameras](../../api/abyss.core.worldcameras.md): camera shake, through [World.Cameras](../../api/abyss.core.world.md#cameras).
- [World.ScreenToWorld](../../api/abyss.core.world.md#screentoworld) and [World.WorldToScreen](../../api/abyss.core.world.md#worldtoscreen): screen and world points.

## See also

- [Sprites](sprites.md)
- [2D lights](lights-2d.md)
- [Cameras](../graphics/cameras.md)
