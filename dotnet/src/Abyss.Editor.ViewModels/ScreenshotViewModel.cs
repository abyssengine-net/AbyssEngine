using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>How a screenshot is kept once it is taken, as the Game panel's screenshot settings say.</summary>
public enum ScreenshotSaving
{
    /// <summary>Saved as a PNG in the screenshots' folder.</summary>
    File,

    /// <summary>Saved as a PNG, and put on the clipboard to paste into a chat.</summary>
    FileAndClipboard,

    /// <summary>Put on the clipboard alone, no file saved.</summary>
    Clipboard,
}

/// <summary>The kind of file a screenshot is saved as.</summary>
public enum ScreenshotFormat
{
    /// <summary>A PNG, every pixel as it was drawn.</summary>
    Png,

    /// <summary>A JPEG, smaller, its pixels near as they were drawn.</summary>
    Jpeg,
}

/// <summary>A screenshot to ask the engine for, as <see cref="World.TakeScreenshot"/> takes one.</summary>
/// <param name="Width">Its width in pixels; zero for the Game view's own size.</param>
/// <param name="Height">Its height in pixels; zero for the Game view's own size.</param>
/// <param name="Supersample">How many times as wide and as high it is drawn before it is scaled down.</param>
/// <param name="Path">The file it is saved as, a PNG or a JPEG by its extension; null for one only copied.</param>
/// <param name="Copy">Whether it is put on the clipboard.</param>
public sealed record ScreenshotRequest(uint Width, uint Height, uint Supersample, string? Path, bool Copy);

/// <summary>
/// The Game panel's screenshots: taken by its camera button or F12, at the Game view's own size or
/// one set here, supersampled or not, and saved as a PNG or a JPEG in the person's Pictures folder,
/// put on the clipboard, or both.
/// </summary>
/// <remarks>
/// <para>
/// <b>Saved where pictures are looked for</b>, outside the project, so a screenshot never ends up in
/// the game's repository: <c>Pictures/AbyssEngine/&lt;game&gt;</c>, the game named as a build names
/// its executable (<see cref="GameBuilder.NameOf"/>), and each file by when it was taken, which sorts
/// them in order. Pictures is the folder the platform says (a Windows Pictures folder moved to
/// OneDrive or another drive is followed); Edit > Preferences sets another in its place
/// (<see cref="EditorPreferences.Screenshots"/>), the game's folder still made in it, so it is said
/// once for every game.
/// </para>
/// <para>
/// <b>What is set here is the person's</b>, kept with the editor's layout, never the project's.
/// </para>
/// <para>
/// <b>The engine takes it</b>, a few frames on: <see cref="Take"/> only asks, and the editor's frame
/// loop hands what is asked to the engine (<see cref="NextRequest"/>, <see cref="Started"/>) and
/// what the engine finished back (<see cref="Finished"/>), which the status line says.
/// </para>
/// </remarks>
public sealed class ScreenshotViewModel
{
    /// <summary>Where screenshots and what the editor says of them come from in the log.</summary>
    public const string Source = "screenshot";

    /// <summary>How many times as wide and as high a screenshot can be drawn before it is scaled down.</summary>
    public static IReadOnlyList<uint> Supersamples { get; } = [1, 2, 4];

    private readonly ProjectViewModel _project;
    private readonly Action<string> _say;
    private readonly Func<string> _root;
    private readonly Queue<ScreenshotRequest> _asked = new();
    private readonly Dictionary<uint, ScreenshotRequest> _taking = [];
    private readonly HashSet<string> _named = new(StringComparer.OrdinalIgnoreCase);
    private uint _supersample = 1;

    /// <summary>
    /// Takes screenshots of the project's game into a folder of its own in <paramref name="root"/>'s,
    /// as Preferences says it now, saying what became of each through <paramref name="say"/>.
    /// </summary>
    public ScreenshotViewModel(ProjectViewModel project, Action<string> say, Func<string> root)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(say);
        ArgumentNullException.ThrowIfNull(root);
        _project = project;
        _say = say;
        _root = root;
    }

    /// <summary>Raised with a screenshot to show in its folder, picked, as Show in Explorer does.</summary>
    public event Action<string>? RevealRequested;

    /// <summary>Raised with the folder to open where it holds no screenshot to show.</summary>
    public event Action<string>? OpenRequested;

    /// <summary>
    /// The folder screenshots go in, a folder for each game made in it: <c>Pictures/AbyssEngine</c>.
    /// Where the desktop says it is, though it is not made yet - on Linux, as the user's folders name
    /// it - which .NET otherwise says nothing of.
    /// </summary>
    public static string DefaultRoot
    {
        get
        {
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify);
            if (pictures.Length == 0)
            {
                pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            }

            return Path.Combine(pictures, "AbyssEngine");
        }
    }

    /// <summary>When it is now, which a screenshot is named by; the clock unless a test says.</summary>
    public Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>
    /// The size a screenshot is taken at: Automatic, the Game view's own as it draws the game, or a
    /// size of the list the Game view's is picked from (<see cref="ViewSizes"/>), turned or not.
    /// </summary>
    public SizeChoice Choice { get; } = new();

    /// <summary>How many times as wide and as high a screenshot is drawn before it is scaled down: one of <see cref="Supersamples"/>.</summary>
    public uint Supersample
    {
        get => _supersample;
        set => _supersample = Supersamples.Contains(value) ? value : 1;
    }

    /// <summary>How a screenshot is kept once it is taken.</summary>
    public ScreenshotSaving Saving { get; set; } = ScreenshotSaving.File;

    /// <summary>The kind of file a screenshot is saved as.</summary>
    public ScreenshotFormat Format { get; set; } = ScreenshotFormat.Png;

    /// <summary>The extension a screenshot's file has, with its dot: <c>.png</c> or <c>.jpg</c>.</summary>
    public string Extension => Format == ScreenshotFormat.Jpeg ? ".jpg" : ".png";

    /// <summary>The folder screenshots go in, a folder for each game made in it, as Preferences says.</summary>
    public string Root => _root();

    /// <summary>The game's name as its screenshots' folder and files are named; empty with no game open.</summary>
    public string GameName => _project.Home.Length > 0 ? GameBuilder.NameOf(_project.Home) : string.Empty;

    /// <summary>The folder this game's screenshots go in: its own in <see cref="Root"/>.</summary>
    public string Folder => Path.Combine(Root, GameName);

    /// <summary>
    /// Asks for a screenshot as set here, of the size set and kept as set, a file named by when it is
    /// taken - <c>DressUpMe 2026-11-07 14-32-05.png</c>, and <c>... 2.png</c> for a second one that
    /// second, or <c>.jpg</c> for a JPEG. Taken a few frames on; see the remarks.
    /// </summary>
    /// <returns>Whether one was asked for: not with no game open.</returns>
    public bool Take()
    {
        if (_project.Home.Length == 0)
        {
            _say("No screenshot: there is no game open");
            return false;
        }

        (uint width, uint height) = Choice.Pixels ?? (0u, 0u);
        string? path = Saving == ScreenshotSaving.Clipboard ? null : NewPath();
        _asked.Enqueue(new ScreenshotRequest(width, height, Supersample, path, Saving != ScreenshotSaving.File));
        return true;
    }

    /// <summary>The oldest screenshot asked for and not yet handed to the engine, taken off the list; null for none.</summary>
    public ScreenshotRequest? NextRequest() => _asked.TryDequeue(out ScreenshotRequest? request) ? request : null;

    /// <summary>The engine took <paramref name="request"/> on as screenshot <paramref name="id"/>.</summary>
    public void Started(ScreenshotRequest request, uint id)
    {
        ArgumentNullException.ThrowIfNull(request);
        _taking[id] = request;
    }

    /// <summary>The engine would not take <paramref name="request"/>, saying <paramref name="why"/>.</summary>
    public void Refused(ScreenshotRequest request, string why)
    {
        ArgumentNullException.ThrowIfNull(request);
        Forget(request);
        Log.Write(LogSeverity.Warning, Source, $"No screenshot: {why}");
        _say($"No screenshot: {why}");
    }

    /// <summary>Screenshot <paramref name="id"/> was taken, and kept as asked where <paramref name="kept"/> says.</summary>
    public void Finished(uint id, bool kept)
    {
        if (!_taking.Remove(id, out ScreenshotRequest? request))
        {
            return;
        }

        Forget(request);
        _say(!kept ? "The screenshot was not kept: the Logs panel says why"
            : request.Path is null ? "Screenshot copied"
            : request.Copy ? $"Screenshot saved and copied: {Path.GetFileName(request.Path)}"
            : $"Screenshot saved: {Path.GetFileName(request.Path)}");
    }

    /// <summary>How many screenshots are asked for or being taken.</summary>
    public int Waiting => _asked.Count + _taking.Count;

    /// <summary>
    /// Shows the game's last screenshot in its folder, picked - the newest PNG or JPEG there - or opens the
    /// folder, made where it is not there yet, while it holds none.
    /// </summary>
    public void Reveal()
    {
        string folder = Folder;
        try
        {
            string? last = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder).Where(IsScreenshot).MaxBy(File.GetLastWriteTimeUtc)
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
            _say($"The screenshots' folder could not be opened: {refused.Message}");
        }
    }

    /// <summary>A file for a screenshot taken now, in this game's folder, named by none before it.</summary>
    private string NewPath()
    {
        string stem = $"{GameName} {Now().ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)}";
        string path = Path.Combine(Folder, stem + Extension);
        for (int number = 2; File.Exists(path) || _named.Contains(path); number++)
        {
            path = Path.Combine(Folder, $"{stem} {number.ToString(CultureInfo.InvariantCulture)}{Extension}");
        }

        _named.Add(path);
        return path;
    }

    /// <summary>Whether a file is a picture a screenshot is saved as: a PNG or a JPEG.</summary>
    private static bool IsScreenshot(string file) =>
        Path.GetExtension(file).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg";

    /// <summary>Lets go of the name a screenshot no longer waiting was given; once saved, the file holds it.</summary>
    private void Forget(ScreenshotRequest request)
    {
        if (request.Path is { } path)
        {
            _named.Remove(path);
        }
    }
}
