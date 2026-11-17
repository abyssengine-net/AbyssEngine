using System.Diagnostics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Physics2D.ProfilerTests;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Profiler's frames, put together from the game's systems as they ran, what the editor said
/// of its frame, and the engine's record of it a frame later: the kinds of work adding up to the
/// frame, each line under its kind, the render thread told to the frame it drew; the frame picked,
/// followed or not; and the table's lines.
/// </summary>
public sealed class ProfilerViewModelTests
{
    private static readonly string[] Stages = ["First", "PreUpdate", "RunFixedMainLoop", "Update", "PostUpdate", "Last"];
    private static readonly string[] Parts = ["Assets and views", "Window (waits for the display)", "Queue, sort and prepare", "Draw, submit and present", "Cleanup"];

    /// <summary>The scripts' own plugin, not a physics package's.</summary>
    private sealed class GamePlugin;

    private static long Ticks(double ms) => (long)(ms * Stopwatch.Frequency / 1000.0);

    private static ulong Ns(double ms) => (ulong)Math.Round(ms * 1e6);

    /// <summary>The engine's record of frame <paramref name="number"/>, laid out as the engine writes it.</summary>
    private static ProfiledFrame Engine(ulong number, double totalMs, double hostMs, double fixedMs, params double[] stagesMs)
    {
        var bytes = new byte[Marshal.SizeOf<ProfiledFrame>()];
        Span<ulong> words = MemoryMarshal.Cast<byte, ulong>(bytes.AsSpan());
        words[0] = number;
        words[2] = Ns(totalMs);
        words[3] = Ns(hostMs);
        words[4] = Ns(fixedMs);
        MemoryMarshal.Cast<byte, uint>(bytes.AsSpan(40, 8))[0] = fixedMs > 0 ? 1u : 0u;
        MemoryMarshal.Cast<byte, uint>(bytes.AsSpan(40, 8))[1] = (uint)stagesMs.Length;
        for (int at = 0; at < stagesMs.Length; at++)
        {
            words[6 + at] = Ns(stagesMs[at]);
        }

        return MemoryMarshal.Read<ProfiledFrame>(bytes);
    }

    /// <summary>The render thread's record of drawing what frame <paramref name="drewAfter"/> ended with: the frame count past it.</summary>
    private static ProfiledRender Render(ulong drewAfter, params double[] partsMs)
    {
        var bytes = new byte[Marshal.SizeOf<ProfiledRender>()];
        Span<ulong> words = MemoryMarshal.Cast<byte, ulong>(bytes.AsSpan());
        words[0] = drewAfter + 1;
        words[2] = Ns(partsMs.Sum());
        for (int at = 0; at < partsMs.Length; at++)
        {
            words[3 + at] = Ns(partsMs[at]);
        }

        return MemoryMarshal.Read<ProfiledRender>(bytes);
    }

    private static ProfileCounters Counters(int young = 0) => new(48 << 20, 612 << 20, 1284, 412, young, 0, 0);

    /// <summary>A frame the editor told and the engine timed, empty but for its time: 16 ms, the whole of it waiting.</summary>
    private static void Idle(ProfilerViewModel profiler, ulong number)
    {
        profiler.HostFrameEnded(number, 0, 0, Counters());
        profiler.EngineFrame(Engine(number, 16, 0, 0, 0, 0, 0, 0, 0, 0), Stages);
    }

    /// <summary>
    /// The kinds add up to the frame: the game's code its frame and fixed steps, the physics
    /// package's systems told apart; the editor the host's frame without the game's; the engine
    /// Bevy's schedules without the host's calls, each schedule a line; waiting the rest. A system
    /// that ran twice is a line of two calls, and what the systems allocated is counted.
    /// </summary>
    [Fact]
    public void AFramesKindsAddUpToItsTime()
    {
        var profiler = new ProfilerViewModel();
        ISystemTimings timings = profiler;
        timings.Ran(new SystemTiming("KnightSystems.Act", typeof(GamePlugin), false, Ticks(0.6), 0));
        timings.Ran(new SystemTiming("KnightSystems.Act", typeof(GamePlugin), true, Ticks(0.4), 0));
        timings.Ran(new SystemTiming("HudSystems.Show", typeof(GamePlugin), false, Ticks(0.5), 1200));
        timings.Ran(new SystemTiming("Physics 2D step", typeof(StepPlugin), true, Ticks(1.2), 0));
        profiler.HostFrameEnded(41, 3, 4, Counters());

        // First, PreUpdate, the fixed steps, Update, PostUpdate, Last: 14.5 ms, 9 of them the host's
        // frame (in Update) and 2 its fixed steps.
        profiler.EngineFrame(Engine(41, 20, 9, 2, 0.5, 0, 2.5, 10, 1, 0.5), Stages);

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

        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(frame);
        ProfileRow act = Assert.Single(rows, row => row.Name == "KnightSystems.Act");
        Assert.Equal((ProfileKind.Scripts, 2, 1.0), (act.Kind!.Value, act.Calls, Math.Round(act.TotalMs, 3)));
        Assert.Equal(1200, Assert.Single(rows, row => row.Name == "HudSystems.Show").Allocated);
        Assert.Equal(2.3, Assert.Single(rows, row => row.Name == "The rest of the game's code").TotalMs, 3);

        // Closed kinds list no lines; opened, their lines come under them, the most first.
        Assert.DoesNotContain(rows, row => row.Name == "Physics 2D step");
        profiler.Toggle(nameof(ProfileKind.Engine));
        profiler.Toggle(nameof(ProfileKind.Editor));
        profiler.Toggle(nameof(ProfileKind.Physics));
        rows = profiler.RowsOf(frame);
        Assert.Equal(ProfileKind.Physics, Assert.Single(rows, row => row.Name == "Physics 2D step").Kind);
        string[] engine = [.. rows.Where(row => row.Kind == ProfileKind.Engine && row.Depth == 1).Select(row => $"{row.Name} {row.TotalMs:F1}")];
        Assert.Equal(["Update 1.0", "PostUpdate 1.0", "First 0.5", "Fixed steps 0.5", "Last 0.5"], engine);
        string[] editor = [.. rows.Where(row => row.Kind == ProfileKind.Editor && row.Depth == 1).Select(row => $"{row.Name} {row.TotalMs:F1}")];
        Assert.Equal(["Interface 4.0", "The rest 2.0"], editor);
        ProfileRow scripts = rows[0];
        Assert.Equal((nameof(ProfileKind.Scripts), 0, true, 1200L), (scripts.Name, scripts.Depth, scripts.Open, scripts.Allocated));
        Assert.Equal(0, scripts.SelfMs, 3);
        Assert.False(rows.Single(row => row.Name == nameof(ProfileKind.Waiting)).HasChildren);
    }

    /// <summary>
    /// The render thread's record is told to the frame it drew, its work without the wait for the
    /// display; the newest frame followed is the newest the render thread has drawn.
    /// </summary>
    [Fact]
    public void TheRenderThreadIsToldToTheFrameItDrew()
    {
        var profiler = new ProfilerViewModel();
        Idle(profiler, 10);
        Idle(profiler, 11);
        Assert.Equal(1, profiler.PickedIndex);
        Assert.Null(profiler.Picked!.RenderMs);

        profiler.RenderFrame(Render(10, 1, 9, 2, 3, 0.5), Parts);
        Assert.Equal(0, profiler.PickedIndex);
        Assert.Equal(6.5, profiler.Picked!.RenderMs!.Value, 3);
        Assert.Equal(Parts, profiler.Picked.RenderParts.Select(part => part.Name));
        Assert.Null(profiler.Frames[1].RenderMs);

        IReadOnlyList<ProfileRow> rows = profiler.RowsOf(profiler.Picked);
        ProfileRow render = rows[^1];
        Assert.Equal((ProfilerViewModel.RenderThread, (ProfileKind?)null, false), (render.Name, render.Kind, render.Open));
        Assert.Equal(15.5, render.TotalMs, 3);
        profiler.Toggle(ProfilerViewModel.RenderThread);
        Assert.Contains(profiler.RowsOf(profiler.Picked), row => row.Name == "Window (waits for the display)" && row.Depth == 1);

        // A record of a frame not kept is passed over.
        profiler.RenderFrame(Render(99, 1, 1, 1, 1, 1), Parts);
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
        var profiler = new ProfilerViewModel();
        for (ulong number = 1; number <= 5; number++)
        {
            Idle(profiler, number);
        }

        Assert.True(profiler.Following);
        Assert.Equal(5ul, profiler.Picked!.Number);

        profiler.Pick(1);
        Assert.False(profiler.Following);
        Idle(profiler, 6);
        Assert.Equal(2ul, profiler.Picked!.Number);
        profiler.PickPrevious();
        Assert.Equal(1ul, profiler.Picked!.Number);
        profiler.PickPrevious();
        Assert.Equal(1ul, profiler.Picked!.Number);
        profiler.PickNext();
        Assert.Equal(2ul, profiler.Picked!.Number);

        profiler.PickLatest();
        Assert.True(profiler.Following);
        Idle(profiler, 7);
        Assert.Equal(7ul, profiler.Picked!.Number);

        profiler.Pick(3);
        for (ulong number = 8; number < 8 + ProfilerViewModel.Kept; number++)
        {
            Idle(profiler, number);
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
    /// editor's; and a restart lets go of what was being put together.
    /// </summary>
    [Fact]
    public void WhatIsToldWithoutAFrameIsLetGo()
    {
        var profiler = new ProfilerViewModel();
        ISystemTimings timings = profiler;
        timings.Ran(new SystemTiming("Early", typeof(GamePlugin), false, Ticks(1), 0));
        profiler.HostFrameEnded(null, 1, 0, Counters(young: 3));

        profiler.HostFrameEnded(20, 0, 0, Counters(young: 5));
        profiler.EngineFrame(Engine(20, 16, 0, 0, 0, 0, 0, 0, 0, 0), Stages);
        Assert.DoesNotContain(profiler.RowsOf(profiler.Frames[0]), row => row.Name == "Early");
        Assert.Equal((2, 0, 0), profiler.Frames[0].Collected);
        Assert.True(profiler.Frames[0].Collects);

        profiler.EngineFrame(Engine(21, 16, 5, 0, 0, 0, 0, 6, 0, 0), Stages);
        Assert.Equal(5, profiler.Frames[1].KindMs(ProfileKind.Editor), 3);
        Assert.Equal(0, profiler.Frames[1].KindMs(ProfileKind.Scripts), 3);
        Assert.False(profiler.Frames[1].Collects);

        timings.Ran(new SystemTiming("Late", typeof(GamePlugin), false, Ticks(1), 0));
        profiler.HostFrameEnded(22, 1, 0, Counters());
        profiler.Restarted();
        profiler.EngineFrame(Engine(22, 16, 1, 0, 0, 0, 0, 1, 0, 0), Stages);
        Assert.DoesNotContain(profiler.RowsOf(profiler.Frames[2]), row => row.Name == "Late");
    }

    /// <summary>The physics packages' plugins' systems are physics; everything else of the game's, scripts.</summary>
    [Fact]
    public void ThePhysicsPackagesSystemsArePhysics()
    {
        Assert.Equal(ProfileKind.Physics, ProfilerViewModel.KindOf(typeof(StepPlugin)));
        Assert.Equal(ProfileKind.Scripts, ProfilerViewModel.KindOf(typeof(GamePlugin)));
        Assert.Equal(ProfileKind.Scripts, ProfilerViewModel.KindOf(null));
    }
}
