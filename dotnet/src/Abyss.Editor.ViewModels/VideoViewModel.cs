using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>How a video keeps the game's time.</summary>
public enum VideoTiming
{
    /// <summary>The game's clock stepped a picture at a time, so the video is smooth however long a frame takes.</summary>
    Steady,

    /// <summary>The game recorded as it plays, a frame left out or a picture shown again where the machine is behind.</summary>
    RealTime,
}

/// <summary>Where a video is.</summary>
public enum VideoPhase
{
    /// <summary>None recorded.</summary>
    Idle,

    /// <summary>Asked for: the game set playing and the Game view held at the video's size, then started.</summary>
    Starting,

    /// <summary>Its pictures being kept.</summary>
    Recording,

    /// <summary>Stopped, its file being written.</summary>
    Finishing,
}

/// <summary>A video to ask the engine for, as <see cref="World.StartRecording"/> starts one.</summary>
/// <param name="Path">The MP4 it is written to, or the WebM beside it on a Linux with no MP4 encoder.</param>
/// <param name="Fps">Pictures a second.</param>
/// <param name="Quality">How good its pictures are.</param>
/// <param name="Steady">Whether the game's clock is stepped a picture at a time.</param>
/// <param name="Sound">Whether the game's sound is kept beside its pictures.</param>
/// <param name="Cursor">Whether the mouse cursor is drawn into its pictures where it is over the Game view.</param>
public sealed record VideoRequest(string Path, uint Fps, RecordingQuality Quality, bool Steady, bool Sound, bool Cursor);

/// <summary>
/// The Game panel's videos: recorded with its Record button or Shift+F12 while the game plays, at the
/// Game view's size or one set here, at a set frame rate and quality, at a steady rate or as played,
/// with or without sound and the mouse cursor, and saved as an MP4 in the person's Videos folder (WebM
/// on a Linux without an MP4 encoder).
/// </summary>
/// <remarks>
/// <para>
/// Saved outside the project, as screenshots are: in <c>Videos/AbyssEngine/&lt;game&gt;</c>
/// (<c>Movies/AbyssEngine/&lt;game&gt;</c> on a Mac), each file named by its start time; Edit >
/// Preferences can set another folder (<see cref="EditorPreferences.Videos"/>). The settings here
/// are the person's, kept with the editor's layout.
/// </para>
/// <para>
/// A video is of the game playing: asked for while it is not, the game is played first, and Stop
/// ends the video. While recording, the Game view is held at its size (<see cref="Held"/>), the
/// panel's own or the one set here, so every frame is the same size; recording starts the frame
/// after it is held.
/// </para>
/// <para>
/// The editor's frame loop drives it: <see cref="Record"/> and <see cref="Stop"/> only ask, and the
/// loop holds the view (<see cref="Hold"/>), starts (<see cref="Request"/>, <see cref="Started"/>)
/// and stops (<see cref="StopAsked"/>, <see cref="Stopping"/>) the recording, and reports the
/// result (<see cref="Finished"/>).
/// </para>
/// </remarks>
public sealed class VideoViewModel
{
    /// <summary>Where videos and what the editor says of them come from in the log.</summary>
    public const string Source = "video";

    /// <summary>The rates a video is recorded at, in pictures a second.</summary>
    public static IReadOnlyList<uint> Rates { get; } = [24, 30, 60];

    private readonly ProjectViewModel _project;
    private readonly Action<string> _say;
    private readonly Func<string> _root;
    private readonly HashSet<string> _named = new(StringComparer.OrdinalIgnoreCase);
    private uint _fps = 60;
    private string? _path;
    private uint? _id;
    private int _waited;

    /// <summary>
    /// Records videos of the project's game into a folder of its own in <paramref name="root"/>'s, as
    /// Preferences says it now, saying what became of each through <paramref name="say"/>.
    /// </summary>
    public VideoViewModel(ProjectViewModel project, Action<string> say, Func<string> root)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(say);
        ArgumentNullException.ThrowIfNull(root);
        _project = project;
        _say = say;
        _root = root;
    }

    /// <summary>Raised with a video to show in its folder, picked, as Show in Explorer does.</summary>
    public event Action<string>? RevealRequested;

    /// <summary>Raised with the folder to open where it holds no video to show.</summary>
    public event Action<string>? OpenRequested;

    /// <summary>Raised as a video is asked for, for the game to be played where it is not playing: a video is of the game playing.</summary>
    public event Action? PlayWanted;

    /// <summary>
    /// The folder videos go in, a folder for each game made in it: <c>Videos/AbyssEngine</c>, and on a Mac
    /// <c>Movies/AbyssEngine</c>, as .NET's <see cref="Environment.SpecialFolder.MyVideos"/> is there.
    /// Where the desktop says it is, though it is not made yet - on Linux, as the user's folders name
    /// it - which .NET otherwise says nothing of.
    /// </summary>
    public static string DefaultRoot
    {
        get
        {
            string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos, Environment.SpecialFolderOption.DoNotVerify);
            if (videos.Length == 0)
            {
                videos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos");
            }

            return Path.Combine(videos, "AbyssEngine");
        }
    }

    /// <summary>When it is now, which a video is named by; the clock unless a test says.</summary>
    public Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>
    /// The size a video is recorded at: Automatic, the Game view's own as it draws the game, or a size
    /// of the list the Game view's is picked from (<see cref="ViewSizes"/>), turned or not.
    /// </summary>
    public SizeChoice Choice { get; } = new();

    /// <summary>Pictures a second: one of <see cref="Rates"/>.</summary>
    public uint Fps
    {
        get => _fps;
        set => _fps = Rates.Contains(value) ? value : 60;
    }

    /// <summary>How good its pictures are.</summary>
    public RecordingQuality Quality { get; set; } = RecordingQuality.Medium;

    /// <summary>How it keeps the game's time.</summary>
    public VideoTiming Timing { get; set; } = VideoTiming.Steady;

    /// <summary>Whether the game's sound is kept beside its pictures.</summary>
    public bool Sound { get; set; } = true;

    /// <summary>Whether the mouse cursor is drawn into its pictures where it is over the Game view, as the system shows it.</summary>
    public bool Cursor { get; set; } = true;

    /// <summary>The folder videos go in, a folder for each game made in it, as Preferences says.</summary>
    public string Root => _root();

    /// <summary>The game's name as its videos' folder and files are named; empty with no game open.</summary>
    public string GameName => _project.Home.Length > 0 ? GameBuilder.NameOf(_project.Home) : string.Empty;

    /// <summary>The folder this game's videos go in: its own in <see cref="Root"/>.</summary>
    public string Folder => Path.Combine(Root, GameName);

    /// <summary>Where the video is.</summary>
    public VideoPhase Phase { get; private set; }

    /// <summary>Whether a video is asked for, recorded or being written: Record is Stop meanwhile.</summary>
    public bool Busy => Phase != VideoPhase.Idle;

    /// <summary>How many seconds of the video being recorded have been kept.</summary>
    public double Seconds { get; private set; }

    /// <summary>The seconds kept as a clock says them: <c>0:12</c>, <c>1:05:09</c>.</summary>
    public string Elapsed => Clock(Seconds);

    /// <summary>
    /// The size and scale the Game view is held at while a video is started and recorded, the
    /// physical pixels it draws and how many make a logical one; null while none is.
    /// </summary>
    public (uint Width, uint Height, float Scale)? Held { get; private set; }

    /// <summary>Whether a stop of the video being recorded is asked for.</summary>
    public bool StopAsked { get; private set; }

    /// <summary>The file the video asked for or recorded is written to.</summary>
    public string? VideoFile => _path;

    /// <summary>Records a video, or stops the one being recorded.</summary>
    public void Toggle()
    {
        if (Busy)
        {
            Stop();
        }
        else
        {
            Record();
        }
    }

    /// <summary>
    /// Asks for a video as set here, a file named by when it is started - <c>DressUpMe 2026-11-07 14-32-05.mp4</c>,
    /// <c>... 2.mp4</c> for a second that second. Started a frame or two on; see the remarks.
    /// </summary>
    /// <returns>Whether one was asked for: not with no game open, nor while one is.</returns>
    public bool Record()
    {
        if (_project.Home.Length == 0)
        {
            _say("No video: there is no game open");
            return false;
        }

        if (Busy)
        {
            return false;
        }

        _path = NewPath();
        Phase = VideoPhase.Starting;
        Seconds = 0;
        StopAsked = false;
        _waited = 0;
        PlayWanted?.Invoke();
        return true;
    }

    /// <summary>Stops the video being recorded, or gives up one not yet started.</summary>
    public void Stop()
    {
        switch (Phase)
        {
            case VideoPhase.Starting:
                Let();
                _say("No video: it was stopped before it started");
                break;
            case VideoPhase.Recording:
                StopAsked = true;
                break;
        }
    }

    /// <summary>Holds the Game view at <paramref name="width"/> by <paramref name="height"/> physical pixels at <paramref name="scale"/>, as the video asked for will be.</summary>
    public void Hold(uint width, uint height, float scale)
    {
        if (Phase == VideoPhase.Starting)
        {
            Held = (width, height, scale);
        }
    }

    /// <summary>Counts a frame the video asked for has waited for the game to play, and says how many it has.</summary>
    public int Wait() => ++_waited;

    /// <summary>The video to hand the engine once the Game view is held at its size; null otherwise.</summary>
    public VideoRequest? Request => Phase == VideoPhase.Starting && Held is not null && _path is { } path
        ? new VideoRequest(path, Fps, Quality, Timing == VideoTiming.Steady, Sound, Cursor)
        : null;

    /// <summary>The engine started the video asked for as video <paramref name="id"/>.</summary>
    public void Started(uint id)
    {
        _id = id;
        Phase = VideoPhase.Recording;
    }

    /// <summary>The engine would not start the video asked for, saying <paramref name="why"/>.</summary>
    public void Refused(string why)
    {
        Let();
        Log.Write(LogSeverity.Warning, Source, $"No video: {why}");
        _say($"No video: {why}");
    }

    /// <summary>How many seconds of the video being recorded the engine has kept.</summary>
    public void Kept(double seconds)
    {
        if (Phase == VideoPhase.Recording)
        {
            Seconds = seconds;
        }
    }

    /// <summary>The video being recorded was stopped: its file is written next, and the Game view let go of.</summary>
    public void Stopping()
    {
        if (Phase == VideoPhase.Recording)
        {
            Phase = VideoPhase.Finishing;
            Held = null;
            StopAsked = false;
        }
    }

    /// <summary>
    /// Video <paramref name="id"/> was finished with <paramref name="pictures"/> pictures, and written
    /// where <paramref name="written"/> says: to <paramref name="path"/>, the one asked for or a WebM beside it.
    /// </summary>
    public void Finished(uint id, ulong pictures, bool written, string path)
    {
        if (_id != id)
        {
            return;
        }

        string name = Path.GetFileName(path);
        double seconds = pictures / (double)Fps;
        Let();
        _say(written
            ? $"Video saved: {name} ({Clock(seconds)})"
            : "The video was not written: the Logs panel says why");
    }

    /// <summary>
    /// Shows the game's last video in its folder, picked - the newest MP4 or WebM there - or opens the
    /// folder, made where it is not there yet, while it holds none.
    /// </summary>
    public void Reveal()
    {
        string folder = Folder;
        try
        {
            string? last = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.mp4").Concat(Directory.EnumerateFiles(folder, "*.webm")).MaxBy(File.GetLastWriteTimeUtc)
                : null;
            if (last is not null)
            {
                RevealRequested?.Invoke(last);
                return;
            }

            Directory.CreateDirectory(folder);
            OpenRequested?.Invoke(folder);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _say($"The videos' folder could not be opened: {refused.Message}");
        }
    }

    /// <summary>Seconds as a clock says them: minutes and seconds, and hours before them where there are any.</summary>
    public static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, Math.Floor(seconds)));
        return time.TotalHours >= 1
            ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>Back to none: the Game view let go of and the file's name forgotten, as the file holds it once written.</summary>
    private void Let()
    {
        if (_path is { } path)
        {
            _named.Remove(path);
        }

        Phase = VideoPhase.Idle;
        Held = null;
        StopAsked = false;
        _id = null;
        _path = null;
        Seconds = 0;
    }

    /// <summary>
    /// A file for a video started now, in this game's folder, named by none before it: neither as an
    /// MP4 nor as the WebM the engine writes beside it where it has no MP4 encoder.
    /// </summary>
    private string NewPath()
    {
        string stem = $"{GameName} {Now().ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)}";
        string path = Path.Combine(Folder, stem + ".mp4");
        for (int number = 2; File.Exists(path) || File.Exists(Path.ChangeExtension(path, ".webm")) || _named.Contains(path); number++)
        {
            path = Path.Combine(Folder, $"{stem} {number.ToString(CultureInfo.InvariantCulture)}.mp4");
        }

        _named.Add(path);
        return path;
    }
}
