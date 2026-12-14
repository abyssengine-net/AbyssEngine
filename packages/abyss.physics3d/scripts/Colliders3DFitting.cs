using System.Numerics;
using Abyss.Core;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Colliders3DFitting>]

namespace Abyss.Physics3D;

/// <summary>
/// A collider put on an entity in the editor fits what the entity draws - its mesh's box, or its
/// sprite's rectangle - as it is added: a box its size, a sphere round it, a capsule along its longest
/// side, a cylinder along the axis it is roundest about. An entity that draws nothing keeps the
/// collider's own defaults.
/// </summary>
[EditorOnly]
public sealed class Colliders3DFitting : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref BoxCollider3D box) =>
        {
            if (Drawn(world, entity) is { } drawn)
            {
                box.Size = drawn.Half * 2f;
                box.Offset = drawn.Middle;
            }
        });

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref SphereCollider3D sphere) =>
        {
            if (Drawn(world, entity) is { } drawn)
            {
                sphere.Radius = MathF.Max(drawn.Half.X, MathF.Max(drawn.Half.Y, drawn.Half.Z));
                sphere.Offset = drawn.Middle;
            }
        });

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref CapsuleCollider3D capsule) =>
        {
            if (Drawn(world, entity) is { } drawn)
            {
                Vector3 half = drawn.Half;
                (CapsuleDirection3D direction, float along, float across) =
                    half.Y >= half.X && half.Y >= half.Z ? (CapsuleDirection3D.Y, half.Y, MathF.Max(half.X, half.Z))
                    : half.X >= half.Z ? (CapsuleDirection3D.X, half.X, MathF.Max(half.Y, half.Z))
                    : (CapsuleDirection3D.Z, half.Z, MathF.Max(half.X, half.Y));
                capsule.Direction = direction;
                capsule.Radius = across;
                capsule.Height = MathF.Max(along, across) * 2f;
                capsule.Offset = drawn.Middle;
            }
        });

        schedule.WhenAddedInEditor(static (World world, ulong entity, ref CylinderCollider3D cylinder) =>
        {
            if (Drawn(world, entity) is { } drawn)
            {
                // Along the axis what it draws is roundest about, its two sides across it the most
                // alike - a coin's, a log's, a person's - and upright where that is more than one, as
                // for a cube: a coin is widest across the way it stands.
                Vector3 half = drawn.Half;
                (CylinderDirection3D direction, float along, float across, float unlike) = (CylinderDirection3D.Y, half.Y, MathF.Max(half.X, half.Z), MathF.Abs(half.X - half.Z));
                if (MathF.Abs(half.Y - half.Z) < unlike - 1e-4f)
                {
                    (direction, along, across, unlike) = (CylinderDirection3D.X, half.X, MathF.Max(half.Y, half.Z), MathF.Abs(half.Y - half.Z));
                }

                if (MathF.Abs(half.X - half.Y) < unlike - 1e-4f)
                {
                    (direction, along, across) = (CylinderDirection3D.Z, half.Z, MathF.Max(half.X, half.Y));
                }

                cylinder.Direction = direction;
                cylinder.Radius = across;
                cylinder.Height = along * 2f;
                cylinder.Offset = drawn.Middle;
            }
        });
    }

    /// <summary>The box round what the entity draws itself, its half sizes and middle in its own units, or null for one that draws nothing.</summary>
    private static (Vector3 Half, Vector3 Middle)? Drawn(World world, ulong entity)
    {
        HandlePlacement placed = world.Placements([entity])[0];
        if (!placed.DrawsItself || (placed.OwnHalf.X <= 0f && placed.OwnHalf.Y <= 0f && placed.OwnHalf.Z <= 0f))
        {
            return null;
        }

        return (Vector3.Max(placed.OwnHalf, Vector3.Zero), placed.OwnCenter);
    }
}
