using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Editor.App.Tests;

/// <summary>How fast a cube of a <see cref="CubeGrid"/> turns, in radians a second.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
internal partial struct Spin
{
    [Range(0f, 10f)]
    [Tooltip("How fast the cube turns, in radians a second.")]
    public float Speed;
}

/// <summary>
/// A scene to play: a light, a camera and a grid of colored cubes under one root, each with a
/// <see cref="Spin"/>, which <see cref="Spinning"/> turns while the game plays.
/// </summary>
internal sealed class CubeGrid
{
    /// <summary>Builds the grid into a scene.</summary>
    public CubeGrid(World world, SceneId scene, int cubes)
    {
        ComponentType<Transform> transform = world.Transform();
        var global = world.GlobalTransform();
        var spin = Spin.Register(world);

        Archetype node = world.CreateArchetype(transform.Id, global.Id, spin.Id);
        Archetype rootNode = world.CreateArchetype(transform.Id, global.Id);

        // Named, as a scene file refers to a mesh made in code by its name.
        MeshId cube = Cube(world, 0.35f);
        world.NameMesh("cube", cube);

        MaterialId[] palette =
        [
            world.CreateMaterial(MaterialSpec.Colored(0.85f, 0.25f, 0.25f)),
            world.CreateMaterial(MaterialSpec.Colored(0.25f, 0.65f, 0.85f)),
            world.CreateMaterial(MaterialSpec.Colored(0.90f, 0.75f, 0.25f)),
        ];

        int side = (int)Math.Ceiling(Math.Sqrt(cubes));
        Light = Spawned(world, rootNode, scene, "Directional Light", "DirectionalLight", new Vector3(4f, 8f, 4f));
        Camera = Spawned(world, rootNode, scene, "Main Camera", "Camera3d", new Vector3(0f, 0f, 10f));

        // Visible, as Bevy passes visibility down the hierarchy and warns about every child whose
        // parent has none to pass (B0004).
        Root = Spawned(world, rootNode, scene, "Cube Grid", "Visibility", Vector3.Zero);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, cubes, scene);
        Span<Transform> transforms = batch.GetSpan<Transform>(0);
        Span<Spin> spins = batch.GetSpan<Spin>(2);
        var random = new Random(7);
        for (int i = 0; i < cubes; i++)
        {
            transforms[i] = Transform.Identity;
            transforms[i].TranslationX = ((i % side) - (side / 2f)) * 0.9f;
            transforms[i].TranslationY = ((i / side) - (side / 2f)) * 0.9f;
            spins[i].Speed = 0.4f + (float)(random.NextDouble() * 1.6);
        }

        ulong[] entities = batch.Entities.ToArray();
        world.Apply(commands);

        var parents = new ulong[entities.Length];
        Array.Fill(parents, Root);
        commands.SetParent(entities, parents);
        for (int i = 0; i < entities.Length; i++)
        {
            commands.SetMesh(entities.AsSpan(i, 1), cube, palette[i % palette.Length]);
        }

        world.Apply(commands);
    }

    /// <summary>What every cube turns about, in its parent's space.</summary>
    public static Vector3 Axis { get; } = Vector3.Normalize(new Vector3(0.3f, 1f, 0.2f));

    /// <summary>The scene's own light.</summary>
    public ulong Light { get; }

    /// <summary>The scene's own camera.</summary>
    public ulong Camera { get; }

    /// <summary>The named entity every cube hangs from.</summary>
    public ulong Root { get; }

    /// <summary>An entity at <paramref name="at"/>, named, with one of Bevy's components added by name.</summary>
    private static ulong Spawned(World world, Archetype node, SceneId scene, string name, string component, Vector3 at)
    {
        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 1, scene);
        Transform placed = Transform.Identity;
        (placed.TranslationX, placed.TranslationY, placed.TranslationZ) = (at.X, at.Y, at.Z);
        batch.GetSpan<Transform>(0)[0] = placed;

        ulong entity = batch.Entities[0];
        world.Apply(commands);

        world.AddComponent(entity, world.LayoutOf(component).Id);
        world.SetEntityName(entity, name);
        return entity;
    }

    /// <summary>A cube <paramref name="half"/> from its middle to each face, as vertex data.</summary>
    private static MeshId Cube(World world, float half)
    {
        (Vector3 Normal, Vector3 Right, Vector3 Up)[] faces =
        [
            (new(0, 0, 1), new(1, 0, 0), new(0, 1, 0)),
            (new(0, 0, -1), new(-1, 0, 0), new(0, 1, 0)),
            (new(1, 0, 0), new(0, 0, -1), new(0, 1, 0)),
            (new(-1, 0, 0), new(0, 0, 1), new(0, 1, 0)),
            (new(0, 1, 0), new(1, 0, 0), new(0, 0, -1)),
            (new(0, -1, 0), new(1, 0, 0), new(0, 0, 1)),
        ];

        var positions = new float[faces.Length * 4 * 3];
        var normals = new float[faces.Length * 4 * 3];
        var indices = new uint[faces.Length * 6];
        for (int face = 0; face < faces.Length; face++)
        {
            (Vector3 normal, Vector3 right, Vector3 up) = faces[face];
            for (int corner = 0; corner < 4; corner++)
            {
                float x = (corner is 0 or 3) ? -1f : 1f;
                float y = (corner is 0 or 1) ? -1f : 1f;
                Vector3 position = (normal + (right * x) + (up * y)) * half;
                int at = ((face * 4) + corner) * 3;
                (positions[at], positions[at + 1], positions[at + 2]) = (position.X, position.Y, position.Z);
                (normals[at], normals[at + 1], normals[at + 2]) = (normal.X, normal.Y, normal.Z);
            }

            uint first = (uint)(face * 4);
            int index = face * 6;
            (indices[index], indices[index + 1], indices[index + 2]) = (first, first + 1, first + 2);
            (indices[index + 3], indices[index + 4], indices[index + 5]) = (first, first + 2, first + 3);
        }

        return world.CreateMesh(new MeshData { Positions = positions, Normals = normals, Indices = indices });
    }
}

/// <summary>Turns a <see cref="CubeGrid"/>'s cubes: a plugin, played as a game's are.</summary>
internal sealed class Spinning : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        schedule.Add("Spin", [world.Transform().Write(), world.Component<Spin>().Read()], context =>
        {
            foreach (var chunk in context.Chunks)
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                ReadOnlySpan<Spin> spins = chunk.GetReadOnlySpan<Spin>(1);
                for (int i = 0; i < transforms.Length; i++)
                {
                    // From where it is, so a rotation set while editing is where it turns on from;
                    // normalized, as a quaternion multiplied every frame drifts off unit length.
                    Quaternion step = Quaternion.CreateFromAxisAngle(CubeGrid.Axis, context.DeltaTime * spins[i].Speed);
                    Vector128<float> now = transforms[i].Rotation;
                    Quaternion turned = Quaternion.Normalize(
                        step * new Quaternion(now.GetElement(0), now.GetElement(1), now.GetElement(2), now.GetElement(3)));
                    transforms[i].Rotation = Vector128.Create(turned.X, turned.Y, turned.Z, turned.W);
                }
            }
        });
    }
}
