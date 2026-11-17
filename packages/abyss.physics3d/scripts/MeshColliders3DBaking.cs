using Abyss.Core;
using Abyss.Physics3D;

[assembly: AbyssPlugin<MeshColliders3DBaking>]

namespace Abyss.Physics3D;

/// <summary>
/// The shapes a Mesh Collider 3D is made of, baked as the editor imports a model ticked for Physics
/// 3D — each mesh's triangles and its hull, saved as Jolt saves them — so a game restores them
/// rather than working them out as it starts; and a model ticked as a Mesh Collider 3D of one of its
/// meshes is added.
/// </summary>
/// <remarks>
/// What is baked is Jolt's, so its version is the baker's: a Jolt of another version bakes every
/// ticked model again, and a game finding a bake of another version works the shapes out instead.
/// </remarks>
[EditorOnly]
public sealed class MeshColliders3DBaking : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        schedule.BakeInEditor(PhysicsWorld3D.Baker, "Physics 3D", $"Jolt {Jolt.GetVersion()}, shapes 1", Bake);
        schedule.WhenAddedInEditor(static (World world, ulong entity, ref MeshCollider3D _) =>
        {
            if (world.MeshCarried(entity) is { Value: not 0 } mesh)
            {
                world.WantBaked(mesh, PhysicsWorld3D.Baker);
            }
        });
    }

    /// <summary>A mesh's triangles' shape and its hull, saved; null where they make none.</summary>
    private static byte[]? Bake(MeshGeometry geometry)
    {
        nint mesh = Jolt.CreateMesh(geometry);
        if (mesh == 0)
        {
            return null;
        }

        try
        {
            return Jolt.Save(mesh);
        }
        finally
        {
            Jolt.DestroyMesh(mesh);
        }
    }
}
