using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Native;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Colliders3DGeometry>]

namespace Abyss.Physics3D;

/// <summary>
/// The static colliders as triangles, for scene-derived data the editor computes without physics of
/// its own, such as a navmesh baked from colliders. Registers itself as the engine's
/// <see cref="IStaticGeometry3D"/> world service.
/// </summary>
/// <remarks>
/// Static means ground (a collider with no Rigidbody 3D on its entity or above it) or a collider whose
/// nearest Rigidbody 3D is Static; triggers collide with nothing and are left out. Each shape is as
/// Physics 3D builds it: a box is its six faces, scaled with its entity; a sphere, a capsule and a
/// cylinder are faces approximating their curves, the radius scaled by the larger scale across, as
/// their shapes are; a mesh collider is its entity's mesh triangles, convex or not; and a terrain
/// collider is two triangles a cell of its entity's Terrain, every one of its heights.
/// </remarks>
[EditorOnly]
public sealed class Colliders3DGeometry : IPlugin, IStaticGeometry3D
{
    /// <summary>How many faces go round a sphere, a capsule or a cylinder, and how many rows from its middle to each end.</summary>
    internal const int Around = 16;

    internal const int Rows = 4;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        world.Services.Remove<IStaticGeometry3D>();
        world.Services.Add<IStaticGeometry3D>(this);
    }

    /// <inheritdoc/>
    public MeshGeometry StaticGeometry(World world, IReadOnlyCollection<ulong> entities)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entities);
        var positions = new List<Vector3>();
        var indices = new List<uint>();
        ComponentId global = world.GlobalTransform().Id;
        ComponentId rigidbody = world.Component<Rigidbody3D>().Id;
        ComponentId box = world.Component<BoxCollider3D>().Id;
        ComponentId sphere = world.Component<SphereCollider3D>().Id;
        ComponentId capsule = world.Component<CapsuleCollider3D>().Id;
        ComponentId cylinder = world.Component<CylinderCollider3D>().Id;
        ComponentId mesh = world.Component<MeshCollider3D>().Id;
        ComponentId terrain = world.Component<TerrainCollider3D>().Id;

        foreach (ulong entity in entities)
        {
            ComponentId[] carried = world.ComponentsOf(entity);
            if (!carried.Any(component => component == box || component == sphere || component == capsule || component == cylinder || component == mesh || component == terrain)
                || !StandsStill(world, entity, rigidbody))
            {
                continue;
            }

            Frame3D frame = carried.Contains(global) ? Frame3D.Of(Read<GlobalTransform>(world, entity, global)) : Frame3D.Identity;
            if (carried.Contains(box) && Read<BoxCollider3D>(world, entity, box) is { IsTrigger: false } boxed)
            {
                Box(positions, indices, frame, boxed.Offset, boxed.Size);
            }

            if (carried.Contains(sphere) && Read<SphereCollider3D>(world, entity, sphere) is { IsTrigger: false } round)
            {
                Capsule(positions, indices, frame, round.Offset, CapsuleDirection3D.Y, round.Radius, 0f);
            }

            if (carried.Contains(capsule) && Read<CapsuleCollider3D>(world, entity, capsule) is { IsTrigger: false } pill)
            {
                Capsule(positions, indices, frame, pill.Offset, pill.Direction, pill.Radius, pill.Height);
            }

            if (carried.Contains(cylinder) && Read<CylinderCollider3D>(world, entity, cylinder) is { IsTrigger: false } drum)
            {
                Cylinder(positions, indices, frame, drum.Offset, drum.Direction, drum.Radius, drum.Height);
            }

            if (carried.Contains(mesh)
                && Read<MeshCollider3D>(world, entity, mesh) is { IsTrigger: false }
                && world.MeshCarried(entity) is { Value: not 0 } carriedMesh
                && world.MeshGeometry(carriedMesh) is { } geometry)
            {
                Mesh(positions, indices, frame, geometry);
            }

            if (carried.Contains(terrain) && Ground(world, entity) is { } ground)
            {
                Mesh(positions, indices, frame, ground.Triangles());
            }
        }

        return new MeshGeometry([.. positions], [.. indices]);
    }

    /// <summary>The ground of the Terrain on <paramref name="entity"/>; none where it has none, or its file cannot be read.</summary>
    private static TerrainGround? Ground(World world, ulong entity)
    {
        try
        {
            return world.Terrains.Ground(entity);
        }
        catch (AbyssException)
        {
            return null;
        }
    }

    /// <summary>Whether an entity's colliders stand still: no Rigidbody 3D on it or above it, or the nearest Static.</summary>
    private static bool StandsStill(World world, ulong entity, ComponentId rigidbody)
    {
        for (ulong? at = entity; at is { } one; at = world.ParentOf(one))
        {
            if (world.ComponentsOf(one).Contains(rigidbody))
            {
                return Read<Rigidbody3D>(world, one, rigidbody).Type == BodyType3D.Static;
            }
        }

        return true;
    }

    /// <summary>
    /// A box of <paramref name="size"/> about <paramref name="offset"/>, its six faces, each facing out
    /// along its axis: a flat one, a floor of no height, faces up on top and down below.
    /// </summary>
    private static void Box(List<Vector3> positions, List<uint> indices, Frame3D frame, Vector3 offset, Vector3 size)
    {
        Vector3 half = size / 2f;
        Vector3 Corner(int x, int y, int z) => frame.Apply(offset + new Vector3(x * half.X, y * half.Y, z * half.Z));
        for (int axis = 0; axis < 3; axis++)
        {
            foreach (int side in (int[])[-1, 1])
            {
                // The face's four corners, round it in order: the axis held at its side, the other two swept.
                Vector3[] face = new Vector3[4];
                for (int corner = 0; corner < 4; corner++)
                {
                    int u = corner is 1 or 2 ? 1 : -1;
                    int v = corner >= 2 ? 1 : -1;
                    face[corner] = axis switch
                    {
                        0 => Corner(side, u, v),
                        1 => Corner(u, side, v),
                        _ => Corner(u, v, side),
                    };
                }

                Vector3 outward = frame.Direction(axis switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ } * side);
                Triangle(positions, indices, face[0], face[1], face[2], outward);
                Triangle(positions, indices, face[0], face[2], face[3], outward);
            }
        }
    }

    /// <summary>
    /// A capsule along <paramref name="direction"/>, <paramref name="height"/> end to end, about
    /// <paramref name="offset"/>; a sphere where it is no longer than it is wide. Scaled as Physics 3D
    /// scales one: its radius by the larger of the scales across it, its length by the scale along it.
    /// </summary>
    private static void Capsule(List<Vector3> positions, List<uint> indices, in Frame3D frame, Vector3 offset, CapsuleDirection3D direction, float radius, float height)
    {
        (Vector3 scale, Quaternion rotation, _) = frame.Parts();
        (Vector3 along, Vector3 first, Vector3 second, float scaleAlong, float scaleAcross) = Axes((int)direction, scale);
        if (height == 0f)
        {
            // A sphere, with no length: the largest scale of all is its radius's.
            scaleAcross = MathF.Max(scaleAcross, scaleAlong);
        }

        float round = radius * scaleAcross;
        float reach = MathF.Max(0f, (height * scaleAlong / 2f) - round);
        Vector3 middle = frame.Apply(offset);
        along = Vector3.Transform(along, rotation);
        first = Vector3.Transform(first, rotation);
        second = Vector3.Transform(second, rotation);

        // Rows from the lower end up, the lower half ball's then the upper's, its middle the cylinder between.
        var rings = new List<Vector3[]>();
        for (int half = -1; half <= 1; half += 2)
        {
            for (int row = 0; row <= Rows; row++)
            {
                float up = half < 0 ? -MathF.PI / 2f * (1f - ((float)row / Rows)) : MathF.PI / 2f * row / Rows;
                float across = MathF.Cos(up) * round;
                Vector3 center = middle + (along * ((MathF.Sin(up) * round) + (half * reach)));
                var ring = new Vector3[Around];
                for (int at = 0; at < Around; at++)
                {
                    float turn = 2f * MathF.PI * at / Around;
                    ring[at] = center + (first * (MathF.Cos(turn) * across)) + (second * (MathF.Sin(turn) * across));
                }

                rings.Add(ring);
            }
        }

        for (int row = 0; row + 1 < rings.Count; row++)
        {
            for (int at = 0; at < Around; at++)
            {
                int next = (at + 1) % Around;
                Vector3 outward = rings[row][at] + rings[row + 1][next] - (2f * middle);
                Triangle(positions, indices, rings[row][at], rings[row][next], rings[row + 1][next], outward);
                Triangle(positions, indices, rings[row][at], rings[row + 1][next], rings[row + 1][at], outward);
            }
        }
    }

    /// <summary>
    /// A cylinder along <paramref name="direction"/>, <paramref name="height"/> end to end, about
    /// <paramref name="offset"/>: its side and its two flat ends. Scaled as Physics 3D scales one: its
    /// radius by the larger of the scales across it, its length by the scale along it.
    /// </summary>
    private static void Cylinder(List<Vector3> positions, List<uint> indices, in Frame3D frame, Vector3 offset, CylinderDirection3D direction, float radius, float height)
    {
        (Vector3 scale, Quaternion rotation, _) = frame.Parts();
        (Vector3 along, Vector3 first, Vector3 second, float scaleAlong, float scaleAcross) = Axes((int)direction, scale);
        float round = MathF.Abs(radius) * scaleAcross;
        Vector3 middle = frame.Apply(offset);
        along = Vector3.Transform(along, rotation) * (MathF.Abs(height) * scaleAlong / 2f);
        first = Vector3.Transform(first, rotation) * round;
        second = Vector3.Transform(second, rotation) * round;

        // The ring round each end, the lower then the upper; the side between them, each end a fan.
        var ends = new Vector3[2][];
        for (int end = 0; end < 2; end++)
        {
            Vector3 center = middle + (end == 0 ? -along : along);
            ends[end] = new Vector3[Around];
            for (int at = 0; at < Around; at++)
            {
                float turn = 2f * MathF.PI * at / Around;
                ends[end][at] = center + (first * MathF.Cos(turn)) + (second * MathF.Sin(turn));
            }
        }

        for (int at = 0; at < Around; at++)
        {
            int next = (at + 1) % Around;
            Vector3 outward = ends[0][at] + ends[1][next] - (2f * middle);
            Triangle(positions, indices, ends[0][at], ends[0][next], ends[1][next], outward);
            Triangle(positions, indices, ends[0][at], ends[1][next], ends[1][at], outward);
            Triangle(positions, indices, middle - along, ends[0][at], ends[0][next], -along);
            Triangle(positions, indices, middle + along, ends[1][at], ends[1][next], along);
        }
    }

    /// <summary>
    /// The axis a capsule or a cylinder lies along (0 X, 1 Y, 2 Z), two square to it, and the scales
    /// its length and its radius are scaled by: the one along it, and the larger of the two across it.
    /// </summary>
    private static (Vector3 Along, Vector3 First, Vector3 Second, float ScaleAlong, float ScaleAcross) Axes(int direction, Vector3 scale) => direction switch
    {
        0 => (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, scale.X, MathF.Max(scale.Y, scale.Z)),
        2 => (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, scale.Z, MathF.Max(scale.X, scale.Y)),
        _ => (Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX, scale.Y, MathF.Max(scale.X, scale.Z)),
    };

    /// <summary>A mesh's triangles where the entity puts them, kept facing the way they face as a mirroring scale turns them over.</summary>
    private static void Mesh(List<Vector3> positions, List<uint> indices, in Frame3D frame, MeshGeometry geometry)
    {
        uint first = (uint)positions.Count;
        foreach (Vector3 point in geometry.Positions)
        {
            positions.Add(frame.Apply(point));
        }

        bool mirrored = Vector3.Dot(Vector3.Cross(frame.X, frame.Y), frame.Z) < 0f;
        for (int at = 0; at + 2 < geometry.Indices.Length; at += 3)
        {
            indices.Add(first + geometry.Indices[at]);
            indices.Add(first + geometry.Indices[at + (mirrored ? 2 : 1)]);
            indices.Add(first + geometry.Indices[at + (mirrored ? 1 : 2)]);
        }
    }

    /// <summary>A triangle facing <paramref name="outward"/>, its corners turned round where they go round the other way.</summary>
    private static void Triangle(List<Vector3> positions, List<uint> indices, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
    {
        uint first = (uint)positions.Count;
        bool inward = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f;
        positions.AddRange([a, inward ? c : b, inward ? b : c]);
        indices.AddRange([first, first + 1, first + 2]);
    }

    private static T Read<T>(World world, ulong entity, ComponentId component)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[ComponentType<T>.Size];
        world.ReadComponent(entity, component, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
