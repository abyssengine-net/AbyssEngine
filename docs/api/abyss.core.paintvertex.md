# PaintVertex

Record struct in `Abyss.Core`, from `Abyss.Core`.

One vertex of a painted frame: where it is, what part of a texture it takes, and what color.

```csharp
public readonly record struct PaintVertex
```

## Remarks

**The layout is the contract:** twenty bytes, sequential, mirrored by `abyss_core::paint::PaintVertex`, and byte for byte what immediate-mode UI libraries produce, so a library's vertex buffer goes to [`Paint`](abyss.core.world.md#paint) as a span of these, unconverted.

**Positions are in logical pixels from the top left**, not clip space: the space a UI and its clip rectangles are laid out in. The engine does the one division.

## Constructors

### PaintVertex

```csharp
public PaintVertex(float X, float Y, float U, float V, uint Color)
```

One vertex of a painted frame: where it is, what part of a texture it takes, and what color.

**Parameters**

- `X`: Horizontal position, in logical pixels from the left of the surface.
- `Y`: Vertical position, in logical pixels from the top of the surface.
- `U`: Horizontal texture coordinate, zero at the left of the texture.
- `V`: Vertical texture coordinate, zero at the top of the texture.
- `Color`: Red, green, blue and alpha, one byte each, least significant first, as `IM_COL32` packs them. In sRGB; the engine converts it to linear for the shader.

**The layout is the contract:** twenty bytes, sequential, mirrored by `abyss_core::paint::PaintVertex`, and byte for byte what immediate-mode UI libraries produce, so a library's vertex buffer goes to [`Paint`](abyss.core.world.md#paint) as a span of these, unconverted.

**Positions are in logical pixels from the top left**, not clip space: the space a UI and its clip rectangles are laid out in. The engine does the one division.

## Properties

### X

```csharp
public float X { get; init; }
```

Horizontal position, in logical pixels from the left of the surface.

### Y

```csharp
public float Y { get; init; }
```

Vertical position, in logical pixels from the top of the surface.

### U

```csharp
public float U { get; init; }
```

Horizontal texture coordinate, zero at the left of the texture.

### V

```csharp
public float V { get; init; }
```

Vertical texture coordinate, zero at the top of the texture.

### Color

```csharp
public uint Color { get; init; }
```

Red, green, blue and alpha, one byte each, least significant first, as `IM_COL32` packs them. In sRGB; the engine converts it to linear for the shader.
