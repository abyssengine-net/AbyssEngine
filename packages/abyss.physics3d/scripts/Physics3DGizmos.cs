using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Physics3DGizmos>]

namespace Abyss.Physics3D;

/// <summary>
/// The wireframes of the colliders of what is picked, in the Scene view, as the editor draws them
/// while editing and while playing: a box's edges, a sphere's three circles, a capsule's and a
/// cylinder's end circles and outlines, a mesh's triangles or its hull's edges as physics will meet
/// it, in collider green, where the entity's GlobalTransform puts them.
/// </summary>
[EditorOnly]
public sealed class Physics3DGizmos : IPlugin
{
    /// <summary>What colliders are drawn in: collider green, #91F48B.</summary>
    public static readonly Vector4 Green = new(145f / 255f, 244f / 255f, 139f / 255f, 1f);

    /// <summary>How many straight pieces half a circle is drawn with.</summary>
    private const int Arc = 12;

    // What the mesh outlines need beyond the picked entity's own components, gathered while one is
    // picked: each body and whether it is Dynamic, each entity's parent, and each mesh's edges.
    private readonly HashSet<ulong> _picked = [];
    private readonly Dictionary<ulong, bool> _bodies = [];
    private readonly Dictionary<ulong, ulong> _parents = [];
    private readonly Dictionary<(ulong Mesh, bool Hull, uint Revision), Vector3[]> _edges = [];
    private readonly HashSet<(ulong Mesh, bool Hull, uint Revision)> _edgesDrawn = [];

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        Meshes(schedule, global);

        Outline(schedule, global, world.Component<BoxCollider3D>(), static (gizmos, in at, in box) =>
        {
            Frame3D placed = new Frame3D(Vector3.UnitX * box.Size.X, Vector3.UnitY * box.Size.Y, Vector3.UnitZ * box.Size.Z, box.Offset).Then(at);
            gizmos.Cube(new Matrix4x4(
                placed.X.X, placed.X.Y, placed.X.Z, 0f,
                placed.Y.X, placed.Y.Y, placed.Y.Z, 0f,
                placed.Z.X, placed.Z.Y, placed.Z.Z, 0f,
                placed.Origin.X, placed.Origin.Y, placed.Origin.Z, 1f), Green);
        });

        Outline(schedule, global, world.Component<SphereCollider3D>(), static (gizmos, in at, in sphere) =>
        {
            (Vector3 scale, Quaternion rotation, _) = at.Parts();
            float largest = MathF.Max(scale.X, MathF.Max(scale.Y, scale.Z));
            gizmos.Sphere(at.Apply(sphere.Offset), rotation, MathF.Abs(sphere.Radius) * largest, Green);
        });

        Outline(schedule, global, world.Component<CapsuleCollider3D>(), static (gizmos, in at, in capsule) =>
        {
            (Vector3 scale, Quaternion rotation, _) = at.Parts();
            (float along, float across, Quaternion turn) = capsule.Direction switch
            {
                CapsuleDirection3D.X => (scale.X, MathF.Max(scale.Y, scale.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f)),
                CapsuleDirection3D.Z => (scale.Z, MathF.Max(scale.X, scale.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f)),
                _ => (scale.Y, MathF.Max(scale.X, scale.Z), Quaternion.Identity),
            };

            float radius = MathF.Abs(capsule.Radius) * across;
            float reach = MathF.Max((MathF.Abs(capsule.Height) * along / 2f) - radius, 0f);
            Vector3 middle = at.Apply(capsule.Offset);
            Quaternion lying = rotation * turn;
            if (reach <= 0.0001f)
            {
                gizmos.Sphere(middle, lying, radius, Green);
                return;
            }

            // A circle round each end, and the outline across each of the two planes along it.
            Vector3 up = Vector3.Transform(Vector3.UnitY, lying);
            Quaternion flat = lying * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
            gizmos.Circle(middle + (up * reach), flat, radius, Green);
            gizmos.Circle(middle - (up * reach), flat, radius, Green);
            Span<Vector3> outline = stackalloc Vector3[(Arc + 1) * 2];
            for (int side = 0; side < 2; side++)
            {
                Vector3 across3 = Vector3.Transform(side == 0 ? Vector3.UnitX : Vector3.UnitZ, lying);
                int made = 0;
                for (int end = 0; end < 2; end++)
                {
                    Vector3 cap = middle + (up * (end == 0 ? reach : -reach));
                    for (int step = 0; step <= Arc; step++)
                    {
                        float angle = (end * MathF.PI) + (step * MathF.PI / Arc);
                        outline[made++] = cap + (((across3 * MathF.Cos(angle)) + (up * MathF.Sin(angle))) * radius);
                    }
                }

                gizmos.Lineloop(outline, Green);
            }
        });

        Outline(schedule, global, world.Component<CylinderCollider3D>(), static (gizmos, in at, in cylinder) =>
        {
            (Vector3 scale, Quaternion rotation, _) = at.Parts();
            (float along, float across, Quaternion turn) = Physics3DPlugin.Lying((int)cylinder.Direction, scale);
            float radius = MathF.Abs(cylinder.Radius) * across;
            float half = MathF.Abs(cylinder.Height) * along / 2f;
            Vector3 middle = at.Apply(cylinder.Offset);
            Quaternion lying = rotation * turn;

            // A circle round each end, and the outline across each of the two planes along it.
            Vector3 up = Vector3.Transform(Vector3.UnitY, lying) * half;
            Quaternion flat = lying * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
            gizmos.Circle(middle + up, flat, radius, Green);
            gizmos.Circle(middle - up, flat, radius, Green);
            Span<Vector3> outline = stackalloc Vector3[4];
            for (int side = 0; side < 2; side++)
            {
                Vector3 out3 = Vector3.Transform(side == 0 ? Vector3.UnitX : Vector3.UnitZ, lying) * radius;
                outline[0] = middle + up + out3;
                outline[1] = middle + up - out3;
                outline[2] = middle - up - out3;
                outline[3] = middle - up + out3;
                gizmos.Lineloop(outline, Green);
            }
        });
    }

    /// <summary>A system drawing each picked entity's colliders of <typeparamref name="T"/>.</summary>
    private static void Outline<T>(Schedule schedule, ComponentType<GlobalTransform> global, ComponentType<T> collider, Drawer<T> draw)
        where T : unmanaged
    {
        schedule.Add($"Physics 3D outlines {typeof(T).Name}", [global.Read(), collider.Read()], context =>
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
                        draw(context.Gizmos, Frame3D.Of(globals[row]), colliders[row]);
                    }
                }
            }
        });
    }

    /// <summary>
    /// The systems drawing each picked entity's mesh collider: its mesh's triangles, or its hull's edges
    /// where it says Convex, is a trigger or is on a Dynamic body, as physics meets it. While one is
    /// picked, the bodies and the hierarchy are gathered first, for the next frame's, to find the body
    /// it is on; each mesh's edges are worked out as it is first drawn, and let go of as it is no longer.
    /// </summary>
    private void Meshes(Schedule schedule, ComponentType<GlobalTransform> global)
    {
        World world = schedule.World;
        ResourceType<Outlining> outlining = world.RegisterResource<Outlining>();
        world.InsertResource(outlining);
        ComponentType<Rigidbody3D> rigidbody = world.Component<Rigidbody3D>();
        ComponentType<MeshCollider3D> meshCollider = world.Component<MeshCollider3D>();
        ComponentLayout childOf = world.LayoutOf("ChildOf");

        schedule.Add("Physics 3D outline bodies", [rigidbody.Read()], default, [outlining.Write()], context =>
        {
            _bodies.Clear();
            if (_picked.Count == 0 || context.Selection.IsEmpty)
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<Rigidbody3D> rigidbodies = chunk.GetReadOnlySpan<Rigidbody3D>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    _bodies[entities[row]] = rigidbodies[row].Type == BodyType3D.Dynamic;
                }
            }
        });

        schedule.Add("Physics 3D outline parents", [childOf.Read()], default, [outlining.Write()], context =>
        {
            _parents.Clear();
            if (_picked.Count == 0 || context.Selection.IsEmpty)
            {
                return;
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<ulong> parents = chunk.GetReadOnlySpan<ulong>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    _parents[entities[row]] = parents[row];
                }
            }
        });

        schedule.Add("Physics 3D outlines MeshCollider3D", [global.Read(), meshCollider.Read()], default, [outlining.Write()], context =>
        {
            _picked.Clear();
            if (!context.Selection.IsEmpty)
            {
                AssetAccess assets = context.Assets;
                foreach (Chunk chunk in context.Chunks)
                {
                    ReadOnlySpan<GlobalTransform> globals = chunk.GetReadOnlySpan<GlobalTransform>(0);
                    ReadOnlySpan<MeshCollider3D> colliders = chunk.GetReadOnlySpan<MeshCollider3D>(1);
                    ReadOnlySpan<ulong> entities = chunk.Entities;
                    for (int row = 0; row < entities.Length; row++)
                    {
                        ulong entity = entities[row];
                        if (!context.Selection.IsSelected(entity))
                        {
                            continue;
                        }

                        _picked.Add(entity);
                        bool hull = colliders[row].Convex || colliders[row].IsTrigger || OnDynamic(entity);
                        if (assets.MeshCarried(entity) is not { Value: not 0 } mesh || EdgesOf(mesh, hull, assets) is not { } edges)
                        {
                            continue;
                        }

                        Frame3D at = Frame3D.Of(globals[row]);
                        for (int end = 0; end + 1 < edges.Length; end += 2)
                        {
                            context.Gizmos.Line(at.Apply(edges[end]), at.Apply(edges[end + 1]), Green);
                        }
                    }
                }
            }

            foreach ((ulong Mesh, bool Hull, uint Revision) drawn in _edges.Keys)
            {
                if (!_edgesDrawn.Contains(drawn))
                {
                    _edges.Remove(drawn);
                }
            }

            _edgesDrawn.Clear();
        });
    }

    /// <summary>Whether the nearest body at or above <paramref name="entity"/> is Dynamic, as the last frame found the bodies and the hierarchy.</summary>
    private bool OnDynamic(ulong entity)
    {
        ulong at = entity;
        for (int up = 0; up <= _parents.Count; up++)
        {
            if (_bodies.TryGetValue(at, out bool dynamic))
            {
                return dynamic;
            }

            if (!_parents.TryGetValue(at, out at))
            {
                break;
            }
        }

        return false;
    }

    /// <summary>
    /// A mesh's triangles' edges, or its hull's, in its own units, worked out the first frame they are
    /// drawn, and again once code has replaced its data; null for a mesh not loaded yet.
    /// </summary>
    private Vector3[]? EdgesOf(MeshId mesh, bool hull, AssetAccess assets)
    {
        (ulong Mesh, bool Hull, uint Revision) key = (mesh.Value, hull, assets.MeshRevision(mesh));
        _edgesDrawn.Add(key);
        if (_edges.TryGetValue(key, out Vector3[]? edges))
        {
            return edges;
        }

        if (assets.MeshGeometry(mesh) is not { } geometry)
        {
            return null;
        }

        nint made = Jolt.CreateMesh(geometry);
        if (made == 0)
        {
            return null;
        }

        try
        {
            edges = Jolt.EdgesOf(made, hull);
        }
        finally
        {
            Jolt.DestroyMesh(made);
        }

        _edges[key] = edges;
        return edges;
    }

    /// <summary>Draws one collider, where the entity's GlobalTransform puts its own units.</summary>
    private delegate void Drawer<T>(Gizmos gizmos, in Frame3D at, in T collider)
        where T : unmanaged;

    /// <summary>What the mesh outline systems write, so they run one at a time, in the order they were added.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Outlining
    {
        private byte _held;
    }
}
