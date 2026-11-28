using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Physics2D;

[assembly: AbyssPlugin<Colliders2DGeometry>]

namespace Abyss.Physics2D;

/// <summary>
/// The colliders that stand still in 2D, as convex outlines, for what is worked out of a scene in the
/// editor by code with no physics of its own: a navmesh in 2D, its floor less what they cover. Adds
/// itself to the world's services as the engine's <see cref="IStaticGeometry2D"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Standing still</b> is ground - a collider with no Rigidbody 2D on its entity or above it - or a
/// collider whose nearest Rigidbody 2D is Static. A trigger meets nothing, and is left out.
/// </para>
/// <para>
/// <b>Each shape as Physics 2D makes it</b>, where its entity's GlobalTransform puts it: a box its four
/// corners, or eight round its rounded corners; a circle eight corners round it, its radius scaled by
/// the larger of the entity's X and Y; a capsule four corners round each end; a polygon the convex
/// pieces Physics 2D cuts it into; an edge each of its lines a thin strip.
/// </para>
/// </remarks>
[EditorOnly]
public sealed class Colliders2DGeometry : IPlugin, IStaticGeometry2D
{
    /// <summary>How far each way of its line an edge's strip reaches, in units.</summary>
    internal const float EdgeReach = 0.02f;

    /// <summary>How far a corner of the eight round a circle is from its middle, for its radius: each side then touches it.</summary>
    private static readonly float Round = 1f / MathF.Cos(MathF.PI / 8f);

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        world.Services.Remove<IStaticGeometry2D>();
        world.Services.Add<IStaticGeometry2D>(this);
    }

    /// <inheritdoc/>
    public IReadOnlyList<Vector2[]> StaticOutlines(World world, IReadOnlyCollection<ulong> entities)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entities);
        var outlines = new List<Vector2[]>();
        ComponentId global = world.GlobalTransform().Id;
        ComponentId rigidbody = world.Component<Rigidbody2D>().Id;
        ComponentId box = world.Component<BoxCollider2D>().Id;
        ComponentId circle = world.Component<CircleCollider2D>().Id;
        ComponentId capsule = world.Component<CapsuleCollider2D>().Id;
        ComponentId polygon = world.Component<PolygonCollider2D>().Id;
        ComponentId edge = world.Component<EdgeCollider2D>().Id;

        foreach (ulong entity in entities)
        {
            ComponentId[] carried = world.ComponentsOf(entity);
            if (!carried.Any(component => component == box || component == circle || component == capsule || component == polygon || component == edge)
                || !StandsStill(world, entity, rigidbody))
            {
                continue;
            }

            Frame2D frame = carried.Contains(global) ? Frame2D.Of(Read<GlobalTransform>(world, entity, global)) : Frame2D.Identity;
            int first = outlines.Count;
            if (carried.Contains(box) && Read<BoxCollider2D>(world, entity, box) is { IsTrigger: false } boxed)
            {
                outlines.Add(Box(frame, boxed.Offset, boxed.Size / 2f, MathF.Max(boxed.EdgeRadius, 0f)));
            }

            if (carried.Contains(circle) && Read<CircleCollider2D>(world, entity, circle) is { IsTrigger: false } round)
            {
                Vector2 middle = frame.Apply(round.Offset);
                float radius = MathF.Abs(round.Radius) * MathF.Max(new Vector2(frame.Xx, frame.Xy).Length(), new Vector2(frame.Yx, frame.Yy).Length()) * Round;
                outlines.Add([.. Enumerable.Range(0, 8).Select(at => middle + (radius * Way(((at * 2) + 1) * MathF.PI / 8f)))]);
            }

            if (carried.Contains(capsule) && Read<CapsuleCollider2D>(world, entity, capsule) is { IsTrigger: false } pill)
            {
                outlines.Add(Capsule(frame, pill));
            }

            if (carried.Contains(polygon) && Read<PolygonCollider2D>(world, entity, polygon) is { IsTrigger: false } shape)
            {
                var corners = new Vector2[shape.Points.Count];
                for (int at = 0; at < corners.Length; at++)
                {
                    corners[at] = shape.Points[at] + shape.Offset;
                }

                outlines.AddRange(ConvexPieces.Of(corners).Select(piece => piece.Select(frame.Apply).ToArray()));
            }

            if (carried.Contains(edge) && Read<EdgeCollider2D>(world, entity, edge) is { IsTrigger: false } line)
            {
                for (int at = 0; at + 1 < line.Points.Count; at++)
                {
                    Vector2 from = frame.Apply(line.Points[at] + line.Offset);
                    Vector2 to = frame.Apply(line.Points[at + 1] + line.Offset);
                    if (Vector2.DistanceSquared(from, to) > 1e-10f)
                    {
                        Vector2 way = Vector2.Normalize(to - from);
                        Vector2 across = new Vector2(-way.Y, way.X) * EdgeReach;
                        outlines.Add([from - across, to - across, to + across, from + across]);
                    }
                }
            }

            // A frame that mirrors winds what it places the other way round.
            if ((frame.Xx * frame.Yy) - (frame.Yx * frame.Xy) < 0f)
            {
                for (int at = first; at < outlines.Count; at++)
                {
                    Array.Reverse(outlines[at]);
                }
            }
        }

        return outlines;
    }

    /// <inheritdoc/>
    public bool MeetsTiles(World world, ulong entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        ComponentId tiles = world.Component<TilemapCollider2D>().Id;
        return world.ComponentsOf(entity).Contains(tiles)
            && !Read<TilemapCollider2D>(world, entity, tiles).IsTrigger
            && StandsStill(world, entity, world.Component<Rigidbody2D>().Id);
    }

    /// <summary>Whether an entity's colliders stand still: no Rigidbody 2D on it or above it, or the nearest Static.</summary>
    private static bool StandsStill(World world, ulong entity, ComponentId rigidbody)
    {
        for (ulong? at = entity; at is { } one; at = world.ParentOf(one))
        {
            if (world.ComponentsOf(one).Contains(rigidbody))
            {
                return Read<Rigidbody2D>(world, one, rigidbody).Type == BodyType2D.Static;
            }
        }

        return true;
    }

    /// <summary>
    /// A box <paramref name="half"/> each way about <paramref name="offset"/>: its four corners, or, grown
    /// by <paramref name="radius"/> all round, eight whose sides each touch it, counter-clockwise.
    /// </summary>
    private static Vector2[] Box(Frame2D frame, Vector2 offset, Vector2 half, float radius)
    {
        half = Vector2.Abs(half);
        if (radius <= 0f)
        {
            return [frame.Apply(offset - half), frame.Apply(offset + new Vector2(half.X, -half.Y)), frame.Apply(offset + half), frame.Apply(offset + new Vector2(-half.X, half.Y))];
        }

        // Each round corner cut across at 45 degrees, the cut touching it.
        float cut = radius * (MathF.Sqrt(2f) - 1f);
        (float x, float y, float outX, float outY) = (half.X, half.Y, half.X + radius, half.Y + radius);
        Vector2[] corners =
        [
            new(-x - cut, -outY), new(x + cut, -outY), new(outX, -y - cut), new(outX, y + cut),
            new(x + cut, outY), new(-x - cut, outY), new(-outX, y + cut), new(-outX, -y - cut),
        ];
        return [.. corners.Select(corner => frame.Apply(offset + corner))];
    }

    /// <summary>
    /// A capsule: four corners round each round end, its sides along its straight ones, counter-clockwise;
    /// a circle where it is no longer than it is wide.
    /// </summary>
    private static Vector2[] Capsule(Frame2D frame, in CapsuleCollider2D pill)
    {
        Vector2 size = Vector2.Abs(pill.Size);
        bool upright = pill.Direction == CapsuleDirection2D.Vertical;
        float radius = (upright ? size.X : size.Y) / 2f;
        float reach = MathF.Max(((upright ? size.Y : size.X) / 2f) - radius, 0f);
        Vector2 along = upright ? Vector2.UnitY : Vector2.UnitX;
        float start = upright ? 0f : -MathF.PI / 2f;
        var corners = new Vector2[8];
        for (int at = 0; at < 4; at++)
        {
            // The first end's four corners from its side round, then the other end's.
            float angle = start + (((at * 2) + 1) * MathF.PI / 8f);
            corners[at] = pill.Offset + (along * reach) + (radius * Round * Way(angle));
            corners[at + 4] = pill.Offset - (along * reach) + (radius * Round * Way(angle + MathF.PI));
        }

        return [.. corners.Select(frame.Apply)];
    }

    private static Vector2 Way(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    private static T Read<T>(World world, ulong entity, ComponentId component)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[ComponentType<T>.Size];
        world.ReadComponent(entity, component, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
