using System.Numerics;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's random numbers: a seed's stream the same every time and every version, whole numbers
/// each as likely, floats, chances, points in and on circles and spheres, turns, picks and shuffles,
/// a stream a thread; and hashes of a place, the same every time and different from place to place.
/// </summary>
public sealed class GameRandomTests
{
    /// <summary>
    /// The same seed gives the same numbers, another seed others; and seed 1's first numbers and the
    /// hashes are what they were when written down, as a saved world needs them to stay.
    /// </summary>
    [Fact]
    public void ASeedGivesTheSameNumbersInEveryVersion()
    {
        var one = new GameRandom(42);
        var again = new GameRandom(42);
        var other = new GameRandom(43);
        uint[] first = [.. Enumerable.Range(0, 100).Select(_ => one.NextUInt())];
        Assert.Equal(first, Enumerable.Range(0, 100).Select(_ => again.NextUInt()));
        Assert.NotEqual(first, Enumerable.Range(0, 100).Select(_ => other.NextUInt()));

        var pinned = new GameRandom(1);
        Assert.Equal([1412771199u, 1791099446u, 124312908u, 1968572995u], new[] { pinned.NextUInt(), pinned.NextUInt(), pinned.NextUInt(), pinned.NextUInt() });
        Assert.Equal(3405767568u, GameRandom.Hash(1, 2));
        Assert.Equal(1066372762u, GameRandom.Hash(1, 2, 3));
        Assert.Equal(2471157208u, GameRandom.Hash(1, 2, 3, 4));
    }

    /// <summary>
    /// A die's six faces come up about as often as each other and nothing else does; the widest range
    /// there is works; an empty one is refused.
    /// </summary>
    [Fact]
    public void WholeNumbersAreEachAsLikely()
    {
        var random = new GameRandom(7);
        int[] faces = new int[8];
        for (int i = 0; i < 60_000; i++)
        {
            faces[random.Range(1, 7)]++;
        }

        Assert.Equal(0, faces[0]);
        Assert.Equal(0, faces[7]);
        for (int face = 1; face <= 6; face++)
        {
            Assert.InRange(faces[face], 9_500, 10_500);
        }

        // A range of three takes the step that keeps it even; 2^32 is no multiple of 3.
        int[] thirds = new int[3];
        for (int i = 0; i < 30_000; i++)
        {
            thirds[random.Range(0, 3)]++;
        }

        Assert.All(thirds, count => Assert.InRange(count, 9_500, 10_500));

        bool negative = false;
        bool positive = false;
        for (int i = 0; i < 200; i++)
        {
            int any = random.Range(int.MinValue, int.MaxValue);
            negative |= any < 0;
            positive |= any > 0;
        }

        Assert.True(negative && positive);
        Assert.Equal(-3, random.Range(-3, -2));
        Assert.Throws<ArgumentOutOfRangeException>(() => random.Range(5, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => random.Range(5, 4));
    }

    /// <summary>Floats are from 0 up to 1, and from a range's ends; chances come as often as they say.</summary>
    [Fact]
    public void FloatsAndChancesKeepTheirRanges()
    {
        var random = new GameRandom(11);
        float least = 1f;
        float most = 0f;
        int quarter = 0;
        for (int i = 0; i < 40_000; i++)
        {
            float value = random.NextFloat();
            Assert.InRange(value, 0f, 0.99999994f);
            least = MathF.Min(least, value);
            most = MathF.Max(most, value);
            Assert.InRange(random.Range(-2f, 3f), -2f, 3f);
            Assert.False(random.Chance(0f));
            Assert.True(random.Chance(1f));
            quarter += random.Chance(0.25f) ? 1 : 0;
        }

        Assert.True(least < 0.001f && most > 0.999f, $"{least} to {most}");
        Assert.InRange(quarter, 9_500, 10_500);
    }

    /// <summary>
    /// Points on a circle and a sphere are 1 from the middle, every way as likely; points inside fill
    /// them evenly, a quarter of a circle's within half its radius and an eighth of a sphere's; a turn
    /// is a unit quaternion.
    /// </summary>
    [Fact]
    public void PointsFillCirclesAndSpheresEvenly()
    {
        var random = new GameRandom(3);
        Vector3 sumOnSphere = Vector3.Zero;
        Vector2 sumOnCircle = Vector2.Zero;
        int innerCircle = 0;
        int innerSphere = 0;
        const int Count = 40_000;
        for (int i = 0; i < Count; i++)
        {
            Vector2 on = random.OnUnitCircle();
            Assert.Equal(1f, on.Length(), 4);
            sumOnCircle += on;

            Vector3 onSphere = random.OnUnitSphere();
            Assert.Equal(1f, onSphere.Length(), 4);
            sumOnSphere += onSphere;

            float inCircle = random.InsideUnitCircle().Length();
            Assert.True(inCircle <= 1.0001f);
            innerCircle += inCircle < 0.5f ? 1 : 0;

            float inSphere = random.InsideUnitSphere().Length();
            Assert.True(inSphere <= 1.0001f);
            innerSphere += inSphere < 0.5f ? 1 : 0;

            Assert.Equal(1f, random.Rotation().Length(), 4);
        }

        Assert.True((sumOnCircle / Count).Length() < 0.02f);
        Assert.True((sumOnSphere / Count).Length() < 0.02f);
        Assert.InRange(innerCircle, Count / 4 * 0.94, Count / 4 * 1.06);
        Assert.InRange(innerSphere, Count / 8 * 0.92, Count / 8 * 1.08);
    }

    /// <summary>
    /// A shuffle keeps every item and makes every order; a pick takes any item and none from nothing.
    /// </summary>
    [Fact]
    public void ShufflesAndPicksTakeEveryItem()
    {
        var random = new GameRandom(5);
        var orders = new HashSet<string>();
        for (int i = 0; i < 2_000; i++)
        {
            int[] items = [1, 2, 3, 4];
            random.Shuffle(items.AsSpan());
            Assert.Equal([1, 2, 3, 4], items.Order());
            orders.Add(string.Join(",", items));
        }

        Assert.Equal(24, orders.Count);

        string[] names = ["a", "b", "c"];
        var picked = new HashSet<string>();
        for (int i = 0; i < 200; i++)
        {
            picked.Add(random.Pick<string>(names));
            picked.Add(random.Pick((IReadOnlyList<string>)names));
        }

        Assert.Equal(names, picked.Order());
        Assert.Throws<ArgumentException>(() => random.Pick(ReadOnlySpan<int>.Empty));
        Assert.Throws<ArgumentException>(() => random.Pick((IReadOnlyList<int>)[]));
    }

    /// <summary>Each thread has its own shared stream, and unseeded streams differ from each other.</summary>
    [Fact]
    public void SharedIsAThreadsOwn()
    {
        GameRandom here = GameRandom.Shared;
        Assert.Same(here, GameRandom.Shared);
        GameRandom? there = null;
        var thread = new Thread(() => there = GameRandom.Shared);
        thread.Start();
        thread.Join();
        Assert.NotNull(there);
        Assert.NotSame(here, there);
        Assert.NotEqual(new GameRandom().NextUInt(), new GameRandom().NextUInt());
    }

    /// <summary>
    /// Streams nobody seeded, made one after another as fast as they can be, each start differently:
    /// none of a hundred thousand begins as another does.
    /// </summary>
    [Fact]
    public void StreamsMadeTogetherDiffer()
    {
        var starts = new HashSet<ulong>();
        for (int made = 0; made < 100_000; made++)
        {
            var random = new GameRandom();
            ulong start = ((ulong)random.NextUInt() << 32) | random.NextUInt();
            Assert.True(starts.Add(start), $"stream {made} began as one before it");
        }
    }

    /// <summary>
    /// A hash is a function of its seed and place: no two places of a block of 32^3 hash alike, nor two
    /// seeds at a place, and a hash as a float is from 0 up to 1.
    /// </summary>
    [Fact]
    public void HashesDifferFromPlaceToPlace()
    {
        var seen = new HashSet<uint>();
        for (int x = -16; x < 16; x++)
        {
            for (int y = -16; y < 16; y++)
            {
                for (int z = -16; z < 16; z++)
                {
                    Assert.True(seen.Add(GameRandom.Hash(9, x, y, z)), $"({x}, {y}, {z})");
                    Assert.InRange(GameRandom.Hash01(9, x, y, z), 0f, 0.99999994f);
                }
            }
        }

        var seeds = new HashSet<uint>();
        for (int seed = 0; seed < 1_000; seed++)
        {
            Assert.True(seeds.Add(GameRandom.Hash(seed, 4, 5, 6)));
        }

        Assert.NotEqual(GameRandom.Hash(1, 2, 3), GameRandom.Hash(1, 3, 2));
        Assert.NotEqual(GameRandom.Hash(1, 2), GameRandom.Hash(2, 1));
    }
}
