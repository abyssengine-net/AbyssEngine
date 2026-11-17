using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Profiler, as the editor shows it: closed at first, a tab beside the Logs; the frames' bars,
/// one clicked picking its frame; Record, the kinds' ticks and the table's lines, each clicked.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>The engine's record of frame <paramref name="number"/>: 16 ms, 4 of them Update's, all of it the host's frame.</summary>
    private static ProfiledFrame EngineRecord(ulong number)
    {
        var bytes = new byte[Marshal.SizeOf<ProfiledFrame>()];
        Span<ulong> words = MemoryMarshal.Cast<byte, ulong>(bytes.AsSpan());
        words[0] = number;
        words[2] = 16_000_000;
        words[3] = 4_000_000;
        MemoryMarshal.Cast<byte, uint>(bytes.AsSpan(40, 8))[1] = 2;
        words[6] = 1_000_000;
        words[7] = 4_000_000;
        return MemoryMarshal.Read<ProfiledFrame>(bytes);
    }

    /// <summary>An editor whose Profiler has three frames, and the Profiler in front.</summary>
    private static (EditorViewModel Editor, Panels Panels) Profiled(GuiRuntime gui)
    {
        EditorViewModel editor = Editor();
        for (ulong number = 1; number <= 3; number++)
        {
            editor.Profiler.HostFrameEnded(number, 1, 2, new ProfileCounters(1 << 20, 1 << 28, 7, 3, 0, 0, 0));
            editor.Profiler.EngineFrame(EngineRecord(number), ["First", "Update"]);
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
    }
}
