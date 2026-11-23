# Noise and random numbers

`Noise` gives smooth values that change gently from place to place, for terrain, caves and clouds. `GameRandom` gives independent numbers for dice, spawn points and loot, and hashes that turn a place into a number. Both give the same numbers for the same seed on every machine and in every engine version.

## Noise

A `Noise` allocates nothing and is safe from any thread, including a parallel system's slices.

```csharp
var hills = new Noise(seed) { Frequency = 1f / 128, Fractal = NoiseFractal.Fbm, Octaves = 5 };
float height = 64 + (24 * hills.Sample(x, z));   // Sample returns -1 to 1
```

| Property | Description | Default |
| --- | --- | --- |
| `Seed` | Which pattern you get. | 0 |
| `Kind` | The pattern each layer makes. See [Kinds](#kinds). | `Simplex` |
| `Frequency` | Features per unit. 1/128 puts features about 128 units apart. | 0.01 |
| `Fractal` | How layers add up. `None` is one layer. | `None` |
| `Octaves` | How many layers a fractal adds, from 1 to 16. | 3 |
| `Lacunarity` | How much finer each layer is than the last. | 2 |
| `Gain` | How much fainter each layer is than the last. | 0.5 |

`Noise` is a record struct, so a variation is a copy with one setting changed, such as `hills with { Seed = seed + 1 }`.

### Kinds

| Kind | Description |
| --- | --- |
| `Perlin` | Smooth hills and hollows. It's 0 at every grid corner, so whole numbers at a frequency of 1 give only 0. |
| `Simplex` | Like Perlin, with fewer streaks along the grid, and cheaper in 3D. |
| `Value` | Soft blobs. |
| `Cellular` | Cells around scattered points, for cracks, scales and cobbles. |
| `Cells` | Regions, each with the value of its scattered point, for patches such as biomes. |

`Fbm` adds layers, each finer and fainter than the last. `Ridged` folds them into sharp crests, for ridges and veins, and `Billow` into round heaps, for clouds and dunes. Every kind and fractal stays between -1 and 1.

### Sampling

`Sample(x, y)` reads the noise on a plane and `Sample(x, y, z)` in space. `Fill` fills a whole grid or block faster, with an optional last `step` between places. `hills.Fill(heights, x0, z0, 16, 16)` fills a span of 16 by 16, with the place (i, j) at `heights[j * 16 + i]`.

`Warp(x, y, amplitude)` pushes a place up to `amplitude` units each way. Sample another noise at the pushed place to make it swirl instead of lying in even bands:

```csharp
(float wx, float wz) = push.Warp(x, z, 40f);   // push is another Noise
float height = hills.Sample(wx, wz);
```

## Random numbers

A `GameRandom` is a stream of numbers from a `ulong` seed, such as `new GameRandom(20261109)`. The same seed gives the same numbers in the same order on every machine.

| Member | Returns |
| --- | --- |
| `NextUInt()`, `NextFloat()` | Any `uint`, or a number at least 0 and less than 1. |
| `Range(min, max)` | A number from `min` to `max`. For whole numbers, `max` is left out, so `Range(1, 7)` rolls a die. |
| `Chance(probability)` | True as often as the probability says. |
| `OnUnitCircle()`, `InsideUnitCircle()`, `OnUnitSphere()`, `InsideUnitSphere()` | A point on, or inside, the circle or sphere of radius 1. |
| `Rotation()` | A rotation, each equally likely. |
| `Pick(items)` | One of the items. Throws if there are none. |
| `Shuffle(items)` | Puts the items in a random order. |

`new GameRandom()` with no seed starts a different stream each time. A `GameRandom` is for one thread, so in a parallel system's slices use `GameRandom.Shared`, a stream for each thread, or a hash. It's a class, so it can't be a component field. Keep it in a plugin field or a [service](lifecycle.md#services), or keep a seed in the component and hash from it. For keys and tokens, use .NET's `RandomNumberGenerator`.

## Numbers made of a place

`GameRandom.Hash(seed, x, y, z)` turns an `int` seed and a place into a whole number, the same every time. Any thread can call it, and a world comes out the same whichever part you make first. `Hash` also takes a place on a line or a grid, and `Hash01` returns a number at least 0 and less than 1:

```csharp
bool tree = GameRandom.Hash01(seed, x, 0, z) < 0.02f;   // whether a tree stands here
```

Give each use its own seed, such as the world's seed plus a number for each.

## In the Scripting API

- [Noise](../../api/abyss.core.noise.md), [NoiseKind](../../api/abyss.core.noisekind.md) and [NoiseFractal](../../api/abyss.core.noisefractal.md): smooth randomness.
- [GameRandom](../../api/abyss.core.gamerandom.md): streams of random numbers, and hashes of places.

## See also

- [One system on every core](systems.md#one-system-on-every-core)
- [Textures](../graphics/textures.md)
