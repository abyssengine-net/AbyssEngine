using System.Runtime.CompilerServices;

namespace Abyss.Core;

/// <summary>The pattern one layer of a <see cref="Noise"/> makes.</summary>
public enum NoiseKind
{
    /// <summary>
    /// Smooth hills and hollows, from a gradient at each corner of a square grid (Ken Perlin's
    /// improved noise, 2002). It is 0 at every corner, so a frequency of 1 sampled at whole numbers
    /// gives nothing but 0.
    /// </summary>
    Perlin,

    /// <summary>
    /// Smooth as Perlin's, with fewer runs along the grid's lines, and cheaper in 3D: gradients at
    /// the corners of a grid of triangles (Ken Perlin's simplex noise, as Stefan Gustavson set it out).
    /// </summary>
    Simplex,

    /// <summary>Soft blobs: a value at each corner of a square grid, blended smoothly between them.</summary>
    Value,

    /// <summary>
    /// Cells: how far a place is from the nearest of points scattered one to each square of a grid -
    /// -1 on a point, rising toward 1 between them. Cracks, scales, cobbles (Steven Worley's noise).
    /// </summary>
    Cellular,

    /// <summary>
    /// Regions: the value of the scattered point nearest, the same across its whole cell, as
    /// <see cref="Cellular"/> divides them - patches such as biomes.
    /// </summary>
    Cells,
}

/// <summary>How a <see cref="Noise"/>'s layers are summed.</summary>
public enum NoiseFractal
{
    /// <summary>One layer.</summary>
    None,

    /// <summary>
    /// Layers, each finer and fainter than the last (fractal Brownian motion): mountains with hills
    /// on them and bumps on those.
    /// </summary>
    Fbm,

    /// <summary>Layers folded at 0 into sharp crests: ridges, ranges, veins.</summary>
    Ridged,

    /// <summary>Layers folded at 0 into round heaps: clouds, rolling dunes.</summary>
    Billow,
}

/// <summary>
/// Smooth randomness: a number from -1 to 1 for each place, changing gently from place to place, and
/// the same for the same place and <see cref="Seed"/> every time it is asked and on every system - the
/// stuff terrain, caves, clouds and wobbles are made of.
/// <code>
/// var hills = new Noise(seed) { Kind = NoiseKind.Simplex, Frequency = 1f / 128, Fractal = NoiseFractal.Fbm, Octaves = 5 };
/// float height = 64 + (24 * hills.Sample(x, z));
/// </code>
/// </summary>
/// <remarks>
/// A value, safe to use from any thread at once; nothing is allocated. The numbers it gives are kept
/// the same from one engine version to the next, since a saved world depends on them. Ranges: every
/// kind and fractal stays within -1 to 1; Perlin and simplex rarely reach past +/-0.9, as such noise
/// rarely does.
/// </remarks>
public readonly record struct Noise
{
    private readonly int _octaves = 3;

    /// <summary>A simplex noise of seed 0, features about 100 units apart.</summary>
    public Noise()
    {
    }

    /// <summary>A simplex noise of <paramref name="seed"/>, features about 100 units apart.</summary>
    public Noise(int seed)
    {
        Seed = seed;
    }

    /// <summary>Which of the possible patterns: another seed, another world.</summary>
    public int Seed { get; init; }

    /// <summary>The pattern each layer makes.</summary>
    public NoiseKind Kind { get; init; } = NoiseKind.Simplex;

    /// <summary>
    /// How many features to a unit: places are multiplied by it before anything else. The default,
    /// 0.01, puts features about 100 units apart.
    /// </summary>
    public float Frequency { get; init; } = 0.01f;

    /// <summary>How the layers are summed; <see cref="NoiseFractal.None"/> is one layer.</summary>
    public NoiseFractal Fractal { get; init; }

    /// <summary>How many layers a fractal sums, 1 to 16.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Not 1 to 16.</exception>
    public int Octaves
    {
        get => _octaves;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 16);
            _octaves = value;
        }
    }

    /// <summary>How much finer each layer is than the last: 2 halves its features.</summary>
    public float Lacunarity { get; init; } = 2f;

    /// <summary>How much fainter each layer is than the last: 0.5 halves it.</summary>
    public float Gain { get; init; } = 0.5f;

    /// <summary>The noise at a place on a plane.</summary>
    public float Sample(float x, float y)
    {
        x *= Frequency;
        y *= Frequency;
        if (Fractal == NoiseFractal.None)
        {
            return Clamp(Single2(Kind, Seed, x, y));
        }

        float sum = 0f;
        float amplitude = 1f;
        float total = 0f;
        for (int octave = 0; octave < _octaves; octave++)
        {
            sum += amplitude * Fold(Fractal, Single2(Kind, Seed + octave, x, y));
            total += amplitude;
            amplitude *= Gain;
            x *= Lacunarity;
            y *= Lacunarity;
        }

        return Clamp(Unfold(Fractal, sum / total));
    }

    /// <summary>The noise at a place in space.</summary>
    public float Sample(float x, float y, float z)
    {
        x *= Frequency;
        y *= Frequency;
        z *= Frequency;
        if (Fractal == NoiseFractal.None)
        {
            return Clamp(Single3(Kind, Seed, x, y, z));
        }

        float sum = 0f;
        float amplitude = 1f;
        float total = 0f;
        for (int octave = 0; octave < _octaves; octave++)
        {
            sum += amplitude * Fold(Fractal, Single3(Kind, Seed + octave, x, y, z));
            total += amplitude;
            amplitude *= Gain;
            x *= Lacunarity;
            y *= Lacunarity;
            z *= Lacunarity;
        }

        return Clamp(Unfold(Fractal, sum / total));
    }

    /// <summary>
    /// The noise over a grid on a plane, <paramref name="width"/> by <paramref name="height"/> places
    /// <paramref name="step"/> apart from (<paramref name="x"/>, <paramref name="y"/>), into
    /// <paramref name="into"/> a row at a time: the place (i, j) at <c>into[j * width + i]</c>.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="into"/> holds fewer than width x height.</exception>
    public void Fill(Span<float> into, float x, float y, int width, int height, float step = 1f)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        if (into.Length < (long)width * height)
        {
            throw new ArgumentException($"{width} by {height} places need {(long)width * height} numbers; there is room for {into.Length}.", nameof(into));
        }

        for (int j = 0; j < height; j++)
        {
            Span<float> row = into.Slice(j * width, width);
            float rowY = y + (j * step);
            for (int i = 0; i < width; i++)
            {
                row[i] = Sample(x + (i * step), rowY);
            }
        }
    }

    /// <summary>
    /// The noise over a grid in space, <paramref name="width"/> by <paramref name="height"/> by
    /// <paramref name="depth"/> places <paramref name="step"/> apart from (<paramref name="x"/>,
    /// <paramref name="y"/>, <paramref name="z"/>), into <paramref name="into"/> along x first, then y,
    /// then z: the place (i, j, k) at <c>into[(k * height + j) * width + i]</c>.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="into"/> holds fewer than width x height x depth.</exception>
    public void Fill(Span<float> into, float x, float y, float z, int width, int height, int depth, float step = 1f)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        long needed = (long)width * height * depth;
        if (into.Length < needed)
        {
            throw new ArgumentException($"{width} by {height} by {depth} places need {needed} numbers; there is room for {into.Length}.", nameof(into));
        }

        int at = 0;
        for (int k = 0; k < depth; k++)
        {
            float placeZ = z + (k * step);
            for (int j = 0; j < height; j++)
            {
                float placeY = y + (j * step);
                for (int i = 0; i < width; i++)
                {
                    into[at++] = Sample(x + (i * step), placeY, placeZ);
                }
            }
        }
    }

    /// <summary>
    /// A place on a plane pushed by this noise up to <paramref name="amplitude"/> units each way, two
    /// samples of it under other seeds giving the push: noise sampled at the pushed place swirls and
    /// folds rather than lying in even bands (domain warping).
    /// </summary>
    public (float X, float Y) Warp(float x, float y, float amplitude)
    {
        float pushX = (this with { Seed = unchecked(Seed + WarpSeedX) }).Sample(x, y);
        float pushY = (this with { Seed = unchecked(Seed + WarpSeedY) }).Sample(x, y);
        return (x + (amplitude * pushX), y + (amplitude * pushY));
    }

    /// <summary>A place in space pushed by this noise up to <paramref name="amplitude"/> units each way, as on a plane.</summary>
    public (float X, float Y, float Z) Warp(float x, float y, float z, float amplitude)
    {
        float pushX = (this with { Seed = unchecked(Seed + WarpSeedX) }).Sample(x, y, z);
        float pushY = (this with { Seed = unchecked(Seed + WarpSeedY) }).Sample(x, y, z);
        float pushZ = (this with { Seed = unchecked(Seed + WarpSeedZ) }).Sample(x, y, z);
        return (x + (amplitude * pushX), y + (amplitude * pushY), z + (amplitude * pushZ));
    }

    // Seeds a warp's pushes are sampled under, far from a fractal's layers (seed + 0 to 15).
    private const int WarpSeedX = 0x2B7E1516;
    private const int WarpSeedY = 0x28AED2A6;
    private const int WarpSeedZ = 0x3C6EF372;

    // How far each kind reaches on its own, made about 1: over two million places Perlin's corner
    // gradients reached 0.99 on a plane and 1.0 in space, and the simplex sums are Gustavson's scales.
    private const float Perlin2Scale = 1f;
    private const float Perlin3Scale = 1f / 1.04f;
    private const float Simplex2Scale = 70f;
    private const float Simplex3Scale = 32f;

    private static float Single2(NoiseKind kind, int seed, float x, float y) => kind switch
    {
        NoiseKind.Perlin => Perlin2(seed, x, y),
        NoiseKind.Simplex => Simplex2(seed, x, y),
        NoiseKind.Value => Value2(seed, x, y),
        NoiseKind.Cellular => Cellular2(seed, x, y, regions: false),
        NoiseKind.Cells => Cellular2(seed, x, y, regions: true),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a kind of noise."),
    };

    private static float Single3(NoiseKind kind, int seed, float x, float y, float z) => kind switch
    {
        NoiseKind.Perlin => Perlin3(seed, x, y, z),
        NoiseKind.Simplex => Simplex3(seed, x, y, z),
        NoiseKind.Value => Value3(seed, x, y, z),
        NoiseKind.Cellular => Cellular3(seed, x, y, z, regions: false),
        NoiseKind.Cells => Cellular3(seed, x, y, z, regions: true),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a kind of noise."),
    };

    // A layer as a fractal sums it: as it is, folded at 0 into a crest, or into a heap.
    private static float Fold(NoiseFractal fractal, float value) => fractal switch
    {
        NoiseFractal.Ridged => Square(1f - MathF.Abs(value)),
        NoiseFractal.Billow => (MathF.Abs(value) * 2f) - 1f,
        _ => value,
    };

    // A ridged sum is 0 to 1; the others already -1 to 1.
    private static float Unfold(NoiseFractal fractal, float sum) =>
        fractal == NoiseFractal.Ridged ? (sum * 2f) - 1f : sum;

    private static float Clamp(float value) => Math.Clamp(value, -1f, 1f);

    private static float Square(float value) => value * value;

    // ---------------------------------------------------------------------------------------------
    // Perlin
    // ---------------------------------------------------------------------------------------------

    private static float Perlin2(int seed, float x, float y)
    {
        int x0 = Floor(x);
        int y0 = Floor(y);
        float fx = x - x0;
        float fy = y - y0;
        float u = Fade(fx);
        float v = Fade(fy);

        float n00 = Gradient(GameRandom.Hash(seed, x0, y0), fx, fy, 0f);
        float n10 = Gradient(GameRandom.Hash(seed, x0 + 1, y0), fx - 1f, fy, 0f);
        float n01 = Gradient(GameRandom.Hash(seed, x0, y0 + 1), fx, fy - 1f, 0f);
        float n11 = Gradient(GameRandom.Hash(seed, x0 + 1, y0 + 1), fx - 1f, fy - 1f, 0f);
        return Lerp(Lerp(n00, n10, u), Lerp(n01, n11, u), v) * Perlin2Scale;
    }

    private static float Perlin3(int seed, float x, float y, float z)
    {
        int x0 = Floor(x);
        int y0 = Floor(y);
        int z0 = Floor(z);
        float fx = x - x0;
        float fy = y - y0;
        float fz = z - z0;
        float u = Fade(fx);
        float v = Fade(fy);
        float w = Fade(fz);

        float n000 = Gradient(GameRandom.Hash(seed, x0, y0, z0), fx, fy, fz);
        float n100 = Gradient(GameRandom.Hash(seed, x0 + 1, y0, z0), fx - 1f, fy, fz);
        float n010 = Gradient(GameRandom.Hash(seed, x0, y0 + 1, z0), fx, fy - 1f, fz);
        float n110 = Gradient(GameRandom.Hash(seed, x0 + 1, y0 + 1, z0), fx - 1f, fy - 1f, fz);
        float n001 = Gradient(GameRandom.Hash(seed, x0, y0, z0 + 1), fx, fy, fz - 1f);
        float n101 = Gradient(GameRandom.Hash(seed, x0 + 1, y0, z0 + 1), fx - 1f, fy, fz - 1f);
        float n011 = Gradient(GameRandom.Hash(seed, x0, y0 + 1, z0 + 1), fx, fy - 1f, fz - 1f);
        float n111 = Gradient(GameRandom.Hash(seed, x0 + 1, y0 + 1, z0 + 1), fx - 1f, fy - 1f, fz - 1f);

        float near = Lerp(Lerp(n000, n100, u), Lerp(n010, n110, u), v);
        float far = Lerp(Lerp(n001, n101, u), Lerp(n011, n111, u), v);
        return Lerp(near, far, w) * Perlin3Scale;
    }

    // Ken Perlin's improved gradients: the twelve edges of a cube, four of them twice so that sixteen
    // ways of the hash pick one. On a plane, with z 0, they are eight directions.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Gradient(uint hash, float x, float y, float z)
    {
        int h = (int)(hash & 15);
        float u = h < 8 ? x : y;
        float v = h < 4 ? y : (h is 12 or 14 ? x : z);
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }

    // The improved fade: 6t^5 - 15t^4 + 10t^3, flat at both ends in slope and in curve.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Fade(float t) => t * t * t * ((t * ((t * 6f) - 15f)) + 10f);

    // ---------------------------------------------------------------------------------------------
    // Simplex
    // ---------------------------------------------------------------------------------------------

    private const float Skew2 = 0.36602540378f;   // (sqrt(3) - 1) / 2
    private const float Unskew2 = 0.21132486540f; // (3 - sqrt(3)) / 6
    private const float Skew3 = 1f / 3f;
    private const float Unskew3 = 1f / 6f;

    private static float Simplex2(int seed, float x, float y)
    {
        // Which triangle of the skewed grid the place is in, and where in it.
        float skew = (x + y) * Skew2;
        int i = Floor(x + skew);
        int j = Floor(y + skew);
        float unskew = (i + j) * Unskew2;
        float x0 = x - (i - unskew);
        float y0 = y - (j - unskew);

        int i1 = x0 > y0 ? 1 : 0;
        int j1 = 1 - i1;
        float x1 = x0 - i1 + Unskew2;
        float y1 = y0 - j1 + Unskew2;
        float x2 = x0 - 1f + (2f * Unskew2);
        float y2 = y0 - 1f + (2f * Unskew2);

        float sum = Corner2(GameRandom.Hash(seed, i, j), x0, y0)
            + Corner2(GameRandom.Hash(seed, i + i1, j + j1), x1, y1)
            + Corner2(GameRandom.Hash(seed, i + 1, j + 1), x2, y2);
        return sum * Simplex2Scale;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Corner2(uint hash, float x, float y)
    {
        float t = 0.5f - (x * x) - (y * y);
        if (t <= 0f)
        {
            return 0f;
        }

        t *= t;
        return t * t * Gradient(hash % 12, x, y, 0f);
    }

    private static float Simplex3(int seed, float x, float y, float z)
    {
        float skew = (x + y + z) * Skew3;
        int i = Floor(x + skew);
        int j = Floor(y + skew);
        int k = Floor(z + skew);
        float unskew = (i + j + k) * Unskew3;
        float x0 = x - (i - unskew);
        float y0 = y - (j - unskew);
        float z0 = z - (k - unskew);

        // Which of the six tetrahedra of the cube: the order of the place's coordinates.
        int i1, j1, k1, i2, j2, k2;
        if (x0 >= y0)
        {
            if (y0 >= z0)
            {
                (i1, j1, k1, i2, j2, k2) = (1, 0, 0, 1, 1, 0);
            }
            else if (x0 >= z0)
            {
                (i1, j1, k1, i2, j2, k2) = (1, 0, 0, 1, 0, 1);
            }
            else
            {
                (i1, j1, k1, i2, j2, k2) = (0, 0, 1, 1, 0, 1);
            }
        }
        else if (y0 < z0)
        {
            (i1, j1, k1, i2, j2, k2) = (0, 0, 1, 0, 1, 1);
        }
        else if (x0 < z0)
        {
            (i1, j1, k1, i2, j2, k2) = (0, 1, 0, 0, 1, 1);
        }
        else
        {
            (i1, j1, k1, i2, j2, k2) = (0, 1, 0, 1, 1, 0);
        }

        float x1 = x0 - i1 + Unskew3;
        float y1 = y0 - j1 + Unskew3;
        float z1 = z0 - k1 + Unskew3;
        float x2 = x0 - i2 + (2f * Unskew3);
        float y2 = y0 - j2 + (2f * Unskew3);
        float z2 = z0 - k2 + (2f * Unskew3);
        float x3 = x0 - 1f + (3f * Unskew3);
        float y3 = y0 - 1f + (3f * Unskew3);
        float z3 = z0 - 1f + (3f * Unskew3);

        float sum = Corner3(GameRandom.Hash(seed, i, j, k), x0, y0, z0)
            + Corner3(GameRandom.Hash(seed, i + i1, j + j1, k + k1), x1, y1, z1)
            + Corner3(GameRandom.Hash(seed, i + i2, j + j2, k + k2), x2, y2, z2)
            + Corner3(GameRandom.Hash(seed, i + 1, j + 1, k + 1), x3, y3, z3);
        return sum * Simplex3Scale;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Corner3(uint hash, float x, float y, float z)
    {
        float t = 0.6f - (x * x) - (y * y) - (z * z);
        if (t <= 0f)
        {
            return 0f;
        }

        t *= t;
        return t * t * Gradient(hash % 12, x, y, z);
    }

    // ---------------------------------------------------------------------------------------------
    // Value
    // ---------------------------------------------------------------------------------------------

    private static float Value2(int seed, float x, float y)
    {
        int x0 = Floor(x);
        int y0 = Floor(y);
        float u = Fade(x - x0);
        float v = Fade(y - y0);
        float n00 = Signed(GameRandom.Hash(seed, x0, y0));
        float n10 = Signed(GameRandom.Hash(seed, x0 + 1, y0));
        float n01 = Signed(GameRandom.Hash(seed, x0, y0 + 1));
        float n11 = Signed(GameRandom.Hash(seed, x0 + 1, y0 + 1));
        return Lerp(Lerp(n00, n10, u), Lerp(n01, n11, u), v);
    }

    private static float Value3(int seed, float x, float y, float z)
    {
        int x0 = Floor(x);
        int y0 = Floor(y);
        int z0 = Floor(z);
        float u = Fade(x - x0);
        float v = Fade(y - y0);
        float w = Fade(z - z0);
        float near = Lerp(
            Lerp(Signed(GameRandom.Hash(seed, x0, y0, z0)), Signed(GameRandom.Hash(seed, x0 + 1, y0, z0)), u),
            Lerp(Signed(GameRandom.Hash(seed, x0, y0 + 1, z0)), Signed(GameRandom.Hash(seed, x0 + 1, y0 + 1, z0)), u),
            v);
        float far = Lerp(
            Lerp(Signed(GameRandom.Hash(seed, x0, y0, z0 + 1)), Signed(GameRandom.Hash(seed, x0 + 1, y0, z0 + 1)), u),
            Lerp(Signed(GameRandom.Hash(seed, x0, y0 + 1, z0 + 1)), Signed(GameRandom.Hash(seed, x0 + 1, y0 + 1, z0 + 1)), u),
            v);
        return Lerp(near, far, w);
    }

    // ---------------------------------------------------------------------------------------------
    // Cellular
    // ---------------------------------------------------------------------------------------------

    private static float Cellular2(int seed, float x, float y, bool regions)
    {
        int cellX = Floor(x);
        int cellY = Floor(y);
        float nearest = float.MaxValue;
        uint nearestHash = 0;
        for (int j = -1; j <= 1; j++)
        {
            for (int i = -1; i <= 1; i++)
            {
                uint hash = GameRandom.Hash(seed, cellX + i, cellY + j);
                float dx = cellX + i + Unit(hash) - x;
                float dy = cellY + j + Unit(GameRandom.Mix(hash)) - y;
                float distance = (dx * dx) + (dy * dy);
                if (distance < nearest)
                {
                    nearest = distance;
                    nearestHash = hash;
                }
            }
        }

        return regions ? Signed(GameRandom.Mix(nearestHash ^ 0x9E3779B9u)) : (MathF.Min(MathF.Sqrt(nearest), 1f) * 2f) - 1f;
    }

    private static float Cellular3(int seed, float x, float y, float z, bool regions)
    {
        int cellX = Floor(x);
        int cellY = Floor(y);
        int cellZ = Floor(z);
        float nearest = float.MaxValue;
        uint nearestHash = 0;
        for (int k = -1; k <= 1; k++)
        {
            for (int j = -1; j <= 1; j++)
            {
                for (int i = -1; i <= 1; i++)
                {
                    uint hash = GameRandom.Hash(seed, cellX + i, cellY + j, cellZ + k);
                    uint second = GameRandom.Mix(hash);
                    float dx = cellX + i + Unit(hash) - x;
                    float dy = cellY + j + Unit(second) - y;
                    float dz = cellZ + k + Unit(GameRandom.Mix(second)) - z;
                    float distance = (dx * dx) + (dy * dy) + (dz * dz);
                    if (distance < nearest)
                    {
                        nearest = distance;
                        nearestHash = hash;
                    }
                }
            }
        }

        return regions ? Signed(GameRandom.Mix(nearestHash ^ 0x9E3779B9u)) : (MathF.Min(MathF.Sqrt(nearest), 1f) * 2f) - 1f;
    }

    // ---------------------------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Floor(float value)
    {
        int whole = (int)value;
        return value < whole ? whole - 1 : whole;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Lerp(float from, float to, float t) => from + (t * (to - from));

    // A hash as a number from 0 up to but not 1, and from -1 up to but not 1.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Unit(uint hash) => (hash >> 8) * (1f / (1 << 24));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Signed(uint hash) => (Unit(hash) * 2f) - 1f;
}
