using Abyss.Core;

namespace Abyss.Physics3D;

/// <remarks>The meshes mesh colliders are made of; see <see cref="MeshOf"/>.</remarks>
internal sealed partial class PhysicsWorld3D
{
    /// <summary>What Physics 3D bakes of a model's meshes as the editor imports it is kept as: <see cref="Schedule.BakeInEditor"/>.</summary>
    internal const string Baker = "abyss.physics3d";

    private readonly Dictionary<ulong, (nint Made, uint Revision)> _meshes = [];
    private readonly HashSet<ulong> _meshesAsked = [];

    /// <summary>The shapes code worked out ahead and handed over with its meshes, by mesh, with the revision of the data each is of.</summary>
    private readonly Dictionary<ulong, (uint Revision, nint Made)> _handed = [];

    /// <summary>
    /// Each entity with a Rigidbody 3D whose Type is Dynamic, as the body system found it this step:
    /// a body whose mesh colliders are their meshes' hulls.
    /// </summary>
    internal HashSet<ulong> Dynamic { get; } = [];

    /// <summary>
    /// What a mesh replaced and the shape handed over with it are done under, and what the step asks a
    /// mesh's revision and takes its shape under: so the step sees the new data with its shape, or neither.
    /// </summary>
    internal Lock Handing { get; } = new();

    /// <summary>How many meshes Jolt holds for mesh colliders: one for each mesh a collider asked for this step.</summary>
    internal int MeshCount => _meshes.Count;

    /// <summary>How many meshes were restored from what the editor baked of them, rather than made of their corners as the game plays.</summary>
    internal int MeshesRestored { get; private set; }

    /// <summary>How many meshes were made of their corners and triangles in the step.</summary>
    internal int MeshesMade { get; private set; }

    /// <summary>How many shapes code worked out ahead and handed over were taken for a mesh's collider, the step making nothing.</summary>
    internal int MeshesHanded { get; private set; }

    /// <summary>
    /// Keeps a shape code worked out ahead of <paramref name="mesh"/>'s data at <paramref name="revision"/>,
    /// for the next step that asks; one handed over before and not taken is let go of. Under <see cref="Handing"/>.
    /// </summary>
    internal void Hand(ulong mesh, uint revision, nint made)
    {
        if (_handed.Remove(mesh, out (uint Revision, nint Made) was))
        {
            Jolt.DestroyMesh(was.Made);
        }

        _handed[mesh] = (revision, made);
    }

    /// <summary>
    /// <paramref name="mesh"/> as Jolt holds it for colliders, and the revision of its data it is of: made
    /// the first step one asks for it and kept while one does - the shape code handed over with the mesh's
    /// data, where it did (<see cref="Physics3D.UpdateMesh"/>); else restored from what the editor baked of
    /// it as its model was imported; else made of its corners and triangles, in the step. Zero for a mesh
    /// not loaded yet, asked again the next step, and for one not of triangles. A mesh whose data code
    /// replaced since (<see cref="World.UpdateMesh"/>) is made again of what it is now, and the bodies made
    /// of it made again with it, as their shapes are not what they were made of
    /// (<see cref="ShapeSpec3D.MeshMade"/>).
    /// </summary>
    internal (nint Made, uint Revision) MeshOf(MeshId mesh, AssetAccess assets)
    {
        _meshesAsked.Add(mesh.Value);
        uint revision;
        (uint Revision, nint Made)? handed = null;
        lock (Handing)
        {
            revision = assets.MeshRevision(mesh);
            if (_handed.Remove(mesh.Value, out (uint Revision, nint Made) given))
            {
                handed = given;
            }
        }

        bool held = _meshes.TryGetValue(mesh.Value, out (nint Made, uint Revision) kept);
        if (handed is { } shape)
        {
            if (shape.Revision == revision)
            {
                if (held)
                {
                    Jolt.DestroyMesh(kept.Made);
                }

                _meshes[mesh.Value] = (shape.Made, revision);
                MeshesHanded++;
                return (shape.Made, revision);
            }

            // Of data the mesh no longer has, replaced again since without one.
            Jolt.DestroyMesh(shape.Made);
        }

        if (held)
        {
            if (kept.Revision == revision)
            {
                return (kept.Made, revision);
            }

            Jolt.DestroyMesh(kept.Made);
            _meshes.Remove(mesh.Value);
        }

        if (revision == 0 && assets.Baked(mesh, Baker) is { } baked && Jolt.Restore(baked) is var restored && restored != 0)
        {
            _meshes[mesh.Value] = (restored, revision);
            MeshesRestored++;
            return (restored, revision);
        }

        if (assets.MeshGeometry(mesh) is not { } geometry)
        {
            return (0, revision);
        }

        nint made = Jolt.CreateMesh(geometry);
        if (made != 0)
        {
            _meshes[mesh.Value] = (made, revision);
            MeshesMade++;
        }

        return (made, revision);
    }

    /// <summary>The meshes no collider asked for this step let go of; a body made of one keeps what it was made of.</summary>
    private void ForgetMeshesUnasked()
    {
        foreach ((ulong mesh, (nint made, _)) in _meshes)
        {
            if (!_meshesAsked.Contains(mesh))
            {
                Jolt.DestroyMesh(made);
                _meshes.Remove(mesh);
            }
        }

        _meshesAsked.Clear();
    }

    /// <summary>Lets go of every mesh Jolt holds for colliders, and every shape handed over and not taken.</summary>
    private void ForgetMeshes()
    {
        foreach ((nint mesh, _) in _meshes.Values)
        {
            Jolt.DestroyMesh(mesh);
        }

        lock (Handing)
        {
            foreach ((_, nint made) in _handed.Values)
            {
                Jolt.DestroyMesh(made);
            }

            _handed.Clear();
        }

        _meshes.Clear();
        _meshesAsked.Clear();
    }
}
