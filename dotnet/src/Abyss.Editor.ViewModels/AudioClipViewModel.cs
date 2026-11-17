using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A sound clip in the inspector: how it is kept once loaded, its Load Type, and how it is
/// encoded as it is imported — Force To Mono, its Compression Format, Vorbis's Quality and a lower
/// Sample Rate — written into its sidecar by Apply, and played with from then on by the world the
/// editor plays the project in; and how big it is before and after its import.
/// </summary>
/// <remarks>
/// A fresh one per selection, as every inspected file is, so a change made and not applied goes no
/// further than the clip it was made on.
/// </remarks>
public sealed class AudioClipViewModel : InspectedFileViewModel, IImportSettings
{
    /// <summary>The sample rate a clip asked to be lowered is lowered to until another is picked.</summary>
    public const int DefaultSampleRate = 22_050;

    private readonly AssetDatabase _database;
    private readonly string _asset;
    private readonly Action<string, AudioSettings>? _applied;
    private readonly AudioImports? _imports;
    private AudioImport _saved;
    private AudioLoadType _loadType;
    private AudioCompression _compression;
    private int _quality;
    private bool _overridesRate;
    private int _sampleRate;
    private bool _mono;
    private string _note = string.Empty;
    private (int Version, AudioImport Saved, string Said)? _sizes;

    /// <summary>Shows what a clip's sidecar says of it.</summary>
    /// <param name="database">The project's database, which keeps the sidecar.</param>
    /// <param name="path">The file, as the Project panel names it.</param>
    /// <param name="asset">Its path under the asset root.</param>
    /// <param name="applied">Told the settings applied, to tell the world that plays the project.</param>
    /// <param name="imports">The project's clip imports, asked for one as it is applied and asked how it went; null for none.</param>
    public AudioClipViewModel(AssetDatabase database, string path, string asset, Action<string, AudioSettings>? applied, AudioImports? imports = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(asset);

        _database = database;
        Path = path;
        _asset = asset;
        _applied = applied;
        _imports = imports;
        _saved = database.AudioOf(asset);
        Take(_saved);

        Apply = new RelayCommand(() => Save(), () => Changed);
        Revert = new RelayCommand(Restore, () => Changed);
    }

    /// <summary>The load types, in the order the list offers them.</summary>
    public static IReadOnlyList<AudioLoadType> LoadTypes { get; } =
        [AudioLoadType.DecompressOnLoad, AudioLoadType.CompressedInMemory, AudioLoadType.Streaming];

    /// <summary>The compression formats, in the order the list offers them.</summary>
    public static IReadOnlyList<AudioCompression> Compressions { get; } =
        [AudioCompression.AsEncoded, AudioCompression.Vorbis, AudioCompression.Adpcm, AudioCompression.Pcm];

    /// <summary>Whether a clip keeps its sample rate or has it overridden, in the order the list offers them.</summary>
    public static IReadOnlyList<bool> RateSettings { get; } = [false, true];

    /// <summary>The sample rates a clip can be lowered to, in hertz, in the order the list offers them.</summary>
    public static IReadOnlyList<int> SampleRates { get; } = [8_000, 11_025, 22_050, 32_000, 44_100, 48_000];

    /// <inheritdoc/>
    public override string Path { get; }

    /// <summary>The clip, by its path under the asset root.</summary>
    public string Asset => _asset;

    /// <inheritdoc/>
    public override string Kind => "Audio Clip";

    /// <summary>How the clip is kept once loaded, as the controls say.</summary>
    public AudioLoadType LoadType
    {
        get => _loadType;
        set => Change(ref _loadType, value);
    }

    /// <summary>How the clip is encoded as it is imported, as the controls say.</summary>
    public AudioCompression Compression
    {
        get => _compression;
        set => Change(ref _compression, value);
    }

    /// <summary>Vorbis's quality, from 1 to 100, as the controls say.</summary>
    public int Quality
    {
        get => _quality;
        set => Change(ref _quality, Math.Clamp(value, AudioEncoding.LeastQuality, AudioEncoding.MostQuality));
    }

    /// <summary>Whether its sample rate is overridden, as the controls say: Override Sample Rate, rather than Preserve.</summary>
    public bool OverridesSampleRate
    {
        get => _overridesRate;
        set
        {
            if (value && _sampleRate == 0)
            {
                _sampleRate = DefaultSampleRate;
            }

            Change(ref _overridesRate, value);
        }
    }

    /// <summary>The sample rate it is lowered to, in hertz, as the controls say; read while it is overridden.</summary>
    public int SampleRate
    {
        get => _sampleRate;
        set => Change(ref _sampleRate, value);
    }

    /// <summary>Whether it is mixed to one channel, as the controls say.</summary>
    public bool ForceToMono
    {
        get => _mono;
        set => Change(ref _mono, value);
    }

    /// <summary>How it is encoded, as the controls say.</summary>
    public AudioEncoding Encoding => new(_compression, _quality, _overridesRate ? _sampleRate : 0, _mono);

    /// <inheritdoc/>
    public bool Present => _database.Located(_asset) is (var root, var inside) && File.Exists(System.IO.Path.Combine(root, inside));

    /// <summary>Whether the controls differ from what the sidecar says.</summary>
    public bool Changed => _loadType != _saved.LoadType || Encoding != _saved.Encoding;

    /// <summary>Whether the clip is importing, as it was last applied.</summary>
    public bool Importing => _imports?.IsImporting(_asset) == true;

    /// <summary>What went wrong importing it the last time it was tried, or null.</summary>
    public string? Problem => _imports?.ProblemOf(_asset);

    /// <summary>
    /// How big the clip is and what its import makes of it, as it was last applied:
    /// <c>Original 52.4 KB, Imported 9.8 KB (18.7%)</c>; the file's own size for a clip As
    /// Encoded, which is what a build packs; and, for one As Encoded asking for mono or a lower
    /// sample rate, that only an import makes those.
    /// </summary>
    public string Sizes
    {
        get
        {
            // Worked out again only as the import or the settings applied change, not every frame
            // the inspector is drawn: it asks the disk.
            int version = _imports?.VersionOf(_asset) ?? 0;
            if (_sizes is { } known && known.Version == version && ReferenceEquals(known.Saved, _saved))
            {
                return known.Said;
            }

            string said = SizesNow();
            _sizes = (version, _saved, said);
            return said;
        }
    }

    /// <summary>What <see cref="Sizes"/> says, worked out from the disk.</summary>
    private string SizesNow()
    {
        long original = OriginalBytes;
        string from = $"Original {Bytes(original)}";
        AudioEncoding applied = _saved.Encoding;

        if (applied.AsksInVain)
        {
            return "Resampling or mixing to mono re-encodes: pick a Compression Format.";
        }

        if (!applied.Imports)
        {
            return $"{from}, Imported {Bytes(original)} (100.0%)";
        }

        if (Importing)
        {
            return $"{from}, importing";
        }

        return _imports?.Imported(_asset) is { } held
            ? $"{from}, Imported {Bytes((long)held.Made.Bytes)} ({Share(held.Made.Bytes, original)})"
            : $"{from}, not imported yet";
    }

    /// <summary>What happened: one line under the controls.</summary>
    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    /// <summary>The identity the file carries, or empty if it has none.</summary>
    public string Identity => _database.IdOf(_asset) is { Known: true } id ? id.ToString() : string.Empty;

    /// <summary>Writes the settings into the sidecar, has the world play the clip with them, and imports it as they say.</summary>
    public RelayCommand Apply { get; }

    /// <summary>Puts the controls back to what the sidecar says.</summary>
    public RelayCommand Revert { get; }

    /// <summary>A load type as the list names it.</summary>
    public static string NameOf(AudioLoadType loadType) => loadType switch
    {
        AudioLoadType.CompressedInMemory => "Compressed In Memory",
        AudioLoadType.Streaming => "Streaming",
        _ => "Decompress On Load",
    };

    /// <summary>A compression format as the list names it.</summary>
    public static string NameOf(AudioCompression compression) => compression switch
    {
        AudioCompression.Vorbis => "Vorbis",
        AudioCompression.Adpcm => "ADPCM",
        AudioCompression.Pcm => "PCM",
        _ => "As Encoded",
    };

    /// <summary>Whether a sample rate is overridden, as the list names it.</summary>
    public static string NameOfRateSetting(bool overridden) => overridden ? "Override Sample Rate" : "Preserve Sample Rate";

    /// <summary>A sample rate as the list names it: <c>22,050 Hz</c>.</summary>
    public static string NameOfRate(int rate) => $"{rate.ToString("N0", CultureInfo.InvariantCulture)} Hz";

    /// <summary>Writes what the controls say; false where the sidecar could not be written, which the note says.</summary>
    public bool Save()
    {
        var wanted = new AudioImport(_loadType, Encoding);
        if (!_database.SetAudio(_asset, wanted))
        {
            Note = _database.Notes.LastOrDefault() ?? "could not be written";
            return false;
        }

        _saved = wanted;
        _applied?.Invoke(_asset, wanted.Settings);
        _imports?.Applied(_asset, wanted.Encoding);
        Note = string.Empty;
        Touched();
        return true;
    }

    private long OriginalBytes
    {
        get
        {
            try
            {
                var file = new FileInfo(_database.FileOf(_asset) ?? System.IO.Path.Combine(_database.Root, _asset));
                return file.Exists ? file.Length : 0;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }

    /// <summary>A size as the inspector writes one: <c>52.4 KB</c>, <c>1.25 MB</c>.</summary>
    private static string Bytes(long bytes) => bytes >= 1024 * 1024
        ? $"{(bytes / 1024.0 / 1024.0).ToString("0.00", CultureInfo.InvariantCulture)} MB"
        : $"{(bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)} KB";

    /// <summary>How much of the original an import is, as a percentage to one place.</summary>
    private static string Share(ulong imported, long original) =>
        original <= 0 ? "—" : $"{(imported * 100.0 / original).ToString("0.0", CultureInfo.InvariantCulture)}%";

    private void Take(AudioImport import)
    {
        _loadType = import.LoadType;
        _compression = import.Encoding.Compression;
        _quality = import.Encoding.Quality;
        _overridesRate = import.Encoding.SampleRate != 0;
        _sampleRate = import.Encoding.SampleRate;
        _mono = import.Encoding.ForceToMono;
    }

    private void Restore()
    {
        Take(_saved);
        Notify(nameof(LoadType));
        Notify(nameof(Compression));
        Notify(nameof(Quality));
        Notify(nameof(OverridesSampleRate));
        Notify(nameof(SampleRate));
        Notify(nameof(ForceToMono));
        Note = string.Empty;
        Touched();
    }

    private void Change<T>(ref T field, T value)
    {
        if (Set(ref field, value))
        {
            Touched();
        }
    }

    private void Touched()
    {
        Notify(nameof(Changed));
        Apply.Revalidate();
        Revert.Revalidate();
    }
}
