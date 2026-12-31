# SpriteSheet

Record in `Abyss.Core`, from `Abyss.Core`.

An image's Sprite Mode and its slices, as its sidecar keeps them: what the Sprite Editor cuts it into, what the editor tells the world ([`World.UseSpriteSheet`](abyss.core.world.md#usespritesheet)), and what a build packs beside the image.

```csharp
public record SpriteSheet
```

## Remarks

Kept in the image's import block (`"spriteMode": "multiple"`, the source's size as cut, `"spriteSize": [w, h]`, and `"slices"`, each its identity, name, rectangle, pivot and border), and only where it says something.

## Constructors

### SpriteSheet

```csharp
public SpriteSheet(SpriteMode Mode, int Width, int Height, IReadOnlyList<SpriteSlice> Slices)
```

An image's Sprite Mode and its slices, as its sidecar keeps them: what the Sprite Editor cuts it into, what the editor tells the world ([`World.UseSpriteSheet`](abyss.core.world.md#usespritesheet)), and what a build packs beside the image.

**Parameters**

- `Mode`: Whole, or cut.
- `Width`: How wide the source was as it was cut.
- `Height`: How tall.
- `Slices`: The slices, in the order sprites find them in.

Kept in the image's import block (`"spriteMode": "multiple"`, the source's size as cut, `"spriteSize": [w, h]`, and `"slices"`, each its identity, name, rectangle, pivot and border), and only where it says something.

## Properties

### Mode

```csharp
public SpriteMode Mode { get; init; }
```

Whole, or cut.

### Width

```csharp
public int Width { get; init; }
```

How wide the source was as it was cut.

### Height

```csharp
public int Height { get; init; }
```

How tall.

### Slices

```csharp
public IReadOnlyList<SpriteSlice> Slices { get; init; }
```

The slices, in the order sprites find them in.

### None

```csharp
public static SpriteSheet None { get; }
```

Whole, and no slices: what an image nobody cut has.

### PixelsPerUnit

```csharp
public float PixelsPerUnit { get; init; }
```

How many of the source image's pixels make one world unit as a sprite draws it - its Pixels Per Unit: at 100, a 64-pixel sprite is 0.64 units across, and a unit is a meter to Physics 2D.

### SaysNothing

```csharp
public bool SaysNothing { get; }
```

Whether it says nothing an image nobody cut does not.

### Cut

```csharp
public bool Cut { get; }
```

Whether it is cut into slices a sprite can draw: Multiple, with at least one.

## Methods

### Slice

```csharp
public SpriteSlice? Slice(ulong id)
```

The slice of identity `id`, or null.

**Parameters**

- `id`

### Equals

```csharp
public bool Equals(SpriteSheet? other)
```

**Parameters**

- `other`

### GetHashCode

```csharp
public override int GetHashCode()
```

### EngineJson

```csharp
public string EngineJson(int width, int height)
```

What the world is told of an image of the Sprite type, for a source now `width` by `height` - or of a size not known, at zero, which the engine takes as the size it loads - as the engine reads it (`abyss_core::sprite::sheet::Sheet::parse`): its Pixels Per Unit, and where it is cut the slices that still fit in it.

**Parameters**

- `width`
- `height`

### UseAll

```csharp
public static IReadOnlyList<string> UseAll(World world, AssetDatabase database)
```

Tells `world` the Pixels Per Unit of every image of the Sprite type, and the slices of each its project's sidecars say is cut, at the size it was cut from: what a game played from its folders does, reading its images from their sources. What could not be used is said, one line each, its sprites drawing the image whole.

**Parameters**

- `world`: The game's world.
- `database`: The game's files and what each sidecar says.

## Constants

### DefaultPixelsPerUnit

```csharp
public const float DefaultPixelsPerUnit = 100
```

How many of an image's pixels make a world unit where its sidecar says nothing.
