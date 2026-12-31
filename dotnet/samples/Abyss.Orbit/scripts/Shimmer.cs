using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>Runs an entity's color round the color wheel, on a surface of its own.</summary>
/// <remarks>
/// <para>
/// Every pyramid in the scene is drawn with the one material the model file gives them, so
/// changing that material would change them all. The first time <see cref="Shimmering"/> sees an
/// entity with this, it copies the entity's material and gives the copy to that entity alone -
/// the others keep the file's - and from then on changes only the copy.
/// </para>
/// <para>
/// The copy is let go of as soon as it is given: the entity holds it, so it lasts exactly as long
/// as the entity is drawn with it, and Stop, which gives the entity back the file's material,
/// is what makes it go.
/// </para>
/// </remarks>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Shimmer
{
    /// <summary>How fast the color goes round, in turns a second.</summary>
    [Range(0f, 2f)]
    [Tooltip("How fast the color goes round the color wheel, in turns a second.")]
    public float Speed;

    /// <summary>Where it is round the wheel, from 0 to 1.</summary>
    [HideInInspector]
    public float Hue;

    /// <summary>The material it was given of its own, or nothing before the first frame it plays.</summary>
    [HideInInspector]
    public ulong Own;
}

/// <summary>The system that moves what carries a <see cref="Shimmer"/> round the color wheel.</summary>
public static class Shimmering
{
    /// <summary>Adds it to a schedule.</summary>
    public static void Add(Schedule schedule, ComponentType<Shimmer> shimmer) =>
        schedule.Add(
            "Shimmer",
            [shimmer.Write()],
            static context =>
            {
                foreach (Chunk chunk in context.Chunks)
                {
                    ReadOnlySpan<ulong> entities = chunk.Entities;
                    Span<Shimmer> shimmers = chunk.GetSpan<Shimmer>(0);

                    for (int i = 0; i < shimmers.Length; i++)
                    {
                        ref Shimmer shimmer = ref shimmers[i];

                        if (shimmer.Own == Assets.None)
                        {
                            // Copied from what it is drawn with now, given to it alone, and let go
                            // of at once: the entity is what keeps it from here on.
                            if (context.Assets.MaterialOf(entities[i]) is not { } shared)
                            {
                                continue;
                            }

                            MaterialId own = context.Assets.CopyMaterial(shared);
                            context.Commands.SetMaterial(entities[i], own);
                            context.Assets.Release(own);
                            shimmer.Own = own.Value;
                        }

                        shimmer.Hue = (shimmer.Hue + (shimmer.Speed * context.DeltaTime)) % 1f;

                        // A copy of the model's material is the model file's until it is changed,
                        // and there is nothing to change until the file has arrived: on a game's
                        // first frames it may still be on its way.
                        var mine = new MaterialId(shimmer.Own);
                        if (context.Assets.StateOf(mine) is AssetState.Loading or AssetState.Failed)
                        {
                            continue;
                        }

                        (float red, float green, float blue) = Wheel(shimmer.Hue);
                        context.Assets.UpdateMaterial(
                            mine,
                            context.Assets.SpecOf(mine) with { BaseColor = new Color(red, green, blue) });
                    }
                }
            },
            structural: StructuralAccess.None.AndSetMaterial);

    /// <summary>A soft color at a place round the wheel, in the linear values a material takes.</summary>
    private static (float Red, float Green, float Blue) Wheel(float hue)
    {
        // Hue, a little short of full saturation, made linear from the way a screen shows it.
        static float Channel(float hue, float offset)
        {
            float shown = 0.55f + (0.4f * MathF.Cos(MathF.Tau * (hue - offset)));
            return MathF.Pow(shown, 2.2f);
        }

        return (Channel(hue, 0f), Channel(hue, 1f / 3f), Channel(hue, 2f / 3f));
    }
}
