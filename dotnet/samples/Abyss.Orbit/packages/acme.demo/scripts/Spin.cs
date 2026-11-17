using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Acme.Demo;

// What the package plays with: built before the game's own plugins, by the editor and the game alike.
[assembly: AbyssPlugin<DemoPlugin>]

namespace Acme.Demo;

/// <summary>The demo package's C#, as a plugin: what it adds to a schedule when the game plays.</summary>
public sealed class DemoPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule) =>
        Spinning.Add(schedule, schedule.World.Transform(), schedule.World.Component<Spin>());
}

/// <summary>Turns what carries it round its up axis: the demo package's own component.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Spin
{
    /// <summary>How fast it turns, in turns a second.</summary>
    [Range(-2f, 2f)]
    [Tooltip("How fast it turns, in turns a second.")]
    public float Speed;
}

/// <summary>The system that turns what carries a <see cref="Spin"/>.</summary>
public static class Spinning
{
    /// <summary>Adds it to a schedule.</summary>
    public static void Add(Schedule schedule, ComponentType<Transform> transform, ComponentType<Spin> spin)
    {
        schedule.Add("Spin", [transform.Write(), spin.Read()], static context =>
            context.ForEachChunkParallel(static (Chunk chunk, in SystemContext slice) =>
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                ReadOnlySpan<Spin> spins = chunk.GetReadOnlySpan<Spin>(1);

                for (int i = 0; i < transforms.Length; i++)
                {
                    Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, spins[i].Speed * MathF.Tau * slice.DeltaTime);
                    transforms[i].Rotation = Quaternion.Normalize(turn * transforms[i].Rotation.AsQuaternion()).AsVector128();
                }
            }));
    }
}
