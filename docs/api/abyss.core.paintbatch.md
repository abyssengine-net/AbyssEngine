# PaintBatch

Record struct in `Abyss.Core`, from `Abyss.Core`.

A run of indices drawn with one texture, clipped to one rectangle.

```csharp
public readonly record struct PaintBatch
```

## Remarks

Thirty-two bytes, sequential, mirrored by `abyss_core::paint::PaintBatch`: the draw command an immediate-mode library emits.

An empty or inverted rectangle means nothing of the batch is visible (a collapsed panel, a row scrolled out), not an error.

## Constructors

### PaintBatch

```csharp
public PaintBatch(float ClipMinX, float ClipMinY, float ClipMaxX, float ClipMaxY, uint IndexOffset, uint IndexCount, uint Texture, uint Reserved = 0)
```

A run of indices drawn with one texture, clipped to one rectangle.

**Parameters**

- `ClipMinX`: Left edge of the clip rectangle, in logical pixels.
- `ClipMinY`: Top edge of the clip rectangle.
- `ClipMaxX`: Right edge of the clip rectangle.
- `ClipMaxY`: Bottom edge of the clip rectangle.
- `IndexOffset`: Where this batch's indices start.
- `IndexCount`: How many indices it uses. A multiple of three.
- `Texture`: Which texture to draw it with, from [`SetPaintTexture`](abyss.core.world.md#setpainttexture). [`Painting.WhiteTexture`](abyss.core.painting.md#whitetexture) for none.
- `Reserved`: Always zero, so the struct has no implicit tail padding for the two sides to disagree about.

Thirty-two bytes, sequential, mirrored by `abyss_core::paint::PaintBatch`: the draw command an immediate-mode library emits.

An empty or inverted rectangle means nothing of the batch is visible (a collapsed panel, a row scrolled out), not an error.

## Properties

### ClipMinX

```csharp
public float ClipMinX { get; init; }
```

Left edge of the clip rectangle, in logical pixels.

### ClipMinY

```csharp
public float ClipMinY { get; init; }
```

Top edge of the clip rectangle.

### ClipMaxX

```csharp
public float ClipMaxX { get; init; }
```

Right edge of the clip rectangle.

### ClipMaxY

```csharp
public float ClipMaxY { get; init; }
```

Bottom edge of the clip rectangle.

### IndexOffset

```csharp
public uint IndexOffset { get; init; }
```

Where this batch's indices start.

### IndexCount

```csharp
public uint IndexCount { get; init; }
```

How many indices it uses. A multiple of three.

### Texture

```csharp
public uint Texture { get; init; }
```

Which texture to draw it with, from [`SetPaintTexture`](abyss.core.world.md#setpainttexture). [`Painting.WhiteTexture`](abyss.core.painting.md#whitetexture) for none.

### Reserved

```csharp
public uint Reserved { get; init; }
```

Always zero, so the struct has no implicit tail padding for the two sides to disagree about.
