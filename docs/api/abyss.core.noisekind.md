# NoiseKind

Enum in `Abyss.Core`, from `Abyss.Core`.

The pattern one layer of a [`Noise`](abyss.core.noise.md) makes.

```csharp
public enum NoiseKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Perlin` | 0 | Smooth hills and hollows, from a gradient at each corner of a square grid (Ken Perlin's improved noise, 2002). It is 0 at every corner, so a frequency of 1 sampled at whole numbers gives nothing but 0. |
| `Simplex` | 1 | Smooth as Perlin's, with fewer runs along the grid's lines, and cheaper in 3D: gradients at the corners of a grid of triangles (Ken Perlin's simplex noise, as Stefan Gustavson set it out). |
| `Value` | 2 | Soft blobs: a value at each corner of a square grid, blended smoothly between them. |
| `Cellular` | 3 | Cells: how far a place is from the nearest of points scattered one to each square of a grid — -1 on a point, rising toward 1 between them. Cracks, scales, cobbles (Steven Worley's noise). |
| `Cells` | 4 | Regions: the value of the scattered point nearest, the same across its whole cell, as [`NoiseKind.Cellular`](abyss.core.noisekind.md) divides them — patches such as biomes. |
