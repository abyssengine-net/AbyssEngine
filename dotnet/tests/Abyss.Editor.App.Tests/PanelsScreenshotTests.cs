using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The Game panel's screenshots: its camera, the settings under the arrow beside it, and F12.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The Game panel's row has a camera before Mute Audio, which asks for a screenshot of the Game
    /// view's own size, as F12 does and Ctrl+F12 does not; under the arrow beside it the Resolution,
    /// the Supersample, how it is kept and the Format, each set by a click or typed, Take Screenshot,
    /// which asks for one as they say and closes them, and beside it a button showing the last one in
    /// its folder. The folder is Preferences', not theirs. All of it kept with the layout and read
    /// back from it.
    /// </summary>
    [Fact]
    public void TheGamePanelsCameraTakesScreenshotsAsItsSettingsSayAndTheyAreKept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");
        string root = Path.Combine(folder, "Shots");
        using var game = new Folders();

        try
        {
            EditorViewModel editor = Editor();
            editor.Preferences = new EditorPreferences(Path.Combine(folder, "editor.json"));
            editor.Preferences.SetScreenshotsFolder(root);
            editor.Project.Scan(game.Root);
            ScreenshotViewModel shots = editor.Screenshots;
            shots.Now = () => new DateTime(2026, 11, 7, 14, 32, 5);
            List<string> opened = [];
            shots.OpenRequested += opened.Add;
            var panels = new Panels(editor);

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                panels.Show(Panels.Game);
                panels.GameCameras = 1;
                panels.GamePixels = (1280, 720);
                Settle(gui, panels);

                // The camera, before Mute Audio, asking for one at the Game view's own size.
                (Vector2 camera, Vector2 cameraEnd) = panels.ToolButtons["Screenshot"];
                Assert.True(cameraEnd.X < panels.ToolButtons["MuteAudio"].Min.X, "the camera is not before Mute Audio");
                Assert.Equal(Icons.Camera, panels.IconButtons["Screenshot"].Icon);
                Click(gui, panels, (camera + cameraEnd) / 2f);
                ScreenshotRequest clicked = Assert.IsType<ScreenshotRequest>(shots.NextRequest());
                Assert.Equal(
                    new ScreenshotRequest(0, 0, 1, Path.Combine(root, shots.GameName, $"{shots.GameName} 2026-11-07 14-32-05.png"), false),
                    clicked);

                // F12 asks the same; Ctrl+F12 is not it.
                Press(gui, panels, Key.F12);
                Assert.NotNull(shots.NextRequest());
                Keys(gui, panels, GuiInputProbe.Shortcut, Key.F12);
                Assert.Null(shots.NextRequest());

                // Under the arrow: 1080p, supersampled twice, saved and copied, as a JPEG; no folder.
                Click(gui, panels, Middle(panels.ToolButtons["ScreenshotSettings"]));
                Settle(gui, panels);
                Assert.False(panels.ToolButtons.ContainsKey("ScreenshotRoot"), "the folder is Preferences'");
                Click(gui, panels, Middle(panels.ToolButtons["ScreenshotSize"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons["ScreenshotSize:1920x1080"]));
                Settle(gui, panels);
                Assert.Equal("Full HD", shots.Choice.Size?.Name);

                Click(gui, panels, Middle(panels.ToolButtons["Supersample2"]));
                Settle(gui, panels);
                Assert.Equal(2u, shots.Supersample);

                Click(gui, panels, Middle(panels.ToolButtons["ScreenshotSave"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons[$"ScreenshotSave:{ScreenshotSaving.FileAndClipboard}"]));
                Settle(gui, panels);
                Assert.Equal(ScreenshotSaving.FileAndClipboard, shots.Saving);

                Click(gui, panels, Middle(panels.ToolButtons[$"ScreenshotFormat:{ScreenshotFormat.Jpeg}"]));
                Settle(gui, panels);
                Assert.Equal(ScreenshotFormat.Jpeg, shots.Format);

                // The folder beside Take Screenshot: with none taken yet, the game's folder opened.
                (Vector2 take, Vector2 takeEnd) = panels.ToolButtons["ScreenshotTake"];
                (Vector2 reveal, _) = panels.ToolButtons["ScreenshotReveal"];
                Assert.True(reveal.X >= takeEnd.X && MathF.Abs(reveal.Y - take.Y) < 1f, "the folder button is not beside Take Screenshot");
                Assert.Equal(Icons.FolderOpen, panels.IconButtons["screenshot-reveal"].Icon);
                Click(gui, panels, Middle(panels.ToolButtons["ScreenshotReveal"]));
                Settle(gui, panels);
                Assert.Equal([shots.Folder], opened);

                Click(gui, panels, Middle(panels.ToolButtons["ScreenshotTake"]));
                Settle(gui, panels);
                Assert.Equal(
                    new ScreenshotRequest(1920, 1080, 2, Path.Combine(root, shots.GameName, $"{shots.GameName} 2026-11-07 14-32-05.jpg"), true),
                    shots.NextRequest());
                Assert.False(panels.ToolButtons.ContainsKey("ScreenshotTake"), "the settings stayed open");
            }

            string[] lines = File.ReadAllLines(file);
            Assert.Superset(
                new HashSet<string> { "ScreenshotSize=1920x1080", "ScreenshotSupersample=2", "ScreenshotSave=FileAndClipboard", "ScreenshotFormat=Jpeg" },
                lines.ToHashSet());
            Assert.DoesNotContain(lines, line => line.StartsWith("ScreenshotRoot", StringComparison.Ordinal));

            EditorViewModel after = Editor();
            var again = new Panels(after);
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, again))
            {
                ScreenshotViewModel kept = after.Screenshots;
                Assert.Equal(("Full HD", 2u, ScreenshotSaving.FileAndClipboard, ScreenshotFormat.Jpeg), (kept.Choice.Size?.Name, kept.Supersample, kept.Saving, kept.Format));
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
    /// The camera's and Record's words name the folder from the game's Player settings, which are read
    /// from the disk each time: they are made only while the pointer rests on one of the two, not in
    /// every frame the row is drawn, where reading them took a playing game off the display's rate.
    /// </summary>
    [Fact]
    public void TheGamePanelsFolderWordsAreMadeOnlyWhileTheirButtonIsPointedAt()
    {
        using var game = new Folders();
        EditorViewModel editor = Editor();
        editor.Project.Scan(game.Root);
        var panels = new Panels(editor);

        using World world = Painting();
        using GuiRuntime gui = Start(world);
        Settle(gui, panels);
        panels.Show(Panels.Game);
        panels.GameCameras = 1;
        panels.GamePixels = (1280, 720);
        Settle(gui, panels);

        // A second of frames with the pointer at rest in the Game view, away from the row.
        (Vector2 shot, Vector2 shotEnd) = panels.ToolButtons["Screenshot"];
        Vector2 away = new(shot.X, shotEnd.Y + 120f);
        for (int frame = 0; frame < 60; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(away.X, away.Y));
        }

        Assert.Equal(0, panels.FolderTipsMade);

        string[] buttons = ["Screenshot", "Record"];
        foreach (string button in buttons)
        {
            int before = panels.FolderTipsMade;
            Vector2 on = Middle(panels.ToolButtons[button]);
            for (int frame = 0; frame < 60; frame++)
            {
                Frame(gui, panels, GuiInputProbe.At(on.X, on.Y));
            }

            Assert.True(panels.FolderTipsMade > before, $"{button}'s words were not made while it was pointed at");
        }
    }
}
