using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Abyss.Core;

/// <summary>
/// Random numbers for a game: a stream of them from a seed, the same stream for the same seed on
/// every system - <c>new GameRandom(seed).Range(0, 6)</c> - and, without one, <see cref="Shared"/>.
/// And numbers that are not a stream at all but a function of where: <see cref="Hash(int, int, int, int)"/>
/// gives the same number for the same seed and place every time it is asked, which is what lets a
/// world made from a seed be made again, a piece at a time, in any order.
/// </summary>
/// <remarks>
/// A stream is PCG32 (Melissa O'Neill, pcg-random.org): small, fast, and good enough for anything
/// but cryptography - <c>System.Security.Cryptography.RandomNumberGenerator</c> is for that. One
/// instance is for one thread; <see cref="Shared"/> is one per thread. The numbers a seed gives,
/// and every hash, are kept the same from one engine version to the next, since a saved world
/// depends on them.
/// </remarks>
public sealed class GameRandom
{
    private const ulong Multiplier = 6364136223846793005UL;
    private const ulong Increment = 1442695040888963407UL;

    [ThreadStatic]
    private static GameRandom? s_shared;

    private static long s_made;

    private ulong _state;

    /// <summary>A stream of numbers from <paramref name="seed"/>: the same seed, the same numbers.</summary>
    public GameRandom(ulong seed)
    {
        _state = 0;
        NextUInt();
        _state += seed;
        NextUInt();
    }

    /// <summary>A stream of numbers from a seed nobody chose: different each time.</summary>
    /// <remarks>
    /// The clock and the count of streams made are mixed each on its own before they meet: XORed
    /// as they were, a clock one tick on and a count one more canceled where both were even, and two
    /// streams made one after the other were the same.
    /// </remarks>
    public GameRandom()
        : this(SplitMix((ulong)Stopwatch.GetTimestamp() ^ ((ulong)Environment.CurrentManagedThreadId << 32)) ^ SplitMix((ulong)Interlocked.Increment(ref s_made)))
    {
    }

    /// <summary>A stream for this thread, seeded by nobody: for numbers that need not come again.</summary>
    public static GameRandom Shared => s_shared ??= new GameRandom();

    /// <summary>The next number, any of the 2^32 there are.</summary>
    public uint NextUInt()
    {
        ulong old = _state;
        _state = unchecked(old * Multiplier + Increment);
        uint shifted = (uint)(((old >> 18) ^ old) >> 27);
        int rotation = (int)(old >> 59);
        return BitOperations.RotateRight(shifted, rotation);
    }

    /// <summary>The next number from 0 up to but not 1.</summary>
    public float NextFloat() => (NextUInt() >> 8) * (1f / (1 << 24));

    /// <summary>
    /// A whole number from <paramref name="min"/> up to but not <paramref name="maxExclusive"/>, each
    /// as likely as the next - <c>Range(1, 7)</c> is a die.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxExclusive"/> is not above <paramref name="min"/>.</exception>
    public int Range(int min, int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxExclusive, min);

        // Daniel Lemire's way: the high half of a 64-bit product, the few products that would favor
        // some numbers thrown away, so that none is likelier than another.
        uint range = (uint)((long)maxExclusive - min);
        ulong product = (ulong)NextUInt() * range;
        uint low = (uint)product;
        if (low < range)
        {
            uint threshold = unchecked(0u - range) % range;
            while (low < threshold)
            {
                product = (ulong)NextUInt() * range;
                low = (uint)product;
            }
        }

        return (int)(min + (long)(product >> 32));
    }

    /// <summary>A number from <paramref name="min"/> up to <paramref name="max"/>.</summary>
    public float Range(float min, float max) => min + ((max - min) * NextFloat());

    /// <summary>True as often as <paramref name="probability"/> says: 0.25 one time in four.</summary>
    public bool Chance(float probability) => NextFloat() < probability;

    /// <summary>A point on the circle of radius 1 about the origin, every direction as likely.</summary>
    public Vector2 OnUnitCircle()
    {
        float angle = NextFloat() * MathF.Tau;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }

    /// <summary>A point inside the circle of radius 1, every part of it as likely.</summary>
    public Vector2 InsideUnitCircle() => OnUnitCircle() * MathF.Sqrt(NextFloat());

    /// <summary>A point on the sphere of radius 1 about the origin, every direction as likely.</summary>
    public Vector3 OnUnitSphere()
    {
        float z = (NextFloat() * 2f) - 1f;
        float angle = NextFloat() * MathF.Tau;
        float ring = MathF.Sqrt(MathF.Max(0f, 1f - (z * z)));
        return new Vector3(ring * MathF.Cos(angle), ring * MathF.Sin(angle), z);
    }

    /// <summary>A point inside the sphere of radius 1, every part of it as likely.</summary>
    public Vector3 InsideUnitSphere() => OnUnitSphere() * MathF.Cbrt(NextFloat());

    /// <summary>A turn, every one as likely (Ken Shoemake's uniform rotation).</summary>
    public Quaternion Rotation()
    {
        float u1 = NextFloat();
        float u2 = NextFloat() * MathF.Tau;
        float u3 = NextFloat() * MathF.Tau;
        float a = MathF.Sqrt(1f - u1);
        float b = MathF.Sqrt(u1);
        return new Quaternion(a * MathF.Sin(u2), a * MathF.Cos(u2), b * MathF.Sin(u3), b * MathF.Cos(u3));
    }

    /// <summary>One of <paramref name="items"/>, each as likely.</summary>
    /// <exception cref="ArgumentException">There are none.</exception>
    public T Pick<T>(ReadOnlySpan<T> items)
    {
        if (items.IsEmpty)
        {
            throw new ArgumentException("There is nothing to pick from.", nameof(items));
        }

        return items[Range(0, items.Length)];
    }

    /// <summary>One of <paramref name="items"/>, each as likely.</summary>
    /// <exception cref="ArgumentException">There are none.</exception>
    public T Pick<T>(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            throw new ArgumentException("There is nothing to pick from.", nameof(items));
        }

        return items[Range(0, items.Count)];
    }

    /// <summary>Puts <paramref name="items"/> in an order every order is as likely as (Fisher and Yates).</summary>
    public void Shuffle<T>(Span<T> items)
    {
        for (int i = items.Length - 1; i > 0; i--)
        {
            int j = Range(0, i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    /// <summary>A number made of <paramref name="seed"/> and a place along a line, the same every time.</summary>
    public static uint Hash(int seed, int x) => Mix(Mix((uint)seed) ^ (uint)x);

    /// <summary>A number made of <paramref name="seed"/> and a place on a grid, the same every time.</summary>
    public static uint Hash(int seed, int x, int y) => Mix(Mix(Mix((uint)seed) ^ (uint)x) ^ (uint)y);

    /// <summary>
    /// A number made of <paramref name="seed"/> and a place in a grid, the same every time - whether
    /// a tree stands at a column, which ore a block is - so a world made from a seed comes out the same
    /// whichever part of it is made first.
    /// </summary>
    public static uint Hash(int seed, int x, int y, int z) => Mix(Mix(Mix(Mix((uint)seed) ^ (uint)x) ^ (uint)y) ^ (uint)z);

    /// <summary><see cref="Hash(int, int, int, int)"/> as a number from 0 up to but not 1.</summary>
    public static float Hash01(int seed, int x, int y, int z) => (Hash(seed, x, y, z) >> 8) * (1f / (1 << 24));

    /// <summary>
    /// Every bit of <paramref name="value"/> stirred into every other (Chris Wellons' lowbias32): the
    /// step each hash takes a coordinate at a time.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Mix(uint value)
    {
        value ^= value >> 16;
        value *= 0x7FEB352Du;
        value ^= value >> 15;
        value *= 0x846CA68Bu;
        value ^= value >> 16;
        return value;
    }

    /// <summary>A 64-bit number stirred (Sebastiano Vigna's SplitMix64), for seeds nobody chose.</summary>
    private static ulong SplitMix(ulong value)
    {
        value += 0x9E3779B97F4A7C15UL;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }
}
