using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>One entity a ray passed through: how far along the ray, and where.</summary>
/// <remarks>Laid out as <c>abyss_core::pick::RayHit</c> is, 24 bytes.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct RayHit
{
    /// <summary>The entity, packed as the engine packs one.</summary>
    public readonly ulong Entity;

    /// <summary>How far along the ray it was hit, in world units from the ray's origin.</summary>
    public readonly float Distance;

    /// <summary>Where it was hit, in world space.</summary>
    public readonly Vector3 Point;
}

public sealed unsafe partial class World
{
    /// <summary>How many hits are asked for at first; a ray through more is asked again, for all of them.</summary>
    private const int FirstHits = 32;

    /// <summary>
    /// How many entities a rectangle is asked for at first; one that sees more is asked again, for
    /// all of them, which pictures it again.
    /// </summary>
    private const int FirstSeen = 256;

    /// <summary>
    /// The entities whose drawn meshes and sprites a ray passes through, each once, what is drawn
    /// over the rest first: what a click in the editor's Scene panel picks from.
    /// </summary>
    /// <remarks>
    /// What is drawn is what can be hit: a hidden or disabled entity, a mesh on a layer the
    /// engine's camera does not see, a side of a surface its material does not draw, and where a
    /// sprite's image is clear are passed through. Sprites are drawn over everything 3D, so they
    /// come first, the one furthest along +Z first, as it is drawn over the others; then meshes,
    /// nearest first. See <c>abyss_core::pick</c>. A direction with no length hits nothing.
    /// </remarks>
    /// <param name="origin">Where the ray starts, in world space.</param>
    /// <param name="direction">Which way it goes, of any length.</param>
    public RayHit[] CastRay(Vector3 origin, Vector3 direction)
    {
        ThrowIfDisposed();

        Span<RayHit> first = stackalloc RayHit[FirstHits];
        uint written;
        uint total;
        fixed (RayHit* buffer = first)
        {
            AbyssFfi.ThrowIfFailed(Cast(buffer, FirstHits, &written, &total), nameof(AbyssFfi.abyss_world_cast_ray));
        }

        if (total <= FirstHits)
        {
            return first[..(int)written].ToArray();
        }

        var hits = new RayHit[total];
        fixed (RayHit* buffer = hits)
        {
            AbyssFfi.ThrowIfFailed(Cast(buffer, total, &written, &total), nameof(AbyssFfi.abyss_world_cast_ray));
        }

        return written == hits.Length ? hits : hits[..(int)written];

        int Cast(RayHit* buffer, uint capacity, uint* outWritten, uint* outTotal) =>
            AbyssFfi.abyss_world_cast_ray(
                _handle,
                origin.X,
                origin.Y,
                origin.Z,
                direction.X,
                direction.Y,
                direction.Z,
                buffer,
                capacity,
                outWritten,
                outTotal);
    }

    /// <summary>
    /// The entities seen in the rectangle from <paramref name="from"/> to <paramref name="to"/> of
    /// the view <paramref name="lens"/> sees, each once, in no order: what a rectangle dragged in the
    /// editor's Scene panel picks from.
    /// </summary>
    /// <remarks>
    /// An entity is seen where a pixel the rectangle covers shows it, nearer than anything else drawn
    /// there; a part of it is enough, and what is hidden behind something else is not seen. What is
    /// drawn is what a ray can hit (see <see cref="CastRay"/>), and nothing else hides anything; a
    /// sprite hides what it is drawn over, as a ray finds it first. See <c>abyss_core::seen</c>.
    /// </remarks>
    /// <param name="lens">How the view sees.</param>
    /// <param name="from">One corner of the rectangle, from the view's top-left corner, in the lens's units.</param>
    /// <param name="to">The opposite corner.</param>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public ulong[] SeenIn(in Lens lens, Vector2 from, Vector2 to)
    {
        ThrowIfDisposed();

        Lens seen = lens;
        Span<ulong> first = stackalloc ulong[FirstSeen];
        uint written;
        uint total;
        fixed (ulong* buffer = first)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_seen_in(_handle, &seen, from.X, from.Y, to.X, to.Y, buffer, FirstSeen, &written, &total),
                nameof(AbyssFfi.abyss_world_seen_in));
        }

        if (total <= FirstSeen)
        {
            return first[..(int)written].ToArray();
        }

        var entities = new ulong[total];
        fixed (ulong* buffer = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_seen_in(_handle, &seen, from.X, from.Y, to.X, to.Y, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_world_seen_in));
        }

        return written == entities.Length ? entities : entities[..(int)written];
    }
}
