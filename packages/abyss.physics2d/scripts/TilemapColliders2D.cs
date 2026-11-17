using System.Numerics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Physics2D;

/// <remarks>
/// <para>
/// <b>A Tilemap's outline</b> is the engine's to work out (<see cref="WorldTilemaps.Outlines"/>): kept
/// here by its version, which changes only as the outline does, so a still Tilemap is asked one
/// number a step and its edges are the same and made once.
/// </para>
/// <para>
/// <b>Its edges are lines</b>, which Box2D meets from either side, where a polygon's inside is no
/// surface; so the loops round its solid tiles are kept too (<see cref="TileLoops"/>), for a
/// character's mover to tell an edge met from inside the tiles, which it leaves out.
/// </para>
/// </remarks>
internal sealed partial class PhysicsWorld2D
{
    private readonly Dictionary<ulong, (ulong Version, IReadOnlyList<TileOutline> Outlines)> _tileOutlines = [];

    /// <summary>
    /// The loops round each Tilemap Collider 2D's solid tiles, by its entity, in the frame of the body
    /// its edges are on: what <see cref="InsideTiles"/> asks.
    /// </summary>
    internal Dictionary<ulong, List<Vector2[]>> TileLoops { get; } = [];

    /// <summary>
    /// Whether <paramref name="point"/>, in the world, is inside the solid tiles of the Tilemap Collider
    /// 2D on <paramref name="collider"/>, whose edges are on <paramref name="body"/>: inside an odd number
    /// of the loops round them, a hole a loop inside another. False for a collider that is no Tilemap's.
    /// </summary>
    internal bool InsideTiles(ulong collider, Box2D.BodyId body, Vector2 point)
    {
        if (!TileLoops.TryGetValue(collider, out List<Vector2[]>? loops))
        {
            return false;
        }

        Box2D.Pose pose = Box2D.GetPose(body);
        Vector2 away = point - new Vector2(pose.Position.X, pose.Position.Y);
        var local = new Vector2(
            (pose.Rotation.Cos * away.X) + (pose.Rotation.Sin * away.Y),
            (-pose.Rotation.Sin * away.X) + (pose.Rotation.Cos * away.Y));

        bool inside = false;
        foreach (Vector2[] loop in loops)
        {
            for (int at = 0, before = loop.Length - 1; at < loop.Length; before = at++)
            {
                Vector2 a = loop[at];
                Vector2 b = loop[before];
                if ((a.Y > local.Y) != (b.Y > local.Y) && local.X < a.X + ((b.X - a.X) * (local.Y - a.Y) / (b.Y - a.Y)))
                {
                    inside = !inside;
                }
            }
        }

        return inside;
    }

    /// <summary>
    /// The outline of the Tilemap on <paramref name="entity"/>, asked again of the world only where its
    /// version changed; none where the entity has no Tilemap.
    /// </summary>
    internal IReadOnlyList<TileOutline> TileOutlinesOf(World world, ulong entity)
    {
        try
        {
            ulong version = world.Tilemaps.OutlineVersion(entity);
            if (_tileOutlines.TryGetValue(entity, out (ulong Version, IReadOnlyList<TileOutline> Outlines) kept) && kept.Version == version)
            {
                return kept.Outlines;
            }

            IReadOnlyList<TileOutline> outlines = world.Tilemaps.Outlines(entity, out ulong made);
            _tileOutlines[entity] = (made, outlines);
            return outlines;
        }
        catch (AbyssException)
        {
            _tileOutlines.Remove(entity);
            return [];
        }
    }

    /// <summary>Lets go of every Tilemap's outline, as the world they were asked of goes.</summary>
    private void ForgetTileOutlines()
    {
        _tileOutlines.Clear();
        TileLoops.Clear();
    }
}
