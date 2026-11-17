namespace Abyss.Core.Tests;

/// <summary>
/// Noise: the same for the same seed every time and every version, every kind and fractal within -1
/// to 1 and reaching well across it, smooth where it should be, Perlin's 0 at its corners, frequency
/// scaling places, grids filled as sampled, fractals as their layers fold, warps bounded, and the same
/// from many threads at once.
/// </summary>
public sealed class NoiseTests
{
    private static readonly NoiseKind[] Kinds = Enum.GetValues<NoiseKind>();
    private static readonly NoiseFractal[] Fractals = Enum.GetValues<NoiseFractal>();

    /// <summary>
    /// A seed's noise comes out the same twice and another seed's differently; and each kind's values at
    /// a place, and a fractal's, are what they were when written down, as a saved world needs.
    /// </summary>
    [Fact]
    public void ASeedGivesTheSameNoiseInEveryVersion()
    {
        var first = new Noise(5) { Frequency = 0.1f };
        var other = new Noise(6) { Frequency = 0.1f };
        Assert.Equal(first, new Noise(5) { Frequency = 0.1f });
        Assert.Equal(first.Sample(3.3f, 4.4f), new Noise(5) { Frequency = 0.1f }.Sample(3.3f, 4.4f));
        Assert.NotEqual(first.Sample(3.3f, 4.4f), other.Sample(3.3f, 4.4f));

        (NoiseKind Kind, float Plane, float Space)[] pinned =
        [
            (NoiseKind.Perlin, -0.08175418f, 0.5908805f),
            (NoiseKind.Simplex, -0.4576971f, 0.14485353f),
            (NoiseKind.Value, -0.3795139f, 0.5408424f),
            (NoiseKind.Cellular, -0.19671673f, -0.14948589f),
            (NoiseKind.Cells, 0.8893788f, -0.079257965f),
        ];
        foreach ((NoiseKind kind, float plane, float space) in pinned)
        {
            var noise = new Noise(1234) { Kind = kind, Frequency = 0.05f };
            Assert.Equal(plane, noise.Sample(12.5f, -7.25f));
            Assert.Equal(space, noise.Sample(12.5f, -7.25f, 3.75f));
        }

        var fbm = new Noise(99) { Fractal = NoiseFractal.Fbm, Octaves = 5, Frequency = 1f / 64 };
        Assert.Equal(-0.5710137f, fbm.Sample(100.5f, 200.25f));
        Assert.Equal(-0.25026134f, fbm.Sample(100.5f, 200.25f, -50f));
    }

    /// <summary>
    /// Every kind under every fractal stays within -1 to 1 on a plane and in space, and spans more than
    /// half of it either side of 0, so none is squashed by its scale — a Perlin billow, folding noise
    /// that rarely strays far from 0, tops out near 0.3.
    /// </summary>
    [Fact]
    public void EveryKindStaysWithinMinusOneToOneAndReachesAcrossIt()
    {
        var random = new GameRandom(17);
        foreach (NoiseKind kind in Kinds)
        {
            foreach (NoiseFractal fractal in Fractals)
            {
                var noise = new Noise(3) { Kind = kind, Fractal = fractal, Frequency = 1f, Octaves = 4 };
                float least = 1f;
                float most = -1f;
                for (int i = 0; i < 20_000; i++)
                {
                    float x = random.Range(-500f, 500f);
                    float y = random.Range(-500f, 500f);
                    float plane = noise.Sample(x, y);
                    float space = noise.Sample(x, y, random.Range(-500f, 500f));
                    Assert.InRange(plane, -1f, 1f);
                    Assert.InRange(space, -1f, 1f);
                    least = MathF.Min(least, MathF.Min(plane, space));
                    most = MathF.Max(most, MathF.Max(plane, space));
                }

                Assert.True(least < 0f && most > 0f && most - least > 1f, $"{kind} {fractal}: {least} to {most}");
            }
        }
    }

    /// <summary>
    /// The smooth kinds change little for a little step — never more than 8 times the step, simplex,
    /// the steepest, measured at 6.45 — and Perlin is 0 at every corner of its grid, as its kind says.
    /// </summary>
    [Fact]
    public void SmoothKindsChangeGently()
    {
        var random = new GameRandom(23);
        const float Step = 0.001f;
        foreach (NoiseKind kind in new[] { NoiseKind.Perlin, NoiseKind.Simplex, NoiseKind.Value })
        {
            var noise = new Noise(8) { Kind = kind, Frequency = 1f };
            for (int i = 0; i < 5_000; i++)
            {
                float x = random.Range(-100f, 100f);
                float y = random.Range(-100f, 100f);
                float z = random.Range(-100f, 100f);
                Assert.True(MathF.Abs(noise.Sample(x + Step, y) - noise.Sample(x, y)) < 8f * Step, kind.ToString());
                Assert.True(MathF.Abs(noise.Sample(x, y, z + Step) - noise.Sample(x, y, z)) < 8f * Step, kind.ToString());
            }
        }

        var perlin = new Noise(8) { Kind = NoiseKind.Perlin, Frequency = 1f };
        for (int x = -5; x <= 5; x++)
        {
            Assert.Equal(0f, perlin.Sample(x, 3), 6);
            Assert.Equal(0f, perlin.Sample(x, -2, 7), 6);
        }
    }

    /// <summary>
    /// Cells hold one value across most small steps; cellular is near -1 somewhere and rises toward 1
    /// between points.
    /// </summary>
    [Fact]
    public void CellsArePatchesAndCellularMeasuresTheWayToAPoint()
    {
        var cells = new Noise(2) { Kind = NoiseKind.Cells, Frequency = 1f };
        int same = 0;
        for (int i = 0; i < 1_000; i++)
        {
            float x = i * 0.37f;
            same += cells.Sample(x, 1.5f) == cells.Sample(x + 0.01f, 1.5f) ? 1 : 0;
        }

        Assert.True(same > 950, $"{same} of 1000 small steps stayed in their cell");

        var cellular = new Noise(2) { Kind = NoiseKind.Cellular, Frequency = 1f };
        float least = 1f;
        for (int i = 0; i < 40_000; i++)
        {
            least = MathF.Min(least, cellular.Sample((i % 200) * 0.05f, (i / 200) * 0.05f));
        }

        Assert.True(least < -0.9f, $"{least}");
    }

    /// <summary>A noise of some frequency at a place is a noise of frequency 1 at that place times it.</summary>
    [Fact]
    public void FrequencyScalesPlaces()
    {
        foreach (NoiseKind kind in Kinds)
        {
            var slow = new Noise(4) { Kind = kind, Frequency = 0.25f };
            var unit = new Noise(4) { Kind = kind, Frequency = 1f };
            Assert.Equal(unit.Sample(2.5f, 1.75f), slow.Sample(10f, 7f), 5);
            Assert.Equal(unit.Sample(2.5f, 1.75f, -0.5f), slow.Sample(10f, 7f, -2f), 5);
        }
    }

    /// <summary>
    /// A filled grid holds what sampling each place gives, a row at a time on a plane and x, then y,
    /// then z in space; a grid too small for it is refused.
    /// </summary>
    [Fact]
    public void FillingAGridIsSamplingEachPlace()
    {
        var noise = new Noise(12) { Fractal = NoiseFractal.Fbm };
        float[] plane = new float[4 * 3];
        noise.Fill(plane, 10f, 20f, 4, 3, 0.5f);
        for (int j = 0; j < 3; j++)
        {
            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(noise.Sample(10f + (i * 0.5f), 20f + (j * 0.5f)), plane[(j * 4) + i]);
            }
        }

        float[] space = new float[4 * 3 * 2];
        noise.Fill(space, 1f, 2f, 3f, 4, 3, 2, 2f);
        for (int k = 0; k < 2; k++)
        {
            for (int j = 0; j < 3; j++)
            {
                for (int i = 0; i < 4; i++)
                {
                    Assert.Equal(noise.Sample(1f + (i * 2f), 2f + (j * 2f), 3f + (k * 2f)), space[(((k * 3) + j) * 4) + i]);
                }
            }
        }

        Assert.Throws<ArgumentException>(() => noise.Fill(new float[11], 0f, 0f, 4, 3));
        Assert.Throws<ArgumentException>(() => noise.Fill(new float[23], 0f, 0f, 0f, 4, 3, 2));
    }

    /// <summary>
    /// One octave of each fractal is its layer as the fractal folds it: as it is, a crest and a heap;
    /// more octaves add detail, and octaves outside 1 to 16 are refused.
    /// </summary>
    [Fact]
    public void FractalsFoldTheirLayers()
    {
        var single = new Noise(21) { Frequency = 1f };
        float plain = single.Sample(0.3f, 0.7f);
        Assert.Equal(plain, (single with { Fractal = NoiseFractal.Fbm, Octaves = 1 }).Sample(0.3f, 0.7f), 6);
        Assert.Equal((MathF.Pow(1f - MathF.Abs(plain), 2f) * 2f) - 1f, (single with { Fractal = NoiseFractal.Ridged, Octaves = 1 }).Sample(0.3f, 0.7f), 5);
        Assert.Equal((MathF.Abs(plain) * 2f) - 1f, (single with { Fractal = NoiseFractal.Billow, Octaves = 1 }).Sample(0.3f, 0.7f), 5);
        Assert.NotEqual(plain, (single with { Fractal = NoiseFractal.Fbm, Octaves = 4 }).Sample(0.3f, 0.7f));

        Assert.Throws<ArgumentOutOfRangeException>(() => new Noise { Octaves = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Noise { Octaves = 17 });
        Assert.Equal(16, new Noise { Octaves = 16 }.Octaves);
    }

    /// <summary>A warp of nothing leaves a place; any other moves it no farther than it says, the same each time.</summary>
    [Fact]
    public void WarpsPushPlacesNoFartherThanTheirAmplitude()
    {
        var noise = new Noise(31) { Frequency = 0.1f };
        Assert.Equal((5f, 6f), noise.Warp(5f, 6f, 0f));
        Assert.Equal((5f, 6f, 7f), noise.Warp(5f, 6f, 7f, 0f));

        bool moved = false;
        for (int i = 0; i < 1_000; i++)
        {
            (float x, float y) = noise.Warp(i, -i, 8f);
            Assert.InRange(x - i, -8f, 8f);
            Assert.InRange(y + i, -8f, 8f);
            moved |= x != i;
            (float sx, float sy, float sz) = noise.Warp(i, 2f, -i, 8f);
            Assert.InRange(sx - i, -8f, 8f);
            Assert.InRange(sy - 2f, -8f, 8f);
            Assert.InRange(sz + i, -8f, 8f);
        }

        Assert.True(moved);
        Assert.Equal(noise.Warp(3f, 4f, 8f), noise.Warp(3f, 4f, 8f));
    }

    /// <summary>Many threads sampling one noise at once get what one thread gets.</summary>
    [Fact]
    public void ManyThreadsSampleAlike()
    {
        var noise = new Noise(77) { Fractal = NoiseFractal.Fbm, Octaves = 6 };
        float[] alone = new float[64 * 64];
        noise.Fill(alone, 0f, 0f, 64, 64, 3f);

        float[] together = new float[64 * 64];
        Parallel.For(0, 64, j =>
        {
            for (int i = 0; i < 64; i++)
            {
                together[(j * 64) + i] = noise.Sample(i * 3f, j * 3f);
            }
        });

        Assert.Equal(alone, together);
    }
}
