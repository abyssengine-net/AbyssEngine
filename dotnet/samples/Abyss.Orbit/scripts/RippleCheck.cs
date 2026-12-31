using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Orbit;
using Abyss.Physics3D;

[assembly: AbyssPlugin<RippleCheck>]

namespace Abyss.Orbit;

/// <summary>
/// A surface of the entity's own mesh, made as the game plays and replaced every frame as waves cross
/// it: what UpdateMesh does to a block world's chunk. Add a Mesh Collider 3D beside it, and what falls
/// onto it rides the waves.
/// </summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Ripple
{
    /// <summary>How wide it is each way, in meters.</summary>
    [Tooltip("How wide it is each way, in meters.")]
    public float Size = 8f;

    /// <summary>How many squares it is each way.</summary>
    [Tooltip("How many squares it is each way.")]
    [Range(2, 64)]
    public int Cells = 24;

    /// <summary>How high the waves are, in meters.</summary>
    [Tooltip("How high the waves are, in meters.")]
    public float Height = 0.3f;

    /// <summary>How fast the waves go.</summary>
    [Tooltip("How fast the waves go.")]
    public float Speed = 1.5f;

    /// <summary>Whether this script works out the collider's shape itself and hands it over with the mesh, the physics step making nothing.</summary>
    [Tooltip("Works out the collider's shape here and hands it over with the mesh in one call, so the physics step makes nothing.")]
    public bool Ahead;

    /// <summary>Whether each corner is colored by its height, darker in the troughs: vertex colors.</summary>
    [Tooltip("Colors each corner by its height, darker in the troughs: the mesh's vertex colors.")]
    public bool Shaded;

    /// <summary>The mesh it made, once it has.</summary>
    [HideInInspector]
    public ulong Mesh;

    /// <summary>How far the waves have gone.</summary>
    [HideInInspector]
    public float Phase;
}

/// <summary>Makes each <see cref="Ripple"/>'s mesh the first frame, and replaces it every frame after.</summary>
public sealed class RippleCheck : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ComponentType<Ripple> ripple = schedule.World.Component<Ripple>();
        schedule.Add("Ripple check", [ripple.Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Ripple> ripples = chunk.GetSpan<Ripple>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    ref Ripple surface = ref ripples[row];
                    surface.Phase += surface.Speed * context.DeltaTime;
                    (float[] positions, float[] normals, uint[] indices) = Grid(surface);
                    var data = new MeshData { Positions = positions, Normals = normals, Colors = surface.Shaded ? Shades(positions, surface.Height) : [], Indices = indices };
                    if (surface.Mesh == 0)
                    {
                        MeshId made = context.Assets.CreateMesh(data);
                        // Tinted by the mesh's colors, which it has only while Shaded.
                        MaterialId material = context.Assets.MaterialOf(entities[row]) ?? context.Assets.CreateMaterial(MaterialSpec.Colored(new Color(0.54f, 0.77f, 0.93f)) with { VertexColors = true });
                        context.Commands.SetMesh(entities[row], made, material);
                        surface.Mesh = made.Value;
                    }
                    else if (surface.Ahead && context.Services.TryGet(out Abyss.Physics3D.Physics3D? physics))
                    {
                        // Worked out here, on this system's thread, and set with the mesh in one call.
                        physics.UpdateMesh(new MeshId(surface.Mesh), data, MeshShape3D.Prepare(data));
                    }
                    else
                    {
                        context.Assets.UpdateMesh(new MeshId(surface.Mesh), data);
                    }
                }
            }
        }, structural: StructuralAccess.None.AndSetMesh);
    }

    /// <summary>Each corner's color, from a third of the light in a trough to all of it on a crest, linear.</summary>
    private static float[] Shades(float[] positions, float height)
    {
        var colors = new float[positions.Length / 3 * 4];
        for (int corner = 0; corner < positions.Length / 3; corner++)
        {
            float up = height > 0f ? Math.Clamp((positions[(corner * 3) + 1] / height + 1f) / 2f, 0f, 1f) : 1f;
            float light = 0.35f + (0.65f * up);
            (colors[corner * 4], colors[(corner * 4) + 1], colors[(corner * 4) + 2], colors[(corner * 4) + 3]) = (light, light, light, 1f);
        }

        return colors;
    }

    /// <summary>The surface's corners, their normals and its triangles, the waves where its phase has them.</summary>
    private static (float[] Positions, float[] Normals, uint[] Indices) Grid(in Ripple surface)
    {
        int cells = Math.Clamp(surface.Cells, 2, 64);
        int across = cells + 1;
        var positions = new float[across * across * 3];
        var normals = new float[across * across * 3];
        float step = surface.Size / cells;
        float half = surface.Size / 2f;
        const float Wave = 1.2f;
        for (int z = 0; z < across; z++)
        {
            for (int x = 0; x < across; x++)
            {
                float px = (x * step) - half;
                float pz = (z * step) - half;
                float y = surface.Height * MathF.Sin((px * Wave) + surface.Phase) * MathF.Cos((pz * Wave) + (surface.Phase * 0.7f));
                float dx = surface.Height * Wave * MathF.Cos((px * Wave) + surface.Phase) * MathF.Cos((pz * Wave) + (surface.Phase * 0.7f));
                float dz = -surface.Height * Wave * MathF.Sin((px * Wave) + surface.Phase) * MathF.Sin((pz * Wave) + (surface.Phase * 0.7f));
                float length = MathF.Sqrt((dx * dx) + 1f + (dz * dz));
                int at = ((z * across) + x) * 3;
                (positions[at], positions[at + 1], positions[at + 2]) = (px, y, pz);
                (normals[at], normals[at + 1], normals[at + 2]) = (-dx / length, 1f / length, -dz / length);
            }
        }

        var indices = new uint[cells * cells * 6];
        int index = 0;
        for (int z = 0; z < cells; z++)
        {
            for (int x = 0; x < cells; x++)
            {
                uint corner = (uint)((z * across) + x);
                uint below = corner + (uint)across;

                // Counter-clockwise seen from above, so its front faces up.
                foreach (uint each in (uint[])[corner, below, corner + 1, corner + 1, below, below + 1])
                {
                    indices[index++] = each;
                }
            }
        }

        return (positions, normals, indices);
    }
}
