# NoiseFractal

Enum in `Abyss.Core`, from `Abyss.Core`.

How a [`Noise`](abyss.core.noise.md)'s layers are summed.

```csharp
public enum NoiseFractal
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | One layer. |
| `Fbm` | 1 | Layers, each finer and fainter than the last (fractal Brownian motion): mountains with hills on them and bumps on those. |
| `Ridged` | 2 | Layers folded at 0 into sharp crests: ridges, ranges, veins. |
| `Billow` | 3 | Layers folded at 0 into round heaps: clouds, rolling dunes. |
