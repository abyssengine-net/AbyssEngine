using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// A Mesh Collider 3D's shape of a mesh's data, worked out ahead — on whatever thread a game's
/// generation runs on — and handed to Physics 3D with the mesh in one call
/// (<see cref="Physics3D.CreateMesh"/>, <see cref="Physics3D.UpdateMesh"/>), so the physics step makes
/// nothing of it: a block world's chunk built whole, mesh and collider, away from the game.
/// </summary>
/// <remarks>
/// <para>
/// <b>Without one</b> a Mesh Collider 3D's shape is made of its mesh's data in the physics step that
/// first asks for it, on the engine thread: a millisecond or so for a chunk.
/// </para>
/// <para>
/// <b>Its triangles are always worked out</b>, for a collider on ground or a Static or Kinematic body;
/// its hull, the smallest convex shape round it, where <c>hull</c> says so, for a collider that is
/// Convex, a trigger, or on a Dynamic body. A part not worked out is made as a collider first asks for it.
/// </para>
/// <para>
/// Handed over, it is Physics 3D's; one never handed over is let go of with <see cref="Dispose"/>, or
/// by the collector.
/// </para>
/// </remarks>
public sealed class MeshShape3D : IDisposable
{
    private nint _mesh;

    private MeshShape3D(nint mesh) => _mesh = mesh;

    /// <summary>Lets go of a shape never handed over nor disposed of.</summary>
    ~MeshShape3D() => Release();

    /// <summary>Whether it has been handed over to Physics 3D, or let go of: either way it is no longer the caller's to hand.</summary>
    public bool IsHandedOver => Volatile.Read(ref _mesh) == 0;

    /// <summary>Whether its triangles, or its hull where <paramref name="hull"/> says so, have been worked out, while it is still the caller's.</summary>
    internal bool IsWorkedOut(bool hull) => Volatile.Read(ref _mesh) is var mesh && mesh != 0 && Jolt.MeshWorkedOut(mesh, hull ? 1 : 0) != 0;

    /// <summary>
    /// The shape of <paramref name="data"/>'s triangles, worked out now, on this thread — and its hull too,
    /// where <paramref name="hull"/> says so. Any thread, as many at once as there are threads.
    /// </summary>
    /// <param name="data">The mesh's corners and triangles, as <see cref="World.CreateMesh"/> takes them; its normals and texture coordinates play no part.</param>
    /// <param name="hull">Whether its hull is worked out too, for a collider that is Convex, a trigger, or on a Dynamic body.</param>
    /// <exception cref="ArgumentException">The data is not whole triples, names a corner it does not have, or its triangles make no shape.</exception>
    public static unsafe MeshShape3D Prepare(in MeshData data, bool hull = false)
    {
        if (data.Positions.IsEmpty || data.Positions.Length % 3 != 0 || data.Indices.Length % 3 != 0)
        {
            throw new ArgumentException("A shape is made of whole x, y, z corners and whole triangles of three of them.", nameof(data));
        }

        ReadOnlySpan<Vector3> corners = MemoryMarshal.Cast<float, Vector3>(data.Positions);
        nint mesh;
        fixed (Vector3* positions = corners)
        fixed (uint* indices = data.Indices)
        {
            mesh = Jolt.CreateMesh(positions, corners.Length, indices, data.Indices.Length);
        }

        if (mesh == 0)
        {
            throw new ArgumentException($"A triangle names a corner the mesh does not have: it has {corners.Length}.", nameof(data));
        }

        if (Jolt.PrepareMesh(mesh, 0) == 0)
        {
            Jolt.DestroyMesh(mesh);
            throw new ArgumentException("Its triangles make no shape a collider can meet: none, or none with any area.", nameof(data));
        }

        // A hull that cannot be worked out — every corner on a line — is a collider that meets nothing, as
        // one made in the step would be.
        if (hull)
        {
            Jolt.PrepareMesh(mesh, 1);
        }

        return new MeshShape3D(mesh);
    }

    /// <summary>Lets go of it, where it was never handed over.</summary>
    public void Dispose()
    {
        Release();
        GC.SuppressFinalize(this);
    }

    /// <summary>The shape, as Jolt holds it, made Physics 3D's: it is no longer the caller's.</summary>
    /// <exception cref="InvalidOperationException">It was handed over, or let go of, already.</exception>
    internal nint Take()
    {
        nint mesh = Interlocked.Exchange(ref _mesh, 0);
        if (mesh == 0)
        {
            throw new InvalidOperationException("This shape was handed over, or let go of, already: prepare one for each mesh.");
        }

        GC.SuppressFinalize(this);
        return mesh;
    }

    private void Release()
    {
        nint mesh = Interlocked.Exchange(ref _mesh, 0);
        if (mesh != 0)
        {
            Jolt.DestroyMesh(mesh);
        }
    }
}
