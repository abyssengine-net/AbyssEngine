using System.Numerics;
using System.Runtime.Intrinsics;
using Abyss.Core;
using Abyss.Physics2D;

[assembly: AbyssPlugin<Physics2DGizmos>]

namespace Abyss.Physics2D;

/// <summary>
/// The outlines of the colliders of what is picked, in the Scene view, as the editor draws them while
/// editing and while playing: a box's, a circle's, a capsule's, a polygon's corners, an edge's line
/// and a Tilemap's outline, in collider green, where the entity's GlobalTransform puts them.
/// </summary>
[EditorOnly]
public sealed class Physics2DGizmos : IPlugin
{
    /// <summary>What colliders are outlined in: collider green, #91F48B.</summary>
    public static readonly Vector4 Green = new(145f / 255f, 244f / 255f, 139f / 255f, 1f);

    /// <summary>How many straight pieces a round end is drawn with.</summary>
    private const int Arc = 12;

    /// <summary>Each picked Tilemap's outline as last asked of the world, by its entity, with its version.</summary>
    private readonly Dictionary<ulong, (ulong Version, IReadOnlyList<TileOutline> Outlines)> _tiles = [];

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        ComponentType<GlobalTransform> global = world.GlobalTransform();

        Outline(schedule, global, world.Component<BoxCollider2D>(), static (gizmos, at, in box) =>
        {
            Vector2 half = box.Size / 2f;
            float r = box.EdgeRadius;
            if (r <= 0f)
            {
                Span<Vector3> corners =
                [
                    at.Point(box.Offset + new Vector2(-half.X, -half.Y)),
                    at.Point(box.Offset + new Vector2(half.X, -half.Y)),
                    at.Point(box.Offset + new Vector2(half.X, half.Y)),
                    at.Point(box.Offset + new Vector2(-half.X, half.Y)),
                ];
                gizmos.Lineloop(corners, Green);
                return;
            }

            // Rounded: each corner a quarter circle, the sides between.
            Span<Vector3> round = stackalloc Vector3[(Arc + 1) * 4];
            int made = 0;
            Vector2[] centers = [new(half.X, half.Y), new(-half.X, half.Y), new(-half.X, -half.Y), new(half.X, -half.Y)];
            for (int corner = 0; corner < 4; corner++)
            {
                for (int step = 0; step <= Arc; step++)
                {
                    float angle = (corner * MathF.PI / 2f) + (step * MathF.PI / 2f / Arc);
                    round[made++] = at.Point(box.Offset + centers[corner] + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r));
                }
            }

            gizmos.Lineloop(round, Green);
        });

        Outline(schedule, global, world.Component<CircleCollider2D>(), static (gizmos, at, in circle) =>
            gizmos.Circle(at.Point(circle.Offset), at.Rotation, circle.Radius * at.LargerScale, Green));

        Outline(schedule, global, world.Component<CapsuleCollider2D>(), static (gizmos, at, in capsule) =>
        {
            bool upright = capsule.Direction == CapsuleDirection2D.Vertical;
            float radius = (upright ? capsule.Size.X : capsule.Size.Y) / 2f;
            float reach = MathF.Max(((upright ? capsule.Size.Y : capsule.Size.X) / 2f) - radius, 0f);
            Vector2 along = upright ? Vector2.UnitY : Vector2.UnitX;
            float start = upright ? 0f : -MathF.PI / 2f;
            Span<Vector3> outline = stackalloc Vector3[(Arc + 1) * 2];
            int made = 0;
            for (int end = 0; end < 2; end++)
            {
                Vector2 middle = capsule.Offset + (along * (end == 0 ? reach : -reach));
                for (int step = 0; step <= Arc; step++)
                {
                    float angle = start + (end * MathF.PI) + (step * MathF.PI / Arc);
                    outline[made++] = at.Point(middle + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius));
                }
            }

            gizmos.Lineloop(outline, Green);
        });

        Outline(schedule, global, world.Component<PolygonCollider2D>(), static (gizmos, at, in polygon) =>
        {
            ReadOnlySpan<Vector2> points = polygon.Points.AsReadOnlySpan();
            Span<Vector3> corners = stackalloc Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                corners[i] = at.Point(points[i] + polygon.Offset);
            }

            gizmos.Lineloop(corners, Green);
        });

        Outline(schedule, global, world.Component<EdgeCollider2D>(), static (gizmos, at, in edge) =>
        {
            ReadOnlySpan<Vector2> points = edge.Points.AsReadOnlySpan();
            Span<Vector3> line = stackalloc Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                line[i] = at.Point(points[i] + edge.Offset);
            }

            gizmos.Linestrip(line, Green);
        });

        // A Tilemap's outline: each loop round its solid tiles, and the top of each row of its one-way
        // tiles with a tick up from its middle, the way it is met from. Asked of the world again only
        // as its version changes.
        ComponentType<TilemapCollider2D> tiled = world.Component<TilemapCollider2D>();
        schedule.Add($"Physics 2D outlines {nameof(TilemapCollider2D)}", [global.Read(), tiled.Read()], context =>
        {
            if (context.Selection.IsEmpty)
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    if (context.Selection.IsSelected(entities[row]))
                    {
                        DrawTiles(context.Gizmos, new Placing(globals[row]), OutlinesOf(world, entities[row]));
                    }
                }
            }
        });

        // A one-way platform's way: its arc about its up, from its middle, the two sides of it to the middle.
        Outline(schedule, global, world.Component<PlatformEffector2D>(), static (gizmos, at, in effector) =>
        {
            if (!effector.UseOneWay)
            {
                return;
            }

            const float Reach = 0.5f;
            float arc = Math.Clamp(effector.SurfaceArc, 0f, 360f) * (MathF.PI / 180f);
            float from = (MathF.PI / 2f) + (effector.RotationalOffset * (MathF.PI / 180f)) - (arc / 2f);
            Span<Vector3> way = stackalloc Vector3[Arc + 3];
            way[0] = at.Point(Vector2.Zero);
            for (int step = 0; step <= Arc; step++)
            {
                float angle = from + (arc * step / Arc);
                way[step + 1] = at.Point(new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * Reach);
            }

            way[Arc + 2] = way[0];
            gizmos.Linestrip(way, Green);
        });
    }

    /// <summary>The outline of the Tilemap on <paramref name="entity"/>, asked again only where its version changed; none where it has no Tilemap.</summary>
    private IReadOnlyList<TileOutline> OutlinesOf(World world, ulong entity)
    {
        try
        {
            ulong version = world.Tilemaps.OutlineVersion(entity);
            if (!_tiles.TryGetValue(entity, out (ulong Version, IReadOnlyList<TileOutline> Outlines) kept) || kept.Version != version)
            {
                kept = (version, world.Tilemaps.Outlines(entity, out ulong made));
                kept.Version = made;
                _tiles[entity] = kept;
            }

            return kept.Outlines;
        }
        catch (Native.AbyssException)
        {
            return [];
        }
    }

    /// <summary>A Tilemap's outline: each loop, and each one-way line with a tick up from its middle a fifth of a unit long.</summary>
    private static void DrawTiles(Gizmos gizmos, Placing at, IReadOnlyList<TileOutline> outlines)
    {
        int most = outlines.Count == 0 ? 0 : outlines.Max(outline => outline.Points.Count);
        Span<Vector3> corners = most <= 256 ? stackalloc Vector3[256] : new Vector3[most];
        Span<Vector3> tick = stackalloc Vector3[2];
        foreach (TileOutline outline in outlines)
        {
            Span<Vector3> line = corners[..outline.Points.Count];
            for (int i = 0; i < line.Length; i++)
            {
                line[i] = at.Point(outline.Points[i]);
            }

            if (outline.Closed)
            {
                gizmos.Lineloop(line, Green);
                continue;
            }

            gizmos.Linestrip(line, Green);
            if (outline.OneWay && outline.Points.Count >= 2)
            {
                Vector2 middle = (outline.Points[0] + outline.Points[^1]) / 2f;
                tick[0] = at.Point(middle);
                tick[1] = at.Point(middle + new Vector2(0f, 0.2f));
                gizmos.Linestrip(tick, Green);
            }
        }
    }

    /// <summary>A system outlining each picked entity's colliders of <typeparamref name="T"/>.</summary>
    private static void Outline<T>(Schedule schedule, ComponentType<GlobalTransform> global, ComponentType<T> collider, Drawer<T> draw)
        where T : unmanaged
    {
        schedule.Add($"Physics 2D outlines {typeof(T).Name}", [global.Read(), collider.Read()], context =>
        {
            if (context.Selection.IsEmpty)
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<T> colliders = chunk.GetReadOnlySpan<T>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    if (context.Selection.IsSelected(entities[row]))
                    {
                        draw(context.Gizmos, new Placing(globals[row]), colliders[row]);
                    }
                }
            }
        });
    }

    /// <summary>Draws one collider's outline.</summary>
    private delegate void Drawer<T>(Gizmos gizmos, Placing at, in T collider)
        where T : unmanaged;

    /// <summary>Where an entity's own points are in the world, as its GlobalTransform puts them, scale and all.</summary>
    private readonly struct Placing(in GlobalTransform global)
    {
        private readonly Vector3 _x = Vector3OfAxis(global.AxisX);
        private readonly Vector3 _y = Vector3OfAxis(global.AxisY);
        private readonly Vector3 _origin = new(global.TranslationX, global.TranslationY, global.TranslationZ);

        /// <summary>The world's point for <paramref name="local"/>, across the entity's own X and Y.</summary>
        public Vector3 Point(Vector2 local) => _origin + (_x * local.X) + (_y * local.Y);

        /// <summary>How it is turned about Z, for a circle.</summary>
        public Quaternion Rotation => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(_x.Y, _x.X));

        /// <summary>The larger of its scales across X and Y, which a circle's radius is scaled by.</summary>
        public float LargerScale => MathF.Max(new Vector2(_x.X, _x.Y).Length(), new Vector2(_y.X, _y.Y).Length());

        private static Vector3 Vector3OfAxis(Vector128<float> axis) => new(axis.GetElement(0), axis.GetElement(1), axis.GetElement(2));
    }
}
