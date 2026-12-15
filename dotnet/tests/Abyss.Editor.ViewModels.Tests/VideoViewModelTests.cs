using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Game panel's videos: asked for, the game played and the Game view held at the video's size,
/// started, kept, stopped and written, each said in the status line; named by when each was started
/// in the game's own folder of the person's Videos.
/// </summary>
public sealed class VideoViewModelTests : IDisposable
{
    private static readonly DateTime Started = new(2026, 11, 7, 14, 32, 5);

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-videos-{Guid.NewGuid():N}", "Dress Up");
    private readonly List<string> _said = [];

    public VideoViewModelTests() => Directory.CreateDirectory(Path.Combine(_game, "assets"));

    private string Root => Path.Combine(Path.GetDirectoryName(_game)!, "Videos", "AbyssEngine");

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private VideoViewModel Video(bool game = true)
    {
        var project = new ProjectViewModel();
        if (game)
        {
            new PlayerSettings { Product = "DressUpMe" }.Write(_game);
            project.Scan(Path.Combine(_game, "assets"));
        }

        return new VideoViewModel(project, _said.Add, () => Root) { Now = () => Started };
    }

    /// <summary>
    /// As it is first set a video is 60 pictures a second of Medium quality, steady and with sound, at
    /// the Game view's own size; asked for, the game is to play, and once the Game view is held at its
    /// size it is handed to the engine, an MP4 named by the game and when it was started in the game's
    /// own folder of Videos/AbyssEngine.
    /// </summary>
    [Fact]
    public void AVideoIsAskedForHeldAtItsSizeAndHandedOnNamedByWhenItStarted()
    {
        Assert.Equal("AbyssEngine", Path.GetFileName(VideoViewModel.DefaultRoot));
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos, Environment.SpecialFolderOption.DoNotVerify), Path.GetDirectoryName(VideoViewModel.DefaultRoot));

        VideoViewModel video = Video();
        Assert.True(video.Choice.Automatic);
        Assert.Equal((60u, RecordingQuality.Medium, VideoTiming.Steady, true, true), (video.Fps, video.Quality, video.Timing, video.Sound, video.Cursor));
        int played = 0;
        video.PlayWanted += () => played++;

        Assert.True(video.Record());
        Assert.Equal(1, played);
        Assert.Equal(VideoPhase.Starting, video.Phase);
        Assert.True(video.Busy);
        Assert.Null(video.Request);
        Assert.False(video.Record(), "one at a time");

        video.Hold(1280, 720, 1.5f);
        Assert.Equal((1280u, 720u, 1.5f), video.Held);
        string file = Path.Combine(Root, "DressUpMe", "DressUpMe 2026-11-07 14-32-05.mp4");
        Assert.Equal(new VideoRequest(file, 60, RecordingQuality.Medium, true, true, true), video.Request);
        video.Cursor = false;
        Assert.Equal(new VideoRequest(file, 60, RecordingQuality.Medium, true, true, false), video.Request);
        video.Cursor = true;

        video.Started(4);
        Assert.Equal(VideoPhase.Recording, video.Phase);
        Assert.Null(video.Request);
        video.Kept(12.4);
        Assert.Equal("0:12", video.Elapsed);
    }

    /// <summary>
    /// Stopped, it is let go of - the Game view free again - and once the engine has written it the
    /// status line says so, its length and the name of the file it was written to, a WebM's where it
    /// wrote one; another video's finish is not its.
    /// </summary>
    [Fact]
    public void StoppedItIsWrittenAndSaid()
    {
        VideoViewModel video = Video();
        video.Record();
        video.Hold(640, 360, 1f);
        video.Started(7);
        string file = video.VideoFile!;

        video.Stop();
        Assert.True(video.StopAsked);
        Assert.Equal(VideoPhase.Recording, video.Phase);
        video.Stopping();
        Assert.Equal((VideoPhase.Finishing, false), (video.Phase, video.StopAsked));
        Assert.Null(video.Held);

        video.Finished(3, 90, true, Path.Combine(Root, "Other.mp4"));
        Assert.Equal(VideoPhase.Finishing, video.Phase);
        video.Finished(7, 150, true, file);
        Assert.Equal(VideoPhase.Idle, video.Phase);
        Assert.Equal("Video saved: DressUpMe 2026-11-07 14-32-05.mp4 (0:02)", _said[^1]);

        video.Record();
        video.Hold(640, 360, 1f);
        video.Started(8);
        video.Stopping();
        video.Finished(8, 10, false, video.VideoFile!);
        Assert.Equal("The video was not written: the Logs panel says why", _said[^1]);

        video.Record();
        video.Hold(640, 360, 1f);
        video.Started(9);
        video.Stopping();
        video.Finished(9, 75, true, Path.ChangeExtension(video.VideoFile!, ".webm"));
        Assert.Equal("Video saved: DressUpMe 2026-11-07 14-32-05.webm (0:01)", _said[^1]);
    }

    /// <summary>
    /// A video given up before it started, one the engine refuses, and one asked for with no game open
    /// are none, each said; two started in the same second are numbered, as one is after a WebM of
    /// that second.
    /// </summary>
    [Fact]
    public void WhatIsNotRecordedIsSaidAndTwoInOneSecondAreNumbered()
    {
        Assert.False(Video(game: false).Record());
        Assert.Equal("No video: there is no game open", _said[^1]);

        VideoViewModel video = Video();
        video.Record();
        string first = video.VideoFile!;
        video.Stop();
        Assert.Equal((VideoPhase.Idle, (ValueTuple<uint, uint, float>?)null), (video.Phase, video.Held));
        Assert.Equal("No video: it was stopped before it started", _said[^1]);

        video.Record();
        video.Hold(640, 360, 1f);
        video.Refused("the platform has no encoder");
        Assert.Equal(VideoPhase.Idle, video.Phase);
        Assert.Equal("No video: the platform has no encoder", _said[^1]);

        Directory.CreateDirectory(Path.GetDirectoryName(first)!);
        File.WriteAllBytes(first, []);
        video.Record();
        string second = video.VideoFile!;
        Assert.EndsWith("DressUpMe 2026-11-07 14-32-05 2.mp4", second, StringComparison.Ordinal);

        video.Stop();
        File.WriteAllBytes(Path.ChangeExtension(second, ".webm"), []);
        video.Record();
        Assert.EndsWith("DressUpMe 2026-11-07 14-32-05 3.mp4", video.VideoFile, StringComparison.Ordinal);
    }

    /// <summary>
    /// A rate it has not is 60; a clock says minutes and seconds, and hours where there are any; and
    /// Show in Explorer shows the newest MP4 or WebM in the game's folder, or opens the folder, made.
    /// </summary>
    [Fact]
    public void ItsRatesClockAndFolderAreAsSaid()
    {
        VideoViewModel video = Video();
        video.Fps = 30;
        Assert.Equal(30u, video.Fps);
        video.Fps = 45;
        Assert.Equal(60u, video.Fps);

        Assert.Equal("0:00", VideoViewModel.Clock(0.9));
        Assert.Equal("1:05", VideoViewModel.Clock(65));
        Assert.Equal("1:01:01", VideoViewModel.Clock(3661));

        string? opened = null;
        string? shown = null;
        video.OpenRequested += folder => opened = folder;
        video.RevealRequested += file => shown = file;
        video.Reveal();
        Assert.Equal(video.Folder, opened);
        Assert.True(Directory.Exists(video.Folder));

        string older = Path.Combine(video.Folder, "a.mp4");
        string newer = Path.Combine(video.Folder, "b.mp4");
        File.WriteAllBytes(older, []);
        File.WriteAllBytes(newer, []);
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddMinutes(-5));
        File.WriteAllBytes(Path.Combine(video.Folder, "c.png"), []);
        video.Reveal();
        Assert.Equal(newer, shown);

        string webm = Path.Combine(video.Folder, "d.webm");
        File.WriteAllBytes(webm, []);
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddMinutes(-1));
        video.Reveal();
        Assert.Equal(webm, shown);
    }

    /// <summary>The videos' folder is kept in the editor's preferences beside the screenshots', and forgotten for the default.</summary>
    [Fact]
    public void TheVideosFolderIsKeptInThePreferences()
    {
        string file = Path.Combine(Path.GetDirectoryName(_game)!, "editor.json");
        var preferences = new EditorPreferences(file);
        Assert.Equal(VideoViewModel.DefaultRoot, preferences.Videos);

        string chosen = Path.Combine(Path.GetDirectoryName(_game)!, "Clips");
        preferences.SetVideosFolder(chosen);
        Assert.Equal(chosen, new EditorPreferences(file).Videos);

        new EditorPreferences(file).SetVideosFolder(null);
        Assert.Null(new EditorPreferences(file).VideosFolder);
    }
}
