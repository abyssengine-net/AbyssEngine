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
    /// What a file's import made changed, as its sidecar now says: a data asset or a sound has an
    /// identity of its own (<see cref="AssetDatabase.Parts"/>), which the world is told again.
    /// </summary>
    public event Action? Remade;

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

        // A font an earlier import made is told at once, before the game's code is built and says what
        // reads what: a sheet the first scene shows names it as the scene opens, and with no loader of
        // its kind yet, Bevy's asset server reads it with another font loader, which fails. Told again
        // as its import is used.
        foreach (string path in files())
        {
            if (FontOf(path) is { } artifact)
            {
                Post(path, "font", world => world.UseImportedFont(path, artifact));
            }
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
    /// The font a file's import made, its whole path, where it is the first thing the import made - the
    /// file's own, what a sheet naming the file reads, and a pack holds under its path - or null where
    /// the import made something else first, or is not there.
    /// </summary>
    public string? FontOf(string path)
    {
        if (Cache.Root.Length == 0 || _database.IdOf(path) is not { Known: true } id || Cache.Of(id) is not { Outputs: [(var label, ImportedKind.Font), ..] })
        {
            return null;
        }

        string artifact = Cache.ArtifactOf(id, label, ImportedKind.Font);
        return File.Exists(artifact) ? artifact : null;
    }

    /// <summary>
    /// The images a file's import made, in order: each its label, its import for this computer's GPUs,
    /// the PNG it is kept as, what is kept of it, and whether it is the file's own, the first thing the
    /// import made; none where the import made none, or is not there.
    /// </summary>
    public IReadOnlyList<ImportedImageFile> ImagesOf(string path)
    {
        if (Cache.Root.Length == 0 || _database.IdOf(path) is not { Known: true } id || Cache.Of(id) is not { } held)
        {
            return [];
        }

        List<ImportedImageFile> images = [];
        for (int at = 0; at < held.Outputs.Count; at++)
        {
            (string label, ImportedKind kind) = held.Outputs[at];
            if (kind == ImportedKind.Image && Cache.ImageOf(id, label, $"{path}#{label}") is { } info)
            {
                images.Add(new ImportedImageFile(label, Cache.ArtifactOf(id, label, kind), Cache.SourceOf(id, label), info, at == 0));
            }
        }

        return images;
    }

    /// <summary>
    /// The meshes, materials, clips and prefabs a file's import made, in order: each its label, its kind, where it is
    /// kept, and whether it is the file's own, the first thing the import made; none where the import
    /// made none, or is not there.
    /// </summary>
    public IReadOnlyList<ImportedModelPart> ModelPartsOf(string path)
    {
        if (Cache.Root.Length == 0 || _database.IdOf(path) is not { Known: true } id || Cache.Of(id) is not { } held)
        {
            return [];
        }

        List<ImportedModelPart> parts = [];
        for (int at = 0; at < held.Outputs.Count; at++)
        {
            (string label, ImportedKind kind) = held.Outputs[at];
            if (kind is ImportedKind.Mesh or ImportedKind.Material or ImportedKind.Clip or ImportedKind.Prefab)
            {
                parts.Add(new ImportedModelPart(label, kind, Cache.ArtifactOf(id, label, kind), at == 0));
            }
        }

        return parts;
    }

    /// <summary>
    /// The sounds a file's import made, in order: each its label, where it is kept, what is kept of it,
    /// and whether it is the file's own, the first thing the import made; none where the import made
    /// none, or is not there.
    /// </summary>
    public IReadOnlyList<ImportedSoundFile> SoundsOf(string path)
    {
        if (Cache.Root.Length == 0 || _database.IdOf(path) is not { Known: true } id || Cache.Of(id) is not { } held)
        {
            return [];
        }

        List<ImportedSoundFile> sounds = [];
        for (int at = 0; at < held.Outputs.Count; at++)
        {
            (string label, ImportedKind kind) = held.Outputs[at];
            if (kind == ImportedKind.Sound && Cache.SoundOf(id, label) is { } info)
            {
                sounds.Add(new ImportedSoundFile(label, Cache.ArtifactOf(id, label, kind), info, at == 0));
            }
        }

        return sounds;
    }

    /// <summary>
    /// The data assets a file's import made, in order: each its label, the <c>.asset</c> it is kept as,
    /// its kind as that says it, and whether it is the file's own, the first thing the import made;
    /// none where the import made none, or is not there.
    /// </summary>
    public IReadOnlyList<ImportedDataFile> DataOf(string path)
    {
        if (Cache.Root.Length == 0 || _database.IdOf(path) is not { Known: true } id || Cache.Of(id) is not { } held)
        {
            return [];
        }

        List<ImportedDataFile> data = [];
        for (int at = 0; at < held.Outputs.Count; at++)
        {
            (string label, ImportedKind kind) = held.Outputs[at];
            if (kind == ImportedKind.Data && KindOfData(Cache.ArtifactOf(id, label, kind)) is { } type)
            {
                data.Add(new ImportedDataFile(label, Cache.ArtifactOf(id, label, kind), type, at == 0));
            }
        }

        return data;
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
            Build(job.Path, job.Id, landed.Prefabs);
        }
    }

    /// <summary>
    /// Builds each prefab an import made in the world and writes it to the cache, after the meshes,
    /// materials and images it is drawn with have been told (<see cref="Use"/>, posted before it): the
    /// game's components it carries are registered there alone. One that cannot be built is said in the
    /// logs, and the prefab before it is kept.
    /// </summary>
    private void Build(string path, AssetGuid id, IReadOnlyDictionary<string, ImportedPrefab> prefabs)
    {
        foreach ((string label, ImportedPrefab prefab) in prefabs)
        {
            string artifact = Cache.ArtifactOf(id, label, ImportedKind.Prefab);
            string temporary = artifact + ".new";
            AssetDatabase database = _database;
            _engine.Post(world =>
            {
                try
                {
                    world.WriteImportedPrefab(prefab, path, label, temporary, database);
                    File.Move(temporary, artifact, overwrite: true);
                }
                catch (Exception refused) when (refused is AbyssException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Log.Write(LogSeverity.Error, Source, $"{path}#{label}, a prefab its import made, could not be built: {refused.Message}");
                }
            });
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
            return new Landed(job, entry, null) { Prefabs = made.Prefabs };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Landed(job, null, error.Message);
        }
    }

    /// <summary>
    /// Tells the world what a file's import made, unless it has been told it already; and writes it into
    /// the file's sidecar, which its keys are made of where it is addressable: the cache is this
    /// computer's alone, and a build elsewhere writes the keys from the sidecar. Nothing is written
    /// where the sidecar says so already.
    /// </summary>
    /// <remarks>
    /// Each image, data asset, sound, mesh, material and clip is told under <c>file#label</c>, an image's
    /// slices and a sound's settings with it; the first thing the import made is the file's own, told
    /// under the file's path too. A font is read by the
    /// file's path alone, as a sheet's <c>@font-face</c> names it, so only a font made first is.
    /// </remarks>
    private void Use(string path, AssetGuid id, CachedImport held)
    {
        List<MadeAsset> made = [.. held.Outputs.Select(output => new MadeAsset(output.Label, output.Kind, SlicesOf(id, path, output))
        {
            DataType = output.Kind == ImportedKind.Data ? KindOfData(Cache.ArtifactOf(id, output.Label, output.Kind)) : null,
        })];
        bool remade = !_database.MadeOf(path).SequenceEqual(made);
        if (!_database.SetMade(path, made))
        {
            Log.Write(LogSeverity.Warning, Source, $"{path}'s sidecar could not say what its import made: {_database.Notes.LastOrDefault()}");
        }
        else if (remade)
        {
            Remade?.Invoke();
        }

        string told = string.Join("|", held.Outputs.Select(output => output.Label + ":" + output.Kind)) + "@" + held.Hash + "@" + held.Settings;
        if (_used.TryGetValue(path, out string? was) && was == told)
        {
            return;
        }

        _used[path] = told;
        for (int at = 0; at < held.Outputs.Count; at++)
        {
            (string label, ImportedKind kind) = held.Outputs[at];
            string artifact = Cache.ArtifactOf(id, label, kind);
            bool own = at == 0;
            switch (kind)
            {
                case ImportedKind.Font when own:
                    Post(path, "font", world => world.UseImportedFont(path, artifact));
                    break;
                case ImportedKind.Image:
                    string named = $"{path}#{label}";
                    if (Cache.ImageOf(id, label, named) is not { } image)
                    {
                        Log.Write(LogSeverity.Warning, Source, $"{named} is not where its import was kept, so it is drawn as nothing: import it again");
                        break;
                    }

                    string? sheet = image.Settings.TextureType == ImportTextureType.Sprite ? image.SheetJson : null;
                    Post(named, "image", world =>
                    {
                        foreach (string name in own ? [named, path] : (string[])[named])
                        {
                            world.UseImported(name, artifact, image.Settings);
                            world.UseSpriteSheet(name, sheet);
                        }
                    });
                    break;
                case ImportedKind.Sound:
                    string sound = $"{path}#{label}";
                    if (Cache.SoundOf(id, label) is not { } heard)
                    {
                        Log.Write(LogSeverity.Warning, Source, $"{sound} is not where its import was kept, so it plays nothing: import it again");
                        break;
                    }

                    Post(sound, "sound", world =>
                    {
                        foreach (string name in own ? [sound, path] : (string[])[sound])
                        {
                            world.UseAudioSettings(name, heard.Settings);
                            world.UseImportedAudio(name, artifact);
                        }
                    });
                    break;
                case ImportedKind.Mesh:
                    string mesh = $"{path}#{label}";
                    Post(mesh, "mesh", world =>
                    {
                        foreach (string name in own ? [mesh, path] : (string[])[mesh])
                        {
                            world.UseImportedMesh(name, artifact, label);
                        }
                    });
                    break;
                case ImportedKind.Material:
                    string material = $"{path}#{label}";
                    Post(material, "material", world =>
                    {
                        foreach (string name in own ? [material, path] : (string[])[material])
                        {
                            world.UseImportedMaterial(name, artifact);
                        }
                    });
                    break;
                case ImportedKind.Data:
                    string data = $"{path}#{label}";
                    Post(data, "data asset", world =>
                    {
                        foreach (string name in own ? [data, path] : (string[])[data])
                        {
                            world.UseImportedData(name, artifact);
                        }
                    });
                    break;
                case ImportedKind.Clip:
                    string clip = $"{path}#{label}";
                    Post(clip, "clip", world =>
                    {
                        foreach (string name in own ? [clip, path] : (string[])[clip])
                        {
                            world.UseImportedClip(name, artifact);
                        }
                    });
                    break;
            }
        }
    }

    /// <summary>The slices' names of what an import made, in order: an image's, as kept beside it; none for anything else.</summary>
    private IReadOnlyList<string> SlicesOf(AssetGuid id, string path, (string Label, ImportedKind Kind) output) =>
        output.Kind == ImportedKind.Image && Cache.ImageOf(id, output.Label, $"{path}#{output.Label}") is { } image
            ? [.. image.Sheet.Slices.Select(slice => slice.Name)]
            : [];

    /// <summary>The kind a data asset an import made is, by its struct's full name, as the file it is kept in says; null where it is not there, or says none.</summary>
    private static string? KindOfData(string artifact)
    {
        try
        {
            return File.Exists(artifact) ? DataAssetFile.TypeOf(File.ReadAllText(artifact)) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Tells the world something an import made, on its thread, saying in the logs where it is refused.</summary>
    private void Post(string name, string what, Action<World> tell) => _engine.Post(world =>
    {
        try
        {
            tell(world);
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, Source, $"{name}'s {what} could not be used: {refused.Message}");
        }
    });

    private sealed record Job(string Path, AssetGuid Id, string Source, ImporterInfo Importer, string Settings, long Generation);

    private sealed record Landed(Job Job, CachedImport? Entry, string? Problem)
    {
        /// <summary>The prefabs the import made, by their labels, built once it has landed; see <see cref="Build"/>.</summary>
        public IReadOnlyDictionary<string, ImportedPrefab> Prefabs { get; init; } = new Dictionary<string, ImportedPrefab>();
    }
}

/// <summary>An image a file's import made, as the editor keeps it: what a build packs it from.</summary>
/// <param name="Label">What the import calls it.</param>
/// <param name="Artifact">Its import for this computer's GPUs, a KTX2, its whole path.</param>
/// <param name="Source">The PNG it is kept as, its whole path: what a build imports it from for another platform.</param>
/// <param name="Info">Its size, its settings and its slices.</param>
/// <param name="Own">Whether it is the first thing the import made, which the file's own path names.</param>
public sealed record ImportedImageFile(string Label, string Artifact, string Source, ImportedImageInfo Info, bool Own);

/// <summary>A mesh, a material, a clip or a prefab a file's import made, as the editor keeps it: what a build packs it from.</summary>
/// <param name="Label">What the import calls it.</param>
/// <param name="Kind">A mesh, a material, a clip or a prefab.</param>
/// <param name="Artifact">Where it is kept, its whole path: a mesh file, a material file, a clip file or a prefab file.</param>
/// <param name="Own">Whether it is the first thing the import made, which the file's own path names.</param>
public sealed record ImportedModelPart(string Label, ImportedKind Kind, string Artifact, bool Own);

/// <summary>A sound a file's import made, as the editor keeps it: what a build packs it from.</summary>
/// <param name="Label">What the import calls it.</param>
/// <param name="Artifact">Where it is kept, its whole path, as it is played.</param>
/// <param name="Info">How long it is, its rate and channels, and how it is kept and played.</param>
/// <param name="Own">Whether it is the first thing the import made, which the file's own path names.</param>
public sealed record ImportedSoundFile(string Label, string Artifact, ImportedSoundInfo Info, bool Own);

/// <summary>A data asset a file's import made, as the editor keeps it: what a build packs it from.</summary>
/// <param name="Label">What the import calls it.</param>
/// <param name="Artifact">The <c>.asset</c> it is kept as, its whole path.</param>
/// <param name="Type">Its kind, by its struct's full name: <c>Game.Weapon</c>.</param>
/// <param name="Own">Whether it is the first thing the import made, which the file's own path names.</param>
public sealed record ImportedDataFile(string Label, string Artifact, string Type, bool Own);
