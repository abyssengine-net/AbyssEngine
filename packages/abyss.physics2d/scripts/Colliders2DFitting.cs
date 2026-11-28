using System.Numerics;
using Abyss.Core;
using Abyss.Physics2D;

[assembly: AbyssPlugin<Colliders2DFitting>]

namespace Abyss.Physics2D;

/// <summary>
/// A collider put on an entity in the editor fits what the entity draws - its sprite's rectangle,
/// or its mesh's box across X and Y - as it is added: a box its size, a circle round it, a capsule
/// along its longer side, a polygon at its corners. An entity that draws nothing keeps the
/// collider's own defaults. And as the entity's sprite is resized in the editor, every collider on
/// it is stretched with it.
/// </summary>
[EditorOnly]
public sealed class Colliders2DFitting : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref BoxCollider2D box) =>
        {
            if (Drawn(world, entity) is { } drawn)
            {
                box.Size = drawn.Size;
                box.Offset = drawn.Middle;
            }
        });

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref CircleCollider2D circle) =>
        {
            if (Drawn(world, entity) is { } drawn)
            {
                circle.Radius = MathF.Max(drawn.Size.X, drawn.Size.Y) / 2f;
                circle.Offset = drawn.Middle;
            }
        });

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref CapsuleCollider2D capsule) =>
        {
            if (Drawn(world, entity) is { } drawn)
            {
                capsule.Size = drawn.Size;
                capsule.Direction = drawn.Size.X > drawn.Size.Y ? CapsuleDirection2D.Horizontal : CapsuleDirection2D.Vertical;
                capsule.Offset = drawn.Middle;
            }
        });

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref PolygonCollider2D polygon) =>
        {
            if (Drawn(world, entity) is { } drawn)
            {
                Vector2 half = drawn.Size / 2f;
                polygon.Points = [new(-half.X, -half.Y), new(half.X, -half.Y), new(half.X, half.Y), new(-half.X, half.Y)];
                polygon.Offset = drawn.Middle;
            }
        });

        Follow(schedule);
    }

    /// <summary>
    /// Every collider on an entity whose sprite is resized in the editor stretched as the sprite is,
    /// each way: its size, offset, points and radii, so one fitted stays fitted.
    /// </summary>
    private static void Follow(Schedule schedule)
    {
        schedule.WhenSpriteResizedInEditor(static (World _, ulong _, Vector2 from, Vector2 to, ref BoxCollider2D box) =>
        {
            Vector2 by = Stretch(from, to);
            box.Size *= by;
            box.Offset *= by;
            box.EdgeRadius *= MathF.Min(by.X, by.Y);
        });

        schedule.WhenSpriteResizedInEditor(static (World _, ulong _, Vector2 from, Vector2 to, ref CircleCollider2D circle) =>
        {
            circle.Radius *= Larger(from, to);
            circle.Offset *= Stretch(from, to);
        });

        schedule.WhenSpriteResizedInEditor(static (World _, ulong _, Vector2 from, Vector2 to, ref CapsuleCollider2D capsule) =>
        {
            Vector2 by = Stretch(from, to);
            capsule.Size *= by;
            capsule.Offset *= by;
        });

        schedule.WhenSpriteResizedInEditor(static (World _, ulong _, Vector2 from, Vector2 to, ref PolygonCollider2D polygon) =>
        {
            Vector2 by = Stretch(from, to);
            foreach (ref Vector2 point in polygon.Points.AsSpan())
            {
                point *= by;
            }

            polygon.Offset *= by;
            polygon.EdgeRadius *= MathF.Min(by.X, by.Y);
        });

        schedule.WhenSpriteResizedInEditor(static (World _, ulong _, Vector2 from, Vector2 to, ref EdgeCollider2D edge) =>
        {
            Vector2 by = Stretch(from, to);
            foreach (ref Vector2 point in edge.Points.AsSpan())
            {
                point *= by;
            }

            edge.Offset *= by;
        });
    }

    /// <summary>How much a sprite grew each way, from <paramref name="from"/> to <paramref name="to"/>: none along a side it had no size on.</summary>
    private static Vector2 Stretch(Vector2 from, Vector2 to) =>
        new(from.X > 0f ? to.X / from.X : 1f, from.Y > 0f ? to.Y / from.Y : 1f);

    /// <summary>How much its larger side grew, which a circle round it grows by.</summary>
    private static float Larger(Vector2 from, Vector2 to)
    {
        float was = MathF.Max(from.X, from.Y);
        return was > 0f ? MathF.Max(to.X, to.Y) / was : 1f;
    }

    /// <summary>The rectangle across X and Y round what the entity draws itself, in its own units, or null for one that draws nothing.</summary>
    private static (Vector2 Size, Vector2 Middle)? Drawn(World world, ulong entity)
    {
        HandlePlacement placed = world.Placements([entity])[0];
        if (!placed.DrawsItself || placed.OwnHalf.X <= 0f || placed.OwnHalf.Y <= 0f)
        {
            return null;
        }

        return (new Vector2(placed.OwnHalf.X, placed.OwnHalf.Y) * 2f, new Vector2(placed.OwnCenter.X, placed.OwnCenter.Y));
    }
}
