# PaintVertex

Record struct in `Abyss.Core`, from `Abyss.Core`.

One vertex of a painted frame: its position, its texture coordinates and its color.

```csharp
public readonly record struct PaintVertex
```

## Remarks

The layout is the contract: twenty bytes, sequential, mirrored by `abyss_core::paint::PaintVertex`, and byte for byte what immediate-mode UI libraries produce, so a library's vertex buffer goes to [`Paint`](abyss.core.world.md#paint) as a span of these without conversion. Positions are in logical pixels from the top left, the space a UI and its clip rectangles are laid out in, not clip space; the engine does the one division.

## Constructors

### PaintVertex

```csharp
public PaintVertex(float X, float Y, float U, float V, uint Color)
```

One vertex of a painted frame: its position, its texture coordinates and its color.

**Parameters**

- `X`: Horizontal position, in logical pixels from the surface's left.
- `Y`: Vertical position, in logical pixels from the surface's top.
- `U`: Horizontal texture coordinate, zero at the texture's left.
- `V`: Vertical texture coordinate, zero at the texture's top.
- `Color`: Red, green, blue and alpha, one byte each, least significant first, as `IM_COL32` packs them; sRGB, which the engine converts to linear for the shader.

The layout is the contract: twenty bytes, sequential, mirrored by `abyss_core::paint::PaintVertex`, and byte for byte what immediate-mode UI libraries produce, so a library's vertex buffer goes to [`Paint`](abyss.core.world.md#paint) as a span of these without conversion. Positions are in logical pixels from the top left, the space a UI and its clip rectangles are laid out in, not clip space; the engine does the one division.

## Properties

### X

```csharp
public float X { get; init; }
```

Horizontal position, in logical pixels from the surface's left.

### Y

```csharp
public float Y { get; init; }
```

Vertical position, in logical pixels from the surface's top.

### U

```csharp
public float U { get; init; }
```

Horizontal texture coordinate, zero at the texture's left.

### V

```csharp
public float V { get; init; }
```

Vertical texture coordinate, zero at the texture's top.

### Color

```csharp
public uint Color { get; init; }
```

Red, green, blue and alpha, one byte each, least significant first, as `IM_COL32` packs them; sRGB, which the engine converts to linear for the shader.
