using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Logs panel: beside the Project panel, brought forward, its filters, a line picked, its
/// details and copying, and its filters kept with the layout.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The Logs panel is a tab beside the Project panel, and the Project panel is the one in front.
    /// </summary>
    /// <remarks>The project browser and the log share the bottom.</remarks>
    [Fact]
    public void LogsIsATabBesideProjectWithProjectInFront()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        Assert.NotEqual(0u, panels.DockOf(Panels.Project));
        Assert.Equal(panels.DockOf(Panels.Project), panels.DockOf(Panels.Logs));
        Assert.True(panels.IsShowing(Panels.Project), "the project browser is behind the log");
        Assert.False(panels.IsShowing(Panels.Logs));
    }

    /// <summary>
    /// A layout saved before the Logs panel existed puts it beside the Project panel rather than
    /// floating it.
    /// </summary>
    /// <remarks>
    /// Which is every layout anybody has, the first time they start this version. Dear ImGui floats
    /// a window its file does not mention - and here a floating panel is a window of its own, which
    /// would open on top of the editor at a size and place nobody chose.
    /// </remarks>
    [Fact]
    public void ALayoutFromBeforeLogsPutsItBesideProject()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            var first = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
            }

            // The file as a version without the panel wrote it: no window called Logs.
            string[] kept = File.ReadAllLines(file);
            int from = Array.IndexOf(kept, "[Window][###Logs]");
            Assert.True(from >= 0, "the file never had the panel to take out");
            int to = Array.FindIndex(kept, from + 1, line => line.StartsWith('['));
            File.WriteAllLines(file, [.. kept[..from], .. kept[to..]]);

            var second = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, second))
            {
                Settle(gui, second, restored: true);

                Assert.NotEqual(0u, second.DockOf(Panels.Logs));
                Assert.Equal(second.DockOf(Panels.Project), second.DockOf(Panels.Logs));
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>Ctrl+Shift+C brings the Logs panel forward.</summary>
    [Fact]
    public void CtrlShiftCBringsTheLogsForward()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);
        Assert.False(panels.IsShowing(Panels.Logs));

        KeyEvent[] chord =
        [
            new(GuiInputProbe.Shortcut, true),
            new(Key.ShiftLeft, true),
            new(Key.C, true),
            new(Key.C, false),
            new(Key.ShiftLeft, false),
            new(GuiInputProbe.Shortcut, false),
        ];

        gui.BeginFrame(1f / 60f, Width, Height, default, default, chord);
        panels.Draw(false);
        gui.EndFrame();
        Settle(gui, panels);

        Assert.True(panels.IsShowing(Panels.Logs));
        Assert.False(panels.IsShowing(Panels.Project), "the two are tabs of one node, and one is in front");
    }

    /// <summary>A click on the line along the bottom opens the Logs panel.</summary>
    [Fact]
    public void ClickingTheStatusLineOpensTheLogs()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        panels.Close(Panels.Logs);
        Settle(gui, panels);

        Click(gui, panels, Width / 2f, Height - 10f);
        Settle(gui, panels);

        Assert.True(panels.IsOpen(Panels.Logs));
        Assert.True(panels.IsShowing(Panels.Logs));
    }

    /// <summary>
    /// The Error button at the right-hand end of the Logs panel hides errors, and says so by its
    /// look rather than by its count, which stays.
    /// </summary>
    /// <remarks>
    /// Found by clicking, from the panel's right-hand edge in, down the band below its tabs - the
    /// same reason the other tests here scan: where a button lands depends on the font.
    /// </remarks>
    [Fact]
    public void TheErrorButtonHidesErrors()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Logs.Add([
            new LogEntry(1, LogSeverity.Error, DateTimeOffset.UtcNow, "game", "the key is gone"),
            new LogEntry(2, LogSeverity.Info, DateTimeOffset.UtcNow, "game", "picked up a lamp"),
        ]);

        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Show(Panels.Logs);
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.Logs));

        (_, float x, float y, float wide, float tall) = Assert.IsType<(uint, float, float, float, float)>(panels.Scene);
        float right = x + wide - 30f;
        float below = y + tall;

        // Upwards from inside the lines, so the scan meets the toolbar before the tab bar above it,
        // whose right-hand end is the button that closes the panel.
        for (float at = below + 80f; at >= below + 20f && editor.Logs.ShowErrors; at -= 4f)
        {
            Click(gui, panels, right, at);
        }

        Assert.True(panels.IsOpen(Panels.Logs), "the scan closed the panel rather than finding the button");

        Assert.False(editor.Logs.ShowErrors, "nothing at the right-hand end of the panel's toolbar hid errors");
        Assert.True(editor.Logs.ShowInfo && editor.Logs.ShowWarnings);
        Assert.Equal(1, editor.Logs.ErrorCount);
        Assert.Equal(["picked up a lamp"], editor.Logs.Shown.Select(line => line.Headline));
    }

    /// <summary>
    /// A click on a line picks it; a click on it again lets go, and so does a click on the list
    /// where there is no line.
    /// </summary>
    /// <remarks>
    /// Found the way the other tests here find things: by clicking down the middle of the panel,
    /// below its toolbar, until something is picked. One line, so there is list below it to click.
    /// </remarks>
    [Fact]
    public void AClickOnALinePicksItAndAnotherLetsGo()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Logs.Add([new LogEntry(1, LogSeverity.Warning, DateTimeOffset.UtcNow, "game", "the lamp is low")]);

        Panels panels = ShowingLogs(gui, editor);
        (_, float x, float y, float wide, float tall) = Assert.IsType<(uint, float, float, float, float)>(panels.Scene);
        float across = x + (wide / 2f);
        float row = y + tall + 30f;

        for (; row <= y + tall + 120f && editor.Logs.Selected is null; row += 4f)
        {
            Click(gui, panels, across, row);
        }

        Assert.Same(editor.Logs.Shown[0], editor.Logs.Selected);
        row -= 4f;
        Settle(gui, panels);

        Click(gui, panels, across, row);
        Assert.Null(editor.Logs.Selected);

        // Picked again, and let go by a click on the list a row's height below the only line.
        Click(gui, panels, across, row);
        Assert.NotNull(editor.Logs.Selected);
        Settle(gui, panels);

        Click(gui, panels, across, row + 28f);
        Assert.Null(editor.Logs.Selected);
    }

    /// <summary>The button at the right-hand end of the details' header lets go of the line.</summary>
    /// <remarks>
    /// <para>
    /// Found by clicking up the right-hand edge of the panel from its bottom, which meets the
    /// message, then the details' header - the button - before the bar and the lines above it.
    /// </para>
    /// <para>
    /// The first of twenty lines is picked, so the lines the scan could reach past the header are
    /// other lines: a click on one of those picks it rather than letting go, and the test fails
    /// rather than passing for the wrong reason.
    /// </para>
    /// </remarks>
    [Fact]
    public void TheDetailsCloseButtonLetsGo()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Logs.Add([.. Enumerable.Range(1, 20).Select(at =>
            new LogEntry(at, LogSeverity.Info, DateTimeOffset.UtcNow, "game", $"step {at}"))]);

        Panels panels = ShowingLogs(gui, editor);
        editor.Logs.Click(editor.Logs.Shown[0]);
        Settle(gui, panels);

        (_, float x, float y, float wide, float tall) = Assert.IsType<(uint, float, float, float, float)>(panels.Scene);
        float edge = x + wide - 16f;

        for (float at = Height - 32f; at >= y + tall + 40f && editor.Logs.Selected is { Headline: "step 1" }; at -= 3f)
        {
            Click(gui, panels, edge, at);
        }

        Assert.Null(editor.Logs.Selected);
        Assert.True(panels.IsOpen(Panels.Logs));
    }

    /// <summary>
    /// With the Logs panel in front, the arrow keys move the pick and Escape lets go of it.
    /// </summary>
    [Fact]
    public void TheArrowsMoveThePickAndEscapeLetsGo()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Logs.Add([
            new LogEntry(1, LogSeverity.Info, DateTimeOffset.UtcNow, "game", "a"),
            new LogEntry(2, LogSeverity.Error, DateTimeOffset.UtcNow, "game", "b"),
            new LogEntry(3, LogSeverity.Info, DateTimeOffset.UtcNow, "game", "c"),
        ]);

        Panels panels = ShowingLogs(gui, editor);
        editor.Logs.Click(editor.Logs.Shown[0]);
        Settle(gui, panels);

        Press(gui, panels, Key.ArrowDown);
        Press(gui, panels, Key.ArrowDown);
        Assert.Equal("c", editor.Logs.Selected?.Headline);

        Press(gui, panels, Key.ArrowUp);
        Assert.Equal("b", editor.Logs.Selected?.Headline);

        Press(gui, panels, Key.Escape);
        Assert.Null(editor.Logs.Selected);
    }

    /// <summary>
    /// Control+C copies the line picked, all of it; the button beside the details' close button
    /// does the same, and a right-click on another line picks it and copies it from its menu.
    /// </summary>
    [Fact]
    public void TheLogsCopyTheLinePicked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Logs.Add([
            new LogEntry(1, LogSeverity.Error, DateTimeOffset.UtcNow, "game", "the key is gone\n   at Door.Open()"),
            new LogEntry(2, LogSeverity.Info, DateTimeOffset.UtcNow, "game", "picked up a lamp"),
        ]);

        Panels panels = ShowingLogs(gui, editor);
        editor.Logs.Click(editor.Logs.Shown[0]);
        Settle(gui, panels);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.C);
        Assert.Equal("the key is gone\n   at Door.Open()" + Environment.NewLine, gui.Clipboard.Text);

        gui.Clipboard.Text = null;
        Vector2 button = Center(Assert.NotNull(Panels.PlaceOfLogItem("Copy all")));
        Click(gui, panels, button.X, button.Y);
        Settle(gui, panels);
        Assert.Equal("the key is gone\n   at Door.Open()" + Environment.NewLine, gui.Clipboard.Text);

        RightClick(gui, panels, Center(Assert.NotNull(Panels.PlaceOfLogItem("line 2"))));
        Assert.Equal("picked up a lamp", editor.Logs.Selected?.Headline);
        Vector2 copy = Center(Assert.NotNull(Panels.PlaceOfLogItem("Copy")));
        Click(gui, panels, copy.X, copy.Y);
        Settle(gui, panels);
        Assert.Equal("picked up a lamp" + Environment.NewLine, gui.Clipboard.Text);
    }

    /// <summary>
    /// Part of the picked line's message is picked out with the mouse, the pointer over it the text
    /// cursor; Control+C then copies that part, and only that, rather than the line, and Control+A
    /// picks all of the message. Another line picked lets go of it, and Control+C copies the whole
    /// line again.
    /// </summary>
    [Fact]
    public void PartOfTheLogsMessageIsPickedOutAndCopied()
    {
        using World world = Painting();
        var copies = new Copies();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, IconFontPath = IconFontPath, FontSize = 15f, Clipboard = copies });

        EditorViewModel editor = Editor();
        editor.Logs.Add([
            new LogEntry(1, LogSeverity.Error, DateTimeOffset.UtcNow, "game", "the key is gone\n   at Door.Open()"),
            new LogEntry(2, LogSeverity.Info, DateTimeOffset.UtcNow, "game", "picked up a lamp"),
        ]);

        Panels panels = ShowingLogs(gui, editor);
        editor.Logs.Click(editor.Logs.Shown[0]);
        Settle(gui, panels);

        // "key", from just inside its k to just inside its y.
        SelectableText text = panels.LogText;
        Vector2 from = text.PointOf(4) + new Vector2(1f, 0f);
        Vector2 to = text.PointOf(7) - new Vector2(1f, 0f);
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
        Assert.Equal(ImGuiMouseCursor.TextInput, ImGui.GetMouseCursor());

        DragRow(gui, panels, from, to);
        Settle(gui, panels);
        Assert.Equal("key", text.Selected);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.C);
        Assert.Equal(["key"], copies.Written);
        Assert.Equal("the key is gone", editor.Logs.Selected?.Headline);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Assert.Equal("the key is gone\n   at Door.Open()", text.Selected);

        Vector2 other = Center(Assert.NotNull(Panels.PlaceOfLogItem("line 2")));
        Click(gui, panels, other.X, other.Y);
        Settle(gui, panels);
        Assert.Equal("picked up a lamp", editor.Logs.Selected?.Headline);
        Assert.False(text.HasSelection);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.C);
        Assert.Equal("picked up a lamp" + Environment.NewLine, gui.Clipboard.Text);
    }

    /// <summary>A clipboard that keeps everything written to it, in order.</summary>
    private sealed class Copies : ITextClipboard
    {
        public List<string?> Written { get; } = [];

        public string? Text
        {
            get => Written.LastOrDefault();
            set => Written.Add(value);
        }
    }

    /// <summary>A settled editor with the Logs panel brought forward.</summary>
    private static Panels ShowingLogs(GuiRuntime gui, EditorViewModel editor)
    {
        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Show(Panels.Logs);
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.Logs));
        return panels;
    }

    /// <summary>A key pressed and let go, and the frames after it.</summary>
    private static void Press(GuiRuntime gui, Panels panels, Key key)
    {
        KeyEvent[] stroke = [new(key, true), new(key, false)];

        gui.BeginFrame(1f / 60f, Width, Height, default, default, stroke);
        panels.Draw(false);
        gui.EndFrame();
        Settle(gui, panels);
    }

    /// <summary>What the Logs panel hides, and whether it collapses, is kept with the layout.</summary>
    [Fact]
    public void TheLogsFiltersAreKeptWithTheLayout()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel before = Editor();
            var first = new Panels(before);

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
                before.Logs.ShowWarnings = false;
                before.Logs.ShowInfo = false;
                before.Logs.Collapse = true;
                first.Layout.Changed();
                Settle(gui, first);
            }

            Assert.Contains("LogsHidden=Info,Warning", File.ReadAllLines(file));
            Assert.Contains("LogsCollapsed=1", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            var second = new Panels(after);

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, second))
            {
                Assert.False(after.Logs.ShowInfo || after.Logs.ShowWarnings);
                Assert.True(after.Logs.ShowErrors);
                Assert.True(after.Logs.Collapse);
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// The Logs panel's search keeps the lines that say what is typed, and its x empties it; Collapse shows a message said
    /// again once, its count at the row's right; a double click on a line opens the file its trace
    /// names at its line, and so does a link in its details.
    /// </summary>
    [Fact]
    public void TheLogsAreSearchedCollapsedAndOpenTheFilesTheyName()
    {
        string script = Path.Combine(Path.GetTempPath(), $"abyss-logs-script-{Guid.NewGuid():N}.cs");
        File.WriteAllText(script, "// a script");
        try
        {
            using World world = Painting();
            using GuiRuntime gui = Start(world);
            EditorViewModel editor = Editor();
            editor.Logs.Add([
                new LogEntry(1, LogSeverity.Warning, DateTimeOffset.UtcNow, "game", "slow frame"),
                new LogEntry(2, LogSeverity.Error, DateTimeOffset.UtcNow, "game", $"the key is gone\n   at Door.Open() in {script}:line 12"),
                new LogEntry(3, LogSeverity.Warning, DateTimeOffset.UtcNow, "game", "slow frame"),
            ]);
            var opened = new List<(string, int)>();
            editor.Logs.OpenRequested += (path, line) => opened.Add((path, line));
            Panels panels = ShowingLogs(gui, editor);

            Vector2 search = Center(Assert.NotNull(Panels.PlaceOfLogItem("Search")));
            Click(gui, panels, search.X, search.Y);
            Type(gui, panels, "KEY");
            Assert.Equal("KEY", editor.Logs.Search);
            Assert.Equal(["the key is gone"], editor.Logs.Shown.Select(line => line.Headline));

            // Escape in the box puts back what it held before, as a field does.
            Keys(gui, panels, Key.Escape);
            Settle(gui, panels);
            Assert.Equal(string.Empty, editor.Logs.Search);
            Assert.Null(Panels.PlaceOfLogItem("Clear search"));

            // And the x at the box's end empties it while it is typed in.
            Click(gui, panels, search.X, search.Y);
            Type(gui, panels, "key");
            Vector2 clear = Center(Assert.NotNull(Panels.PlaceOfLogItem("Clear search")));
            Click(gui, panels, clear.X, clear.Y);
            Settle(gui, panels);
            Assert.Equal(string.Empty, editor.Logs.Search);
            Assert.Equal(3, editor.Logs.Shown.Count);

            Vector2 collapse = Center(Assert.NotNull(Panels.PlaceOfLogItem("Collapse")));
            Click(gui, panels, collapse.X, collapse.Y);
            Settle(gui, panels);
            Assert.True(editor.Logs.Collapse);
            Assert.Equal(["slow frame", "the key is gone"], editor.Logs.Shown.Select(line => line.Headline));
            (Vector2 countMin, _) = Assert.NotNull(Panels.PlaceOfLogItem("count 1"));
            (_, Vector2 lineMax) = Assert.NotNull(Panels.PlaceOfLogItem("line 1"));
            Assert.InRange(lineMax.X - countMin.X, 1f, 80f);
            Assert.Null(Panels.PlaceOfLogItem("count 2"));

            Vector2 line = Center(Assert.NotNull(Panels.PlaceOfLogItem("line 2")));
            for (int click = 0; click < 2; click++)
            {
                Frame(gui, panels, GuiInputProbe.At(line.X, line.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
                Frame(gui, panels, GuiInputProbe.At(line.X, line.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
            }

            Settle(gui, panels);
            Assert.Equal([(Path.GetFullPath(script), 12)], opened);
            Assert.Equal("the key is gone", editor.Logs.Selected?.Headline);

            Vector2 link = Center(Assert.NotNull(Panels.PlaceOfLogItem("location 0")));
            Click(gui, panels, link.X, link.Y);
            Settle(gui, panels);
            Assert.Equal([(Path.GetFullPath(script), 12), (Path.GetFullPath(script), 12)], opened);
        }
        finally
        {
            File.Delete(script);
        }
    }
}
