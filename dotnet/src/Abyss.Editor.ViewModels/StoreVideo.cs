using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The video of a store page's gallery as the Package Manager plays it on its stage: its poster until it is played; then
/// downloaded, the first time, and played by the engine in a texture the panel draws, held, sought and played again as
/// asked.
/// </summary>
/// <remarks>
/// It plays as the editor's own videos do (<see cref="WorldVideoPreviews"/>), on the real clock, whatever the game does.
/// Interface thread, but for the work posted to the engine.
/// </remarks>
public sealed class StoreVideo
{
    /// <summary>The most a video's file downloads: the store keeps none larger.</summary>
    public const long MostBytes = 150_000_000;

    private readonly IEngineGateway _engine;
    private readonly Func<StoreMediaFiles> _files;
    private readonly object _gate = new();

    private uint _texture;
    private Task<string>? _fetching;

    // Written on both threads, under _gate.
    private VideoPreviewStatus _status;
    private bool _open;
    private string? _problem;

    // How many times it was played, held, sought or let go of, under _gate: a status asked for before one of them, and
    // read after it, says how the video was, not how it is, and is not heard.
    private int _asked;

    /// <param name="engine">Where the video is played.</param>
    /// <param name="files">Where its file is downloaded to.</param>
    public StoreVideo(IEngineGateway engine, Func<StoreMediaFiles> files)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(files);
        _engine = engine;
        _files = files;
    }

    /// <summary>The video shown on the stage; null for none.</summary>
    public StoreMedia? Shown { get; private set; }

    /// <summary>Whether it is being downloaded.</summary>
    public bool Fetching => _fetching is not null;

    /// <summary>Whether its picture is in the texture, to be drawn in place of its poster: from its first picture on.</summary>
    public bool Showing => Status.State is VideoState.Playing or VideoState.Paused or VideoState.Ended;

    /// <summary>Whether it plays, or is to as soon as it is downloaded and opened.</summary>
    public bool Playing => Fetching || Status.State is VideoState.Playing or VideoState.Waiting;

    /// <summary>Where it is, and what its file holds, once it is opened.</summary>
    public VideoPreviewStatus Status
    {
        get
        {
            lock (_gate)
            {
                return _status;
            }
        }
    }

    /// <summary>Why it could not be played; null where it could.</summary>
    public string? Problem
    {
        get
        {
            lock (_gate)
            {
                return _problem;
            }
        }
    }

    /// <summary>
    /// Shows <paramref name="video"/> on the stage, once a frame while it is drawn; another, or null, stops what played. A
    /// download that came is opened in <paramref name="texture"/>, and the video playing asked where it is.
    /// </summary>
    /// <param name="video">The gallery's video on the stage, or null for none.</param>
    /// <param name="texture">The paint texture the panel draws it from.</param>
    public void Follow(StoreMedia? video, uint texture)
    {
        if (video?.Id != Shown?.Id)
        {
            Release();
            Shown = video;
        }

        if (video is null)
        {
            return;
        }

        _texture = texture;
        if (_fetching is { IsCompleted: true } fetched)
        {
            _fetching = null;
            if (fetched.IsCompletedSuccessfully)
            {
                Open(fetched.Result);
            }
            else
            {
                Refused(fetched.Exception?.InnerException?.Message ?? "It could not be downloaded.");
            }
        }

        Poll();
    }

    /// <summary>Plays it, downloading and opening it the first time; holds it where it plays; plays it on where it is held, from its start where it ended: its button.</summary>
    public void Toggle()
    {
        if (Shown is not { } video || Fetching)
        {
            return;
        }

        bool open;
        VideoState state;
        lock (_gate)
        {
            open = _open;
            state = _status.State;
        }

        if (!open)
        {
            Start(video);
        }
        else if (state is VideoState.Playing or VideoState.Waiting)
        {
            Control(VideoState.Paused, (previews, texture) => previews.Pause(texture));
        }
        else
        {
            Control(VideoState.Playing, (previews, texture) => previews.Play(texture));
        }
    }

    /// <summary>Moves it to <paramref name="fraction"/> of the way through, playing or held as it was: a click on its bar.</summary>
    /// <param name="fraction">How far through it, from zero to one.</param>
    public void Seek(double fraction)
    {
        double seconds = Math.Clamp(fraction, 0, 1) * Status.Length;
        lock (_gate)
        {
            if (!_open)
            {
                return;
            }

            _asked++;
            _status = _status with { Time = seconds, State = _status.State == VideoState.Ended ? VideoState.Paused : _status.State };
        }

        uint texture = _texture;
        _engine.Post(world => Engine(() => world.VideoPreviews.Seek(texture, seconds)));
    }

    /// <summary>Stops it, and forgets it: nothing is shown after.</summary>
    public void Release()
    {
        Shown = null;
        _fetching = null;
        bool open;
        lock (_gate)
        {
            open = _open;
            _asked++;
            _open = false;
            _status = default;
            _problem = null;
        }

        if (open)
        {
            uint texture = _texture;
            _engine.Post(world => world.VideoPreviews.Close(texture));
        }
    }

    /// <summary>Downloads it where it is not kept, and opens it once it is.</summary>
    private void Start(StoreMedia video)
    {
        lock (_gate)
        {
            _problem = null;
        }

        StoreMediaFiles files = _files();
        string key = $"video:{video.Id}";
        string kept = files.FileOf(key, ".mp4");
        if (File.Exists(kept))
        {
            Open(kept);
            return;
        }

        _fetching = files.FetchAsync(key, video.Url, ".mp4", MostBytes);
    }

    private void Open(string file)
    {
        int asked;
        lock (_gate)
        {
            asked = ++_asked;
            _open = true;
            _status = _status with { State = VideoState.Waiting };
        }

        uint texture = _texture;
        _engine.Post(world =>
        {
            try
            {
                VideoPreviewStatus opened = world.VideoPreviews.Open(texture, file);
                lock (_gate)
                {
                    if (asked == _asked)
                    {
                        _status = opened;
                    }
                }
            }
            catch (AbyssException refused)
            {
                // The engine names the file, whose name is the key's hash; the video is what a person knows.
                string name = Path.GetFileName(file);
                Refused(refused.Detail.StartsWith(name, StringComparison.Ordinal) ? "The video" + refused.Detail[name.Length..] : refused.Detail);
            }
        });
    }

    /// <summary>Asks the engine to play or hold it, showing it so at once.</summary>
    private void Control(VideoState state, Action<WorldVideoPreviews, uint> control)
    {
        lock (_gate)
        {
            _asked++;
            _status = _status with { State = state };
        }

        uint texture = _texture;
        _engine.Post(world => Engine(() => control(world.VideoPreviews, texture)));
    }

    /// <summary>Does what is asked of the engine, saying why where it is refused.</summary>
    private void Engine(Action asked)
    {
        try
        {
            asked();
        }
        catch (AbyssException refused)
        {
            Refused(refused.Detail);
        }
    }

    /// <summary>Says why it could not be played, and shows its poster again, to be opened again if it is played; from either thread.</summary>
    private void Refused(string why)
    {
        lock (_gate)
        {
            _asked++;
            _open = false;
            _problem = why;
            _status = _status with { State = VideoState.Stopped };
        }
    }

    /// <summary>Asks where the video playing is; what it finds is not heard if it was played, held or sought since.</summary>
    private void Poll()
    {
        int asked;
        lock (_gate)
        {
            if (!_open || _problem is not null)
            {
                return;
            }

            asked = _asked;
        }

        uint texture = _texture;
        _engine.Post(world =>
        {
            try
            {
                VideoPreviewStatus status = world.VideoPreviews.StatusOf(texture);
                lock (_gate)
                {
                    if (asked == _asked)
                    {
                        _status = status;
                    }
                }
            }
            catch (AbyssException refused)
            {
                world.VideoPreviews.Close(texture);
                Refused(refused.Detail);
            }
        });
    }
}
