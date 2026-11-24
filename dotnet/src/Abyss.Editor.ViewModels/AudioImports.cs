using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Imports the project's sound clips into its cache in the background — each one its settings ask
/// to be Vorbis, ADPCM or PCM — and tells the world of each as it lands; see <see cref="AudioCache"/>
/// and <see cref="AudioImporter"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>As a texture is imported</b>: the editor stays usable while a clip imports and plays its file
/// meanwhile; when the import lands, the world is told (<see cref="World.UseImportedAudio"/>) and
/// reads the clip again from it, under the id it has. The status bar says how many are left, and
/// the clip's row in the Project panel and its inspector say it is importing.
/// </para>
/// <para>
/// <b>A clip set back to As Encoded</b> is played from its file again; its import stays in the
/// cache, for a clip set back to what it was.
/// </para>
/// <para>
/// <b>As many at once as half the processor's cores</b>: an import is a function of two files and
/// no world. A clip asked for again while it imports is imported again after, and only the last
/// one's result is used.
/// </para>
/// <para>
/// Interface thread, but for the imports themselves; what they make reaches the interface at
/// <see cref="Pump"/>.
/// </para>
/// </remarks>
public sealed class AudioImports
{
    private const string Source = "audio";

    private readonly IEngineGateway _engine;
    private readonly SemaphoreSlim _slots = new(Math.Max(1, Environment.ProcessorCount / 2));
    private readonly ConcurrentQueue<Landed> _landed = new();
    private readonly Dictionary<string, long> _wanted = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AudioEncoding> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _versions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _problems = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Task> _running = [];

    /// <summary>Each clip's latest import, which the next of it waits for; held under the lock on <see cref="_running"/>.</summary>
    private readonly Dictionary<string, Task> _last = new(StringComparer.OrdinalIgnoreCase);
    private AssetDatabase _database = AssetDatabase.Empty;
    private Func<IReadOnlyList<string>> _clips = () => [];
    private long _generation;
    private int _total;
    private int _done;
    private string? _current;

    /// <param name="engine">Where the world is told of each import.</param>
    public AudioImports(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>The cache the imports are kept in.</summary>
    public AudioCache Cache { get; } = new();

    /// <summary>
    /// What the status bar says while clips import — <c>Importing 2 of 5 · step.wav</c> — and null
    /// when none are.
    /// </summary>
    public string? Status => _wanted.Count == 0
        ? null
        : $"Importing {Math.Min(_done + 1, _total)} of {_total} · {Path.GetFileName(Volatile.Read(ref _current) ?? _wanted.Keys.First())}";

    /// <summary>Whether any clip is importing.</summary>
    public bool Busy => _wanted.Count > 0;

    /// <summary>How far along the clips importing now are, from nothing to all of them.</summary>
    public float Progress => _total == 0 ? 0f : (float)_done / _total;

    /// <summary>
    /// Opens a project's cache and looks at every clip in it: one current is told to the world, one
    /// not is imported, and one As Encoded is played from its file.
    /// </summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which imports nothing.</param>
    /// <param name="database">The project's files, their identities and settings.</param>
    /// <param name="clips">Every sound clip under the assets, by its path there, as it is now.</param>
    public void Open(string home, AssetDatabase database, Func<IReadOnlyList<string>> clips)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(clips);

        _database = database;
        _clips = clips;
        _used.Clear();
        _problems.Clear();

        if (!Cache.Open(home) && Cache.Problem is { } problem)
        {
            Log.Write(LogSeverity.Warning, Source, problem);
        }

        Sync();
    }

    /// <summary>
    /// Looks at every clip again, as the editor does when something on the disk changed: a source
    /// changed since its import is imported again, and a new one imported.
    /// </summary>
    public void Sync()
    {
        if (Cache.Root.Length == 0)
        {
            return;
        }

        foreach (string path in _clips())
        {
            if (!_wanted.ContainsKey(path))
            {
                Applied(path, _database.AudioOf(path).Encoding);
            }
        }
    }

    /// <summary>
    /// What a clip's encoding becoming <paramref name="encoding"/> asks of its import: As Encoded,
    /// played from its file; otherwise its import, made again unless the cache holds it as it is.
    /// </summary>
    /// <param name="path">The clip, by its path under the asset root.</param>
    /// <param name="encoding">How it is encoded now, written down.</param>
    public void Applied(string path, AudioEncoding encoding)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        AssetGuid id = _database.IdOf(path);
        if (Cache.Root.Length == 0 || !id.Known)
        {
            return;
        }

        if (!encoding.Imports)
        {
            // Whatever was under way for it is no longer wanted.
            if (_wanted.Remove(path))
            {
                _done++;
            }

            _problems.Remove(path);
            Forget(path);
            _versions[path] = VersionOf(path) + 1;
            return;
        }

        if (!_wanted.ContainsKey(path) && Cache.Current(id, OnDisk(path), encoding) is not null)
        {
            Use(path, id, encoding);
            _versions[path] = VersionOf(path) + 1;
            return;
        }

        Want(path, encoding);
    }

    /// <summary>
    /// Imports a clip again from its file, whatever its import holds — Reimport — where its encoding
    /// imports it; one played As Encoded has nothing to import.
    /// </summary>
    /// <param name="path">The clip, by its path under the asset root.</param>
    public void Reimport(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        AudioEncoding encoding = _database.AudioOf(path).Encoding;
        if (Cache.Root.Length > 0 && _database.IdOf(path).Known && encoding.Imports)
        {
            Want(path, encoding, fresh: true);
        }
    }

    /// <summary>Whether a clip is importing.</summary>
    public bool IsImporting(string path) => _wanted.ContainsKey(path);

    /// <summary>What went wrong importing a clip the last time it was tried, or null.</summary>
    public string? ProblemOf(string path) => _problems.GetValueOrDefault(path);

    /// <summary>What the cache holds of a clip if it is current, encoded as its settings say now; null for one As Encoded or not imported yet.</summary>
    public CachedAudio? Imported(string path)
    {
        AudioEncoding encoding = _database.AudioOf(path).Encoding;
        return encoding.Imports && _database.IdOf(path) is { Known: true } id
            ? Cache.Current(id, OnDisk(path), encoding) ?? (Cache.Of(id) is { } held && Cache.Holds(id, held.Hash, encoding) ? held : null)
            : null;
    }

    /// <summary>Where a clip's import is, its whole path, or null for a clip As Encoded, or one with no import there yet.</summary>
    public string? ArtifactOf(string path)
    {
        AudioEncoding encoding = _database.AudioOf(path).Encoding;
        if (!encoding.Imports || Cache.Root.Length == 0 || _database.IdOf(path) is not { Known: true } id)
        {
            return null;
        }

        string artifact = Cache.ArtifactOf(id, encoding.Compression);
        return File.Exists(artifact) ? artifact : null;
    }

    /// <summary>A number that changes whenever a clip's import does, for a panel to see it has.</summary>
    public int VersionOf(string path) => _versions.GetValueOrDefault(path);

    /// <summary>Takes what imports have landed: records each, and tells the world. Interface thread, every frame.</summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Landed? landed))
        {
            Job job = landed.Job;

            // Asked for again since, or set back to As Encoded: the later wish is what counts.
            if (!_wanted.TryGetValue(job.Path, out long wanted) || wanted != job.Generation)
            {
                continue;
            }

            _wanted.Remove(job.Path);
            _done++;
            _versions[job.Path] = VersionOf(job.Path) + 1;

            if (landed.Problem is { } problem)
            {
                _problems[job.Path] = problem;
                Log.Write(LogSeverity.Warning, Source, $"{job.Path} could not be imported, so it is played as its file encodes it: {problem}");
                continue;
            }

            Cache.Record(job.Id, landed.Entry!);
            if (Cache.Problem is { } trouble)
            {
                Log.Write(LogSeverity.Warning, Source, trouble);
            }

            _used.Remove(job.Path);
            Use(job.Path, job.Id, job.Encoding);
        }
    }

    /// <summary>
    /// Waits for every import under way to land, for <see cref="Pump"/> to take: what the editor
    /// closing does, so no import is left half-written, and what a test does.
    /// </summary>
    public void Finish()
    {
        Task[] running;
        lock (_running)
        {
            running = [.. _running];
        }

        Task.WaitAll(running);
    }

    private string OnDisk(string path) => _database.FileOf(path) ?? Path.Combine(_database.Root, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Imports a clip, after any import of it already under way; whatever its import holds where <paramref name="fresh"/>.</summary>
    private void Want(string path, AudioEncoding encoding, bool fresh = false)
    {
        AssetGuid id = _database.IdOf(path);
        if (_wanted.Count == 0)
        {
            _total = 0;
            _done = 0;
        }

        long generation = ++_generation;
        if (!_wanted.ContainsKey(path))
        {
            _total++;
        }

        _wanted[path] = generation;
        _problems.Remove(path);
        _versions[path] = VersionOf(path) + 1;

        var job = new Job(path, id, OnDisk(path), encoding, Cache.ArtifactOf(id, encoding.Compression), generation, fresh ? null : Cache.Of(id));
        lock (_running)
        {
            _running.RemoveAll(task => task.IsCompleted);

            // Each import of a clip in one format writes the same file: one started beside another may
            // finish first and be written over by the one before it, which the cache would then say is
            // the later one.
            Task before = _last.GetValueOrDefault(path) ?? Task.CompletedTask;
            Task task = before.ContinueWith(_ => Run(job), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            _last[path] = task;
            _running.Add(task);
        }
    }

    /// <summary>Tells the world a clip's import, unless it already has it encoded so.</summary>
    private void Use(string path, AssetGuid id, AudioEncoding encoding)
    {
        if (_used.TryGetValue(path, out AudioEncoding told) && told == encoding.Made())
        {
            return;
        }

        _used[path] = encoding.Made();
        string artifact = Cache.ArtifactOf(id, encoding.Compression);
        Tell(path, artifact);
    }

    /// <summary>Has the world play a clip from its file again, if it was told an import of it.</summary>
    private void Forget(string path)
    {
        if (_used.Remove(path))
        {
            Tell(path, null);
        }
    }

    private void Tell(string path, string? artifact) =>
        _engine.Post(world =>
        {
            try
            {
                world.UseImportedAudio(path, artifact);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{path}'s import could not be used, so it is played as its file encodes it: {refused.Message}");
            }
        });

    /// <summary>One import, on a thread of its own: its source hashed, and imported unless the cache holds it already.</summary>
    private async Task Run(Job job)
    {
        await _slots.WaitAsync().ConfigureAwait(false);
        try
        {
            Volatile.Write(ref _current, job.Path);

            var file = new FileInfo(job.Source);
            string hash = TextureCache.HashOf(job.Source);
            ImportedAudio made = job.Held is { } held && held.Hash == hash && held.Encoding == job.Encoding.Made()
                && held.Importer == AudioImporter.Version && File.Exists(job.Artifact)
                ? held.Made
                : AudioImporter.Import(job.Source, job.Encoding, job.Artifact);

            var entry = new CachedAudio(job.Path, file.Length, file.LastWriteTimeUtc, hash, job.Encoding.Made(), AudioImporter.Version, made);
            _landed.Enqueue(new Landed(job, entry, null));
        }
        catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException)
        {
            _landed.Enqueue(new Landed(job, null, error.Message));
        }
        finally
        {
            _slots.Release();
        }
    }

    private sealed record Job(string Path, AssetGuid Id, string Source, AudioEncoding Encoding, string Artifact, long Generation, CachedAudio? Held);

    private sealed record Landed(Job Job, CachedAudio? Entry, string? Problem);
}
