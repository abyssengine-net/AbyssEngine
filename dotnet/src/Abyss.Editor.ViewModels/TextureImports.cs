using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Imports the project's textures into its cache in the background, and tells the world of each as it
/// lands; see <see cref="TextureCache"/> and <see cref="TextureImporter"/>.
/// </summary>
/// <remarks>
/// <para>
/// The editor stays usable while a texture imports and draws its source meanwhile. When the import
/// lands, the world is told (<see cref="World.UseImported"/>) and swaps the texture in place under
/// its id and handle, so only the picture changes for what is drawn with it. The status bar counts
/// what is left, and the texture's row and Inspector show it importing.
/// </para>
/// <para>
/// Up to half the processor's cores import at once, each on its own thread, since an import depends
/// only on two files and no world. A texture asked for again while it imports (its settings applied
/// again) is imported again afterward, and only the last result is used.
/// </para>
/// <para>
/// Interface thread, except for the imports; results reach the interface at <see cref="Pump"/>.
/// </para>
/// </remarks>
public sealed class TextureImports
{
    private const string Source = "texture";

    private readonly IEngineGateway _engine;
    private readonly SemaphoreSlim _slots = new(Math.Max(1, Environment.ProcessorCount / 2));
    private readonly ConcurrentQueue<Landed> _landed = new();
    private readonly Dictionary<string, long> _wanted = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImportSettings> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _versions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _problems = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The slices each image's sprites were last given, as the world was told them; null for none.</summary>
    private readonly Dictionary<string, string?> _sheets = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Task> _running = [];

    /// <summary>Each texture's latest import, which the next of it waits for; held under the lock on <see cref="_running"/>.</summary>
    private readonly Dictionary<string, Task> _last = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each platform's imports, one cache each, which a build for it and the inspector share; see <see cref="For"/>.</summary>
    private readonly Dictionary<TexturePlatform, PlatformTextures> _platforms = [];
    private readonly HashSet<(string Path, TexturePlatform Platform)> _platformWanted = [];
    private readonly Dictionary<(string Path, TexturePlatform Platform), string> _platformProblems = [];
    private readonly ConcurrentQueue<(string Path, TexturePlatform Platform, string? Problem)> _platformLanded = new();
    private string _home = string.Empty;
    private AssetDatabase _database = AssetDatabase.Empty;
    private Func<IReadOnlyList<string>> _images = () => [];
    private long _generation;
    private int _total;
    private int _done;
    private string? _current;

    /// <param name="engine">Where the world is told of each import.</param>
    public TextureImports(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>The cache the imports are kept in.</summary>
    public TextureCache Cache { get; } = new();

    /// <summary>
    /// What the status bar says while textures import - <c>Importing 2 of 5 · stone.png</c> - and
    /// null when none are.
    /// </summary>
    public string? Status => _wanted.Count == 0
        ? null
        : $"Importing {Math.Min(_done + 1, _total)} of {_total} · {Path.GetFileName(Volatile.Read(ref _current) ?? _wanted.Keys.First())}";

    /// <summary>Whether any texture is importing.</summary>
    public bool Busy => _wanted.Count > 0;

    /// <summary>How far along the textures importing now are, from nothing to all of them.</summary>
    public float Progress => _total == 0 ? 0f : (float)_done / _total;

    /// <summary>
    /// Opens a project's cache and looks at every texture in it: one current is told to the world,
    /// one not is imported.
    /// </summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which imports nothing.</param>
    /// <param name="database">The project's files, their identities and settings.</param>
    /// <param name="images">Every image under the assets, by its path there, as it is now.</param>
    public void Open(string home, AssetDatabase database, Func<IReadOnlyList<string>> images)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(images);

        _database = database;
        _images = images;
        _home = home;
        _used.Clear();
        _problems.Clear();
        _sheets.Clear();
        _platforms.Clear();
        _platformProblems.Clear();

        if (!Cache.Open(home) && Cache.Problem is { } problem)
        {
            Log.Write(LogSeverity.Warning, Source, problem);
        }

        Sync();
    }

    /// <summary>
    /// Looks at every texture again, as the editor does when something on the disk changed: a
    /// source changed since its import is imported again, and a new one imported.
    /// </summary>
    public void Sync()
    {
        if (Cache.Root.Length == 0)
        {
            return;
        }

        foreach (string path in _images())
        {
            TellSheet(path);
            if (_wanted.ContainsKey(path))
            {
                continue;
            }

            AssetGuid id = _database.IdOf(path);
            ImportSettings settings = _database.SettingsFor(path, TexturePlatform.Desktop);

            if (!id.Known)
            {
                continue;
            }

            if (Cache.Current(id, _database.OnDisk(path), settings, packed: PackedOf(path)) is not null)
            {
                Use(path, id, settings);
                continue;
            }

            Want(path);
        }
    }

    /// <summary>
    /// What a texture's settings becoming <paramref name="settings"/> asks of its import: imported
    /// again for a change of its pixels, and drawn with its new sampler for a change of how it is
    /// filtered, which needs no import.
    /// </summary>
    /// <param name="path">The texture, by its path under the asset root.</param>
    /// <param name="settings">Its settings now, written down, as its Desktop tab says them: what the editor draws it as.</param>
    public void Applied(string path, ImportSettings settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        TellSheet(path);
        foreach (TexturePlatform platform in Enum.GetValues<TexturePlatform>())
        {
            _platformProblems.Remove((path, platform));
        }

        AssetGuid id = _database.IdOf(path);
        if (Cache.Root.Length == 0 || !id.Known)
        {
            return;
        }

        if (!_wanted.ContainsKey(path) && Cache.Current(id, _database.OnDisk(path), settings, packed: PackedOf(path)) is not null)
        {
            Use(path, id, settings);
            _versions[path] = VersionOf(path) + 1;
            return;
        }

        Want(path);
    }

    /// <summary>
    /// Imports a texture again from its file whatever its imports hold - Reimport - the editor's,
    /// and each platform's of its own it has already been imported for.
    /// </summary>
    /// <param name="path">The texture, by its path under the asset root.</param>
    public void Reimport(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Want(path, fresh: true);
        AssetGuid id = _database.IdOf(path);
        foreach ((TexturePlatform platform, PlatformTextures cache) in _platforms.ToArray())
        {
            if (id.Known && cache.Of(id) is not null)
            {
                WantOn(path, platform, fresh: true);
            }
        }
    }

    /// <summary>Imports a texture, after any import of it already under way.</summary>
    /// <param name="path">The texture, by its path under the asset root.</param>
    /// <param name="fresh">Whether it is imported from its file whatever its import holds, rather than kept where it is current.</param>
    public void Want(string path, bool fresh = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        AssetGuid id = _database.IdOf(path);
        if (Cache.Root.Length == 0 || !id.Known)
        {
            return;
        }

        if (_wanted.Count == 0)
        {
            _total = 0;
            _done = 0;
        }

        long generation = ++_generation;
        bool already = _wanted.ContainsKey(path);
        _wanted[path] = generation;
        if (!already)
        {
            _total++;
        }

        _problems.Remove(path);
        _versions[path] = VersionOf(path) + 1;

        var job = new Job(path, id, _database.OnDisk(path), _database.SettingsFor(path, TexturePlatform.Desktop), Cache.ArtifactOf(id), generation, fresh ? null : Cache.Of(id), PackedOf(path));
        lock (_running)
        {
            _running.RemoveAll(task => task.IsCompleted);

            // Each import of a texture writes the same file: one started beside another may finish
            // first and be written over by the one before it, which the cache would then say is the
            // later one.
            Task before = _last.GetValueOrDefault(path) ?? Task.CompletedTask;
            Task task = before.ContinueWith(_ => Run(job), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            _last[path] = task;
            _running.Add(task);
        }
    }

    /// <summary>Whether a texture is importing.</summary>
    public bool IsImporting(string path) => _wanted.ContainsKey(path);

    /// <summary>
    /// The project's textures as a game built for <paramref name="platform"/> ships them, in that
    /// platform's cache folder: one for each, which a build for it and the inspector share, opened
    /// as it is first asked for. Interface thread; what it holds, any.
    /// </summary>
    public PlatformTextures For(TexturePlatform platform)
    {
        if (!_platforms.TryGetValue(platform, out PlatformTextures? held))
        {
            held = new PlatformTextures(platform);
            if (_home.Length > 0 && !held.Open(_home) && held.Problem is { } problem)
            {
                Log.Write(LogSeverity.Warning, Source, problem);
            }

            _platforms[platform] = held;
        }

        return held;
    }

    /// <summary>
    /// What <paramref name="platform"/> takes of a texture: the editor's own import where it ships
    /// that, as a desktop does; else its import for the platform where that is current; null where
    /// there is none yet.
    /// </summary>
    /// <param name="path">The texture, by its path under the asset root.</param>
    /// <param name="platform">The platform.</param>
    public CachedTexture? ImportedOn(string path, TexturePlatform platform)
    {
        if (Own(path, platform) is not { } own)
        {
            return Imported(path);
        }

        return For(platform).Current(own.Id, _database.OnDisk(path), own.Settings, own.Target, PackedOf(path));
    }

    /// <summary>Where <paramref name="platform"/>'s import of a texture is, its whole path, as <see cref="ImportedOn"/> finds it; null where there is none.</summary>
    public string? ArtifactOn(string path, TexturePlatform platform)
    {
        if (Own(path, platform) is not { } own)
        {
            return ArtifactOf(path);
        }

        PlatformTextures cache = For(platform);
        return cache.Root.Length > 0 && cache.Current(own.Id, _database.OnDisk(path), own.Settings, own.Target, PackedOf(path)) is not null ? cache.ArtifactOf(own.Id) : null;
    }

    /// <summary>Whether a texture is importing for <paramref name="platform"/>, for its inspector.</summary>
    public bool IsImportingOn(string path, TexturePlatform platform) => _platformWanted.Contains((path, platform));

    /// <summary>Why a texture's last import for <paramref name="platform"/> failed, or null.</summary>
    public string? ProblemOn(string path, TexturePlatform platform) => _platformProblems.GetValueOrDefault((path, platform));

    /// <summary>
    /// Imports a texture for <paramref name="platform"/> in the background, unless it ships the
    /// editor's import there, its import there is current, or one is under way: what its inspector
    /// asks as that platform's tab is shown, so the tab says what the platform takes before a game is
    /// built for it. What it makes is the build's too.
    /// </summary>
    /// <param name="path">The texture, by its path under the asset root.</param>
    /// <param name="platform">The platform.</param>
    /// <param name="fresh">Whether it is imported whatever its import there holds, rather than left where it is current, or was refused.</param>
    public void WantOn(string path, TexturePlatform platform, bool fresh = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        // Once refused, not tried again every frame its tab is shown: its settings applied again try again.
        if (Own(path, platform) is not { } own || _platformWanted.Contains((path, platform)) || (!fresh && _platformProblems.ContainsKey((path, platform))))
        {
            return;
        }

        PlatformTextures cache = For(platform);
        string source = _database.OnDisk(path);
        IReadOnlyList<PackedChannel>? packed = PackedOf(path);
        if (cache.Root.Length == 0 || !File.Exists(source) || (!fresh && cache.Current(own.Id, source, own.Settings, own.Target, packed) is not null))
        {
            return;
        }

        _platformWanted.Add((path, platform));
        _platformProblems.Remove((path, platform));
        lock (_running)
        {
            _running.RemoveAll(task => task.IsCompleted);
            _running.Add(Task.Run(async () =>
            {
                await _slots.WaitAsync().ConfigureAwait(false);
                try
                {
                    cache.Import(own.Id, path, source, own.Settings, own.Target, packed);
                    _platformLanded.Enqueue((path, platform, null));
                }
                catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException)
                {
                    _platformLanded.Enqueue((path, platform, error.Message));
                }
                finally
                {
                    _slots.Release();
                }
            }));
        }
    }

    /// <summary>A texture's import of its own for <paramref name="platform"/> - its identity, its settings there and what it is imported for - or null where the platform ships the editor's.</summary>
    private (AssetGuid Id, ImportSettings Settings, ImportTarget Target)? Own(string path, TexturePlatform platform)
    {
        AssetGuid id = _database.IdOf(path);
        ImportSettings said = _database.SettingsOf(path);
        TexturePlatforms platforms = _database.PlatformsOf(path);
        return id.Known && PlatformTextures.Needs(platform, said, platforms)
            ? (id, platforms.Apply(said, platform), platforms.TargetFor(platform))
            : null;
    }

    /// <summary>What went wrong importing a texture the last time it was tried, or null.</summary>
    public string? ProblemOf(string path) => _problems.GetValueOrDefault(path);

    /// <summary>What the cache holds of a texture, or null.</summary>
    public CachedTexture? Imported(string path) =>
        _database.IdOf(path) is { Known: true } id ? Cache.Of(id) : null;

    /// <summary>Where a texture's import is, its whole path, or null where there is none yet.</summary>
    public string? ArtifactOf(string path) =>
        _database.IdOf(path) is { Known: true } id && Cache.Root.Length > 0 && File.Exists(Cache.ArtifactOf(id))
            ? Cache.ArtifactOf(id)
            : null;

    /// <summary>A number that changes whenever a texture's import does, for a panel to see it has.</summary>
    public int VersionOf(string path) => _versions.GetValueOrDefault(path);

    /// <summary>Takes what imports have landed: records each, and tells the world. Interface thread, every frame.</summary>
    public void Pump()
    {
        while (_platformLanded.TryDequeue(out (string Path, TexturePlatform Platform, string? Problem) landed))
        {
            _platformWanted.Remove((landed.Path, landed.Platform));
            _versions[landed.Path] = VersionOf(landed.Path) + 1;
            if (landed.Problem is { } why)
            {
                _platformProblems[(landed.Path, landed.Platform)] = why;
                Log.Write(LogSeverity.Warning, Source, $"{landed.Path} could not be imported for {landed.Platform}: {why}");
            }
        }

        while (_landed.TryDequeue(out Landed? landed))
        {
            Job job = landed.Job;

            // Asked for again since: the later import is the one whose result counts.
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
                Log.Write(LogSeverity.Warning, Source, $"{job.Path} could not be imported, so its source is drawn: {problem}");
                continue;
            }

            Cache.Record(job.Id, landed.Entry!);
            if (Cache.Problem is { } trouble)
            {
                Log.Write(LogSeverity.Warning, Source, trouble);
            }

            _used.Remove(job.Path);
            Use(job.Path, job.Id, job.Settings);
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

    /// <summary>
    /// What an image's sprites are drawn by, as the world is told it and a build packs it: for an image
    /// of the Sprite type, its Pixels Per Unit at the size of its source as it was last imported, and
    /// where it is cut Multiple its slices, fitted to that - or as it was cut, before it is - those
    /// reaching past it left out; null for any other image.
    /// </summary>
    /// <param name="path">The image, by its path under the asset root.</param>
    public string? SheetOf(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (_database.SettingsOf(path).TextureType != ImportTextureType.Sprite)
        {
            return null;
        }

        SpriteSheet sheet = _database.SpritesOf(path);
        (int width, int height) = Imported(path)?.Made is { SourceWidth: > 0 } made
            ? ((int)made.SourceWidth, (int)made.SourceHeight)
            : (sheet.Width, sheet.Height);
        return sheet.EngineJson(width, height);
    }

    /// <summary>
    /// Tells the world an image's slices, as <see cref="SheetOf"/> gives them, unless it already has
    /// them: what the Sprite Editor's Apply, a change of the image's settings and its import landing
    /// each ask.
    /// </summary>
    /// <param name="path">The image, by its path under the asset root.</param>
    public void TellSheet(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        string? sheet = SheetOf(path);
        if (_sheets.TryGetValue(path, out string? told) ? told == sheet : sheet is null)
        {
            return;
        }

        _sheets[path] = sheet;
        _engine.Post(world =>
        {
            try
            {
                world.UseSpriteSheet(path, sheet);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{path}'s slices could not be used, so its sprites draw it whole: {refused.Message}");
            }
        });
    }

    /// <summary>Tells the world a texture's import, unless it already has it with these settings.</summary>
    private void Use(string path, AssetGuid id, ImportSettings settings)
    {
        TellSheet(path);
        if (_used.TryGetValue(path, out ImportSettings told) && told == settings)
        {
            return;
        }

        _used[path] = settings;
        string artifact = Cache.ArtifactOf(id);

        _engine.Post(world =>
        {
            try
            {
                world.UseImported(path, artifact, settings);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{path}'s import could not be read, so its source is drawn: {refused.Message}");
            }
        });
    }

    /// <summary>One import, on a thread of its own: its source hashed, and imported unless the cache holds it already.</summary>
    private async Task Run(Job job)
    {
        await _slots.WaitAsync().ConfigureAwait(false);
        try
        {
            Volatile.Write(ref _current, job.Path);

            var file = new FileInfo(job.Source);
            IReadOnlyList<CachedInput>? inputs = TextureCache.InputsNow(job.Packed);
            string hash = TextureCache.HashOf(job.Source, job.Packed);
            ImportedTexture made = job.Held is { } held && held.Hash == hash && held.Pixels == job.Settings.PixelSettings()
                && held.Importer == TextureImporter.Version && TextureCache.IsWhole(job.Artifact, job.Settings)
                ? held.Made
                : ImportFrom(job.Path, job.Source, job.Packed, job.Settings, ImportTarget.Desktop, job.Artifact);

            var entry = new CachedTexture(job.Path, file.Length, file.LastWriteTimeUtc, hash, job.Settings.PixelSettings(), TextureImporter.Version, made, Inputs: inputs);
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

    /// <summary>
    /// Imports a texture from its source: a packed texture's from the images its channels read, as
    /// they were resolved; any other's from its file. Any thread.
    /// </summary>
    /// <exception cref="IOException">A packed texture whose channels are not known: its file is no packed texture's.</exception>
    /// <exception cref="AbyssException">The source or an image of its cannot be read or decoded, or the import written.</exception>
    internal static ImportedTexture ImportFrom(string path, string source, IReadOnlyList<PackedChannel>? packed, ImportSettings settings, ImportTarget target, string artifact)
    {
        if (!PackedTextureFile.IsPacked(path))
        {
            return TextureImporter.Import(source, settings, target, artifact);
        }

        return packed is null
            ? throw new IOException($"it is no packed texture's file of version {PackedTextureFile.Format}")
            : TextureImporter.ImportPacked(packed, source, settings, target, artifact);
    }

    /// <summary>
    /// A packed texture's channels as they resolve now, each image by its whole path, as its import
    /// reads them; null for any other texture, or one whose file cannot be read. Interface thread, as
    /// the project's files are.
    /// </summary>
    /// <param name="path">The texture, by its path under the asset root.</param>
    public IReadOnlyList<PackedChannel>? PackedOf(string path)
    {
        if (!PackedTextureFile.IsPacked(path))
        {
            return null;
        }

        try
        {
            return PackedTextureFile.Read(File.ReadAllText(_database.OnDisk(path)))?.Resolved(_database);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private sealed record Job(string Path, AssetGuid Id, string Source, ImportSettings Settings, string Artifact, long Generation, CachedTexture? Held, IReadOnlyList<PackedChannel>? Packed);

    private sealed record Landed(Job Job, CachedTexture? Entry, string? Problem);
}
