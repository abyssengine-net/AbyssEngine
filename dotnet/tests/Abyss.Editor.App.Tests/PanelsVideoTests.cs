using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The Game panel's videos: its Record button, the settings under the arrow beside it, and Shift+F12.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The Game panel's row has Record between the screenshot camera and Maximize on Play, which asks
    /// for a video and gives it up again, as Shift+F12 does and F12 alone does not; while one records,
    /// how long it is so far before it and the Game view drawn at the size it holds. Under the arrow
    /// beside it the Resolution, the Frame Rate, the Quality, Steady or As It Plays and the game's
    /// sound, each set by a click, and Record, which asks for one and closes them, with a button
    /// beside it showing the last one in its folder. All of it kept with the layout and read back.
    /// </summary>
    [Fact]
    public void TheGamePanelsRecordButtonRecordsVideosAsItsSettingsSayAndTheyAreKept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");
        using var game = new Folders();

        try
        {
            EditorViewModel editor = Editor();
            editor.Preferences = new EditorPreferences(Path.Combine(folder, "editor.json"));
            editor.Preferences.SetVideosFolder(Path.Combine(folder, "Clips"));
            editor.Project.Scan(game.Root);
            VideoViewModel video = editor.Video;
            int played = 0;
            video.PlayWanted += () => played++;
            List<string> opened = [];
            video.OpenRequested += opened.Add;
            var panels = new Panels(editor);

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                panels.Show(Panels.Game);
                panels.GameCameras = 1;
                panels.GamePixels = (1280, 720);
                Settle(gui, panels);

                // Between the camera and Maximize on Play.
                (Vector2 record, Vector2 recordEnd) = panels.ToolButtons["Record"];
                Assert.True(panels.ToolButtons["VideoSettings"].Max.X <= panels.ToolButtons["Screenshot"].Min.X, "Record is not before the camera");
                Assert.True(panels.ToolButtons["MaximizeOnPlay"].Max.X <= record.X, "Record is not after Maximize on Play");
                Assert.Equal(Icons.Record, panels.IconButtons["Record"].Icon);

                // A click asks for one, the game asked to play; another gives it up.
                Click(gui, panels, (record + recordEnd) / 2f);
                Assert.Equal((VideoPhase.Starting, 1), (video.Phase, played));
                Click(gui, panels, Middle(panels.ToolButtons["Record"]));
                Assert.Equal(VideoPhase.Idle, video.Phase);

                // Shift+F12 the same; F12 alone is the screenshot's.
                Keys(gui, panels, Key.ShiftLeft, Key.F12);
                Assert.Equal(VideoPhase.Starting, video.Phase);
                Keys(gui, panels, Key.ShiftLeft, Key.F12);
                Assert.Equal(VideoPhase.Idle, video.Phase);
                Press(gui, panels, Key.F12);
                Assert.Equal(VideoPhase.Idle, video.Phase);
                Assert.NotNull(editor.Screenshots.NextRequest());

                // Recording: how long so far before the button, and the Game view at the size it holds.
                video.Record();
                video.Hold(800, 600, 1f);
                video.Started(1);
                video.Kept(12.4);
                Settle(gui, panels);
                Assert.Equal((800u, 600u), panels.GameFixed);
                (Vector2 elapsed, Vector2 elapsedEnd) = panels.ToolButtons["RecordElapsed"];
                Assert.True(elapsedEnd.X <= panels.ToolButtons["Record"].Min.X, "how long is not before Record");
                Assert.True(panels.ToolButtons["MaximizeOnPlay"].Max.X <= elapsed.X, "Maximize on Play is not before how long");
                Click(gui, panels, Middle(panels.ToolButtons["Record"]));
                Assert.True(video.StopAsked);
                video.Stopping();
                video.Finished(1, 120, true, video.VideoFile!);
                Settle(gui, panels);
                Assert.Null(panels.GameFixed);
                Assert.False(panels.ToolButtons.ContainsKey("RecordElapsed"));

                // Under the arrow: 1080p, 30 a second, High, as it plays, silent, no cursor.
                Click(gui, panels, Middle(panels.ToolButtons["VideoSettings"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons["VideoSize"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons["VideoSize:1920x1080"]));
                Settle(gui, panels);
                Assert.Equal("Full HD", video.Choice.Size?.Name);
                Click(gui, panels, Middle(panels.ToolButtons["VideoFps30"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons[$"VideoQuality:{RecordingQuality.High}"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons["VideoTiming:RealTime"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons["VideoSound"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons["VideoCursor"]));
                Settle(gui, panels);
                Assert.Equal((30u, RecordingQuality.High, VideoTiming.RealTime, false, false), (video.Fps, video.Quality, video.Timing, video.Sound, video.Cursor));

                // The folder beside Record: with none recorded yet, the game's folder opened.
                (Vector2 start, Vector2 startEnd) = panels.ToolButtons["VideoRecord"];
                (Vector2 reveal, _) = panels.ToolButtons["VideoReveal"];
                Assert.True(reveal.X >= startEnd.X && MathF.Abs(reveal.Y - start.Y) < 1f, "the folder button is not beside Record");
                Click(gui, panels, Middle(panels.ToolButtons["VideoReveal"]));
                Settle(gui, panels);
                Assert.Equal([video.Folder], opened);

                Click(gui, panels, Middle(panels.ToolButtons["VideoRecord"]));
                Settle(gui, panels);
                Assert.Equal(VideoPhase.Starting, video.Phase);
                Assert.False(panels.ToolButtons.ContainsKey("VideoRecord"), "the settings stayed open");
                video.Stop();
            }

            string[] lines = File.ReadAllLines(file);
            Assert.Superset(
                new HashSet<string> { "VideoSize=1920x1080", "VideoFps=30", "VideoQuality=High", "VideoRealTime", "VideoSilent", "VideoNoCursor" },
                lines.ToHashSet());

            EditorViewModel after = Editor();
            var again = new Panels(after);
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, again))
            {
                VideoViewModel kept = after.Video;
                Assert.Equal(
                    ("Full HD", 30u, RecordingQuality.High, VideoTiming.RealTime, false, false),
                    (kept.Choice.Size?.Name, kept.Fps, kept.Quality, kept.Timing, kept.Sound, kept.Cursor));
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
}
