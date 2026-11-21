# Noise and random numbers

`Noise` gives smooth values that change gently from place to place, for terrain, caves and clouds. `GameRandom` gives independent numbers for dice, spawn points and loot, and hashes that turn a place into a number. Both give the same numbers for the same seed on every machine and in every engine version, so a world saved as a seed comes out the same.

## Noise

A `Noise` is a value you create with its settings and sample anywhere. It allocates nothing and is safe from any thread, including a parallel system's slices.

```csharp
var hills = new Noise(seed)
{
    Kind = NoiseKind.Simplex,
    Frequency = 1f / 128,
    Fractal = NoiseFractal.Fbm,
    Octaves = 5,
};

float height = 64 + (24 * hills.Sample(x, z));   // a number from -1 to 1, scaled to 40 to 88
```

| Property | Description | Default |
| --- | --- | --- |
| `Seed` | Which pattern you get. | 0 |
| `Kind` | The pattern each layer makes. See [Kinds](#kinds). | `Simplex` |
| `Frequency` | Features per unit. 1/128 puts features about 128 units apart. | 0.01, about 100 units apart |
| `Fractal` | How layers add up. `None` is one layer. | `None` |
| `Octaves` | How many layers a fractal adds, from 1 to 16. | 3 |
| `Lacunarity` | How much finer each layer is than the last. 2 halves its features. | 2 |
| `Gain` | How much fainter each layer is than the last. 0.5 halves it. | 0.5 |

`Noise` is a record struct, so a variation is a copy with one setting changed: `hills with { Seed = seed + 1 }`.

### Kinds

| Kind | Description |
| --- | --- |
| `Perlin` | Smooth hills and hollows on a square grid. It's 0 at every grid corner, so whole numbers at a frequency of 1 give only 0. |
| `Simplex` | Like Perlin, with fewer streaks along the grid lines, and cheaper in 3D. |
| `Value` | Soft blobs, blended between grid corners. |
| `Cellular` | Cells, from the distance to the nearest of points scattered one per square. It's -1 on a point and rises toward 1 between them. For cracks, scales and cobbles. |
| `Cells` | Regions, each with the value of its nearest scattered point. For patches such as biomes. |

### Fractals

| Fractal | Description |
| --- | --- |
| `None` | One layer. |
| `Fbm` | Layers, each finer and fainter than the last, such as mountains with hills and bumps on them. |
| `Ridged` | Layers folded at 0 into sharp crests, for ridges and veins. |
| `Billow` | Layers folded at 0 into round heaps, for clouds and dunes. |

Every kind and fractal stays between -1 and 1. Perlin and simplex noise rarely go past ±0.9.

### Sampling

`Sample(x, y)` reads the noise on a plane and `Sample(x, y, z)` in space. `Fill` fills a whole grid faster:

```csharp
// A 16 by 16 heightmap, one unit apart, from (x0, z0): the place (i, j) is heights[j * 16 + i].
Span<float> heights = stackalloc float[16 * 16];
hills.Fill(heights, x0, z0, 16, 16);

// A 16 by 16 by 16 block, the place (i, j, k) at caves[(k * 16 + j) * 16 + i].
var holes = new Noise(seed + 1) { Kind = NoiseKind.Cellular, Frequency = 1f / 24 };
float[] caves = new float[16 * 16 * 16];
holes.Fill(caves, x0, y0, z0, 16, 16, 16);
```

Both take an optional last `step`, the distance between places, 1 by default. The span must hold at least width × height (× depth) values, or the call throws.

### Warping

`Warp(x, y, amplitude)` pushes a place up to `amplitude` units each way. Sample another noise at the pushed place to make it swirl and fold instead of lying in even bands:

```csharp
var push = new Noise(seed + 7) { Frequency = 1f / 200 };
(float wx, float wz) = push.Warp(x, z, 40f);
float height = hills.Sample(wx, wz);
```

`Warp(x, y, z, amplitude)` does the same in space.

## Random numbers

A `GameRandom` is a stream of numbers from a `ulong` seed. The same seed gives the same numbers in the same order on every machine.

```csharp
var random = new GameRandom(20261109);

int roll = random.Range(1, 7);                     // a die: 1 to 6
float spread = random.Range(-0.5f, 0.5f);
bool rare = random.Chance(0.05f);                  // one time in twenty
Vector3 aim = random.OnUnitSphere();
Quaternion turn = random.Rotation();
string loot = random.Pick(drops);                  // drops: a span or a list
random.Shuffle(deck);                              // deck: a span
```

| Member | Returns |
| --- | --- |
| `NextUInt()` | Any of the 2³² whole numbers. |
| `NextFloat()` | A number at least 0 and less than 1. |
| `Range(int min, int maxExclusive)` | A whole number at least `min` and less than `maxExclusive`, each equally likely. |
| `Range(float min, float max)` | A number from `min` to `max`. |
| `Chance(probability)` | True as often as the probability says, so 0.25 is one time in four. |
| `OnUnitCircle()`, `InsideUnitCircle()` | A point on, or inside, the circle of radius 1, evenly spread. |
| `OnUnitSphere()`, `InsideUnitSphere()` | A point on, or inside, the sphere of radius 1. |
| `Rotation()` | A rotation, each equally likely. |
| `Pick(items)` | One of the items, each equally likely. Throws if there are none. |
| `Shuffle(items)` | Puts the items in a random order. |

`new GameRandom()` with no seed starts a different stream each time. `GameRandom.Shared` is such a stream for each thread, for numbers you don't need to repeat.

A stream is PCG32, which is fast and fine for games but not for security. For keys and tokens, use .NET's `System.Security.Cryptography.RandomNumberGenerator`.

A `GameRandom` is for one thread, so use `GameRandom.Shared` or a hash in a parallel system's slices. It's a class, so it can't be a component field. Keep it in a plugin field or a [service](lifecycle.md#services), or keep a seed in the component and hash from it.

## Numbers made of a place

`GameRandom.Hash(seed, x, y, z)` turns a seed and a place into a whole number, the same every time. Its seed is an `int`, like a `Noise` seed. It keeps no state, so any thread can call it, and a world comes out the same whichever part you make first:

```csharp
// Whether a tree stands at this column of the world.
bool tree = GameRandom.Hash01(seed, x, 0, z) < 0.02f;

// Which of eight ores a block is.
int ore = (int)(GameRandom.Hash(seed, x, y, z) % 8);
```

`Hash(seed, x)` and `Hash(seed, x, y)` take a place on a line and on a grid. `Hash01(seed, x, y, z)` returns the hash as a number at least 0 and less than 1. Give each use its own seed, such as the world's seed plus a number for each, so the trees don't follow the ore.

## In the Scripting API

- [Noise](../../api/abyss.core.noise.md), [NoiseKind](../../api/abyss.core.noisekind.md) and [NoiseFractal](../../api/abyss.core.noisefractal.md): smooth randomness.
- [GameRandom](../../api/abyss.core.gamerandom.md): streams of random numbers, and hashes of places.

## See also

- [One system on every core](systems.md#one-system-on-every-core)
- [Textures](../graphics/textures.md)
