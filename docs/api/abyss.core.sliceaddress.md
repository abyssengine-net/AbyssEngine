# SliceAddress

Class in `Abyss.Core`, from `Abyss.Core`.

The key of a slice of an image cut into sprites, which [`World.SetSpriteImage`](abyss.core.world.md#setspriteimage-1) takes: its image's key, and the slice's name. A sliced image's own key, which the build writes, has its slices on it: `Addresses.Hero.Slices.Run0`.

```csharp
public sealed class SliceAddress : AssetKey
```

## Constructors

### SliceAddress

```csharp
public SliceAddress(string address, string slice, string? id = null)
```

A key for the slice called `slice` of the image at `address`.

**Parameters**

- `address`: What its image is loaded by: `sprites/hero`, `sprites/hero#Sheet`.
- `slice`: What the slice is called: `Run0`.
- `id`: The identity of its image's file, as its sidecar writes it; null for none.

## Properties

### Slice

```csharp
public string Slice { get; }
```

What the slice is called.

### Image

```csharp
public ImageAddress Image { get; }
```

Its image's key.

## Methods

### ToString

```csharp
public override string ToString()
```
