# WorldCameras

Struct in `Abyss.Core`, from `Abyss.Core`.

Cameras, as a game moves them from its code beyond what their components say: shaken for a hit or a boss's slam.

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

Cameras, as a game moves them from its code beyond what their components say: shaken for a hit or a boss's slam.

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
