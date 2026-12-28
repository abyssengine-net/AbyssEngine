using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.Editor.ViewModels.Tests;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Profiler, as the editor shows it: closed at first, a tab beside the Logs; the frames' bars,
/// one clicked picking its frame; Record, the kinds' ticks and the table's lines, each clicked.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// An editor whose Profiler has three frames, each 16 ms, 4 of them Update's and all of that
    /// the host's frame, with one of Bevy's systems in First; and the Profiler in front.
    /// </summary>
    private static (EditorViewModel Editor, Panels Panels) Profiled(GuiRuntime gui)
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
        return (editor, panels);
    }

    private static Vector2 ProfilerItem(Panels panels, string key) => Center(Assert.NotNull(panels.PlaceOfProfilerItem(key)));

    /// <summary>The Profiler opens as a tab beside the Logs, with its gauge, the newest frame picked.</summary>
    [Fact]
    public void TheProfilerOpensBesideTheLogs()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Profiled(gui);

        Assert.Equal(panels.DockOf(Panels.Logs), panels.DockOf(Panels.ProfilerPanel));
        Assert.Equal($"{Icons.Gauge} Profiler###Profiler", Panels.Label(Panels.ProfilerPanel));
        Assert.Equal(3ul, editor.Profiler.Picked!.Number);
        Assert.NotNull(panels.PlaceOfProfilerItem("graph"));
        Assert.NotNull(panels.PlaceOfProfilerItem("row:Scripts"));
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
        (EditorViewModel editor, Panels panels) = Profiled(gui);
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
}
