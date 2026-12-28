using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The GPU's side of the Profiler: what the device can tell; the GPU's time told to the frame it
/// drew, by camera, then by kind of work, then by pass, each kind's time without what passes of
/// other kinds in it took; and the newest frame measured followed.
/// </summary>
public sealed partial class ProfilerViewModelTests
{
    private const string GameView = "gpu:Game view/Main Camera";

    /// <summary>
    /// A frame's GPU spans: the game view's camera, its passes and its time none of them accounts
    /// for; a pass of no kind with passes of a kind in it, one deeper still; the scene view's
    /// camera; and the work no camera drew, the shadows in Bevy's auxiliary views among it.
    /// </summary>
    private static readonly (string Path, string? Detail, bool Camera, double Ms, long? Triangles)[] Spans =
    [
        ("Game view", "Main Camera", true, 5.0, null),
        ("Game view/early prepass", null, false, 0.5, 1000),
        ("Game view/main_opaque_pass_3d", null, false, 2.0, 3000),
        ("Game view/abyss_sky", null, false, 0.6, null),
        ("Game view/main_transparent_pass_3d", null, false, 0.4, 200),
        ("Game view/tonemapping", null, false, 0.3, null),
        ("Game view/glass", null, false, 0.7, null),
        ("Game view/glass/main_opaque_pass_3d", null, false, 0.25, 50),
        ("Game view/glass/inner", null, false, 0.2, null),
        ("Game view/glass/inner/ssao", null, false, 0.05, null),
        ("Scene view", null, true, 2.0, null),
        ("Scene view/ui", null, false, 0.5, 10),
        ("early_mesh_preprocessing", null, false, 0.3, null),
        ("auxiliary_views", null, false, 1.0, null),
        ("auxiliary_views/shadows", null, false, 0.8, 500),
    ];

    private static string[] Said(IEnumerable<GpuRow> rows) => [.. rows.Select(row => $"{new string(' ', row.Depth)}{row.Name} {row.Ms:F2} {row.Triangles}")];

    /// <summary>
    /// The GPU's time is told to the frame it drew, a frame before the count it is told with: the
    /// cameras the most first, then the work no camera drew; each camera's kinds of work in their
    /// order, a camera's time no pass accounts for among the rest; a kind's passes under it, a pass
    /// of no kind without the time of the passes of a kind in it however deep, and those passes
    /// under their kind; the kinds over the frame adding up to its GPU time. The newest frame
    /// measured is followed while the GPU is timed.
    /// </summary>
    [Fact]
    public void TheGpusTimeIsByCameraThenKindThenPass()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        profiler.GpuWanted = true;
        profiler.Read(engine.GpuAbout(times: true, counts: true, "Vulkan").Take());
        Idle(profiler, engine, 10);
        Idle(profiler, engine, 11);
        Assert.Equal(11ul, profiler.Picked!.Number);

        profiler.Read(engine.Gpu(11, Spans).Take());
        ProfileFrame frame = profiler.Frames[0];
        Assert.Equal(10ul, profiler.Picked!.Number);
        Assert.Equal(8.3, frame.GpuMs!.Value, 3);
        Assert.Null(profiler.Frames[1].GpuMs);
        Assert.Equal(0, profiler.Frames[1].GpuWorkMs(GpuWork.Opaque));
        double[] work = [.. Enum.GetValues<GpuWork>().Select(frame.GpuWorkMs)];
        Assert.Equal([0.8, 0.8, 2.3, 0.6, 0.4, 0.3, 0.5, 2.6], work.Select(ms => Math.Round(ms, 3)));
        Assert.Equal(frame.GpuMs.Value, work.Sum(), 3);

        // Cameras are open until closed, the kinds in them closed until opened.
        Assert.Equal(
            [
                "Game view 5.00 4250",
                " Prepass 0.50 1000",
                " Opaque 2.30 3050",
                " Sky and clouds 0.60 ",
                " Transparent 0.40 200",
                " Post-processing 0.30 ",
                " Other 0.90 ",
                "Scene view 2.00 10",
                " UI 0.50 10",
                " Other 1.50 ",
                "Shared 1.30 500",
                " Shadows 0.80 500",
                " Prepass 0.30 ",
                " Other 0.20 ",
            ],
            Said(profiler.GpuRowsOf(frame)));
        GpuRow camera = profiler.GpuRowsOf(frame)[0];
        Assert.Equal((GameView, "Main Camera", (GpuWork?)null, true), (camera.Key, camera.Detail, camera.Work, camera.Open));

        profiler.Toggle($"{GameView}/{GpuWork.Opaque}");
        profiler.Toggle($"{GameView}/{GpuWork.Other}");
        profiler.Toggle($"{GameView}/{GpuWork.Other}/glass");
        List<GpuRow> rows = [.. profiler.GpuRowsOf(frame).TakeWhile(row => row.Name != "Scene view")];
        Assert.Equal(
            [
                "Game view 5.00 4250",
                " Prepass 0.50 1000",
                " Opaque 2.30 3050",
                "  main_opaque_pass_3d 2.00 3000",
                "  main_opaque_pass_3d 0.25 50",
                "  ssao 0.05 ",
                " Sky and clouds 0.60 ",
                " Transparent 0.40 200",
                " Post-processing 0.30 ",
                " Other 0.90 ",
                "  The rest 0.50 ",
                "  glass 0.40 ",
                "   inner 0.15 ",
            ],
            Said(rows));
        Assert.Equal(rows.Count, rows.Select(row => row.Key).Distinct().Count());
        Assert.Equal(GpuWork.Opaque, rows[3].Work);

        profiler.Toggle(GameView);
        Assert.Equal(["Game view", "Scene view", ProfilerViewModel.SharedGpuWork], profiler.GpuRowsOf(frame).Where(row => row.Depth == 0).Select(row => row.Name));
        Assert.DoesNotContain(profiler.GpuRowsOf(frame), row => row.Name == "Prepass" && row.Ms > 0.4);

        // Not timing the GPU, the newest frame the render thread drew is followed again.
        profiler.GpuWanted = false;
        Idle(profiler, engine, 12);
        Assert.Equal(12ul, profiler.Picked!.Number);
    }

    /// <summary>
    /// What the device can tell is kept until it is told again; a GPU record of a frame not kept,
    /// one cut short, and one naming what was never told are passed over.
    /// </summary>
    [Fact]
    public void WhatTheDeviceCanTellIsKept()
    {
        (ProfilerViewModel profiler, EngineRecords engine) = Started();
        Assert.Null(profiler.GpuBackend);
        Assert.False(profiler.GpuTimes);

        profiler.Read(engine.GpuAbout(times: false, counts: false, "Metal").Take());
        Assert.Equal(("Metal", false, false), (profiler.GpuBackend, profiler.GpuTimes, profiler.GpuCounts));
        profiler.Read(engine.Start(Session + 1).Take());
        Assert.Equal("Metal", profiler.GpuBackend);
        profiler.Read(engine.GpuAbout(times: true, counts: false, "DirectX 12").Take());
        Assert.Equal(("DirectX 12", true, false), (profiler.GpuBackend, profiler.GpuTimes, profiler.GpuCounts));

        Idle(profiler, engine, 30);
        profiler.Read(engine.Gpu(100, Spans).Take());
        profiler.Read(engine.Gpu(0, Spans).Take());
        byte[] cut = engine.Gpu(31, Spans).Take();
        profiler.Read(cut.AsSpan(0, cut.Length - 3));
        Assert.Null(profiler.Frames[0].GpuMs);

        // A reader that missed the names knows none of the spans.
        var late = new ProfilerViewModel();
        var lateEngine = new EngineRecords();
        late.Read(lateEngine.Start(9).Take());
        Idle(late, lateEngine, 40);
        late.Read(engine.Gpu(41, Spans).Take());
        Assert.Null(Assert.Single(late.Frames).GpuMs);

        profiler.Read(engine.Gpu(31, Spans).Take());
        Assert.Equal(8.3, profiler.Frames[0].GpuMs!.Value, 3);
    }

    /// <summary>Bevy's and the engine's passes are of the kind of work they do; one of no known kind is of none, which the pass it is in decides.</summary>
    [Theory]
    [InlineData("per_view_shadow_pass", GpuWork.Shadows)]
    [InlineData("early deferred prepass", GpuWork.Prepass)]
    [InlineData("mip_generation::early_downsample_depth", GpuWork.Prepass)]
    [InlineData("late_mesh_preprocessing", GpuWork.Prepass)]
    [InlineData("deferred_lighting", GpuWork.Opaque)]
    [InlineData("abyss_lights_2d", GpuWork.Opaque)]
    [InlineData("atmosphere_luts", GpuWork.Sky)]
    [InlineData("abyss_cloud_noise", GpuWork.Sky)]
    [InlineData("abyss_lit_runs_2d", GpuWork.Transparent)]
    [InlineData("dlss_super_resolution", GpuWork.PostProcessing)]
    [InlineData("upscaling", GpuWork.PostProcessing)]
    [InlineData("abyss_ui_layered", GpuWork.Interface)]
    [InlineData("abyss_backdrop", GpuWork.Interface)]
    [InlineData("auxiliary_views", null)]
    [InlineData("mip generation pass 1", null)]
    [InlineData("abyss_video", null)]
    public void PassesAreOfTheirKind(string pass, GpuWork? work) =>
        Assert.Equal(work, ProfilerViewModel.WorkOf(pass));
}
