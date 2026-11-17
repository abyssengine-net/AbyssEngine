using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// A schedule's systems timed for a profiler (<see cref="Schedule.Timings"/>): each run told with its
/// name, the plugin that added it, whether it ran in a fixed step, and what it allocated; the
/// commands applied after, where there were any; and nothing told with nobody to tell.
/// </summary>
public sealed class SystemTimingsTests
{
    private sealed class Heard : ISystemTimings
    {
        public List<SystemTiming> Runs { get; } = [];

        public void Ran(in SystemTiming timing)
        {
            lock (Runs)
            {
                Runs.Add(timing);
            }
        }
    }

    /// <summary>A plugin of three systems: one that allocates, one that spawns on its first frame, and a fixed one.</summary>
    private sealed class Timed(ComponentType<Transform> transform, Archetype archetype) : IPlugin
    {
        public static byte[]? Kept { get; private set; }

        public void Build(Schedule schedule)
        {
            bool spawned = false;
            schedule.Add("Allocates", [transform.Read()], _ => Kept = new byte[4096]);
            schedule.Add(
                "Spawns",
                [transform.Read()],
                context =>
                {
                    if (!spawned)
                    {
                        spawned = true;
                        context.Commands.Spawn(archetype, 1);
                    }
                },
                structural: StructuralAccess.Using(archetype));
            schedule.Fixed.Add("Steps", [transform.Read()], _ => { });
        }
    }

    /// <summary>
    /// Every run is told: a plugin's systems as its, one added outside a plugin as nobody's, a fixed
    /// step's as fixed, an allocation counted where it was made, and the commands applied once after
    /// the frame that had some; once nothing is told, nothing is.
    /// </summary>
    [Fact]
    public void EachRunIsToldWithWhoseItIsAndWhatItAllocated()
    {
        using World world = World.Create();
        ComponentType<Transform> transform = world.Transform();
        Archetype archetype = world.CreateArchetype(transform.Id);
        var heard = new Heard();
        using var schedule = new Schedule(world) { Timings = heard };
        schedule.AddPlugin(new Timed(transform, archetype));
        schedule.Add("Loose", [transform.Read()], _ => { });

        schedule.Run(1f / 60f);
        schedule.RunFixed(0.02f);
        schedule.RunFixed(0.02f);

        Assert.Equal(
            ["Allocates", "Spawns", "Loose", SystemTiming.CommandsApplied, "Steps", "Steps"],
            heard.Runs.Select(run => run.System));
        Assert.Equal(
            [typeof(Timed), typeof(Timed), null, null, typeof(Timed), typeof(Timed)],
            heard.Runs.Select(run => run.Plugin));
        Assert.Equal([false, false, false, false, true, true], heard.Runs.Select(run => run.Fixed));
        Assert.True(heard.Runs[0].Allocated >= 4096, $"{heard.Runs[0].Allocated} bytes");
        Assert.All(heard.Runs, run => Assert.True(run.Ticks >= 0));
        Assert.NotNull(Timed.Kept);

        // No commands this frame, so none applied are told.
        heard.Runs.Clear();
        schedule.Run(1f / 60f);
        Assert.Equal(["Allocates", "Spawns", "Loose"], heard.Runs.Select(run => run.System));

        heard.Runs.Clear();
        schedule.Timings = null;
        schedule.Run(1f / 60f);
        schedule.RunFixed(0.02f);
        Assert.Empty(heard.Runs);
    }
}
