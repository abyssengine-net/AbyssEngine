using System.Diagnostics;
using System.Net.WebSockets;
using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.Editor.ViewModels.Tests;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Profiler, as the editor shows it: closed at first, a tab beside the Logs; the frames' bars,
/// one clicked picking its frame; Record, the kinds' ticks and the table's lines, each clicked;
/// what is profiled, picked from its list.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// An editor whose Profiler has three frames, each 16 ms, 4 of them Update's and all of that
    /// the host's frame, with one of Bevy's systems in First; and the Profiler in front.
    /// </summary>
    private static (EditorViewModel Editor, Panels Panels, EngineRecords Engine) Profiled(GuiRuntime gui)
    {
        EditorViewModel editor = Editor();
        var engine = new EngineRecords();
        editor.Profiler.Read(engine.Start(1).Take());
        for (ulong number = 1; number <= 3; number++)
        {
            editor.Profiler.Read(editor.Profiler.EndHostFrame(number, 1, 1, 2, new ProfileCounters(1 << 20, 1 << 28, 7, 3, 0, 0, 0)));
            editor.Profiler.Read(engine.Frame(number, 16, 4, 0, [("First", 1), ("Update", 4)], ("bevy_time::time_system", "First", 0.5, 0.5, 1)).Take());
        }

        var panels = new Panels(editor);
        Settle(gui, panels);
        Assert.False(panels.ProfilerShown, "closed until it is opened");
        panels.Show(Panels.ProfilerPanel);
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.ProfilerPanel));
        Assert.True(panels.ProfilerShown);
        return (editor, panels, engine);
    }

    private static Vector2 ProfilerItem(Panels panels, string key) => Center(Assert.NotNull(panels.PlaceOfProfilerItem(key)));

    /// <summary>The Profiler opens as a tab beside the Logs, with its gauge, the newest frame picked.</summary>
    [Fact]
    public void TheProfilerOpensBesideTheLogs()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, _) = Profiled(gui);

        Assert.Equal(panels.DockOf(Panels.Logs), panels.DockOf(Panels.ProfilerPanel));
        Assert.Equal($"{Icons.Gauge} Profiler###Profiler", Panels.Label(Panels.ProfilerPanel));
        Assert.Equal(3ul, editor.Profiler.Picked!.Number);
        Assert.NotNull(panels.PlaceOfProfilerItem("graph"));
        Assert.NotNull(panels.PlaceOfProfilerItem("row:Scripts"));
    }

    /// <summary>The toolbar's buttons are as tall as the list of what is profiled at its left, and in line with it.</summary>
    [Fact]
    public void TheProfilersButtonsAreAsTallAsItsList()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (_, Panels panels, _) = Profiled(gui);

        (Vector2 Min, Vector2 Max) target = Assert.NotNull(panels.PlaceOfProfilerItem("target"));
        foreach (string button in new[] { "record", "gpu", "clear", "previous", "next", "latest" })
        {
            (Vector2 Min, Vector2 Max) place = Assert.NotNull(panels.PlaceOfProfilerItem(button));
            Assert.Equal(target.Min.Y, place.Min.Y);
            Assert.Equal(target.Max.Y, place.Max.Y);
        }
    }

    /// <summary>
    /// A bar clicked picks its frame and stops following the newest, Latest follows it again; the
    /// Record button stops recording; a kind's tick leaves it off the graph; a kind's line closes and opens.
    /// </summary>
    [Fact]
    public void TheProfilersPartsAreClicked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, _) = Profiled(gui);
        ProfilerViewModel profiler = editor.Profiler;

        (Vector2 Min, Vector2 Max) bars = Assert.NotNull(panels.PlaceOfProfilerItem("bars"));
        Click(gui, panels, new Vector2(bars.Min.X + 2f, (bars.Min.Y + bars.Max.Y) / 2f));
        Assert.Equal(1ul, profiler.Picked!.Number);
        Assert.False(profiler.Following);

        Click(gui, panels, ProfilerItem(panels, "latest"));
        Assert.True(profiler.Following);
        Assert.Equal(3ul, profiler.Picked!.Number);

        Click(gui, panels, ProfilerItem(panels, "record"));
        Assert.False(profiler.Recording);
        Assert.False(panels.ProfilerShown && profiler.Recording);

        Click(gui, panels, ProfilerItem(panels, "kind:Engine"));
        Assert.False(profiler.IsShown(ProfileKind.Engine));

        // Scripts is open from the start: clicked, it closes, and clicked again it opens.
        Assert.NotNull(panels.PlaceOfProfilerItem("row:Scripts/The rest of the game's code"));
        Click(gui, panels, ProfilerItem(panels, "row:Scripts"));
        Assert.Null(panels.PlaceOfProfilerItem("row:Scripts/The rest of the game's code"));
        Click(gui, panels, ProfilerItem(panels, "row:Scripts"));
        Assert.NotNull(panels.PlaceOfProfilerItem("row:Scripts/The rest of the game's code"));

        // The engine's schedules open to Bevy's systems in them, a line deeper; opened from the view
        // model, as the panel in a window this short shows the engine's line at its bottom edge.
        profiler.Toggle(nameof(ProfileKind.Engine));
        Settle(gui, panels);
        (Vector2 Min, Vector2 Max) first = Assert.NotNull(panels.PlaceOfProfilerItem("row:Engine/First"));
        Assert.Null(panels.PlaceOfProfilerItem("row:Engine/First/bevy_time::time_system"));
        profiler.Toggle("Engine/First");
        Settle(gui, panels);
        (Vector2 Min, Vector2 Max) system = Assert.NotNull(panels.PlaceOfProfilerItem("row:Engine/First/bevy_time::time_system"));
        Assert.True(system.Min.Y > first.Min.Y, "under its schedule");
    }

    /// <summary>
    /// The GPU button shows the GPU's graph under the CPU's, its kinds' ticks and its table beside
    /// the CPU's, the cameras open to their kinds, and clicked again leaves them off; on a device
    /// with no GPU times there is no button, and the Profiler says so.
    /// </summary>
    [Fact]
    public void TheGpusPartIsShownWhileItsButtonIsOn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, EngineRecords engine) = Profiled(gui);
        ProfilerViewModel profiler = editor.Profiler;
        profiler.Read(engine.GpuAbout(times: true, counts: true, "Vulkan")
            .Gpu(4, ("Game view", "Main Camera", true, 5, null), ("Game view/main_opaque_pass_3d", null, false, 3, 1200))
            .Take());
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfProfilerItem("gpu-graph"));
        Assert.NotNull(panels.PlaceOfProfilerItem("row:Scripts"));

        Click(gui, panels, ProfilerItem(panels, "gpu"));
        Assert.True(profiler.GpuWanted);
        Assert.Equal(3ul, profiler.Picked!.Number);
        (Vector2 Min, Vector2 Max) cpu = Assert.NotNull(panels.PlaceOfProfilerItem("bars"));
        (Vector2 Min, Vector2 Max) gpu = Assert.NotNull(panels.PlaceOfProfilerItem("gpu-bars"));
        Assert.True(gpu.Min.Y > cpu.Max.Y, "under the CPU's");
        Assert.Equal(cpu.Min.X, gpu.Min.X);
        Assert.Equal(cpu.Max.X, gpu.Max.X);

        const string camera = "gpu-row:gpu:Game view/Main Camera";
        (Vector2 Min, Vector2 Max) scripts = Assert.NotNull(panels.PlaceOfProfilerItem("row:Scripts"));
        (Vector2 Min, Vector2 Max) cameraRow = Assert.NotNull(panels.PlaceOfProfilerItem(camera));
        Assert.True(cameraRow.Min.X > scripts.Max.X, "beside the CPU's table");
        Assert.NotNull(panels.PlaceOfProfilerItem($"{camera}/Opaque"));

        // The column down the left is taller than this short panel: rolled down to the GPU's kinds.
        Vector2 side = new(ProfilerItem(panels, "record").X, ProfilerItem(panels, "graph").Y);
        (Vector2 Min, Vector2 Max) graph = Assert.NotNull(panels.PlaceOfProfilerItem("graph"));
        for (int roll = 0; roll < 60 && ProfilerItem(panels, "work:Opaque").Y > graph.Max.Y; roll++)
        {
            Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(side.X, side.Y), -0.2f));
            Settle(gui, panels);
        }

        Click(gui, panels, ProfilerItem(panels, "work:Opaque"));
        Assert.False(profiler.IsShown(GpuWork.Opaque));

        // Closed from the view model, as the panel in a window this short has the camera's line
        // under the status bar.
        profiler.Toggle("gpu:Game view/Main Camera");
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfProfilerItem(camera));
        Assert.Null(panels.PlaceOfProfilerItem($"{camera}/Opaque"));

        Click(gui, panels, ProfilerItem(panels, "gpu"));
        Assert.False(profiler.GpuWanted);
        Assert.Null(panels.PlaceOfProfilerItem("gpu-graph"));
        Assert.Null(panels.PlaceOfProfilerItem(camera));

        profiler.Read(engine.GpuAbout(times: false, counts: false, "Metal").Take());
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfProfilerItem("gpu"));
        Assert.NotNull(panels.PlaceOfProfilerItem("gpu-none"));
    }

    /// <summary>
    /// The list at the toolbar's left names the editor and each game connected: the game Build And
    /// Run started is shown once it connects, with no kind of the editor's; picked from the list,
    /// the editor's own again, then the game once more.
    /// </summary>
    [Fact]
    public async Task TheProfilersTargetIsPickedFromItsList()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels, _) = Profiled(gui);
        ProfilerViewModel profiler = editor.Profiler;
        using ProfilerServer server = profiler.Server;
        Assert.NotNull(panels.PlaceOfProfilerItem("kind:Editor"));

        (Uri, ProfiledGame)? expected = server.Expect("Orbit", "Android", "SM A165F", network: false);
        Assert.True(expected.HasValue);
        (Uri address, ProfiledGame game) = expected.Value;
        using var socket = new ClientWebSocket();
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
        {
            await socket.ConnectAsync(address, timeout.Token);
        }

        var clock = Stopwatch.StartNew();
        while (profiler.Target != game)
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "the Profiler waited too long for the game");
            Thread.Sleep(5);
            profiler.FollowGames(wanted: true);
        }

        Settle(gui, panels);
        Assert.Null(panels.PlaceOfProfilerItem("kind:Editor"));
        Assert.Null(panels.PlaceOfProfilerItem("target:editor"));

        Click(gui, panels, ProfilerItem(panels, "target"));
        Settle(gui, panels);
        Click(gui, panels, ProfilerItem(panels, "target:editor"));
        Assert.Null(profiler.Target);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfProfilerItem("kind:Editor"));

        Click(gui, panels, ProfilerItem(panels, "target"));
        Settle(gui, panels);
        Click(gui, panels, ProfilerItem(panels, "target:0"));
        Assert.Same(game, profiler.Target);
    }
}
