# CameraSkybox

Record struct in `Abyss.Core`, from `Abyss.Core`.

A sky drawn from a cubemap behind everything a camera sees, where its clear color would show: an image imported as a Cubemap, which [`World.LoadCubemap`](abyss.core.world.md#loadcubemap) gives. Nothing is drawn until the cubemap is in hand, or where the image is imported as another Texture Type.

```csharp
public readonly record struct CameraSkybox
```

## Remarks

Laid out as `abyss_core::skybox::CameraSkybox` is, 16 bytes.

## Constructors

### CameraSkybox

```csharp
public CameraSkybox(ImageId Image, float Brightness = 1000, float Turn = 0)
```

A sky drawn from a cubemap behind everything a camera sees, where its clear color would show: an image imported as a Cubemap, which [`World.LoadCubemap`](abyss.core.world.md#loadcubemap) gives. Nothing is drawn until the cubemap is in hand, or where the image is imported as another Texture Type.

**Parameters**

- `Image`: The cubemap, as [`World.LoadCubemap`](abyss.core.world.md#loadcubemap) gives it.
- `Brightness`: How bright it is drawn, in candela per square meter: about 1,000 for a clear day at a camera's own exposure.
- `Turn`: How far it is turned about the up axis, in degrees, as the same turn about Y turns an entity.

Laid out as `abyss_core::skybox::CameraSkybox` is, 16 bytes.

## Properties

### Image

```csharp
public ImageId Image { get; init; }
```

The cubemap, as [`World.LoadCubemap`](abyss.core.world.md#loadcubemap) gives it.

### Brightness

```csharp
public float Brightness { get; init; }
```

How bright it is drawn, in candela per square meter: about 1,000 for a clear day at a camera's own exposure.

### Turn

```csharp
public float Turn { get; init; }
```

How far it is turned about the up axis, in degrees, as the same turn about Y turns an entity.
