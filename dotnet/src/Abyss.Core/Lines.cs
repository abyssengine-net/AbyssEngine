using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Lines, as a game drives them from its code: an entity's <c>Line</c> given its points, all at once
/// or one by its place, and read.
/// </summary>
/// <remarks>
/// A Line's points are in its entity's own space, moved, turned and scaled with it, or with its World
/// Space ticked in the world's, where code that sets them each frame - a laser between two things -
/// wants them. Its mesh is made again only as they, or the entity, change. A Line with Along Spline
/// ticked keeps its points but is drawn along the curve of the <c>Spline</c> on its entity, made
/// again as that changes; set the spline's knots (<see cref="WorldSplines.SetKnots"/>) to move it.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldLines(World world)
{
    /// <summary>Gives the Line on an entity the points <paramref name="points"/>, in its entity's space or the world's as it says.</summary>
    /// <exception cref="AbyssException">The id packs no entity, the entity is gone, or it carries no Line.</exception>
    public void SetPoints(ulong entity, ReadOnlySpan<Vector3> points)
    {
        lock (world.LinesLock)
        {
            fixed (Vector3* first = points)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_lines_set_points(world.CheckedHandle, entity, first, (uint)points.Length));
            }
        }
    }

    /// <summary>Moves the Line on an entity's point <paramref name="index"/> to <paramref name="point"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is below zero.</exception>
    /// <exception cref="AbyssException">
    /// The index is past its last point (<see cref="AbyssStatus.LinePointOutOfRange"/>), the id packs no
    /// entity, the entity is gone, or it carries no Line.
    /// </exception>
    public void SetPoint(ulong entity, int index, Vector3 point)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        lock (world.LinesLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_lines_set_point(world.CheckedHandle, entity, (uint)index, point.X, point.Y, point.Z));
        }
    }

    /// <summary>
    /// Reads the points of the Line on an entity into <paramref name="into"/>, as many as it holds: how
    /// many there are, which may be more. None for an entity with no Line.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public int Points(ulong entity, Span<Vector3> into)
    {
        uint count;
        lock (world.LinesLock)
        {
            fixed (Vector3* first = into)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_lines_points(world.CheckedHandle, entity, first, (uint)into.Length, &count));
            }
        }

        return (int)count;
    }

    /// <summary>The points of the Line on an entity, in its entity's space or the world's as it says; none for an entity with no Line.</summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public Vector3[] Points(ulong entity)
    {
        int count = Points(entity, []);
        var points = new Vector3[count];
        int read = Points(entity, points);
        return read == count ? points : points[..Math.Min(read, count)];
    }
}

public sealed unsafe partial class World
{
    /// <summary>What calls about Lines take turns on, as a game's systems running together ask.</summary>
    internal readonly object LinesLock = new();

    /// <summary>Lines, as a game drives them from its code; see <see cref="WorldLines"/>.</summary>
    public WorldLines Lines => new(this);
}
