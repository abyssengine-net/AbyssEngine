using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How a spline turns at a knot.</summary>
public enum KnotMode : uint
{
    /// <summary>Smooth through its neighbors, its handles worked out from where they are.</summary>
    Auto = 0,

    /// <summary>Its handles in line and as long: <see cref="SplineKnot.HandleOut"/> as set, the In one its opposite.</summary>
    Mirrored = 1,

    /// <summary>Each handle as set, for a sharp turn that still curves.</summary>
    Broken = 2,

    /// <summary>No handles: straight toward each neighbor.</summary>
    Corner = 3,
}

/// <summary>One place a spline goes through, in its entity's space, and how it turns there.</summary>
/// <param name="Position">Where it is, in its spline's entity's space.</param>
/// <param name="Mode">How the spline turns at it.</param>
/// <param name="HandleIn">Its In handle, from it toward where the spline comes from: what <see cref="KnotMode.Broken"/> curves by.</param>
/// <param name="HandleOut">Its Out handle, from it toward where the spline goes: what <see cref="KnotMode.Mirrored"/> and <see cref="KnotMode.Broken"/> curve by.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct SplineKnot(Vector3 Position, KnotMode Mode, Vector3 HandleIn, Vector3 HandleOut)
{
    /// <summary>An <see cref="KnotMode.Auto"/> knot at <paramref name="position"/>, smooth through its neighbors.</summary>
    public SplineKnot(Vector3 position)
        : this(position, KnotMode.Auto, Vector3.Zero, Vector3.Zero)
    {
    }
}

/// <summary>A place on a spline, and the way it goes there, in the world.</summary>
/// <param name="Position">Where it is.</param>
/// <param name="Direction">The way the spline goes there, a unit long; zero on a spline with no length.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct SplinePoint(Vector3 Position, Vector3 Direction);

/// <summary>
/// Splines, as a game reads them from its code: the place and the way along an entity's <c>Spline</c>
/// at a distance, its length and the distance nearest a point, all in the world; and its knots, set and
/// read.
/// </summary>
/// <remarks>
/// A distance along a spline is in the world's units, however its entity is scaled. An open spline's
/// distances stop at its ends, and a closed one's go round, so a distance that only grows rides a
/// closed one forever. What is read follows the spline and its entity at once; the engine measures a
/// spline again only after either changes, so a still one costs little however much is read of it.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldSplines(World world)
{
    /// <summary>
    /// Where the Spline on an entity is <paramref name="distance"/> along, and the way it goes there, in
    /// the world: stopped at its ends where it is open, round again where it is closed.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity, the entity is gone, or it carries no Spline.</exception>
    public SplinePoint At(ulong entity, float distance)
    {
        SplinePoint at;
        lock (world.SplinesLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_splines_at(world.CheckedHandle, entity, distance, &at));
        }

        return at;
    }

    /// <summary>How long the Spline on an entity is, in the world's units.</summary>
    /// <exception cref="AbyssException">The id packs no entity, the entity is gone, or it carries no Spline.</exception>
    public float Length(ulong entity)
    {
        float length;
        lock (world.SplinesLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_splines_length(world.CheckedHandle, entity, &length));
        }

        return length;
    }

    /// <summary>How far along the Spline on an entity the place on it nearest <paramref name="position"/> in the world is.</summary>
    /// <exception cref="AbyssException">The id packs no entity, the entity is gone, or it carries no Spline.</exception>
    public float Nearest(ulong entity, Vector3 position)
    {
        float distance;
        lock (world.SplinesLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_splines_nearest(world.CheckedHandle, entity, position.X, position.Y, position.Z, &distance));
        }

        return distance;
    }

    /// <summary>Gives the Spline on an entity the knots <paramref name="knots"/>, in its entity's space.</summary>
    /// <exception cref="AbyssException">
    /// A knot's mode is none of <see cref="KnotMode"/>'s (<see cref="AbyssStatus.UnknownKnotMode"/>), the id
    /// packs no entity, the entity is gone, or it carries no Spline.
    /// </exception>
    public void SetKnots(ulong entity, ReadOnlySpan<SplineKnot> knots)
    {
        lock (world.SplinesLock)
        {
            fixed (SplineKnot* first = knots)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_splines_set_knots(world.CheckedHandle, entity, first, (uint)knots.Length));
            }
        }
    }

    /// <summary>
    /// Reads the knots of the Spline on an entity into <paramref name="into"/>, as many as it holds: how
    /// many there are, which may be more. None for an entity with no Spline.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public int Knots(ulong entity, Span<SplineKnot> into)
    {
        uint count;
        lock (world.SplinesLock)
        {
            fixed (SplineKnot* first = into)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_splines_knots(world.CheckedHandle, entity, first, (uint)into.Length, &count));
            }
        }

        return (int)count;
    }

    /// <summary>The knots of the Spline on an entity, in its entity's space; none for an entity with no Spline.</summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public SplineKnot[] Knots(ulong entity)
    {
        int count = Knots(entity, []);
        var knots = new SplineKnot[count];
        int read = Knots(entity, knots);
        return read == count ? knots : knots[..Math.Min(read, count)];
    }
}

public sealed unsafe partial class World
{
    /// <summary>What calls about Splines take turns on, as a game's systems running together ask.</summary>
    internal readonly object SplinesLock = new();

    /// <summary>Splines, as a game reads them along and sets their knots from its code; see <see cref="WorldSplines"/>.</summary>
    public WorldSplines Splines => new(this);
}
