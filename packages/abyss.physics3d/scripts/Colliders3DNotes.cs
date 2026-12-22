using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Colliders3DNotes>]

namespace Abyss.Physics3D;

/// <summary>
/// What the Inspector says under a collider that will not meet things as its fields alone say: a mesh
/// collider that is its mesh's hull, on a Dynamic body or as a trigger, and one whose entity carries no
/// mesh; a terrain collider on a Dynamic body, and one whose entity has no Terrain.
/// </summary>
[EditorOnly]
public sealed class Colliders3DNotes : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        schedule.NoteInEditor(static (World world, ulong entity, in MeshCollider3D collider) =>
        {
            if (world.MeshCarried(entity) is not { Value: not 0 })
            {
                return "Its entity carries no mesh, so it meets nothing: a Mesh Collider 3D is made of its entity's own mesh.";
            }

            if (collider.Convex)
            {
                return null;
            }

            if (collider.IsTrigger)
            {
                return "As a trigger it is its mesh's hull: triangles have no inside to be in.";
            }

            return OnDynamic(world, entity)
                ? "Its body is Dynamic, so it is its mesh's hull: triangles have no inside to weigh or to push out of."
                : null;
        });

        schedule.NoteInEditor(static (World world, ulong entity, in TerrainCollider3D _) =>
        {
            if (world.ComponentByName("Terrain") is not { } terrain || !world.ComponentsOf(entity).Contains(terrain))
            {
                return "Its entity has no Terrain, so it meets nothing: a Terrain Collider 3D is made of its entity's own Terrain.";
            }

            return OnDynamic(world, entity)
                ? "Its body is Dynamic, so it meets nothing: a terrain has no inside to weigh or to push out of."
                : null;
        });
    }

    /// <summary>Whether the nearest entity with a Rigidbody 3D at or above <paramref name="entity"/> says Dynamic.</summary>
    private static bool OnDynamic(World world, ulong entity)
    {
        ComponentId rigidbody = world.Component<Rigidbody3D>().Id;
        ulong? at = entity;

        // No higher than a hierarchy goes, so a loop in one ends.
        for (int up = 0; up < 4096 && at is { } here; up++)
        {
            if (world.ComponentsOf(here).Contains(rigidbody))
            {
                return Read(world, here, rigidbody).Type == BodyType3D.Dynamic;
            }

            at = world.ParentOf(here);
        }

        return false;
    }

    private static Rigidbody3D Read(World world, ulong entity, ComponentId rigidbody)
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<Rigidbody3D>()];
        world.ReadComponent(entity, rigidbody, bytes);
        return MemoryMarshal.Read<Rigidbody3D>(bytes);
    }
}
