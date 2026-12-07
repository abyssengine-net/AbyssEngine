using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>Draws an entity with the game's own shader, <c>shaders/glow.wesl</c>: a pulsing rim of light.</summary>
/// <remarks>
/// <para>
/// The first time <see cref="Glowing"/> sees an entity with this, it reads the shader out of the
/// game's <c>shaders</c> folder, makes a material that runs it, and gives the material to that entity
/// alone; from then on it sets the shader's <c>speed</c> from this by its key, <c>Shaders.Glow.Speed</c>, so changing it in the inspector
/// while the game plays changes how fast the rim pulses.
/// </para>
/// <para>
/// The material is let go of as soon as it is given, as <see cref="Shimmer"/>'s copy is: the entity
/// holds it, and Stop, which gives the entity back the model's material, is what makes it go.
/// </para>
/// </remarks>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Glow
{
    /// <summary>How fast the rim pulses, in radians a second.</summary>
    [Range(0f, 8f)]
    [Tooltip("How fast the rim of light pulses, in radians a second.")]
    public float Speed;

    /// <summary>The material running the shader it was given, or nothing before the first frame it plays.</summary>
    [HideInInspector]
    public ulong Own;
}

/// <summary>The system that draws what carries a <see cref="Glow"/> with the game's shader.</summary>
public static class Glowing
{
    /// <summary>The shader, the game's own, by its key.</summary>
    public static ShaderAddress Shader => Shaders.Glow;

    /// <summary>Adds it to a schedule.</summary>
    public static void Add(Schedule schedule, ComponentType<Glow> glow) =>
        schedule.Add(
            "Glow",
            [glow.Write()],
            static context =>
            {
                foreach (Chunk chunk in context.Chunks)
                {
                    ReadOnlySpan<ulong> entities = chunk.Entities;
                    Span<Glow> glows = chunk.GetSpan<Glow>(0);

                    for (int i = 0; i < glows.Length; i++)
                    {
                        ref Glow glow = ref glows[i];

                        if (glow.Own == Assets.None)
                        {
                            // Read once for every entity that glows: the world keeps the shader, and
                            // asking for one file again gives the same one.
                            MaterialId material = context.Assets.CreateMaterial(context.Assets.LoadShader(Shader));
                            context.Commands.SetMaterial(entities[i], material);
                            context.Assets.Release(material);
                            glow.Own = material.Value;
                        }

                        context.Assets.Set(new MaterialId(glow.Own), Shaders.Glow.Speed, glow.Speed);
                    }
                }
            },
            structural: StructuralAccess.None.AndSetMaterial);
}
