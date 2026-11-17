using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Orbit;

// What the game plays with, and what the editor draws over it, each named once: its own Program
// builds the first, and the editor builds both.
[assembly: AbyssPlugin<OrbitGame>]
[assembly: AbyssPlugin<WobbleGizmos>]

namespace Abyss.Orbit;

/// <summary>The game's C#, as a plugin: what it adds to a schedule when it plays.</summary>
/// <remarks>
/// The C# half of what <c>abyss_ffi::plugin!(OrbitPlugin)</c> is for the Rust half. The editor
/// builds it at every Play, long after it registered <see cref="Wobble"/>, <see cref="Shimmer"/> and
/// <see cref="Glow"/> for the scene to use, so it asks the world for the components rather than registering them again.
/// </remarks>
public sealed class OrbitGame : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        Wobbling.Add(schedule, schedule.World.Transform(), schedule.World.Component<Wobble>());
        Shimmering.Add(schedule, schedule.World.Component<Shimmer>());
        Glowing.Add(schedule, schedule.World.Component<Glow>());
        Moons.Add(schedule);
        Rain.Add(schedule, schedule.World.Transform(), schedule.World.Component<Falling>());
        Foxes.Add(schedule, schedule.World.Component<Fox>());
        Doors.Add(schedule, schedule.World.Component<Swing>());
    }
}

/// <summary>Bobs an entity up and down.</summary>
/// <remarks>
/// The game's own C#, beside the Rust that moves the same entities round in a circle: the plugin's
/// <c>Orbit</c> writes where an entity is across the ground and this writes how high it is, so a
/// scene shows both halves of a game working on one transform. Its fields say how the inspector
/// shows them.
/// </remarks>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Wobble
{
    /// <summary>How far above and below its resting height it goes, in meters.</summary>
    [Range(0f, 2f)]
    [Tooltip("How far up and down it goes, in meters.")]
    public float Height;

    /// <summary>How fast it goes up and down, in radians a second.</summary>
    [Range(0f, 10f)]
    [Tooltip("How fast it goes up and down, in radians a second.")]
    public float Speed;

    /// <summary>Where it is in its bob, in radians.</summary>
    /// <remarks>What the system keeps between frames rather than anything to set by hand.</remarks>
    [HideInInspector]
    public float Phase;
}

/// <summary>The system that moves what carries a <see cref="Wobble"/>.</summary>
/// <remarks>
/// A slice of its entities a core: each bob is its own entity's alone, so a thousand of them go up
/// and down on every core at once, and a few on the one thread that asked.
/// </remarks>
public static class Wobbling
{
    /// <summary>Adds it to a schedule.</summary>
    public static void Add(Schedule schedule, ComponentType<Transform> transform, ComponentType<Wobble> wobble)
    {
        schedule.Add("Wobble", [transform.Write(), wobble.Write()], static context =>
            context.ForEachChunkParallel(static (Chunk chunk, in SystemContext slice) =>
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                Span<Wobble> wobbles = chunk.GetSpan<Wobble>(1);

                for (int i = 0; i < transforms.Length; i++)
                {
                    ref Wobble bob = ref wobbles[i];
                    bob.Phase = (bob.Phase + (bob.Speed * slice.DeltaTime)) % MathF.Tau;
                    transforms[i].TranslationY = bob.Height * MathF.Sin(bob.Phase);
                }
            }));
    }
}

/// <summary>
/// Draws over the editor's Scene panel how far each picked <see cref="Wobble"/> goes: a line through
/// where it rests, from its lowest to its highest, with a small box at each end.
/// </summary>
/// <remarks>
/// The editor's alone: it builds it and runs it while the game is edited, played or paused, and the
/// game's own Program never does, so a game on its own does none of this work.
/// </remarks>
[EditorOnly]
public sealed class WobbleGizmos : IPlugin
{
    private static readonly Vector4 Pink = new(0.95f, 0.45f, 0.85f, 1f);

    /// <inheritdoc/>
    public void Build(Schedule schedule) =>
        schedule.Add("Bob reach", [schedule.World.GlobalTransform().Read(), schedule.World.Component<Wobble>().Read()], static context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<ulong> entities = chunk.Entities;
                ReadOnlySpan<GlobalTransform> places = chunk.GetReadOnlySpan<GlobalTransform>(0);
                ReadOnlySpan<Wobble> wobbles = chunk.GetReadOnlySpan<Wobble>(1);

                for (int i = 0; i < entities.Length; i++)
                {
                    if (!context.Selection.IsSelected(entities[i]))
                    {
                        continue;
                    }

                    Wobble bob = wobbles[i];
                    var at = new Vector3(places[i].TranslationX, places[i].TranslationY, places[i].TranslationZ);
                    Vector3 rest = at - (Vector3.UnitY * (bob.Height * MathF.Sin(bob.Phase)));
                    Vector3 reach = Vector3.UnitY * bob.Height;

                    context.Gizmos.Line(rest - reach, rest + reach, Pink);
                    context.Gizmos.Cube(Matrix4x4.CreateScale(0.12f) * Matrix4x4.CreateTranslation(rest + reach), Pink);
                    context.Gizmos.Cube(Matrix4x4.CreateScale(0.12f) * Matrix4x4.CreateTranslation(rest - reach), Pink);
                }
            }
        });
}
