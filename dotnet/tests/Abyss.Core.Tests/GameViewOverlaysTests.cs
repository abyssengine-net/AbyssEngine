using System.Numerics;
using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// The drawings a plugin gives the editor's Game view (<see cref="Schedule.GameViewOverlay"/>): kept as the plugin's
/// that gave them, drawn in the order given with the editor's world, one that throws said once until it draws again
/// while the rest draw, and let go of with the schedule.
/// </summary>
public sealed class GameViewOverlaysTests
{
    /// <summary>
    /// Each drawing is kept as the plugin's that gave it, and a loose one as nobody's, in the order given, which is the
    /// order they draw in, each handed the world; they go with their schedule.
    /// </summary>
    [Fact]
    public void APluginsDrawingsAreKeptAsItsAndGoWithItsSchedule()
    {
        using World world = World.Create();
        var schedule = new Schedule(world);
        schedule.AddPlugin(new Drawings());
        schedule.GameViewOverlay((ui, drawn) => ui.Rect(Vector2.Zero, ui.Screen, drawn == world ? Color.White : Color.Black));

        Assert.Equal([typeof(Drawings), typeof(Drawings), null], world.GameViewOverlays.Select(overlay => overlay.Plugin));
        var ui = new Drawn();
        world.DrawGameViewOverlays(ui);
        Assert.Equal(["rect 0,0 10,20", "text Banner", "covered", "rect 0,0 10,20 1"], ui.Said);

        schedule.Dispose();
        Assert.Empty(world.GameViewOverlays);
        var after = new Drawn();
        world.DrawGameViewOverlays(after);
        Assert.Empty(after.Said);
    }

    /// <summary>A drawing that throws is said in the log once, until it draws again, and those after it still draw.</summary>
    [Fact]
    public void ADrawingThatThrowsIsSaidOnceAndTheRestDraw()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        bool broken = true;
        schedule.AddPlugin(new Throwing(() => broken));
        schedule.AddPlugin(new Drawings());

        LogReader reader = LogReader.FromNow();
        var ui = new Drawn();
        world.DrawGameViewOverlays(ui);
        world.DrawGameViewOverlays(ui);
        Assert.Equal(2, ui.Said.Count(said => said == "text Banner"));
        Assert.Equal(["Throwing's drawing over the Game view could not be drawn: broken"], Said(reader));

        broken = false;
        world.DrawGameViewOverlays(ui);
        broken = true;
        LogReader again = LogReader.FromNow();
        world.DrawGameViewOverlays(ui);
        Assert.Equal(["Throwing's drawing over the Game view could not be drawn: broken"], Said(again));
    }

    private static List<string> Said(LogReader reader)
    {
        List<LogEntry> read = [];
        reader.Read(read);
        return [.. read.Where(entry => entry.Source == "editor" && entry.Message.Contains("over the Game view", StringComparison.Ordinal)).Select(entry => entry.Message)];
    }

    /// <summary>What was drawn, as a list, on a screen 10 by 20.</summary>
    private sealed class Drawn : GameViewUi
    {
        public List<string> Said { get; } = [];

        public override Vector2 Screen => new(10f, 20f);

        public override void Rect(Vector2 at, Vector2 size, Color color) =>
            Said.Add($"rect {at.X},{at.Y} {size.X},{size.Y}{(color.R == 1f ? " 1" : string.Empty)}");

        public override void Text(Vector2 at, Vector2 size, string text, Color color) => Said.Add($"text {text}");

        public override bool Button(Vector2 at, Vector2 size, string label)
        {
            Said.Add($"button {label}");
            return false;
        }

        public override void CoverGame() => Said.Add("covered");
    }

    /// <summary>A plugin of two drawings: a banner, then a cover.</summary>
    private sealed class Drawings : IPlugin
    {
        public void Build(Schedule schedule)
        {
            schedule.GameViewOverlay((ui, _) =>
            {
                ui.Rect(Vector2.Zero, ui.Screen, Color.Transparent);
                ui.Text(Vector2.Zero, ui.Screen, "Banner", Color.White);
            });
            schedule.GameViewOverlay((ui, _) => ui.CoverGame());
        }
    }

    /// <summary>A plugin whose drawing throws while <paramref name="broken"/> says so.</summary>
    private sealed class Throwing(Func<bool> broken) : IPlugin
    {
        public void Build(Schedule schedule) =>
            schedule.GameViewOverlay((_, _) =>
            {
                if (broken())
                {
                    throw new InvalidOperationException("broken");
                }
            });
    }
}
