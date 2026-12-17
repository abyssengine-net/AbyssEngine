using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Sounds of a store page's gallery as the Package Manager plays them, as the site does: one at a time, the next
/// in the list played as one ends, each downloaded the first time it is played.
/// </summary>
/// <remarks>
/// A sound plays as the editor's other sounds do, as a 2D game sound: Mute Audio mutes it, and the end of play stops
/// it. Interface thread, but for the work posted to the engine.
/// </remarks>
public sealed class StoreSounds
{
    /// <summary>The most a sound's file downloads: the store keeps none larger.</summary>
    public const long MostBytes = 20_000_000;

    private readonly IEngineGateway _engine;
    private readonly Func<StoreMediaFiles> _files;
    private readonly object _gate = new();

    private IReadOnlyList<StoreMedia> _list = [];
    private (StoreMedia Sound, Task<string> File)? _fetching;

    // Written on both threads, under _gate.
    private readonly Dictionary<string, string> _problems = new(StringComparer.Ordinal);
    private SoundState _state = SoundState.Stopped;
    private double _position;
    private double _from;
    private bool _ended;

    // How many times a sound was played, held or stopped, under _gate: a poll posted before one of them, and run
    // after it, says how the sound was, not how it is, and is not heard.
    private int _asked;

    // Touched only by work posted to the engine.
    private AudioClipId _clip;
    private string? _clipOf;
    private Sound _sound;

    /// <param name="engine">Where the sounds are loaded and played.</param>
    /// <param name="files">Where their files are downloaded to.</param>
    public StoreSounds(IEngineGateway engine, Func<StoreMediaFiles> files)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(files);
        _engine = engine;
        _files = files;
    }

    /// <summary>The sound picked last: playing, held, being downloaded, or played to its end; null for none.</summary>
    public StoreMedia? Current { get; private set; }

    /// <summary>Whether <see cref="Current"/> plays, or is to as soon as it is downloaded and loaded.</summary>
    public bool Playing
    {
        get
        {
            lock (_gate)
            {
                return _state is SoundState.Playing or SoundState.Waiting;
            }
        }
    }

    /// <summary>Whether <see cref="Current"/> is being downloaded.</summary>
    public bool Fetching => _fetching is not null;

    /// <summary>How many seconds into <see cref="Current"/> it is: zero once it ended or was stopped.</summary>
    public double Position
    {
        get
        {
            lock (_gate)
            {
                return _state == SoundState.Stopped ? 0 : _position;
            }
        }
    }

    /// <summary>Why <paramref name="sound"/> could not be played the last time it was; null where it could.</summary>
    public string? ProblemOf(StoreMedia sound)
    {
        ArgumentNullException.ThrowIfNull(sound);
        lock (_gate)
        {
            return _problems.GetValueOrDefault(sound.Id);
        }
    }

    /// <summary>
    /// Shows the playlist <paramref name="sounds"/>, once a frame while it is drawn: one downloaded is played, the
    /// next one played as one ends, and the one playing asked how far along it is. Another playlist stops what played.
    /// </summary>
    /// <param name="sounds">The gallery's sounds, in order.</param>
    public void Follow(IReadOnlyList<StoreMedia> sounds)
    {
        ArgumentNullException.ThrowIfNull(sounds);
        if (!sounds.Select(sound => sound.Id).SequenceEqual(_list.Select(sound => sound.Id), StringComparer.Ordinal))
        {
            Release();
            _list = sounds;
        }

        if (_fetching is { File.IsCompleted: true } fetched)
        {
            _fetching = null;
            if (fetched.File.IsCompletedSuccessfully)
            {
                Start(fetched.Sound, fetched.File.Result);
            }
            else
            {
                Refused(fetched.Sound, fetched.File.Exception?.InnerException?.Message ?? "It could not be downloaded.");
            }
        }

        bool ended;
        lock (_gate)
        {
            ended = _ended;
            _ended = false;
        }

        // Played to its end, the next is played, as the site plays them; the last stays picked.
        if (ended && Current is { } current)
        {
            int at = IndexOf(current);
            if (at >= 0 && at + 1 < _list.Count)
            {
                Play(_list[at + 1]);
            }
        }

        Poll();
    }

    /// <summary>Plays <paramref name="sound"/> from its start, or, where it is the one picked, holds it or plays it on: its button.</summary>
    /// <param name="sound">One of the playlist's sounds.</param>
    public void Toggle(StoreMedia sound)
    {
        ArgumentNullException.ThrowIfNull(sound);
        SoundState state;
        lock (_gate)
        {
            state = _state;
        }

        if (sound != Current || state == SoundState.Stopped)
        {
            Play(sound);
        }
        else if (state is SoundState.Playing or SoundState.Waiting)
        {
            Hold();
        }
        else
        {
            Resume();
        }
    }

    /// <summary>Plays <paramref name="sound"/> from <paramref name="fraction"/> of the way through it: a click on its waveform.</summary>
    /// <param name="sound">One of the playlist's sounds.</param>
    /// <param name="fraction">How far through it, from zero to one.</param>
    public void Seek(StoreMedia sound, double fraction)
    {
        ArgumentNullException.ThrowIfNull(sound);
        Play(sound, Math.Clamp(fraction, 0, 1) * (sound.Duration ?? 0));
    }

    /// <summary>Plays <paramref name="sound"/> from <paramref name="from"/> seconds in, downloading it first where it is not kept.</summary>
    /// <param name="sound">One of the playlist's sounds.</param>
    /// <param name="from">Where to start, in seconds.</param>
    public void Play(StoreMedia sound, double from = 0)
    {
        ArgumentNullException.ThrowIfNull(sound);
        Current = sound;
        lock (_gate)
        {
            _asked++;
            _state = SoundState.Waiting;
            _from = Math.Max(0, from);
            _position = _from;
            _ended = false;
            _problems.Remove(sound.Id);
        }

        // What played stops at once, not once this is downloaded, or never where it cannot be.
        _engine.Post(world =>
        {
            if (!_sound.IsNone)
            {
                world.Audio.Stop(_sound);
                _sound = Sound.None;
            }
        });

        StoreMediaFiles files = _files();
        string extension = StoreMediaFiles.ExtensionOf(sound.Url);
        string kept = files.FileOf(KeyOf(sound), extension);
        if (File.Exists(kept))
        {
            _fetching = null;
            Start(sound, kept);
            return;
        }

        _fetching = (sound, files.FetchAsync(KeyOf(sound), sound.Url, extension, MostBytes));
    }

    /// <summary>Stops the sound playing and lets go of its clip and the playlist; nothing is picked after. Said every frame the playlist is not shown, it does nothing more.</summary>
    public void Release()
    {
        if (Current is null && _list.Count == 0)
        {
            return;
        }

        Current = null;
        _fetching = null;
        _list = [];
        lock (_gate)
        {
            _asked++;
            _state = SoundState.Stopped;
            _position = 0;
            _ended = false;
            _problems.Clear();
        }

        _engine.Post(world =>
        {
            if (!_sound.IsNone)
            {
                world.Audio.Stop(_sound);
                _sound = Sound.None;
            }

            if (!_clip.IsNone)
            {
                world.Release(_clip);
                _clip = AudioClipId.None;
                _clipOf = null;
            }
        });
    }

    /// <summary>The key a sound's file is kept by: its id, which names it as long as its file is the same.</summary>
    private static string KeyOf(StoreMedia sound) => $"sound:{sound.Id}";

    private int IndexOf(StoreMedia sound)
    {
        for (int at = 0; at < _list.Count; at++)
        {
            if (_list[at].Id == sound.Id)
            {
                return at;
            }
        }

        return -1;
    }

    /// <summary>Plays the downloaded <paramref name="file"/> of <paramref name="sound"/> from where it was asked to start, where it is still the one asked for.</summary>
    private void Start(StoreMedia sound, string file)
    {
        int asked;
        float from;
        lock (_gate)
        {
            asked = _asked;
            from = (float)_from;
        }

        string id = sound.Id;
        _engine.Post(world =>
        {
            lock (_gate)
            {
                if (asked != _asked)
                {
                    return;
                }
            }

            try
            {
                if (_clipOf != id)
                {
                    if (!_clip.IsNone)
                    {
                        world.Release(_clip);
                    }

                    _clip = world.LoadAudioFile(file);
                    _clipOf = id;
                }

                _sound = world.Audio.Play(_clip, new PlayOptions { Start = from });

                // Held while it was downloaded, it is held from its start.
                lock (_gate)
                {
                    if (_state == SoundState.Paused)
                    {
                        world.Audio.Pause(_sound);
                    }
                }
            }
            catch (AbyssException refused)
            {
                _sound = Sound.None;
                Refused(sound, refused.Detail);
            }
        });
    }

    private void Hold()
    {
        lock (_gate)
        {
            _asked++;
            _state = SoundState.Paused;
        }

        _engine.Post(world =>
        {
            if (!_sound.IsNone)
            {
                world.Audio.Pause(_sound);
            }
        });
    }

    private void Resume()
    {
        lock (_gate)
        {
            _asked++;
            _state = SoundState.Playing;
        }

        _engine.Post(world =>
        {
            if (!_sound.IsNone)
            {
                world.Audio.Resume(_sound);
            }
        });
    }

    /// <summary>Says why <paramref name="sound"/> could not be played, and stops; from either thread.</summary>
    private void Refused(StoreMedia sound, string why)
    {
        lock (_gate)
        {
            _asked++;
            _state = SoundState.Stopped;
            _position = 0;
            _problems[sound.Id] = why;
        }
    }

    /// <summary>
    /// Asks how far along the sound playing is, and whether it still plays: one over is said to have ended, or, where
    /// its file could not be read, why. What it finds is not heard if a sound was played, held or stopped since.
    /// </summary>
    private void Poll()
    {
        int asked;
        lock (_gate)
        {
            asked = _asked;
        }

        StoreMedia? current = Current;
        _engine.Post(world =>
        {
            if (_sound.IsNone)
            {
                return;
            }

            SoundState state = world.Audio.StateOf(_sound);
            double at = world.Audio.PositionOf(_sound);
            bool failed = state == SoundState.Stopped && !_clip.IsNone && world.StateOf(_clip) == AssetState.Failed;
            if (state == SoundState.Stopped)
            {
                _sound = Sound.None;
            }

            lock (_gate)
            {
                if (asked != _asked)
                {
                    return;
                }

                if (failed && current is not null)
                {
                    _state = SoundState.Stopped;
                    _position = 0;
                    _problems[current.Id] = "Its file is no sound the engine plays.";
                    return;
                }

                // A hold or a resume is heard a frame after it is asked: until then the sound says what it was, and what
                // was asked stands. What the sound does of itself - start, end - is taken as it says.
                switch (state)
                {
                    case SoundState.Stopped:
                        _state = SoundState.Stopped;
                        _ended = true;
                        break;
                    case SoundState.Paused when _state == SoundState.Paused:
                        _position = at;
                        break;
                    case SoundState.Playing or SoundState.Waiting when _state != SoundState.Paused:
                        _state = state;
                        _position = state == SoundState.Waiting ? _from : at;
                        break;
                }
            }
        });
    }
}
