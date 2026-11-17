using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Trails, as a game drives them from its code: an entity's <c>Trail</c> turned on and off, what it
/// has left cleared, points added to it, and read.
/// </summary>
/// <remarks>
/// <para>
/// <b>A Trail leaves points as its entity moves</b>: one each time it has gone Minimum Vertex
/// Distance from the last, each lasting Time seconds, where the entity was in the world. Its ribbon runs from
/// the entity through them, the newest first.
/// </para>
/// <para>
/// In the editor, every Trail is begun again, empty, as play starts and as it stops, and is held
/// while the game is paused.
/// </para>
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldTrails(World world)
{
    /// <summary>
    /// Whether the Trail on an entity leaves points as it moves; false for an entity with none.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public bool IsEmitting(ulong entity)
    {
        uint emitting;
        lock (world.TrailsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_trails_emitting(world.Handle, entity, &emitting),
                nameof(AbyssFfi.abyss_trails_emitting));
        }

        return emitting != 0;
    }

    /// <summary>
    /// Has the Trail on an entity leave points as it moves, or stop: stopped, its ribbon lets go of
    /// the entity and fades as its points go. Nothing for an entity with none.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public void SetEmitting(ulong entity, bool emitting)
    {
        lock (world.TrailsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_trails_set_emitting(world.Handle, entity, emitting ? 1u : 0u),
                nameof(AbyssFfi.abyss_trails_set_emitting));
        }
    }

    /// <summary>
    /// Lets go of every point the Trail on an entity has left, so its ribbon begins again from where
    /// the entity is: what a teleport or a respawn wants, which would otherwise draw a ribbon across.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity, or the world has no Trails.</exception>
    public void Clear(ulong entity)
    {
        lock (world.TrailsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_trails_clear(world.Handle, entity),
                nameof(AbyssFfi.abyss_trails_clear));
        }
    }

    /// <summary>
    /// Has the Trail on an entity leave a point at <paramref name="position"/>, in the world, now: its
    /// newest, lasting as each it leaves does.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity, or the world has no Trails.</exception>
    public void AddPoint(ulong entity, Vector3 position)
    {
        lock (world.TrailsLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_trails_add_point(world.Handle, entity, position.X, position.Y, position.Z),
                nameof(AbyssFfi.abyss_trails_add_point));
        }
    }

    /// <summary>
    /// Reads the points the Trail on an entity has left into <paramref name="into"/>, the oldest
    /// first, in the world, as many as it holds: how many there are, which may be more.
    /// </summary>
    /// <exception cref="AbyssException">The id packs no entity.</exception>
    public int Points(ulong entity, Span<Vector3> into)
    {
        uint count;
        lock (world.TrailsLock)
        {
            fixed (Vector3* first = into)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_trails_points(world.Handle, entity, first, (uint)into.Length, &count),
                    nameof(AbyssFfi.abyss_trails_points));
            }
        }

        return (int)count;
    }

    /// <summary>The points the Trail on an entity has left, the oldest first, in the world; none for one that has left none.</summary>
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
    /// <summary>What calls about Trails take turns on, as a game's systems running together ask.</summary>
    internal readonly object TrailsLock = new();

    /// <summary>Trails, as a game drives them from its code; see <see cref="WorldTrails"/>.</summary>
    public WorldTrails Trails => new(this);
}
