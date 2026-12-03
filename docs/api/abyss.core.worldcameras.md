# WorldCameras

Struct in `Abyss.Core`, from `Abyss.Core`.

Cameras, as a game moves them from its code beyond what their components say: shaken for a hit or a boss's slam, or drawing into a render texture.

```csharp
public readonly struct WorldCameras
```

## Remarks

A camera with a Camera Follow 2D follows its Target while the game plays, kept inside the Camera Bounds 2D box the target is in; a shake moves it about where it follows. See `abyss_core::camera_follow`.

## Constructors

### WorldCameras

```csharp
public WorldCameras(World world)
```

Cameras, as a game moves them from its code beyond what their components say: shaken for a hit or a boss's slam, or drawing into a render texture.

**Parameters**

- `world`: The world they are in.

A camera with a Camera Follow 2D follows its Target while the game plays, kept inside the Camera Bounds 2D box the target is in; a shake moves it about where it follows. See `abyss_core::camera_follow`.

## Methods

### Shake

```csharp
public void Shake(ulong camera, float strength, float seconds = 0.4)
```

Shakes `camera` around its position by at most `strength` units, fading over `seconds`; a Pixel Perfect Camera shakes by whole art pixels. A stronger shake replaces the current one, and a weaker one does nothing. It moves the camera only during play.

**Parameters**

- `camera`: The camera's entity.
- `strength`: The largest offset at the start, in units.
- `seconds`: How long it lasts.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity, `AbyssStatus.EntityNotFound` for a removed entity, and `AbyssStatus.InvalidCameraEffect` for an entity that is not a camera, or an invalid strength or duration.

### SetTexture

```csharp
public void SetTexture(ulong camera, ImageId? texture, bool everyFrame = true)
```

Has `camera` draw into a render texture in place of the screen, or into the screen again for null: over its Target Texture, which this takes away. The texture is one made by [`World.CreateRenderTexture`](abyss.core.world.md#createrendertexture) or loaded from a `.rtex` file; a material, a UI image or a sprite shows it as any image.

**Parameters**

- `camera`: The camera's entity.
- `texture`: The render texture, or null for the screen.
- `everyFrame`: Whether it draws at every frame. Otherwise it draws once it has the texture, again as the editor plays the game or stops it, and again for [`WorldCameras.Redraw`](abyss.core.worldcameras.md#redraw), and the texture keeps the picture between.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity, `AbyssStatus.EntityNotFound` for a removed entity, and `AbyssStatus.InvalidImage` for an entity that is not a camera, or an image that is no render texture.

### Redraw

```csharp
public void Redraw(ulong camera)
```

Has `camera`, drawing into its render texture only when asked - its Target Texture's Every Frame off, or [`WorldCameras.SetTexture`](abyss.core.worldcameras.md#settexture) told so - draw it again from the next frame: a photo taken, or a picture of a scene that has finished loading. A camera drawing at every frame, or into the screen, draws as it did.

**Parameters**

- `camera`: The camera's entity.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity, `AbyssStatus.EntityNotFound` for a removed entity, and `AbyssStatus.InvalidImage` for an entity that is not a camera.
