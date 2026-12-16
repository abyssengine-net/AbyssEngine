# WorldCameras

Struct in `Abyss.Core`, from `Abyss.Core`.

Cameras, as a game moves them from its code beyond what their components say: shaken for a hit or a boss's slam, turned to face the way a player spawned, or drawing into a render texture.

```csharp
public readonly struct WorldCameras
```

## Remarks

A camera with a Camera Follow 2D follows its Target while the game plays, kept inside the Camera Bounds 2D box the target is in; a shake moves it about where it follows. See `abyss_core::camera_follow`. A camera with a Camera Director shows the live Camera Shot, at a First Person target's eyes, turned by its Look Control or toward a Look At Target; a shake moves it about where its shot puts it. See `abyss_core::camera_shots`.

## Constructors

### WorldCameras

```csharp
public WorldCameras(World world)
```

Cameras, as a game moves them from its code beyond what their components say: shaken for a hit or a boss's slam, turned to face the way a player spawned, or drawing into a render texture.

**Parameters**

- `world`: The world they are in.

A camera with a Camera Follow 2D follows its Target while the game plays, kept inside the Camera Bounds 2D box the target is in; a shake moves it about where it follows. See `abyss_core::camera_follow`. A camera with a Camera Director shows the live Camera Shot, at a First Person target's eyes, turned by its Look Control or toward a Look At Target; a shake moves it about where its shot puts it. See `abyss_core::camera_shots`.

## Methods

### Shake

```csharp
public void Shake(ulong camera, float strength, float seconds = 0.4)
```

Shakes `camera` around its position by at most `strength` units, fading over `seconds`; a Pixel Perfect Camera shakes by whole art pixels. A camera with a perspective projection, a 3D one, turns about its own axes by at most `strength` degrees instead, and moves by at most a fiftieth of it in units. A stronger shake replaces the current one, and a weaker one does nothing. It moves the camera only during play.

**Parameters**

- `camera`: The camera's entity.
- `strength`: The largest offset at the start, in units; a 3D camera's largest turn, in degrees.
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

### LiveShot

```csharp
public ulong LiveShot(ulong director)
```

The shot the camera with a Camera Director on `director` shows now, or blends to: the active Camera Shot of the highest Priority, and of those the one made active last. Zero where it shows none, has no Camera Director, or the game does not play.

**Parameters**

- `director`: The camera's entity.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity, and `AbyssStatus.EntityNotFound` for a removed entity.

### Look

```csharp
public LookAngles Look(ulong shot)
```

Which way the Look Control on `shot` looks: what the player has turned it to, or a Look At Target has.

**Parameters**

- `shot`: The shot's entity.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity, `AbyssStatus.EntityNotFound` for a removed entity, and `AbyssStatus.InvalidCameraEffect` for one with no Look Control.

### SetLook

```csharp
public void SetLook(ulong shot, LookAngles look)
```

Turns the Look Control on `shot` to `look` at once, its pitch kept inside its limits: facing a player the way they spawned, or kicking the view up for a gun's recoil.

**Parameters**

- `shot`: The shot's entity.
- `look`: Which way it looks.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity, `AbyssStatus.EntityNotFound` for a removed entity, and `AbyssStatus.InvalidCameraEffect` for one with no Look Control, or an angle that is not a number.

### SetTarget

```csharp
public void SetTarget(ulong shot, ulong target)
```

Has `shot` follow `target`: the Target of its First Person and of its Third Person, whichever it has, as for a player spawned while the game plays. A Third Person view starts behind a new target, rather than catching up with it from the last.

**Parameters**

- `shot`: The shot's entity.
- `target`: The entity to follow, or zero for none.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity, `AbyssStatus.EntityNotFound` for a removed shot or target, and `AbyssStatus.InvalidCameraEffect` for a shot with neither First Person nor Third Person.

### SetLookAtTarget

```csharp
public void SetLookAtTarget(ulong shot, ulong target)
```

Has the Look At Target on `shot` turn toward `target`: what a Third Person shot locks on to, such as the enemy nearest the player.

**Parameters**

- `shot`: The shot's entity.
- `target`: The entity to turn toward, or zero for none.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity, `AbyssStatus.EntityNotFound` for a removed shot or target, and `AbyssStatus.InvalidCameraEffect` for a shot with no Look At Target.

### LookThrough

```csharp
public void LookThrough(ulong shot)
```

Has every camera with a Camera Director look through `shot` while the game is edited, as it would as play starts, from the next frame until another shot or zero is named: what the editor does for the shot it has selected. Nothing a scene saves is written, and while the game plays it does nothing.

**Parameters**

- `shot`: The shot's entity, or zero for none. An entity with no Camera Shot counts as none.

**Exceptions**

- `AbyssException`: `AbyssStatus.MalformedEntityId` for bits that are not an entity.
