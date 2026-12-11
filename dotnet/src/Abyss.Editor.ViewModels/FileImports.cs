using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Imports the project's files of the kinds packages' and the game's importers read
/// (<see cref="ImportsAttribute"/>) into its cache in the background, and tells the world of each as it
/// lands; see <see cref="FileImportCache"/>.
/// </summary>
/// <remarks>
/// <para>
/// A file is imported as it is found, as it, a file it read beside it, or its settings change, and as
/// its importer's version does; a file current in the cache is told to the world as it is. The world
/// runs the importer, which is the game's or a package's code, on a thread of its own
/// (<see cref="World.ImportFile"/>), and a font it made is told back (<see cref="World.UseImportedFont"/>),
/// so a sheet naming the file draws with it.
/// </para>
/// <para>
/// An importer of an extension the engine reads itself - an image's, a model's, a font's - is passed
/// over, and said once in the logs.
/// </para>
/// <para>Interface thread, except for the imports; results reach the interface at <see cref="Pump"/>.</para>
/// </remarks>
public sealed class FileImports
{
    private const string Source = "import";

    private readonly IEngineGateway _engine;
    private readonly ConcurrentQueue<Landed> _landed = new();
    private readonly Dictionary<string, long> _wanted = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _versions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _problems = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _refused = new(StringComparer.Ordinal);
    private Dictionary<string, ImporterInfo> _byExtension = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<ImporterInfo> _importers = [];
    private AssetDatabase _database = AssetDatabase.Empty;
    private Func<IEnumerable<string>> _files = () => [];
    private long _generation;
    private int _total;
    private int _done;
    private int _running;

    /// <param name="engine">Where the world is asked to import, and told of each import.</param>
    public FileImports(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>The cache the imports are kept in.</summary>
    public FileImportCache Cache { get; } = new();

    /// <summary>
    /// The importers the game's and packages' code declare: set as the editor learns them, which
    /// imports what they read anew where it is not current.
    /// </summary>
    public IReadOnlyList<ImporterInfo> Importers
    {
        get => _importers;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _importers = value;
            var byExtension = new Dictionary<string, ImporterInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (ImporterInfo importer in value)
            {
                if (AssetShelf.FlavorOf("file" + importer.Extension) is not (AssetFlavor.Unknown or AssetFlavor.Imported))
                {
                    if (_refused.Add(importer.Name))
                    {
                        Log.Write(LogSeverity.Warning, Source, $"{importer.Title} ({importer.Name}) imports {importer.Extension} files, which the engine reads itself, so it is not used.");
                    }

                    continue;
                }

                if (byExtension.TryGetValue(importer.Extension, out ImporterInfo? first))
                {
                    if (_refused.Add(importer.Name))
                    {
                        Log.Write(LogSeverity.Warning, Source, $"{importer.Title} ({importer.Name}) imports {importer.Extension} files, as {first.Title} ({first.Name}) does, so only that one is used.");
                    }

                    continue;
                }

                byExtension[importer.Extension] = importer;
            }

            _byExtension = byExtension;
            AssetShelf.ImportedExtensions = new HashSet<string>(byExtension.Keys.Select(extension => extension.ToLowerInvariant()), StringComparer.Ordinal);
            Sync();
        }
    }

    /// <summary>What the status bar says while files import - <c>Importing 2 of 5 · font.fnt</c> - and null when none are.</summary>
    public string? Status => _wanted.Count == 0
        ? null
        : $"Importing {Math.Min(_done + 1, _total)} of {_total} · {Path.GetFileName(_wanted.Keys.First())}";

    /// <summary>Whether any file is importing.</summary>
    public bool Busy => _wanted.Count > 0;

    /// <summary>How far along the files importing now are, from nothing to all of them.</summary>
    public float Progress => _total == 0 ? 0f : (float)_done / _total;

    /// <summary>Opens a project's cache and looks at every file an importer reads: one current is told to the world, one not imported.</summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which imports nothing.</param>
    /// <param name="database">The project's files, their identities and settings.</param>
    /// <param name="files">Every file under the assets, by its path there, as it is now.</param>
    public void Open(string home, AssetDatabase database, Func<IEnumerable<string>> files)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(files);

        _database = database;
        _files = files;
        _used.Clear();
        _problems.Clear();
        if (!Cache.Open(home) && Cache.Problem is { } problem)
        {
            Log.Write(LogSeverity.Warning, Source, problem);
        }

        Sync();
    }

    /// <summary>Looks at every file an importer reads again, as the editor does when something on the disk changed.</summary>
    public void Sync()
    {
        if (Cache.Root.Length == 0 || _byExtension.Count == 0)
        {
            return;
        }

        foreach (string path in _files())
        {
            if (!_wanted.ContainsKey(path) && ImporterOf(path) is not null)
            {
                Applied(path);
            }
        }
    }

    /// <summary>The importer of a file, by its extension; null for a file none reads.</summary>
    public ImporterInfo? ImporterOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _byExtension.GetValueOrDefault(Path.GetExtension(path));
    }

    /// <summary>What a file's settings changing asks of its import: made again unless the cache holds it as it is.</summary>
    /// <param name="path">The file, by its path under the asset root.</param>
    public void Applied(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        AssetGuid id = _database.IdOf(path);
        if (Cache.Root.Length == 0 || !id.Known || ImporterOf(path) is not { } importer)
        {
            return;
        }

        string settings = _database.ImporterSettingsOf(path) ?? string.Empty;
        if (!_wanted.ContainsKey(path) && Cache.Current(id, _database.OnDisk(path), importer, settings) is { } held)
        {
            Use(path, id, held);
            return;
        }

        Want(path, importer, settings);
    }

    /// <summary>Imports a file again whatever its import holds: Reimport.</summary>
    public void Reimport(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (Cache.Root.Length > 0 && _database.IdOf(path).Known && ImporterOf(path) is { } importer)
        {
            Want(path, importer, _database.ImporterSettingsOf(path) ?? string.Empty);
        }
    }

    /// <summary>Whether a file is importing.</summary>
    public bool IsImporting(string path) => _wanted.ContainsKey(path);

    /// <summary>What went wrong importing a file the last time it was tried, or null.</summary>
    public string? ProblemOf(string path) => _problems.GetValueOrDefault(path);

    /// <summary>What the cache holds of a file's last import, or null for one not imported yet.</summary>
    public CachedImport? Imported(string path) =>
        _database.IdOf(path) is { Known: true } id ? Cache.Of(id) : null;

    /// <summary>
    /// The font a file's import made first, its whole path - what a sheet naming the file reads, and a
    /// pack holds under its path - or null where its import made none, or is not there.
    /// </summary>
    public string? FontOf(string path)
    {
        if (Cache.Root.Length == 0 || _database.IdOf(path) is not { Known: true } id || Cache.Of(id) is not { } held)
        {
            return null;
        }

        foreach ((string label, ImportedKind kind) in held.Outputs)
        {
            if (kind == ImportedKind.Font)
            {
                string artifact = Cache.ArtifactOf(id, label, kind);
                return File.Exists(artifact) ? artifact : null;
            }
        }

        return null;
    }

    /// <summary>A number that changes whenever a file's import does, for a panel to see it has.</summary>
    public int VersionOf(string path) => _versions.GetValueOrDefault(path);

    /// <summary>Takes what imports have landed: records each, and tells the world. Interface thread, every frame.</summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Landed? landed))
        {
            Job job = landed.Job;
            Interlocked.Decrement(ref _running);

            // Asked for again since: the later wish is what counts.
            if (!_wanted.TryGetValue(job.Path, out long wanted) || wanted != job.Generation)
            {
                continue;
            }

            _wanted.Remove(job.Path);
            _done++;
            _versions[job.Path] = VersionOf(job.Path) + 1;
            foreach (string warning in landed.Entry?.Warnings ?? [])
            {
                Log.Write(LogSeverity.Warning, Source, $"{job.Path}: {warning}");
            }

            if (landed.Problem is { } problem)
            {
                _problems[job.Path] = problem;
                Log.Write(LogSeverity.Error, Source, $"{job.Path} could not be imported: {problem}");
                continue;
            }

            _problems.Remove(job.Path);
            Cache.Record(job.Id, landed.Entry!);

            if (Cache.Problem is { } trouble)
            {
                Log.Write(LogSeverity.Warning, Source, trouble);
            }

            _used.Remove(job.Path);
            Use(job.Path, job.Id, landed.Entry!);
        }
    }

    /// <summary>Waits for every import under way to land, for <see cref="Pump"/> to take: what a build and a test do.</summary>
    /// <param name="pump">What lets the world run meanwhile: it imports on the engine's thread.</param>
    public void Finish(Action pump)
    {
        ArgumentNullException.ThrowIfNull(pump);
        while (Volatile.Read(ref _running) > 0 || !_landed.IsEmpty)
        {
            pump();
            Pump();
            Thread.Sleep(1);
        }
    }

    /// <summary>Imports a file, whatever its import holds.</summary>
    private void Want(string path, ImporterInfo importer, string settings)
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

        string source = _database.OnDisk(path);
        byte[] bytes = [];
        if (importer.Settings is { } type)
        {
            (bytes, IReadOnlyList<string> problems) = ImportSettingsFile.Read(type, settings.Length == 0 ? null : settings, path);
            foreach (string problem in problems)
            {
                Log.Write(LogSeverity.Warning, Source, problem);
            }
        }

        var job = new Job(path, id, source, importer, settings, generation);
        var request = new FileImportJob(importer.Name, path, source, bytes, Cache.FolderOf(id), id.ToString());
        Interlocked.Increment(ref _running);
        _engine.Post(world =>
        {
            try
            {
                world.ImportFile(request, made => _landed.Enqueue(Landing(job, made)));
            }
            catch (Exception refused) when (refused is AbyssException or ObjectDisposedException)
            {
                _landed.Enqueue(new Landed(job, null, refused.Message));
            }
        });
    }

    /// <summary>What an import came to, with the source and what it read as they are now, on the thread it ran on.</summary>
    private static Landed Landing(Job job, FileImportLanded made)
    {
        if (made.Problem is { } problem)
        {
            return new Landed(job, null, problem);
        }

        try
        {
            var file = new FileInfo(job.Source);
            var entry = new CachedImport(
                job.Path,
                file.Length,
                file.LastWriteTimeUtc,
                TextureCache.HashOf(job.Source),
                job.Importer.Name,
                job.Importer.Version,
                job.Settings,
                [.. made.Reads.Select(FileImportCache.ReadNow)],
                [.. made.Outputs.Select(output => (output.Label, output.Kind))],
                made.Warnings);
            return new Landed(job, entry, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Landed(job, null, error.Message);
        }
    }

    /// <summary>
    /// Tells the world what a file's import made, unless it has been told it already; and writes it into
    /// the file's sidecar, which its key is the kind of where it is addressable: the cache is this
    /// computer's alone, and a build elsewhere writes the keys from the sidecar. Nothing is written
    /// where the sidecar says so already.
    /// </summary>
    private void Use(string path, AssetGuid id, CachedImport held)
    {
        if (!_database.SetMade(path, held.Outputs))
        {
            Log.Write(LogSeverity.Warning, Source, $"{path}'s sidecar could not say what its import made: {_database.Notes.LastOrDefault()}");
        }

        foreach ((string label, ImportedKind kind) in held.Outputs)
        {
            if (kind != ImportedKind.Font)
            {
                continue;
            }

            string artifact = Cache.ArtifactOf(id, label, kind);
            if (_used.TryGetValue(path, out string? told) && told == artifact + "@" + held.Hash)
            {
                return;
            }

            _used[path] = artifact + "@" + held.Hash;
            _engine.Post(world =>
            {
                try
                {
                    world.UseImportedFont(path, artifact);
                }
                catch (AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, Source, $"{path}'s font could not be used: {refused.Message}");
                }
            });
            return;
        }
    }

    private sealed record Job(string Path, AssetGuid Id, string Source, ImporterInfo Importer, string Settings, long Generation);

    private sealed record Landed(Job Job, CachedImport? Entry, string? Problem);
}
