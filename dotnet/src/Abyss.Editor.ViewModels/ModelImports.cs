using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Imports the project's models into its cache in the background, and tells the world of each as it
/// lands; see <see cref="ModelCache"/> and <see cref="ModelImporter"/>. <see cref="TextureImports"/>
/// for models.
/// </summary>
/// <remarks>
/// <para>
/// The editor stays usable while a model imports and draws nothing of it meanwhile, since a model is
/// never read from its source. When the import lands, the world is told
/// (<see cref="World.UseImportedModel"/>) and reads the meshes on the engine's IO threads, each under
/// its id. The status bar counts what is left, and the model's tile and Inspector show it importing.
/// </para>
/// <para>
/// Once an import lands, the model's prefab is made from the engine's description of its nodes,
/// materials and textures (<see cref="ModelPrefab"/>) and kept beside it for scenes that instance
/// the model, and the world is told of each texture the model carries under its path and label
/// (<c>models/crate.gltf#Textures/Planks</c>). Changing Preserve Hierarchy remakes only the prefab.
/// </para>
/// <para>
/// Up to half the processor's cores import at once, sharing only the folder with the texture
/// imports. A model asked for again while it imports (its settings applied again) is imported again
/// afterward, and only the last result is used.
/// </para>
/// <para>
/// A model whose sidecar ticks a package's baker (<see cref="Schedule.BakeInEditor"/>) is then baked:
/// once its import is current, the world runs each baker on its meshes in the background, and the
/// result is kept beside the import with the bakers' versions, so changing a tick or a baker's
/// version bakes it again.
/// </para>
/// <para>
/// Interface thread, except for the imports; results reach the interface at <see cref="Pump"/>.
/// </para>
/// </remarks>
public sealed class ModelImports
{
    private const string Source = "model";

    private readonly IEngineGateway _engine;
    private readonly SemaphoreSlim _slots = new(Math.Max(1, Environment.ProcessorCount / 2));
    private readonly ConcurrentQueue<Landed> _landed = new();
    private readonly Dictionary<string, long> _wanted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _versions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _problems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime Written, ModelDescription Read)> _descriptions = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Task> _running = [];

    /// <summary>Each model's latest import, which the next of it waits for; held under the lock on <see cref="_running"/>.</summary>
    private readonly Dictionary<string, Task> _last = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<Baked> _baked = new();
    private readonly Dictionary<string, Baking> _baking = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<BakerInfo> _bakers = [];
    private AssetDatabase _database = AssetDatabase.Empty;
    private Func<IReadOnlyList<string>> _models = () => [];
    private long _generation;
    private int _total;
    private int _done;
    private string? _current;

    /// <param name="engine">Where the world is told of each import.</param>
    public ModelImports(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>The cache the imports are kept in.</summary>
    public ModelCache Cache { get; } = new();

    /// <summary>
    /// What the status bar says while models import - <c>Importing 2 of 5 · crate.gltf</c> - and
    /// null when none are.
    /// </summary>
    public string? Status => _wanted.Count > 0
        ? $"Importing {Math.Min(_done + 1, _total)} of {_total} · {Path.GetFileName(Volatile.Read(ref _current) ?? _wanted.Keys.First())}"
        : _baking.Count > 0 ? $"Baking {Path.GetFileName(_baking.Keys.First())}" : null;

    /// <summary>Whether any model is importing, or being baked.</summary>
    public bool Busy => _wanted.Count > 0 || _baking.Count > 0;

    /// <summary>
    /// The bakers the game's and its packages' plugins registered, as the world says them: what a
    /// model ticked for one is baked by. Set as the capture says they changed, every model is looked
    /// at again: one ticked for a baker just come is baked, and one whose baker's version changed is
    /// baked again.
    /// </summary>
    public IReadOnlyList<BakerInfo> Bakers
    {
        get => _bakers;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.SequenceEqual(_bakers))
            {
                return;
            }

            _bakers = value;
            if (Cache.Root.Length == 0)
            {
                return;
            }

            foreach (string path in _models())
            {
                if (_database.IdOf(path) is { Known: true } id)
                {
                    Bake(path, id);
                }
            }
        }
    }

    /// <summary>How far along the models importing now are, from nothing to all of them.</summary>
    public float Progress => _total == 0 ? 0f : (float)_done / _total;

    /// <summary>
    /// Opens a project's cache and looks at every model in it: one current is told to the world,
    /// one not is imported.
    /// </summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which imports nothing.</param>
    /// <param name="database">The project's files, their identities and settings.</param>
    /// <param name="models">Every model under the assets, by its path there, as it is now.</param>
    public void Open(string home, AssetDatabase database, Func<IReadOnlyList<string>> models)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(models);

        _database = database;
        _models = models;
        _used.Clear();
        _problems.Clear();

        if (!Cache.Open(home) && Cache.Problem is { } problem)
        {
            Log.Write(LogSeverity.Warning, Source, problem);
        }

        Sync();
    }

    /// <summary>
    /// Looks at every model again, as the editor does when something on the disk changed: a source
    /// changed since its import is imported again, and a new one imported.
    /// </summary>
    public void Sync()
    {
        if (Cache.Root.Length == 0)
        {
            return;
        }

        foreach (string path in _models())
        {
            if (_wanted.ContainsKey(path))
            {
                continue;
            }

            AssetGuid id = _database.IdOf(path);
            if (!id.Known)
            {
                continue;
            }

            if (Cache.Current(id, _database.Located(path).Root, _database.SettingsOf(path), _database.ClipsOf(path), _database.MaterialsOf(path)) is { } held)
            {
                Use(path, id);
                Bake(path, id);
                FindAgain(path, id, held);
                continue;
            }

            Want(path);
        }
    }

    /// <summary>
    /// What a model's settings becoming <paramref name="settings"/> asks of its import: imported
    /// again, unless what changed changes none of its meshes - its prefab made again, where what
    /// changed is what its materials are drawn as, or its Preserve Hierarchy.
    /// </summary>
    /// <param name="path">The model, by its path under the asset root.</param>
    /// <param name="settings">Its settings now, written down.</param>
    public void Applied(string path, ImportSettings settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        AssetGuid id = _database.IdOf(path);
        if (Cache.Root.Length == 0 || !id.Known)
        {
            return;
        }

        if (!_wanted.ContainsKey(path) && Cache.Current(id, _database.Located(path).Root, settings, _database.ClipsOf(path), _database.MaterialsOf(path)) is not null)
        {
            Bake(path, id);
            return;
        }

        Want(path);
    }

    /// <summary>
    /// Bakes a model again as its sidecar ticks it now, where its import is current: what a tick a
    /// plugin asked for (<see cref="World.WantBaked"/>) does, once written down.
    /// </summary>
    /// <param name="path">The model, by its path under the asset root.</param>
    public void Rebake(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (Cache.Root.Length > 0 && !_wanted.ContainsKey(path) && _database.IdOf(path) is { Known: true } id)
        {
            Bake(path, id);
        }
    }

    /// <summary>Whether a model is being baked.</summary>
    public bool IsBaking(string path) => _baking.ContainsKey(path);

    /// <summary>
    /// What the cache holds baked of a model: each baker's name and the file it made beside the
    /// import, for the build to pack; none for a model baked by none.
    /// </summary>
    public IReadOnlyList<(string Baker, string File)> BakesOf(string path)
    {
        if (Imported(path) is not { Baked.Length: > 0 } held || ArtifactOf(path) is not { } artifact)
        {
            return [];
        }

        return [.. BakedNames(held.Baked)
            .Select(baker => (baker, ModelImporter.BakedOf(artifact, baker)))
            .Where(baked => File.Exists(baked.Item2))];
    }

    /// <summary>Imports a model, after any import of it already under way.</summary>
    /// <param name="path">The model, by its path under the asset root.</param>
    /// <param name="fresh">
    /// Whether it is imported from its file whatever its import holds - Reimport - rather than kept
    /// where its file and settings are what its import was made from.
    /// </param>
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

        // A package's model is read in its package's folder, by its path there.
        (string root, string inside) = _database.Located(path);
        var job = new Job(path, id, root, inside, _database.SettingsOf(path), _database.ClipsOf(path), Cache.ArtifactOf(id), generation, fresh ? null : Cache.Of(id));
        lock (_running)
        {
            _running.RemoveAll(task => task.IsCompleted);

            // Each import of a model writes the same files: one started beside another may finish
            // first and be written over by the one before it, which the cache would then say is the
            // later one.
            Task before = _last.GetValueOrDefault(path) ?? Task.CompletedTask;
            Task task = before.ContinueWith(_ => Run(job), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            _last[path] = task;
            _running.Add(task);
        }
    }

    /// <summary>Whether a model is importing.</summary>
    public bool IsImporting(string path) => _wanted.ContainsKey(path);

    /// <summary>What went wrong importing a model the last time it was tried, or null.</summary>
    public string? ProblemOf(string path) => _problems.GetValueOrDefault(path);

    /// <summary>What the cache holds of a model, or null.</summary>
    public CachedModel? Imported(string path) =>
        _database.IdOf(path) is { Known: true } id ? Cache.Of(id) : null;

    /// <summary>What a model's import says of it - its nodes, their paths, its clips - or null where it has none yet or it cannot be read; read again only once its file is written again.</summary>
    public ModelDescription? DescriptionOf(string path)
    {
        if (ArtifactOf(path) is not { } artifact)
        {
            return null;
        }

        string file = ModelImporter.DescriptionOf(artifact);
        try
        {
            DateTime written = File.GetLastWriteTimeUtc(file);
            if (_descriptions.TryGetValue(path, out (DateTime Written, ModelDescription Read) known) && known.Written == written)
            {
                return known.Read;
            }

            ModelDescription read = ModelDescription.Read(file);
            _descriptions[path] = (written, read);
            return read;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or System.Text.Json.JsonException or AbyssException)
        {
            return null;
        }
    }

    /// <summary>Where a model's import is, its whole path, or null where there is none yet.</summary>
    public string? ArtifactOf(string path) =>
        _database.IdOf(path) is { Known: true } id && Cache.Root.Length > 0 && File.Exists(Cache.ArtifactOf(id))
            ? Cache.ArtifactOf(id)
            : null;

    /// <summary>
    /// Raised on the interface thread when a model's prefab has been made, by the model's identity:
    /// what brings the instances already in a scene up to date with it.
    /// </summary>
    public event Action<AssetGuid>? PrefabMade;

    /// <summary>A number that changes whenever a model's import does, for a panel to see it has.</summary>
    public int VersionOf(string path) => _versions.GetValueOrDefault(path);

    /// <summary>Takes what imports have landed: records each, and tells the world. Interface thread, every frame.</summary>
    public void Pump()
    {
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
                Log.Write(LogSeverity.Warning, Source, $"{job.Path} could not be imported, so it is drawn as it was imported before, if it was: {problem}");
                continue;
            }

            ModelDescription? described = Described(job.Path, job.Id);
            MaterialRemap materials = _database.MaterialsOf(job.Path);
            bool prefab = described is not null && MakePrefab(job.Path, job.Id, job.Settings, described, materials);
            Cache.Record(job.Id, landed.Entry! with
            {
                Prefab = prefab ? ModelPrefab.Version : 0,
                Scene = prefab ? SceneDocument.CurrentVersion : 0,
                Materials = materials.ToJson(),
                Baked = landed.Imported ? string.Empty : job.Held?.Baked ?? string.Empty,
                Unfound = prefab ? UnfoundOf(described!) : string.Empty,
            });
            if (prefab)
            {
                PrefabMade?.Invoke(job.Id);
            }

            if (Cache.Problem is { } trouble)
            {
                Log.Write(LogSeverity.Warning, Source, trouble);
            }

            if (landed.Entry!.Made.WithoutTangents > 0)
            {
                Log.Write(
                    LogSeverity.Info,
                    Source,
                    $"{job.Path}: {landed.Entry.Made.WithoutTangents} of its meshes have no texture coordinates, so no tangents: a normal map draws flat on them");
            }

            if (landed.Imported && described is not null)
            {
                foreach (ModelTexture texture in described.Textures)
                {
                    if (texture.Problem is { } why)
                    {
                        Log.Write(LogSeverity.Warning, Source, $"{job.Path}: {why}, so it is drawn without it");
                    }
                }
            }

            _used.Remove(job.Path);
            Use(job.Path, job.Id, described);
            Bake(job.Path, job.Id);
        }

        while (_baked.TryDequeue(out Baked? baked))
        {
            TakeBaked(baked);
        }
    }

    /// <summary>
    /// Waits for every import under way to land, for <see cref="Pump"/> to take: what a test does,
    /// and what the editor closing does, so no import is left half-written.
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
    /// Tells the world a model's import and each texture it carries, unless it has been told since
    /// it was last made.
    /// </summary>
    /// <param name="path">The model, by its path under the asset root.</param>
    /// <param name="id">Its identity.</param>
    /// <param name="described">What its import says of it, if it has been read already.</param>
    private void Use(string path, AssetGuid id, ModelDescription? described = null)
    {
        if (!_used.Add(path))
        {
            return;
        }

        string artifact = Cache.ArtifactOf(id);
        described ??= Described(path, id);
        NameParts(path, described);
        List<(string Path, string Artifact, ImportSettings Settings)> textures = [];
        IReadOnlyList<ModelTexture> carried = described?.Textures ?? [];
        for (int at = 0; at < carried.Count; at++)
        {
            ModelTexture texture = carried[at];
            if (texture.File is null && texture.Problem is null)
            {
                textures.Add(($"{path}#{texture.Label}", ModelImporter.TextureOf(artifact, at), texture.Settings));
            }
        }

        _engine.Post(world =>
        {
            try
            {
                world.UseImportedModel(path, artifact);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{path}'s import could not be read, so it is not drawn: {refused.Message}");
            }

            foreach ((string texture, string imported, ImportSettings settings) in textures)
            {
                try
                {
                    world.UseImported(texture, imported, settings);
                }
                catch (AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, Source, $"{texture}'s import could not be read, so the model's own is drawn: {refused.Message}");
                }
            }
        });
    }

    /// <summary>
    /// Bakes a model whose import is current by each baker its sidecar ticks it for whose bake is not
    /// what it would make now: none, or one made by another version. A ticked baker no plugin has
    /// registered - the game not built yet - leaves what it made as it is; what a baker no longer
    /// ticked made is let go of.
    /// </summary>
    private void Bake(string path, AssetGuid id)
    {
        if (_wanted.ContainsKey(path) || Cache.Of(id) is not { } held)
        {
            return;
        }

        IReadOnlyList<string> ticked = _database.BakesOf(path);
        string artifact = Cache.ArtifactOf(id);
        Dictionary<string, string> was = BakedVersions(held.Baked);
        List<BakerInfo> kept = [];
        List<BakerInfo> due = [];
        foreach (string name in ticked)
        {
            bool there = was.TryGetValue(name, out string? version) && File.Exists(ModelImporter.BakedOf(artifact, name));
            if (_bakers.FirstOrDefault(baker => baker.Name == name) is not { } baker)
            {
                if (there)
                {
                    kept.Add(new BakerInfo(name, name, version!));
                }
            }
            else if (there && version == baker.Version)
            {
                kept.Add(baker);
            }
            else
            {
                due.Add(baker);
            }
        }

        // What a baker no longer ticked made goes with its tick.
        foreach (string stale in was.Keys.Where(name => !ticked.Contains(name, StringComparer.Ordinal)))
        {
            TryDelete(ModelImporter.BakedOf(artifact, stale));
        }

        if (due.Count == 0)
        {
            _baking.Remove(path);
            string record = ModelCache.BakedKey(kept);
            if (record != held.Baked)
            {
                Cache.Record(id, held with { Baked = record });
                _versions[path] = VersionOf(path) + 1;
                _engine.Post(world => world.ForgetBaked(path));
            }

            return;
        }

        string key = ModelCache.BakedKey([.. kept, .. due]);
        if (_baking.TryGetValue(path, out Baking? under) && under.Key == key)
        {
            return;
        }

        long generation = ++_generation;
        _baking[path] = new Baking(generation, key, kept);
        _versions[path] = VersionOf(path) + 1;
        string[] names = [.. due.Select(baker => baker.Name)];
        _engine.Post(world =>
        {
            Task baking = world.BakeModel(artifact, names, landed => _baked.Enqueue(new Baked(path, id, generation, landed)));
            lock (_running)
            {
                _running.RemoveAll(task => task.IsCompleted);
                _running.Add(baking);
            }
        });
    }

    /// <summary>A model's bakes landed: recorded with the versions that made them, beside what was kept, what went wrong said, and the world told to read them again.</summary>
    private void TakeBaked(Baked baked)
    {
        if (!_baking.TryGetValue(baked.Path, out Baking? under) || under.Generation != baked.Generation)
        {
            return;
        }

        _baking.Remove(baked.Path);
        _versions[baked.Path] = VersionOf(baked.Path) + 1;
        foreach (BakedBy failed in baked.Landed.Bakers.Where(by => by.Problem is not null))
        {
            Log.Write(LogSeverity.Warning, Source, $"{baked.Path} could not be baked by {failed.Baker}, so what it makes is worked out as the game plays: {failed.Problem}");
        }

        if (Cache.Of(baked.Id) is { } held)
        {
            IEnumerable<BakerInfo> made = baked.Landed.Bakers.Where(by => by.Problem is null).Select(by => new BakerInfo(by.Baker, by.Baker, by.Version));
            Cache.Record(baked.Id, held with { Baked = ModelCache.BakedKey([.. under.Kept, .. made]) });
        }

        _engine.Post(world => world.ForgetBaked(baked.Path));
    }

    /// <summary>The version each baker a record says baked a model baked it as, by the baker's name.</summary>
    private static Dictionary<string, string> BakedVersions(string key)
    {
        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in key.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Split('\t', 2);
            versions[parts[0]] = parts.Length > 1 ? parts[1] : string.Empty;
        }

        return versions;
    }

    /// <summary>The names of the bakers a record says baked a model.</summary>
    private static IEnumerable<string> BakedNames(string key) => BakedVersions(key).Keys;

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Left where it is: what is not ticked is never packed.
        }
    }

    /// <summary>What a model's import says of its nodes, materials and textures, or null, said in the log, where it cannot be read.</summary>
    private ModelDescription? Described(string path, AssetGuid id)
    {
        try
        {
            return ModelDescription.Read(ModelImporter.DescriptionOf(Cache.ArtifactOf(id))).WithImagesFound(path, _database);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{path}'s description could not be read, so it has no prefab: {error.Message}");
            return null;
        }
    }

    /// <summary>
    /// Keeps a model's clips and its meshes' parts by name in its sidecar, for the keys the build
    /// writes of them, which it cannot read from the model: as it is used, whether its import just
    /// landed or was in the cache already, so a project imported before is named too. Written only
    /// where they changed.
    /// </summary>
    private void NameParts(string path, ModelDescription? described)
    {
        if (described is not null && !_database.SetModelNames(path, [.. described.Clips.Select(clip => clip.Name)], [.. described.Meshes.SelectMany(mesh => mesh.Primitives).Select(part => part.Label)], MaterialSlotName.Of(described), BlendShapeName.Of(described)))
        {
            Log.Write(LogSeverity.Warning, Source, $"{path}'s clips, meshes and materials could not be named in its sidecar, so the build writes no keys for them");
        }
    }

    /// <summary>
    /// Makes a model's prefab of what its import says, each material given a file drawn as that file
    /// where it is now, and keeps it beside the import, written whole; whether it was.
    /// </summary>
    private bool MakePrefab(string path, AssetGuid id, ImportSettings settings, ModelDescription described, MaterialRemap materials)
    {
        var notes = new List<string>();
        RemappedMaterial? Remapped(string name) =>
            materials.Of(name) is { } file ? file with { Path = _database.Resolve(file.Guid, file.Path) ?? file.Path } : null;
        SceneDocument prefab = ModelPrefab.Build(described, path, id, settings.KeepsHierarchy, _database.IdOf, notes, Remapped, settings.CastsShadows, settings.ReceivesShadows);
        foreach (string note in notes)
        {
            Log.Write(LogSeverity.Warning, Source, note);
        }

        string file = ModelImporter.PrefabOf(Cache.ArtifactOf(id));
        string partial = file + ".partial";
        try
        {
            using (var stream = new FileStream(partial, FileMode.Create, FileAccess.Write))
            {
                SceneJson.Write(prefab, stream);
            }

            File.Move(partial, file, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{path}'s prefab could not be written, so it cannot be instanced: {error.Message}");
            return false;
        }
    }

    /// <summary>
    /// Makes a model's prefab again where an image it was made without is in the project now, put
    /// there after the model was imported: its instances drawn with it at once. Where the image is
    /// one its import packs a map from, the model is imported again instead.
    /// </summary>
    private void FindAgain(string path, AssetGuid id, CachedModel held)
    {
        if (held.Unfound.Length == 0
            || !held.Unfound.Split('\n').Any(file => ModelImages.Find(_database, path, file) is not null))
        {
            return;
        }

        // Its source unchanged, so made again whatever the cache holds.
        if (MapFoundOf(path, id))
        {
            Want(path, fresh: true);
            return;
        }

        if (Described(path, id) is not { } described)
        {
            return;
        }

        if (MakePrefab(path, id, _database.SettingsOf(path), described, _database.MaterialsOf(path)))
        {
            Cache.Record(id, held with { Unfound = UnfoundOf(described) });
            PrefabMade?.Invoke(id);
        }
    }

    /// <summary>Whether an image a model's import packs a map from, which it could not find, is in the project now.</summary>
    private bool MapFoundOf(string path, AssetGuid id)
    {
        ModelDescription read;
        try
        {
            read = ModelDescription.Read(ModelImporter.DescriptionOf(Cache.ArtifactOf(id)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            return false;
        }

        return read.Textures.SelectMany(texture => texture.PackedFrom).Distinct().Any(from =>
            from >= 0 && from < read.Textures.Count
            && read.Textures[from] is { File: { } file, Problem: not null }
            && ModelImages.Find(_database, path, file) is not null);
    }

    /// <summary>The images a model names that are not in the project, as it names them, a line each; empty for none.</summary>
    private static string UnfoundOf(ModelDescription described) =>
        string.Join('\n', described.Textures.Where(texture => texture.File is not null && texture.Problem is not null).Select(texture => texture.File));

    /// <summary>One import, on a thread of its own: its source and what it reads beside it hashed, and imported unless the cache holds it already.</summary>
    private async Task Run(Job job)
    {
        await _slots.WaitAsync().ConfigureAwait(false);
        try
        {
            Volatile.Write(ref _current, job.Path);

            IReadOnlyList<string> beside = ModelCache.BesideOf(job.Root, job.Inside);
            string hash = ModelCache.HashOf(job.Root, job.Inside, beside);
            ImportSettings meshes = job.Settings.MeshSettings();
            bool kept = job.Held is { } held && held.Hash == hash
                && held.Imports(job.Settings, job.Clips, File.Exists(ModelImporter.AnimationOf(job.Artifact)))
                && held.Importer == ModelImporter.Version && File.Exists(job.Artifact)
                && File.Exists(ModelImporter.DescriptionOf(job.Artifact))
                && ModelCache.PackedUnchanged(job.Root, held);
            ImportedModel made = kept
                ? job.Held!.Made
                : ModelImporter.Import(ModelCache.OnDisk(job.Root, job.Inside), job.Settings, job.Artifact, job.Clips, job.Root);
            IReadOnlyList<CachedBeside> packed = kept ? job.Held!.Packed ?? [] : ModelCache.PackedOf(job.Root, job.Inside, job.Artifact);

            var source = new FileInfo(ModelCache.OnDisk(job.Root, job.Inside));
            var entry = new CachedModel(
                job.Inside,
                source.Length,
                source.LastWriteTimeUtc,
                [.. beside.Select(path => new FileInfo(ModelCache.OnDisk(job.Root, path))).Zip(beside, (file, path) => new CachedBeside(path, file.Length, file.LastWriteTimeUtc))],
                hash,
                meshes,
                ModelImporter.Version,
                made,
                job.Settings.KeepsHierarchy,
                Clips: job.Clips.ToJson() ?? string.Empty,
                CastsShadows: job.Settings.CastsShadows,
                ReceivesShadows: job.Settings.ReceivesShadows,
                Packed: packed);
            _landed.Enqueue(new Landed(job, entry, null, !kept));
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

    // Inside: its path in Root, a package's model's without its id.
    private sealed record Job(string Path, AssetGuid Id, string Root, string Inside, ImportSettings Settings, ClipSettings Clips, string Artifact, long Generation, CachedModel? Held);

    /// <summary>A model's bakes landed, for <see cref="Pump"/> to take: the model, the bake asked for, and what it made.</summary>
    private sealed record Baked(string Path, AssetGuid Id, long Generation, BakeLanded Landed);

    /// <summary>A model being baked: the bake asked for, what it will record, and what bakes of it are kept as they are.</summary>
    private sealed record Baking(long Generation, string Key, IReadOnlyList<BakerInfo> Kept);

    /// <summary>One import landed, for <see cref="Pump"/> to take.</summary>
    /// <param name="Job">What was asked.</param>
    /// <param name="Entry">What the cache records of it, or null where it failed.</param>
    /// <param name="Problem">Why it failed, or null.</param>
    /// <param name="Imported">Whether the meshes were imported, rather than kept from an import already made.</param>
    private sealed record Landed(Job Job, CachedModel? Entry, string? Problem, bool Imported = false);
}
