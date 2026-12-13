using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <remarks>
/// <b>Queries</b> ask Jolt of the world as the last step left it, one at a time under a lock, as
/// systems ask from several threads and never while Jolt steps: on the layers asked about, a body
/// on several asked of collider by collider; triggers found or not, and what a ray or a shape starts
/// inside of hit or passed over, as the settings said at the last step. Asked as a player saw the
/// world, each body of an entity the player saw elsewhere is asked of where it saw it instead.
/// </remarks>
internal sealed partial class PhysicsWorld3D
{
    private Jolt.QueryFlags _queryFlags = Jolt.QueryFlags.HitTriggers | Jolt.QueryFlags.StartInside;
    private Jolt.Hit[] _hits = new Jolt.Hit[16];
    private ulong[] _found = new ulong[16];
    private Jolt.Seen[] _seenBodies = new Jolt.Seen[16];

    /// <summary>The nearest collider on <paramref name="layers"/> a ray from <paramref name="origin"/> along <paramref name="translation"/> hits.</summary>
    internal unsafe RaycastHit3D? CastRay(Vector3 origin, Vector3 translation, LayerMask layers, ReadOnlySpan<NetSeen> seen)
    {
        Jolt.Hit hit;
        int count;
        lock (_queries)
        {
            if (_world == 0)
            {
                return null;
            }

            int bodies = SeenBodies(seen);
            fixed (Jolt.Seen* elsewhere = _seenBodies)
            {
                count = Jolt.CastRay(_world, &origin, &translation, layers.Bits, _queryFlags, elsewhere, bodies, &hit, 1, 0);
            }
        }

        return count > 0 ? HitOf(hit, translation) : null;
    }

    /// <summary>Every entity a ray hits on <paramref name="layers"/>, the nearest first, each once where it is first hit.</summary>
    internal unsafe RaycastHit3D[] CastRayAll(Vector3 origin, Vector3 translation, LayerMask layers, ReadOnlySpan<NetSeen> seen)
    {
        Jolt.Hit[] hits;
        int count;
        lock (_queries)
        {
            if (_world == 0)
            {
                return [];
            }

            int bodies = SeenBodies(seen);
            fixed (Jolt.Seen* elsewhere = _seenBodies)
            {
                fixed (Jolt.Hit* first = _hits)
                {
                    count = Jolt.CastRay(_world, &origin, &translation, layers.Bits, _queryFlags, elsewhere, bodies, first, _hits.Length, 1);
                }

                if (count > _hits.Length)
                {
                    _hits = new Jolt.Hit[count];
                    fixed (Jolt.Hit* first = _hits)
                    {
                        count = Jolt.CastRay(_world, &origin, &translation, layers.Bits, _queryFlags, elsewhere, bodies, first, _hits.Length, 1);
                    }
                }
            }

            hits = _hits[..Math.Min(count, _hits.Length)];
        }

        var nearest = new Dictionary<ulong, Jolt.Hit>();
        foreach (Jolt.Hit hit in hits)
        {
            if (!nearest.TryGetValue(hit.Entity, out Jolt.Hit kept) || hit.Fraction < kept.Fraction)
            {
                nearest[hit.Entity] = hit;
            }
        }

        Vector3 along = translation;
        return [.. nearest.Values.OrderBy(hit => hit.Fraction).ThenBy(hit => hit.Entity).Select(hit => HitOf(hit, along))];
    }

    /// <summary>
    /// The nearest collider on <paramref name="layers"/> a shape - a box of half sizes, a ball of a
    /// radius, a capsule of a radius and half the length of its middle - meets swept from where it is
    /// along <paramref name="translation"/>.
    /// </summary>
    internal unsafe RaycastHit3D? CastShape(Jolt.PartKind kind, Vector3 size, Vector3 position, Quaternion rotation, Vector3 translation, LayerMask layers, ReadOnlySpan<NetSeen> seen)
    {
        Jolt.Hit hit;
        int count;
        lock (_queries)
        {
            if (_world == 0)
            {
                return null;
            }

            int bodies = SeenBodies(seen);
            fixed (Jolt.Seen* elsewhere = _seenBodies)
            {
                count = Jolt.CastShape(_world, kind, &size, &position, &rotation, &translation, layers.Bits, _queryFlags, elsewhere, bodies, &hit);
            }
        }

        return count > 0 ? HitOf(hit, translation) : null;
    }

    /// <summary>
    /// The entities whose colliders on <paramref name="layers"/> are at a point (<paramref name="kind"/>
    /// 3) or in or touch a shape where it is, each once, in the order of their entities.
    /// </summary>
    internal unsafe ulong[] Overlap(int kind, Vector3 size, Vector3 position, Quaternion rotation, LayerMask layers, ReadOnlySpan<NetSeen> seen)
    {
        ulong[] found;
        lock (_queries)
        {
            if (_world == 0)
            {
                return [];
            }

            int bodies = SeenBodies(seen);
            int count;
            fixed (Jolt.Seen* elsewhere = _seenBodies)
            {
                fixed (ulong* first = _found)
                {
                    count = Jolt.Overlap(_world, kind, &size, &position, &rotation, layers.Bits, _queryFlags, elsewhere, bodies, first, _found.Length);
                }

                if (count > _found.Length)
                {
                    _found = new ulong[count];
                    fixed (ulong* first = _found)
                    {
                        count = Jolt.Overlap(_world, kind, &size, &position, &rotation, layers.Bits, _queryFlags, elsewhere, bodies, first, _found.Length);
                    }
                }
            }

            found = _found[..Math.Min(count, _found.Length)];
        }

        return [.. found.Where(entity => entity != 0).Distinct().Order()];
    }

    /// <summary>
    /// The bodies of the entities a player saw elsewhere, into <see cref="_seenBodies"/>, each moved as its entity
    /// moved from where the last step left it to where the player saw it, its sensor with it: how many. Under the
    /// query lock.
    /// </summary>
    private int SeenBodies(ReadOnlySpan<NetSeen> seen)
    {
        int count = 0;
        foreach (NetSeen entity in seen)
        {
            if (!_bodies.TryGetValue(entity.Entity, out Body? body))
            {
                continue;
            }

            // Moved as its entity moved since, not put where the entity was: a character's inner body stands
            // apart from its entity, upright however the entity turns.
            Quaternion turn = Quaternion.Normalize(entity.Rotation * Quaternion.Conjugate(body.Current.Rotation));
            Vector3 shift = entity.Position - Vector3.Transform(body.Current.Position, turn);
            if (count + 2 > _seenBodies.Length)
            {
                Array.Resize(ref _seenBodies, _seenBodies.Length * 2);
            }

            _seenBodies[count++] = new Jolt.Seen { Body = body.Id, Shift = shift, Turn = turn };
            if (body.Sensor != Jolt.NoBody)
            {
                _seenBodies[count++] = new Jolt.Seen { Body = body.Sensor, Shift = shift, Turn = turn };
            }
        }

        return count;
    }

    /// <summary>
    /// A hit as a query gives it back, how far along in meters: where it started inside what it hit,
    /// which has no normal there, its normal back along the way it was going.
    /// </summary>
    private static RaycastHit3D HitOf(in Jolt.Hit hit, Vector3 translation)
    {
        Vector3 normal = hit.Normal;
        if (!(normal.LengthSquared() > 1e-12f))
        {
            normal = -Vector3.Normalize(translation);
        }

        return new RaycastHit3D(hit.Entity, hit.Collider, hit.Point, normal, hit.Fraction * translation.Length());
    }
}
