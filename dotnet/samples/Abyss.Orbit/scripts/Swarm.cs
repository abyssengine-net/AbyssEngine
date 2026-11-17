using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Orbit;

[assembly: AbyssPlugin<SwarmTest>]

namespace Abyss.Orbit;

/// <summary>
/// Goes round a circle, as the sample's <c>Orbit</c> does, without the circle drawn for each: drawn
/// a hundred thousand times, sixty-four lines each, the circles alone made a frame a third of a second.
/// </summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Swirl
{
    /// <summary>How far from the center, in meters.</summary>
    public float Radius;

    /// <summary>How fast it goes round, in radians a second.</summary>
    public float Speed;

    /// <summary>Where it is on the circle, in radians.</summary>
    public float Angle;
}

/// <summary>
/// Asks for the swarm: while an entity carrying it is in a scene the game has open, the swarm comes and
/// goes, and once none is, it is taken away and stays away. <c>scenes/swarm-test.scene</c> has one;
/// add it to an entity of any other scene to try the swarm there.
/// </summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct SwarmSpawner
{
    /// <summary>How long the swarm stays, in seconds.</summary>
    [Tooltip("How long the swarm stays, in seconds.")]
    public float Stay = 6f;

    /// <summary>How long it stays away, in seconds.</summary>
    [Tooltip("How long it stays away, in seconds.")]
    public float Away = 3f;
}

/// <summary>Where the swarm is in its round, and what its frames have cost so far in this part of it.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SwarmClock
{
    /// <summary>The swarm's scene, as <see cref="SceneId.Value"/>; zero before it first came.</summary>
    public ulong Scene;

    /// <summary>0 away, 1 coming, 2 shown, 3 going.</summary>
    public int Part;

    /// <summary>Seconds since this part began.</summary>
    public float Since;

    /// <summary>Frames since this part began.</summary>
    public int Frames;

    /// <summary>The longest of those frames, in seconds.</summary>
    public float Longest;
}

/// <summary>
/// A test of a big scene: <c>scenes/swarm10k.scene</c>, ten thousand pyramids under one root,
/// brought in, kept a while, taken away and left away a while, over and over while a scene the game
/// has open holds a <see cref="SwarmSpawner"/>, whose fields say how long. What each part cost is
/// written to the log under <c>game</c>: how many frames it took, how long, and the longest frame in it.
/// </summary>
public sealed class SwarmTest : IPlugin
{
    /// <summary>How the swarm comes and goes. <see cref="ScenePace.AtOnce"/> to compare.</summary>
    public const ScenePace Pace = ScenePace.Gradual;

    /// <summary>The swarm's scene, by its key.</summary>
    public static SceneAddress Scene => Addresses.Scenes.Swarm10k;

    private const int Gone = 0;
    private const int Coming = 1;
    private const int Shown = 2;
    private const int Going = 3;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        // Every component of the game's is registered before its plugins are built, by the editor and
        // by the game's own generated code alike; a world made some other way registers it here.
        ComponentType<Swirl> swirl;
        try
        {
            swirl = schedule.World.Component<Swirl>();
        }
        catch (InvalidOperationException)
        {
            swirl = Swirl.Register(schedule.World);
        }

        schedule.Add("Swirl", [schedule.World.Transform().Write(), swirl.Write()], static context =>
            context.ForEachChunkParallel(static (Chunk chunk, in SystemContext slice) =>
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                Span<Swirl> swirls = chunk.GetSpan<Swirl>(1);

                for (int i = 0; i < transforms.Length; i++)
                {
                    ref Swirl round = ref swirls[i];
                    round.Angle = (round.Angle + (round.Speed * slice.DeltaTime)) % MathF.Tau;
                    transforms[i].TranslationX = round.Radius * MathF.Cos(round.Angle);
                    transforms[i].TranslationZ = round.Radius * MathF.Sin(round.Angle);
                }
            }));

        ResourceType<SwarmClock> clock = schedule.World.RegisterResource<SwarmClock>();
        schedule.World.InsertResource(clock);

        ComponentType<SwarmSpawner> spawner = schedule.World.Component<SwarmSpawner>();
        schedule.Add("Swarm", [spawner.Read()], default, [clock.Write()], static context =>
        {
            ref SwarmClock time = ref context.ResourceMut<SwarmClock>(0).Value;
            var swarm = new SceneId(time.Scene);
            SceneState state = context.Scenes.StateOf(swarm);

            // The first spawner's, where a scene has one.
            SwarmSpawner? asked = null;
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<SwarmSpawner> spawners = chunk.GetReadOnlySpan<SwarmSpawner>(0);
                if (!spawners.IsEmpty)
                {
                    asked = spawners[0];
                    break;
                }
            }

            // This frame's time is the last frame's length, which is when the loader last worked.
            time.Since += context.DeltaTime;
            time.Frames++;
            time.Longest = MathF.Max(time.Longest, context.DeltaTime);

            switch (time.Part)
            {
                case Gone when asked is null:
                    // The wait starts again when a scene with a spawner comes.
                    Begin(ref time, Gone);
                    break;

                case Gone when time.Since >= asked.Value.Away:
                    time.Scene = context.Scenes.Load(Scene, SceneMode.Additive, pace: Pace).Value;
                    Begin(ref time, Coming);
                    break;

                case Coming or Shown when asked is null:
                    Log.Info("swarm sent away: no scene open has a Swarm Spawner");
                    context.Scenes.Unload(swarm, Pace);
                    Begin(ref time, Going);
                    break;

                case Coming when state == SceneState.Active:
                    Log.Info($"swarm came in ({Pace}): {time.Frames:N0} frames, {time.Since:F2} s, the longest {time.Longest * 1000f:F1} ms");
                    Begin(ref time, Shown);
                    break;

                case Coming when state == SceneState.None:
                    Log.Warning("swarm could not be loaded; see the scene log");
                    Begin(ref time, Gone);
                    break;

                case Shown when time.Since >= asked.Value.Stay:
                    Log.Info($"swarm shown: {time.Frames:N0} frames in {time.Since:F2} s, {time.Since * 1000f / time.Frames:F1} ms a frame, the longest {time.Longest * 1000f:F1} ms");
                    context.Scenes.Unload(swarm, Pace);
                    Begin(ref time, Going);
                    break;

                case Going when state == SceneState.None:
                    Log.Info($"swarm went ({Pace}): {time.Frames:N0} frames, {time.Since:F2} s, the longest {time.Longest * 1000f:F1} ms");
                    Begin(ref time, Gone);
                    break;
            }
        });
    }

    /// <summary>Starts a part of the round afresh.</summary>
    private static void Begin(ref SwarmClock time, int part)
    {
        time.Part = part;
        time.Since = 0f;
        time.Frames = 0;
        time.Longest = 0f;
    }
}
