using System.Globalization;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The sound a clip's Inspector lets a person hear: its waveform, what its file holds, and playback
/// from the start or from where the waveform is clicked, looping or not.
/// </summary>
/// <remarks>
/// <para>
/// It plays what the game plays. The waveform is read from the file the world plays (the import, or
/// the source when As Encoded) and reread when the import changes, and the sound is the clip the
/// world loads by its path, so the import too. Reading runs in the background; a long clip takes as
/// long as it takes to decode.
/// </para>
/// <para>
/// It plays as a 2D game sound, so Mute Audio mutes it and the end of play stops it. It stops, and the
/// clip is released, when the Inspector shows something else.
/// </para>
/// </remarks>
public sealed class SoundPreview
{
    /// <summary>How many columns the waveform is read at; it is drawn at any width from them.</summary>
    public const int Columns = 1024;

    private readonly IEngineGateway _engine;
    private readonly AudioImports _imports;
    private readonly Func<AssetDatabase> _database;
    private readonly object _gate = new();

    private string? _path;
    private string? _file;
    private int _version = -1;
    private Task<AudioPeaks>? _reading;
    private bool _loop;

    // Touched only by work posted to the engine.
    private AudioClipId _clip;
    private Sound _sound;

    // Written by work posted to the engine, read by the interface, under _gate.
    private bool _playing;
    private double _position;
    private double _from;

    // How many times Play and Stop have been asked, under _gate: a poll posted before one of them,
    // and run after it, says how the sound was, not how it is, and is not heard.
    private int _asked;

    /// <summary>Makes the preview for an editor.</summary>
    /// <param name="engine">Where the clip is loaded and played.</param>
    /// <param name="imports">The project's clip imports, whose files a clip is read from where it is imported.</param>
    /// <param name="database">The project's assets, as they are when a clip is read.</param>
    public SoundPreview(IEngineGateway engine, AudioImports imports, Func<AssetDatabase> database)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(imports);
        ArgumentNullException.ThrowIfNull(database);
        _engine = engine;
        _imports = imports;
        _database = database;
    }

    /// <summary>The clip shown, by its path under the asset root, or null.</summary>
    public string? Shown => _path;

    /// <summary>Its waveform and what its file holds, once read; null while it is read, or could not be.</summary>
    public AudioPeaks? Peaks { get; private set; }

    /// <summary>Why it could not be read, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>
    /// What its file holds, in a line: <c>Vorbis · 44,100 Hz · Stereo · 0:03.250 · 52.4 KB</c>;
    /// <c>Reading</c> while it is read.
    /// </summary>
    public string Info => Peaks is { } peaks
        ? string.Join(
            " · ",
            NameOf(peaks.Shape.Codec),
            $"{peaks.Shape.SampleRate.ToString("N0", CultureInfo.InvariantCulture)} Hz",
            peaks.Shape.Channels == 1 ? "Mono" : "Stereo",
            Clock(peaks.Shape.Length.TotalSeconds),
            Size(_file))
        : Problem is { } problem ? $"Cannot be read: {problem}" : "Reading";

    /// <summary>How long it plays, in seconds; zero until it is read.</summary>
    public double Length => Peaks?.Shape.Length.TotalSeconds ?? 0;

    /// <summary>Whether a sound of it is playing, or waiting to.</summary>
    public bool Playing
    {
        get
        {
            lock (_gate)
            {
                return _playing;
            }
        }
    }

    /// <summary>How many seconds into it the sound playing is: the playhead; zero while none plays.</summary>
    public double Position
    {
        get
        {
            lock (_gate)
            {
                return _playing ? _position : 0;
            }
        }
    }

    /// <summary>Where it is and how long it is: <c>0:01.250 / 0:03.250</c>.</summary>
    public string Time => $"{Clock(Position)} / {Clock(Length)}";

    /// <summary>Whether it plays again from its start each time it ends: the loop button, told to a sound playing as it changes.</summary>
    public bool Loop
    {
        get => _loop;
        set
        {
            if (_loop == value)
            {
                return;
            }

            _loop = value;
            _engine.Post(world =>
            {
                if (!_sound.IsNone)
                {
                    world.Audio.SetLooping(_sound, value);
                }
            });
        }
    }

    /// <summary>A codec as the info line names it.</summary>
    public static string NameOf(AudioCodec codec) => codec switch
    {
        AudioCodec.Pcm => "PCM",
        AudioCodec.Adpcm => "ADPCM",
        AudioCodec.Vorbis => "Vorbis",
        AudioCodec.Mp3 => "MP3",
        AudioCodec.Flac => "FLAC",
        _ => "Sound",
    };

    /// <summary>Seconds as the preview writes them: <c>0:03.250</c>.</summary>
    public static string Clock(double seconds)
    {
        seconds = Math.Max(0, seconds);
        int minutes = (int)(seconds / 60);
        return $"{minutes}:{(seconds - (minutes * 60)).ToString("00.000", CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// Shows the clip <paramref name="clip"/> is the inspector of, once a frame while it is drawn: its
    /// waveform read, again as its import changes, and the sound playing asked how far along it is.
    /// Null lets go of what was shown.
    /// </summary>
    /// <param name="clip">The clip's inspector, or null.</param>
    public void Follow(AudioClipViewModel? clip)
    {
        if (clip is null)
        {
            Release();
            return;
        }

        // The file the world plays it from now, read again as it, or its import, changes.
        string path = clip.Asset;
        Follow(path, _imports.ArtifactOf(path) ?? Path.Combine(_database().Root, path.Replace('/', Path.DirectorySeparatorChar)), _imports.VersionOf(path));
    }

    /// <summary>
    /// Shows the sound the world loads by <paramref name="path"/> - a sound an importer made,
    /// <c>sfx/ui.bleeps#High</c>, say - once a frame while it is drawn, as <see cref="Follow(AudioClipViewModel?)"/>
    /// shows a clip's: its waveform read from <paramref name="file"/>, which the world plays it from,
    /// and read again as <paramref name="version"/> changes.
    /// </summary>
    /// <param name="path">The sound, as the world loads it.</param>
    /// <param name="file">The file it is played from, its whole path.</param>
    /// <param name="version">Which version of that file it is: changed, it is read again.</param>
    public void Follow(string path, string file, int version)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(file);
        if (_path != path)
        {
            Release();
            _path = path;
        }

        if (file != _file || version != _version)
        {
            _file = file;
            _version = version;
            _reading = Task.Run(() => AudioImporter.Peaks(file, Columns));
        }

        if (_reading is { IsCompleted: true } read)
        {
            _reading = null;
            if (read.IsCompletedSuccessfully)
            {
                Peaks = read.Result;
                Problem = null;
            }
            else
            {
                Peaks = null;
                Problem = read.Exception?.InnerException?.Message ?? "it could not be read";
            }
        }

        Poll();
    }

    /// <summary>Waits for the waveform being read, for <see cref="Follow(string, string, int)"/> to take: what a test does.</summary>
    public void Finish()
    {
        if (_reading is { } reading)
        {
            ((IAsyncResult)reading).AsyncWaitHandle.WaitOne();
        }
    }

    /// <summary>Plays the clip from <paramref name="from"/> seconds in, stopping what played before.</summary>
    public void Play(double from = 0)
    {
        if (_path is not { } path)
        {
            return;
        }

        float start = (float)Math.Clamp(from, 0, Math.Max(0, Length));
        bool loop = _loop;
        lock (_gate)
        {
            _asked++;
            _playing = true;
            _from = start;
            _position = start;
        }

        _engine.Post(world =>
        {
            try
            {
                if (_clip.IsNone)
                {
                    _clip = world.LoadAudioClip(path);
                }

                if (!_sound.IsNone)
                {
                    world.Audio.Stop(_sound);
                }

                _sound = world.Audio.Play(_clip, new PlayOptions { Loop = loop, Start = start });
            }
            catch (AbyssException refused)
            {
                lock (_gate)
                {
                    _playing = false;
                }

                Problem = refused.Message;
            }
        });
    }

    /// <summary>Stops the sound playing, its playhead back at the start.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _asked++;
            _playing = false;
            _position = 0;
        }

        _engine.Post(world =>
        {
            if (!_sound.IsNone)
            {
                world.Audio.Stop(_sound);
                _sound = Sound.None;
            }
        });
    }

    /// <summary>Lets go of the clip shown, stopping its sound, if there is one.</summary>
    public void Release()
    {
        if (_path is null)
        {
            return;
        }

        Stop();
        _engine.Post(world =>
        {
            if (!_clip.IsNone)
            {
                world.Release(_clip);
                _clip = AudioClipId.None;
            }
        });

        _path = null;
        _file = null;
        _version = -1;
        _reading = null;
        Peaks = null;
        Problem = null;
    }

    /// <summary>
    /// Asks how far along the sound playing is, and whether it still plays: one that ended stops the
    /// playhead. What it finds is not heard if Play or Stop was asked since it was posted.
    /// </summary>
    private void Poll()
    {
        int asked;
        lock (_gate)
        {
            asked = _asked;
        }

        _engine.Post(world =>
        {
            if (_sound.IsNone)
            {
                return;
            }

            SoundState state = world.Audio.StateOf(_sound);
            double at = world.Audio.PositionOf(_sound);
            lock (_gate)
            {
                if (asked == _asked)
                {
                    _playing = state is SoundState.Playing or SoundState.Waiting or SoundState.Paused;
                    _position = state == SoundState.Waiting ? _from : at;
                }
            }

            if (state == SoundState.Stopped)
            {
                _sound = Sound.None;
            }
        });
    }

    /// <summary>A file's size as the info line writes it.</summary>
    private static string Size(string? file)
    {
        try
        {
            long bytes = file is not null && File.Exists(file) ? new FileInfo(file).Length : 0;
            return bytes >= 1024 * 1024
                ? $"{(bytes / 1024.0 / 1024.0).ToString("0.00", CultureInfo.InvariantCulture)} MB"
                : $"{(bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)} KB";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "?";
        }
    }
}
