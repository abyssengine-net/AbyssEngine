using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// The colliders that stand still, as triangles for a navmesh's bake (<see cref="IStaticGeometry3D"/>):
/// ground and what is on a Static body, each shape where its entity puts it and facing out; what is on
/// a body that moves, and a trigger, left out.
/// </summary>
public sealed partial class Physics3DTests
{
    /// <summary>
    /// Ground's box is its twelve triangles about where it stands, its top facing up; a crate on a
    /// Dynamic body and a trigger are left out; a box under a Static body is in.
    /// </summary>
    [Fact]
    public void TheCollidersThatStandStillAreGivenAsTriangles()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DGeometry());
        IStaticGeometry3D statics = _world.Services.Get<IStaticGeometry3D>();

        ulong ground = Ground(new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f));
        ulong crate = Crate(new Vector3(0f, 2f, 0f));
        ulong trigger = Spawn(new Vector3(5f, 0f, 0f), (_box, new BoxCollider3D { Size = Vector3.One, IsTrigger = true }));
        ulong wall = Spawn(new Vector3(-5f, 0f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }));
        ulong brick = Under(wall, new Vector3(0f, 1f, 0f), (_box, new BoxCollider3D { Size = Vector3.One }));

        MeshGeometry still = statics.StaticGeometry(_world, [ground, crate, trigger, wall, brick]);
        Assert.Equal(2 * 12 * 3, still.Indices.Length);
        Vector3[] grounds = [.. still.Positions.Take(36)];
        Assert.Equal(-10f, grounds.Min(point => point.X), 4);
        Assert.Equal(10f, grounds.Max(point => point.Z), 4);
        Assert.Equal((-0.2f, 0f), (grounds.Min(point => point.Y), grounds.Max(point => point.Y)), new Within(1e-4f));
        Assert.Equal((-5.5f, -4.5f), (still.Positions.Skip(36).Min(point => point.X), still.Positions.Skip(36).Max(point => point.X)), new Within(1e-4f));
        Assert.Equal(1.5f, still.Positions.Skip(36).Max(point => point.Y), 4);

        int up = 0;
        for (int at = 0; at < 36; at += 3)
        {
            Vector3 a = still.Positions[still.Indices[at]];
            Vector3 normal = Vector3.Cross(still.Positions[still.Indices[at + 1]] - a, still.Positions[still.Indices[at + 2]] - a);
            Vector3 middle = (a + still.Positions[still.Indices[at + 1]] + still.Positions[still.Indices[at + 2]]) / 3f;
            Assert.True(Vector3.Dot(normal, middle - new Vector3(0f, -0.1f, 0f)) > 0f, "each face facing out");
            up += normal.Y > 0f ? 1 : 0;
        }

        Assert.Equal(2, up);
    }

    /// <summary>A flat box, a floor of no height as a plane's collider is made, faces up on top and down below.</summary>
    [Fact]
    public void AFlatBoxFacesUpOnTop()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DGeometry());
        ulong floor = Ground(Vector3.Zero, new Vector3(10f, 0f, 10f));

        MeshGeometry flat = _world.Services.Get<IStaticGeometry3D>().StaticGeometry(_world, [floor]);
        var normals = new List<Vector3>();
        for (int at = 0; at < flat.Indices.Length; at += 3)
        {
            Vector3 a = flat.Positions[flat.Indices[at]];
            normals.Add(Vector3.Cross(flat.Positions[flat.Indices[at + 1]] - a, flat.Positions[flat.Indices[at + 2]] - a));
        }

        Assert.Equal(2, normals.Count(normal => normal.Y > 1f));
        Assert.Equal(2, normals.Count(normal => normal.Y < -1f));
    }

    /// <summary>A sphere is round its middle at its radius scaled by the largest scale; a capsule as long as its height along its axis.</summary>
    [Fact]
    public void SpheresAndCapsulesAreFacesCloseToTheirRound()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DGeometry());
        IStaticGeometry3D statics = _world.Services.Get<IStaticGeometry3D>();

        ulong ball = Spawn(new Vector3(3f, 0f, 0f), new Vector3(1f, 2f, 1f), (_sphere, new SphereCollider3D { Radius = 0.5f }), (_box, new BoxCollider3D { IsTrigger = true }));
        MeshGeometry round = statics.StaticGeometry(_world, [ball]);
        Assert.NotEmpty(round.Indices);
        Assert.All(round.Positions, point => Assert.InRange(Vector3.Distance(point, new Vector3(3f, 0f, 0f)), 0.98f, 1.0001f));

        ulong pill = Spawn(Vector3.Zero, (_capsule, new CapsuleCollider3D { Radius = 0.5f, Height = 3f, Direction = CapsuleDirection3D.X }));
        MeshGeometry capsule = statics.StaticGeometry(_world, [pill]);
        Assert.Equal((-1.5f, 1.5f), (capsule.Positions.Min(point => point.X), capsule.Positions.Max(point => point.X)), new Within(1e-4f));
        Assert.Equal(0.5f, capsule.Positions.Max(point => point.Y), 3);
    }

    /// <summary>Two numbers the same within a distance.</summary>
    private sealed class Within(float within) : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) a, (float, float) b) => MathF.Abs(a.Item1 - b.Item1) <= within && MathF.Abs(a.Item2 - b.Item2) <= within;

        public int GetHashCode((float, float) pair) => 0;
    }
}
