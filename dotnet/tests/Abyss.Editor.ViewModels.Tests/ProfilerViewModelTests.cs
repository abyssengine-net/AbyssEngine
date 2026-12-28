using System.Diagnostics;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Physics2D.ProfilerTests;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Profiler's frames, put together from the profile's records: the host's side of each frame
/// (the game's systems and sections, what the editor said of it) and the engine's record of it a
/// frame later, with Bevy's systems under their schedules; the kinds of work adding up to the
/// frame, each line under its kind, the render thread told to the frame it drew; the frame picked,
/// followed or not; and the table's lines.
/// </summary>
[Collection(ProfilerCollection.Name)]
public sealed partial class ProfilerViewModelTests
{
    private const uint Session = 1;

    private static readonly (string, double)[] NoStages = [];

    /// <summary>The scripts' own plugin, not a physics package's.</summary>
    private sealed class GamePlugin;

    private static long Ticks(double ms) => (long)(ms * Stopwatch.Frequency / 1000.0);

    private static ProfileCounters Counters(int young = 0) => new(48 << 20, 612 << 20, 1284, 412, young, 0, 0);

    /// <summary>A Profiler reading a session the engine started.</summary>
    private static (ProfilerViewModel Profiler, EngineRecords Engine) Started()
    {
        var profiler = new ProfilerViewModel();
        var engine = new EngineRecords();
        profiler.Read(engine.Start(Session).Take());
        return (profiler, engine);
    }

    /// <summary>The host's side of frame <paramref name="number"/>, passed on among the engine's records as the engine passes it.</summary>
    private static void Host(ProfilerViewModel profiler, ulong number, double gameMs = 0, double interfaceMs = 0, int young = 0) =>
        profiler.Read(profiler.EndHostFrame(number, Session, gameMs, interfaceMs, Counters(young)));

    /// <summary>A frame the editor told and the engine timed, empty but for its time: 16 ms, the whole of it waiting.</summary>
    private static void Idle(ProfilerViewModel profiler, EngineRecords engine, ulong number)
    {
        Host(profiler, number);
        profiler.Read(engine.Frame(number, 16, 0, 0, NoStages).Take());
    }

    private static string[] Said(IEnumerable<ProfileRow> rows) => [.. rows.Select(row => $"{row.Name} {row.TotalMs:F1}")];

    /// <summary>
    /// The kinds add up to the frame: the game's code its frame and fixed steps, the physics
    /// package's systems told apart; the editor the host's frame without the game's; the engine
    /// Bevy's schedules without the host's calls, each schedule a line; waiting the rest. A system
    /// that ran twice is a line of two calls, and what the systems allocated is counted.
    /// </summary>
    [Fact]
    public void AFramesKindsAddUpToItsTime()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        ISystemTimings timings = profiler.Timings;
        timings.Ran(new SystemTiming("KnightSystems.Act", typeof(GamePlugin), false, Ticks(0.6), 0));
        timings.Ran(new SystemTiming("KnightSystems.Act", typeof(GamePlugin), true, Ticks(0.4), 0));
        timings.Ran(new SystemTiming("HudSystems.Show", typeof(GamePlugin), false, Ticks(0.5), 1200));
        timings.Ran(new SystemTiming("Physics 2D step", typeof(StepPlugin), true, Ticks(1.2), 0));
        Host(profiler, 41, gameMs: 3, interfaceMs: 4);

        // First, PreUpdate, the fixed steps, Update, PostUpdate, Last: 14.5 ms, 9 of them the host's
        // frame (in Update) and 2 its fixed steps.
        profiler.Read(engine.Frame(41, 20, 9, 2, [("First", 0.5), ("PreUpdate", 0), ("RunFixedMainLoop", 2.5), ("Update", 10), ("PostUpdate", 1), ("Last", 0.5)]).Take());

        ProfileFrame frame = Assert.Single(profiler.Frames);
        Assert.Equal(41ul, frame.Number);
        Assert.Equal(3.8, frame.KindMs(ProfileKind.Scripts), 3);
        Assert.Equal(1.2, frame.KindMs(ProfileKind.Physics), 3);
        Assert.Equal(3.5, frame.KindMs(ProfileKind.Engine), 3);
        Assert.Equal(6, frame.KindMs(ProfileKind.Editor), 3);
        Assert.Equal(5.5, frame.KindMs(ProfileKind.Waiting), 3);
        Assert.Equal(20, Enum.GetValues<ProfileKind>().Sum(frame.KindMs), 3);
        Assert.Equal(14.5, frame.WorkMs, 3);
        Assert.Equal(1200, frame.Allocated);
        Assert.Equal(Counters(), frame.Counters);

        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(frame);
        ProfileRow act = Assert.Single(rows, row => row.Name == "KnightSystems.Act");
        Assert.Equal((ProfileKind.Scripts, 2, 1.0, "Scripts/KnightSystems.Act"), (act.Kind!.Value, act.Calls, Math.Round(act.TotalMs, 3), act.Key));
        Assert.Equal(1200, Assert.Single(rows, row => row.Name == "HudSystems.Show").Allocated);
        Assert.Equal(2.3, Assert.Single(rows, row => row.Key == "Scripts/The rest").TotalMs, 3);

        // Closed kinds list no lines; opened, their lines come under them, the most first.
        Assert.DoesNotContain(rows, row => row.Name == "Physics 2D step");
        profiler.Toggle(nameof(ProfileKind.Engine));
        profiler.Toggle(nameof(ProfileKind.Editor));
        profiler.Toggle(nameof(ProfileKind.Physics));
        rows = profiler.RowsOf(frame);
        Assert.Equal(ProfileKind.Physics, Assert.Single(rows, row => row.Name == "Physics 2D step").Kind);
        Assert.Equal(["Update 1.0", "PostUpdate 1.0", "First 0.5", "Fixed steps 0.5", "Last 0.5"], Said(rows.Where(row => row.Kind == ProfileKind.Engine && row.Depth == 1)));
        Assert.Equal(["Interface 4.0", "The rest 2.0"], Said(rows.Where(row => row.Kind == ProfileKind.Editor && row.Depth == 1)));
        ProfileRow scripts = rows[0];
        Assert.Equal((nameof(ProfileKind.Scripts), 0, true, 1200L), (scripts.Name, scripts.Depth, scripts.Open, scripts.Allocated));
        Assert.Equal(0, scripts.SelfMs, 3);
        Assert.False(rows.Single(row => row.Name == nameof(ProfileKind.Waiting)).HasChildren);
    }

    /// <summary>
    /// Bevy's systems are under the schedule they ran in, by their function's name with the crate
    /// beside it, a schedule's own time what none of them accounts for; those run between frames
    /// are the engine's extraction, its time the engine's and not the wait's.
    /// </summary>
    [Fact]
    public void BevysSystemsAreUnderTheirSchedules()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        Host(profiler, 7, gameMs: 1);
        profiler.Read(engine.Frame(
            7,
            10,
            1,
            0,
            [("First", 0.2), ("Update", 3), ("PostUpdate", 1.5)],
            ("bevy_time::time_system", "First", 0.1, 0.1, 1),
            ("bevy_transform::systems::propagate_parent_transforms", "PostUpdate", 0.8, 0.8, 1),
            ("bevy_asset::assets::Assets<bevy_mesh::mesh::Mesh>::track_assets", "PostUpdate", 0.5, 0.5, 1),
            ("bevy_render::extract_resource::extract_resource<bevy_core_pipeline::tonemapping::TonemappingLuts>", "Extract", 0.3, 0.3, 1),
            ("bevy_render::view::extract_cameras", "Extract", 0.2, 0.2, 2)).Take());

        ProfileFrame frame = Assert.Single(profiler.Frames);
        Assert.Equal(4.2, frame.KindMs(ProfileKind.Engine), 3);
        Assert.Equal(4.8, frame.KindMs(ProfileKind.Waiting), 3);
        Assert.Equal(10, Enum.GetValues<ProfileKind>().Sum(frame.KindMs), 3);

        profiler.Toggle(nameof(ProfileKind.Engine));
        profiler.Toggle("Engine/PostUpdate");
        profiler.Toggle("Engine/Extract");
        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(frame);
        Assert.Equal(["Update 2.0", "PostUpdate 1.5", "Extract 0.5", "First 0.2"], Said(rows.Where(row => row.Kind == ProfileKind.Engine && row.Depth == 1)));
        Assert.True(Assert.Single(rows, row => row.Name == "First").HasChildren);
        Assert.Equal(0.2, Assert.Single(rows, row => row.Name == "PostUpdate").SelfMs, 3);

        ProfileRow propagate = Assert.Single(rows, row => row.Name == "propagate_parent_transforms");
        Assert.Equal(("bevy_transform", 2, "Engine/PostUpdate/bevy_transform::systems::propagate_parent_transforms"), (propagate.Detail, propagate.Depth, propagate.Key));
        Assert.Equal("bevy_transform::systems::propagate_parent_transforms", propagate.Path);
        Assert.Null(Assert.Single(rows, row => row.Name == "PostUpdate").Path);
        Assert.Equal("bevy_asset", Assert.Single(rows, row => row.Name == "Assets<Mesh>::track_assets").Detail);
        Assert.Equal(["extract_resource<TonemappingLuts> 0.3", "extract_cameras 0.2"], Said(rows.Where(row => row.Key.StartsWith("Engine/Extract/", StringComparison.Ordinal))));
        Assert.Equal(2, Assert.Single(rows, row => row.Name == "extract_cameras").Calls);
        Assert.DoesNotContain(rows, row => row.Name == "time_system");
    }

    /// <summary>
    /// A section of the game's code is under the system that ran it, a section in it under that,
    /// told apart from the systems; one opened outside every system is on its own under the scripts.
    /// </summary>
    [Fact]
    public void ASectionIsUnderItsSystem()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        using var world = World.Create();
        using var schedule = new Schedule(world) { Timings = profiler.Timings };
        schedule.Add("BrainSystems.Think", [], _ =>
        {
            using (Profiler.Section("Pathfinding"))
            {
                using (Profiler.Section("Open list"))
                {
                    Thread.Sleep(1);
                }
            }
        });

        profiler.Record(world, true);
        try
        {
            schedule.Run(1f / 60f);
            using (Profiler.Section("Saving"))
            {
                Thread.Sleep(1);
            }

            Host(profiler, 3, gameMs: 50);
            profiler.Read(engine.Frame(3, 60, 50, 0, [("Update", 50)]).Take());
        }
        finally
        {
            profiler.Record(world, false);
        }

        ProfileFrame frame = Assert.Single(profiler.Frames);
        profiler.Toggle("Scripts/BrainSystems.Think");
        profiler.Toggle("Scripts/BrainSystems.Think/section:Pathfinding");
        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(frame);

        ProfileRow think = Assert.Single(rows, row => row.Name == "BrainSystems.Think");
        ProfileRow path = Assert.Single(rows, row => row.Name == "Pathfinding");
        ProfileRow open = Assert.Single(rows, row => row.Name == "Open list");
        ProfileRow saving = Assert.Single(rows, row => row.Name == "Saving");
        Assert.Equal((1, false, true, true), (think.Depth, think.Section, think.HasChildren, think.Open));
        Assert.Equal((2, true, "Scripts/BrainSystems.Think/section:Pathfinding", 1), (path.Depth, path.Section, path.Key, path.Calls));
        Assert.Equal((3, true), (open.Depth, open.Section));
        Assert.Equal((1, true, ProfileKind.Scripts), (saving.Depth, saving.Section, saving.Kind!.Value));
        Assert.True(open.TotalMs >= 1 && path.TotalMs >= open.TotalMs && think.TotalMs >= path.TotalMs);
        Assert.Equal(path.TotalMs - open.TotalMs, path.SelfMs, 6);
    }

    /// <summary>
    /// The sections the game's own threads ran are under Background threads, after the kinds, one
    /// in another under it, as the game's C#; none of the frame's time, so the scripts' rest of the
    /// code is what the frame's own sections leave.
    /// </summary>
    [Fact]
    public void TheBackgroundThreadsSectionsAreApartFromTheFrame()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        using var world = World.Create();
        profiler.Record(world, true);
        try
        {
            var worker = new Thread(() =>
            {
                using (Profiler.Section("Generating"))
                {
                    using (Profiler.Section("Noise"))
                    {
                        Thread.Sleep(2);
                        GC.KeepAlive(new byte[4096]);
                    }

                    Thread.Sleep(2);
                }
            });
            worker.Start();
            Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
            using (Profiler.Section("Saving"))
            {
                Thread.Sleep(1);
            }

            Host(profiler, 5, gameMs: 50);
            profiler.Read(engine.Frame(5, 60, 50, 0, [("Update", 50)]).Take());
        }
        finally
        {
            profiler.Record(world, false);
        }

        ProfileFrame frame = Assert.Single(profiler.Frames);
        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(frame);
        ProfileRow saving = Assert.Single(rows, row => row.Name == "Saving");
        ProfileRow rest = Assert.Single(rows, row => row.Key == "Scripts/The rest");
        Assert.Equal(50, frame.KindMs(ProfileKind.Scripts), 3);
        Assert.Equal(50 - saving.TotalMs, rest.TotalMs, 6);
        Assert.DoesNotContain(rows, row => row.Name == "Generating");

        ProfileRow threads = rows[^1];
        Assert.Equal((ProfilerViewModel.BackgroundThreads, ProfileKind.Scripts, 0, true, false), (threads.Name, threads.Kind!.Value, threads.Depth, threads.HasChildren, threads.Open));
        Assert.True(threads.TotalMs >= 4, $"slept 2 ms twice: {threads.TotalMs}");
        Assert.True(threads.Allocated >= 4096);

        profiler.Toggle(ProfilerViewModel.BackgroundThreads);
        profiler.Toggle($"{ProfilerViewModel.BackgroundThreads}/section:Generating");
        rows = profiler.RowsOf(frame);
        ProfileRow generating = Assert.Single(rows, row => row.Name == "Generating");
        ProfileRow noise = Assert.Single(rows, row => row.Name == "Noise");
        Assert.Equal((1, true, 1, $"{ProfilerViewModel.BackgroundThreads}/section:Generating"), (generating.Depth, generating.Section, generating.Calls, generating.Key));
        Assert.Equal((2, true, 1), (noise.Depth, noise.Section, noise.Calls));
        Assert.Equal(threads.TotalMs, generating.TotalMs, 6);
    }

    /// <summary>
    /// A flow is a line of its own under Scripts, named as a flow, with the sections opened in it
    /// under it, and out of the scripts' rest; so are the engine's steps it ran in, named
    /// as the engine's.
    /// </summary>
    [Fact]
    public void AFlowIsALineOfItsOwnUnderScripts()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        using var world = World.Create();
        using var schedule = new Schedule(world);
        schedule.AddFlow("Waves", async flow =>
        {
            while (true)
            {
                await flow.NextFrame();
                using (Profiler.Section("Spawning"))
                {
                    Thread.Sleep(2);
                }

                // Long past what the async step takes of its own on a busy machine.
                Thread.Sleep(30);
            }
        });
        schedule.Started();
        profiler.Record(world, true);
        double gameMs;
        try
        {
            long started = Stopwatch.GetTimestamp();
            world.StepAsync(1f / 60f);

            // The game's frame longer than what ran in it, however far a busy machine drew out the
            // sleeps (a sleep is the timer's 15.6 ms steps), so a part of it is the rest.
            gameMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds + 10;
            Host(profiler, 5, gameMs: gameMs);
            profiler.Read(engine.Frame(5, gameMs + 10, gameMs, 0, [("Update", gameMs)]).Take());
        }
        finally
        {
            profiler.Record(world, false);
        }

        ProfileFrame frame = Assert.Single(profiler.Frames);
        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(frame);
        ProfileRow waves = Assert.Single(rows, row => row.Name == "Waves");
        ProfileRow rest = Assert.Single(rows, row => row.Key == "Scripts/The rest");
        Assert.Equal(("Scripts/flow:Waves", "flow", ProfileKind.Scripts, 1, false), (waves.Key, waves.Detail, waves.Kind!.Value, waves.Depth, waves.Section));
        Assert.Equal((1, true, false), (waves.Calls, waves.HasChildren, waves.Open));
        Assert.True(waves.TotalMs >= 32, $"slept 32 ms: {waves.TotalMs}");
        ProfileRow async = Assert.Single(rows, row => row.Name == "Async code");
        Assert.Equal(("Scripts/engine:Async code", "engine", ProfileKind.Scripts, 1, 1), (async.Key, async.Detail, async.Kind!.Value, async.Depth, async.Calls));
        Assert.True(async.TotalMs < 30, $"the flow's 30 ms are its own: {async.TotalMs}");
        double named = rows.Where(row => row.Depth == 1 && row.Kind == ProfileKind.Scripts && row != rest).Sum(row => row.TotalMs);
        Assert.Equal(gameMs - named, rest.TotalMs, 6);

        profiler.Toggle("Scripts/flow:Waves");
        ProfileRow spawning = Assert.Single(profiler.RowsOf(frame), row => row.Name == "Spawning");
        Assert.Equal((2, true, 1, "Scripts/flow:Waves/section:Spawning"), (spawning.Depth, spawning.Section, spawning.Calls, spawning.Key));
    }

    /// <summary>
    /// The game's code the engine runs is a line under Scripts of whose code it is, with how the
    /// engine ran it said beside its name: a plugin's Started, and what follows the awaits of its
    /// BeforeFirstScene, lines apart though both are named by the plugin.
    /// </summary>
    [Fact]
    public void APluginsHooksAreLinesOfItsOwn()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        using var world = World.Create();
        using var schedule = new Schedule(world);
        schedule.AddPlugin(new Hooked());
        profiler.Record(world, true);
        try
        {
            _ = schedule.Begin(null, inEditor: true, out _);
            schedule.Started();
            world.StepAsync(1f / 60f);
            Host(profiler, 5, gameMs: 50);
            profiler.Read(engine.Frame(5, 60, 50, 0, [("Update", 50)]).Take());
        }
        finally
        {
            profiler.Record(world, false);
        }

        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(Assert.Single(profiler.Frames));
        ProfileRow started = Assert.Single(rows, row => row.Key == $"Scripts/started:{nameof(Hooked)}");
        ProfileRow start = Assert.Single(rows, row => row.Key == $"Scripts/start:{nameof(Hooked)}");
        Assert.Equal((nameof(Hooked), "started", ProfileKind.Scripts, 1, false), (started.Name, started.Detail, started.Kind!.Value, started.Depth, started.Section));
        Assert.Equal((nameof(Hooked), "before first scene", 1), (start.Name, start.Detail, start.Depth));
        Assert.True(started.TotalMs >= 2 && start.TotalMs >= 2, $"slept 2 ms each: {started.TotalMs}, {start.TotalMs}");
    }

    /// <summary>A plugin whose hooks sleep, so their time shows.</summary>
    private sealed class Hooked : IPlugin
    {
        public void Build(Schedule schedule)
        {
        }

        public async Task BeforeFirstScene(GameStart start)
        {
            await start.NextFrame();
            Thread.Sleep(2);
        }

        public void Started(World world) => Thread.Sleep(2);
    }

    /// <summary>
    /// The render thread's record is told to the frame it drew, its work without the wait for the
    /// display; the newest frame followed is the newest the render thread has drawn; the render
    /// world's systems are under the part they ran in.
    /// </summary>
    [Fact]
    public void TheRenderThreadIsToldToTheFrameItDrew()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        Idle(profiler, engine, 10);
        Idle(profiler, engine, 11);
        Assert.Equal(1, profiler.PickedIndex);
        Assert.Null(profiler.Picked!.RenderMs);

        profiler.Read(engine.Render(
            11,
            [1, 9, 2, 3, 0.5],
            ("bevy_render::render_phase::sort_phase_system<bevy_core_pipeline::core_3d::Opaque3d>", 2, 0.4, 0.4, 1),
            ("bevy_render::renderer::render_system", 3, 2.5, 2.5, 1)).Take());
        Assert.Equal(0, profiler.PickedIndex);
        Assert.Equal(10ul, profiler.Picked!.Number);
        Assert.Equal(6.5, profiler.Picked.RenderMs!.Value, 3);
        Assert.Null(profiler.Frames[1].RenderMs);

        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(profiler.Picked);
        ProfileRow render = rows[^1];
        Assert.Equal((ProfilerViewModel.RenderThread, (ProfileKind?)null, false), (render.Name, render.Kind, render.Open));
        Assert.Equal(15.5, render.TotalMs, 3);
        profiler.Toggle(ProfilerViewModel.RenderThread);
        profiler.Toggle($"{ProfilerViewModel.RenderThread}/Queue, sort and prepare");
        rows = profiler.RowsOf(profiler.Picked);
        Assert.Equal(EngineRecords.Parts, rows.Where(row => row.Depth == 1 && row.Kind is null).Select(row => row.Name));
        ProfileRow sort = Assert.Single(rows, row => row.Name == "sort_phase_system<Opaque3d>");
        Assert.Equal(("bevy_render", 2), (sort.Detail, sort.Depth));
        Assert.Equal(1.6, Assert.Single(rows, row => row.Name == "Queue, sort and prepare").SelfMs, 3);
        Assert.DoesNotContain(rows, row => row.Name == "render_system");

        // A record of a frame not kept is passed over.
        profiler.Read(engine.Render(100, [1, 1, 1, 1, 1]).Take());
        Assert.Null(profiler.Frames[1].RenderMs);
    }

    /// <summary>
    /// A frame picked stays picked as frames come, and the newest is followed again from Latest;
    /// the previous and next move the pick; only the most recent frames are kept, the pick kept on
    /// its frame as the oldest goes.
    /// </summary>
    [Fact]
    public void AFramePickedStaysAsFramesCome()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        for (ulong number = 1; number <= 5; number++)
        {
            Idle(profiler, engine, number);
        }

        Assert.True(profiler.Following);
        Assert.Equal(5ul, profiler.Picked!.Number);

        profiler.Pick(1);
        Assert.False(profiler.Following);
        Idle(profiler, engine, 6);
        Assert.Equal(2ul, profiler.Picked!.Number);
        profiler.PickPrevious();
        Assert.Equal(1ul, profiler.Picked!.Number);
        profiler.PickPrevious();
        Assert.Equal(1ul, profiler.Picked!.Number);
        profiler.PickNext();
        Assert.Equal(2ul, profiler.Picked!.Number);

        profiler.PickLatest();
        Assert.True(profiler.Following);
        Idle(profiler, engine, 7);
        Assert.Equal(7ul, profiler.Picked!.Number);

        profiler.Pick(3);
        for (ulong number = 8; number < 8 + ProfilerViewModel.Kept; number++)
        {
            Idle(profiler, engine, number);
        }

        Assert.Equal(ProfilerViewModel.Kept, profiler.Frames.Count);
        Assert.Equal(8ul, profiler.Frames[0].Number);
        Assert.Equal(8ul, profiler.Picked!.Number);

        profiler.Clear();
        Assert.Empty(profiler.Frames);
        Assert.Null(profiler.Picked);
        Assert.True(profiler.Following);
    }

    /// <summary>
    /// What was timed while the engine timed no frame is let go; C#'s collections are counted from
    /// one frame to the next; a frame the editor never told is still kept, the host's frame all the
    /// editor's; a new session lets go of what was being put together; and a record cut short, or
    /// one naming what was never told, is passed over.
    /// </summary>
    [Fact]
    public void WhatIsToldWithoutAFrameIsLetGo()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        ISystemTimings timings = profiler.Timings;
        timings.Ran(new SystemTiming("Early", typeof(GamePlugin), false, Ticks(1), 0));
        Assert.Null(profiler.EndHostFrame(null, 0, 1, 0, Counters()));

        Host(profiler, 20, young: 3);
        profiler.Read(engine.Frame(20, 16, 0, 0, NoStages).Take());
        Host(profiler, 21, young: 5);
        profiler.Read(engine.Frame(21, 16, 0, 0, NoStages).Take());
        Assert.DoesNotContain(profiler.RowsOf(profiler.Frames[0]), row => row.Name == "Early");
        Assert.False(profiler.Frames[0].Collects);
        Assert.Equal((2, 0, 0), profiler.Frames[1].Collected);
        Assert.True(profiler.Frames[1].Collects);

        profiler.Read(engine.Frame(22, 16, 5, 0, [("Update", 6)]).Take());
        Assert.Equal(5, profiler.Frames[2].KindMs(ProfileKind.Editor), 3);
        Assert.Equal(0, profiler.Frames[2].KindMs(ProfileKind.Scripts), 3);
        Assert.False(profiler.Frames[2].Collects);

        timings.Ran(new SystemTiming("Late", typeof(GamePlugin), false, Ticks(1), 0));
        Host(profiler, 23, gameMs: 1);
        profiler.Read(engine.Start(Session + 1).Frame(23, 16, 1, 0, [("Update", 1)]).Take());
        Assert.DoesNotContain(profiler.RowsOf(profiler.Frames[3]), row => row.Name == "Late");

        byte[] cut = engine.Frame(24, 16, 0, 0, [("Update", 1)]).Take();
        profiler.Read(cut.AsSpan(0, cut.Length - 3));
        Assert.Equal(4, profiler.Frames.Count);

        // A session's names start at none again: a reader that missed its start knows none of them.
        var late = new ProfilerViewModel();
        late.Read(new EngineRecords().Start(9).Take());
        late.Read(engine.Frame(25, 16, 0, 0, [("Update", 1)]).Take());
        Assert.Empty(late.Frames);
    }

    /// <summary>
    /// Bevy's systems are said by their function, with the type a method is of and the types each
    /// is made for, their paths cut, and the crate they are of beside them.
    /// </summary>
    [Theory]
    [InlineData("bevy_time::time_system", "time_system", "bevy_time")]
    [InlineData("bevy_render::extract_resource::extract_resource<bevy_core_pipeline::tonemapping::TonemappingLuts>", "extract_resource<TonemappingLuts>", "bevy_render")]
    [InlineData("bevy_asset::assets::Assets<bevy_mesh::mesh::Mesh>::track_assets", "Assets<Mesh>::track_assets", "bevy_asset")]
    [InlineData("bevy_app::main_schedule::Main::run_main", "Main::run_main", "bevy_app")]
    [InlineData("abyss_core::window::follow::{{closure}}", "follow::{{closure}}", "abyss_core")]
    [InlineData("bevy_ecs::event::update::event_update_system<bevy_ecs::event::Events<a::B>, c::D>", "event_update_system<Events<B>, D>", "bevy_ecs")]
    [InlineData("apply_deferred", "apply_deferred", null)]
    public void BevysSystemsAreSaidShort(string full, string name, string? crate) =>
        Assert.Equal((name, crate), ProfilerViewModel.SystemName(full));
}
