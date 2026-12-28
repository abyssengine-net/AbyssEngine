using System.Numerics;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A prefab a game loaded to make instances of: a hand-made <c>.prefab</c> or a model's, by the
/// path it was loaded by. See <see cref="World.LoadPrefab(string)"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>A number, as a mesh's id is</b>, so a component or a resource can keep it: its kind in the top
/// byte, its number among prefabs below, and zero for none. Loading the same prefab again gives the
/// same id, held once more; each load is given back with <see cref="World.Release(PrefabId)"/>.
/// </para>
/// </remarks>
/// <param name="Value">The id: its kind in the top byte, its number among prefabs below.</param>
[ProcessLocal]
public readonly record struct PrefabId(ulong Value)
{
    /// <summary>No prefab.</summary>
    public static PrefabId None => default;

    /// <summary>Whether this names no prefab.</summary>
    public bool IsNone => Value == 0;

    /// <summary>The id as a person reads it: <c>prefab 3</c>.</summary>
    public override string ToString() => Assets.Describe(Value);
}

public sealed partial class World
{
    private PrefabLoads? _prefabs;

    /// <summary>The prefabs loaded, if any ever was: what a buffer applying asks before looking for instances waiting.</summary>
    internal PrefabLoads? PrefabsIfAny => _prefabs;

    /// <summary>The prefabs this world's game loaded, and the instances waiting for them.</summary>
    internal PrefabLoads Prefabs
    {
        get
        {
            ThrowIfDisposed();
            lock (_assets)
            {
                return _prefabs ??= new PrefabLoads(this);
            }
        }
    }

    /// <summary>
    /// Starts loading a prefab to instantiate: a <c>.prefab</c> under the assets, or a model
    /// (<c>models/pyramid.gltf</c>) whose import made a prefab. It is read off the frame with the meshes,
    /// materials and images it is drawn with, so an instance is drawn complete from its first frame.
    /// </summary>
    /// <remarks>
    /// Loading the same prefab again returns the same id, held once more, as for a mesh path: release each
    /// load with <see cref="Release(PrefabId)"/>, and the prefab and what it is drawn with go once the last
    /// load is released and the last pending instance is built. <see cref="StateOf(PrefabId)"/> reports
    /// progress. It comes from the pack a built game plays from when the pack has it, and otherwise from
    /// the folders beside it (a model's prefab from the editor's cache).
    /// </remarks>
    /// <param name="path">The prefab or model, under the assets.</param>
    public PrefabId LoadPrefab(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Prefabs.Load(Reachable(path.Replace('\\', '/')), AssetGuid.None);
    }

    /// <summary>Starts loading a prefab by its identity, which finds it wherever it has been moved. See <see cref="LoadPrefab(string)"/>.</summary>
    /// <param name="prefab">The prefab's or the model's identity.</param>
    public PrefabId LoadPrefab(AssetGuid prefab)
    {
        if (!prefab.Known)
        {
            throw new ArgumentException("no prefab is named by no identity", nameof(prefab));
        }

        return Prefabs.Load(null, prefab);
    }

    /// <summary>Starts loading the prefab a component names. See <see cref="LoadPrefab(string)"/>.</summary>
    /// <param name="prefab">What the component holds: a prefab's or a model's identity.</param>
    /// <exception cref="ArgumentException">It names no prefab.</exception>
    public PrefabId LoadPrefab(PrefabRef prefab)
    {
        if (prefab.IsNone)
        {
            throw new ArgumentException("the reference names no prefab: nothing was put in its slot", nameof(prefab));
        }

        return Prefabs.Load(null, prefab.Id);
    }

    /// <summary>
    /// Starts loading every addressable prefab and model with a label - in order of their paths - each
    /// held as <see cref="LoadPrefab(string)"/> holds one, and each given back with
    /// <see cref="Release(PrefabId)"/>.
    /// </summary>
    /// <remarks>
    /// A label is given in a file's inspector, under its address; what else has the label - a texture,
    /// a material - is not a prefab, and is left out.
    /// </remarks>
    /// <param name="label">The label, matched exactly.</param>
    /// <returns>The prefabs, none for a label no prefab has.</returns>
    public IReadOnlyList<PrefabId> LoadPrefabs(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);

        return [.. Labeled(label)
            .Where(path => path.EndsWith(SceneFile.PrefabExtension, StringComparison.OrdinalIgnoreCase) || ModelImporter.IsModel(path))
            .Select(path => Prefabs.Load(path, AssetGuid.None))];
    }

    /// <summary>Starts loading every addressable prefab and model carrying a label, by the name the build wrote for it - <c>Labels.Enemies</c>; see <see cref="LoadPrefabs(string)"/>.</summary>
    /// <param name="label">The label.</param>
    public IReadOnlyList<PrefabId> LoadPrefabs(LabelName label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return LoadPrefabs(label.Name);
    }

    /// <summary>Starts loading a prefab or a model by its key - <c>Addresses.Pyramid</c> - found by its identity wherever it is, then by its address; see <see cref="LoadPrefab(string)"/>.</summary>
    /// <param name="prefab">The key the build wrote for an addressable prefab or model.</param>
    public PrefabId LoadPrefab(PrefabAddress prefab) => LoadPrefab(PathOf(prefab));

    /// <summary>
    /// How far a prefab's load is: <see cref="AssetState.Loading"/> until it and what it is drawn
    /// with are here, <see cref="AssetState.Loaded"/>, <see cref="AssetState.Failed"/> when it
    /// cannot be read - the log says why - and <see cref="AssetState.Unloaded"/> once every load of
    /// it is given back.
    /// </summary>
    public AssetState StateOf(PrefabId prefab) => Prefabs.StateOf(prefab);

    /// <summary>
    /// Gives back one load of a prefab. With the last - and once every instance waiting for it is
    /// built - the prefab goes, and what it is drawn with goes as the instances made of it do.
    /// </summary>
    /// <exception cref="InvalidOperationException">Every load of it was given back already, or it was never loaded.</exception>
    public void Release(PrefabId prefab) => Prefabs.Release(prefab);

    /// <summary>
    /// Instantiates a prefab now, between frames, and returns its top entity: at
    /// <paramref name="position"/> with <paramref name="rotation"/>, relative to <paramref name="parent"/>
    /// when given, at the prefab's scale. A prefab still loading is instantiated once loaded, and the
    /// entity exists from then.
    /// </summary>
    /// <remarks>
    /// Systems use <see cref="CommandBuffer.Instantiate"/>; this is for code between frames, where the
    /// caller has the world to itself. Despawning the returned entity despawns the whole instance.
    /// </remarks>
    /// <param name="prefab">A prefab loaded or loading, and not released.</param>
    /// <param name="position">Its position, relative to its parent if it has one.</param>
    /// <param name="rotation">Its rotation, relative to its parent if it has one.</param>
    /// <param name="parent">Its parent; zero for none.</param>
    /// <param name="scene">The scene it belongs to and is unloaded with; <see cref="SceneId.None"/> for none.</param>
    /// <exception cref="InvalidOperationException">The prefab was released, or never loaded.</exception>
    public ulong Instantiate(PrefabId prefab, Vector3 position, Quaternion rotation, ulong parent = 0, SceneId scene = default)
    {
        PrefabLoads prefabs = Prefabs;
        var ask = new InstanceAsk(prefabs.Reserve(prefab), prefab, position, rotation, parent, scene);
        prefabs.Ask(ask);
        return ask.Root;
    }
}

/// <summary>
/// An instance asked for: the entity reserved for its top, the prefab, and where it goes; or, <paramref name="Again"/>, one
/// built before, to be placed again where it goes (<see cref="GameNetwork.Spawn"/>).
/// </summary>
internal readonly record struct InstanceAsk(ulong Root, PrefabId Prefab, Vector3 Position, Quaternion Rotation, ulong Parent, SceneId Scene, bool Again = false);

/// <summary>
/// The prefabs a game loaded, each read off the frame and held for as many loads as were requested,
/// and the instances requested of each, built once it has loaded. See
/// <see cref="World.LoadPrefab(string)"/>.
/// </summary>
/// <remarks>
/// <para>
/// Prefabs are read as scene files are: from the pack a built game plays from when it has them (a
/// hand-made prefab by path, a model's beside its mesh, <c>models/pyramid.gltf#Prefab</c>), otherwise
/// from the folders through a <see cref="PrefabFolder"/> of its own, with every prefab it instances.
/// What it is drawn with is loaded next and held while the prefab is.
/// </para>
/// <para>
/// An instance is built as a scene is, all at once, from the pack's image or from a one-entity
/// document naming the prefab, as the editor makes one: its top at the entity reserved when it was
/// requested, then parented and placed. A build releases what it loaded once the instance holds it;
/// the prefab's own load keeps it for the next.
/// </para>
/// <para>
/// Loads, states and releases are safe from parallel systems; building (requesting an instance,
/// <see cref="Step"/>) belongs to the engine thread, between frames.
/// </para>
/// </remarks>
internal sealed class PrefabLoads
{
    /// <summary>The kind in a prefab id's top byte: after the engine's own kinds of asset.</summary>
    internal const ulong Kind = 6UL << 56;

    private const string Source = "prefab";

    private readonly World _world;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong, Entry> _byId = [];
    private readonly List<InstanceAsk> _waiting = [];

    // What a step works through, kept from step to step: a step runs every frame once a game has
    // loaded a prefab, and makes no garbage.
    private readonly List<Entry> _stepEntries = [];
    private readonly List<InstanceAsk> _ready = [];
    private ulong _next;

    internal PrefabLoads(World world) => _world = world;

    private sealed class Entry(PrefabId id, string key, string? path, AssetGuid guid)
    {
        public PrefabId Id { get; } = id;

        public string Key { get; } = key;

        public string? Path { get; } = path;

        public AssetGuid Guid { get; } = guid;

        /// <summary>The loads given out and not given back, and the instances waiting for it.</summary>
        public int Holds { get; set; } = 1;

        public AssetState State { get; set; } = AssetState.Loading;

        /// <summary>What was read: a <see cref="SceneImage"/>, or a <see cref="Read"/> from the folders.</summary>
        public Task<object>? Reading { get; set; }

        public object? Read { get; set; }

        /// <summary>What it is drawn with, loaded for it and held while it is.</summary>
        public List<ulong> Held { get; } = [];

        /// <summary>Its image's components as the world has them, found as its first instance was built, for the rest to take.</summary>
        public SceneFile.ImageComponents? Components { get; set; }
    }

    /// <summary>
    /// A prefab read from the folders: where the rest is read from, its document instanced and
    /// expanded, and its image, which its instances are built from as a built game's are from its
    /// pack: written once, as the first is built, rather than its document expanded and planned
    /// again for each one.
    /// </summary>
    private sealed class Folder(PrefabFolder source, SceneDocument expanded)
    {
        public PrefabFolder Source { get; } = source;

        public SceneDocument Expanded { get; } = expanded;

        public SceneImage? Image { get; set; }
    }

    /// <summary>Loads a prefab, or holds one loaded already once more.</summary>
    public PrefabId Load(string? path, AssetGuid guid)
    {
        AssetDatabase database = _world.SceneLoader.Database;

        // By identity, the folders' first and then a pack's catalog, which is all a built game has
        // to find one by; and by the path where neither knows it.
        string? where = (guid.Known ? _world.PathOf(guid) : null) ?? path;
        string key = where ?? guid.ToString();

        Entry entry;
        lock (_gate)
        {
            if (_byKey.TryGetValue(key, out Entry? found))
            {
                found.Holds++;
                return found.Id;
            }

            AssetGuid id = guid.Known ? guid : where is null ? AssetGuid.None : database.IdOf(where);
            entry = new Entry(new PrefabId(Kind | ++_next), key, where, id);
            _byKey[key] = entry;
            _byId[entry.Id.Value] = entry;
        }

        Begin(entry, database);
        return entry.Id;
    }

    /// <summary>How far a prefab's load is; <see cref="AssetState.Unloaded"/> for one given back, or never loaded.</summary>
    public AssetState StateOf(PrefabId prefab)
    {
        lock (_gate)
        {
            return _byId.TryGetValue(prefab.Value, out Entry? entry) ? entry.State : AssetState.Unloaded;
        }
    }

    /// <summary>A prefab's identity, which a server's copies of its instances are built by; none for one given back, or never loaded.</summary>
    public AssetGuid GuidOf(PrefabId prefab)
    {
        lock (_gate)
        {
            return _byId.TryGetValue(prefab.Value, out Entry? entry) ? entry.Guid : AssetGuid.None;
        }
    }

    /// <summary>Places again an instance built before, where <paramref name="ask"/> says, its scale as it is; nothing where it is not built yet.</summary>
    public void PlaceAgain(InstanceAsk ask) => Place(ask);

    /// <summary>Gives back one load; with the last, and no instance waiting, the prefab goes.</summary>
    public void Release(PrefabId prefab)
    {
        Entry entry;
        lock (_gate)
        {
            if (!_byId.TryGetValue(prefab.Value, out Entry? found))
            {
                throw new InvalidOperationException($"{prefab} was given back already, or never loaded");
            }

            entry = found;
        }

        Unhold(entry);
    }

    /// <summary>
    /// Reserves the entity an instance's top will be, and holds the prefab for the instance until it
    /// is built. Safe from systems running in parallel.
    /// </summary>
    public ulong Reserve(PrefabId prefab)
    {
        lock (_gate)
        {
            if (!_byId.TryGetValue(prefab.Value, out Entry? entry))
            {
                throw new InvalidOperationException($"{prefab} was given back, or never loaded, so nothing can be made of it");
            }

            entry.Holds++;
        }

        Span<ulong> root = stackalloc ulong[1];
        _world.ReserveEntities(root);
        return root[0];
    }

    /// <summary>An instance asked for, as a command applies or between frames: built now if its prefab has loaded, and once it has otherwise.</summary>
    public void Ask(InstanceAsk ask)
    {
        Entry? entry;
        lock (_gate)
        {
            _byId.TryGetValue(ask.Prefab.Value, out entry);
            if (entry is { State: AssetState.Loading })
            {
                _waiting.Add(ask);
                return;
            }
        }

        if (entry is not null)
        {
            Build(entry, ask);
        }
    }

    /// <summary>Takes back an instance that will not be built - its buffer was cleared - and its hold of the prefab.</summary>
    public void Abandon(InstanceAsk ask)
    {
        _world.ReleaseEntities([ask.Root]);
        Entry? entry;
        lock (_gate)
        {
            _byId.TryGetValue(ask.Prefab.Value, out entry);
        }

        if (entry is not null)
        {
            Unhold(entry);
        }
    }

    /// <summary>Instances still waiting whose tops were despawned before they were built: never built, and their holds given back.</summary>
    public void Cancel(ReadOnlySpan<ulong> despawned)
    {
        if (despawned.IsEmpty)
        {
            return;
        }

        var gone = new HashSet<ulong>(despawned.ToArray());
        List<InstanceAsk> canceled;
        lock (_gate)
        {
            canceled = _waiting.FindAll(ask => gone.Contains(ask.Root));
            _waiting.RemoveAll(ask => gone.Contains(ask.Root));
        }

        foreach (InstanceAsk ask in canceled)
        {
            Abandon(ask);
        }
    }

    /// <summary>
    /// Moves every load along - what was read taken in and what it is drawn with loaded, what has
    /// arrived said to have - and builds the instances waiting for a prefab that has. The engine
    /// thread's, between frames.
    /// </summary>
    public void Step()
    {
        lock (_gate)
        {
            if (_byId.Count == 0)
            {
                return;
            }

            _stepEntries.AddRange(_byId.Values);
        }

        try
        {
            foreach (Entry entry in _stepEntries)
            {
                if (entry.State != AssetState.Loading)
                {
                    continue;
                }

                if (entry.Read is null)
                {
                    if (entry.Reading is not { IsCompleted: true } reading)
                    {
                        continue;
                    }

                    try
                    {
                        entry.Read = reading.Result;
                    }
                    catch (AggregateException failed)
                    {
                        Fail(entry, failed.InnerException?.Message ?? failed.Message);
                        continue;
                    }

                    Preload(entry);
                }

                if (Arrived(entry.Held))
                {
                    lock (_gate)
                    {
                        entry.State = AssetState.Loaded;
                    }
                }
            }

            // The instances whose prefab has loaded, failed or gone, taken out in the order they were asked.
            lock (_gate)
            {
                int kept = 0;
                for (int at = 0; at < _waiting.Count; at++)
                {
                    InstanceAsk ask = _waiting[at];
                    if (!_byId.TryGetValue(ask.Prefab.Value, out Entry? entry) || entry.State != AssetState.Loading)
                    {
                        _ready.Add(ask);
                    }
                    else
                    {
                        _waiting[kept++] = ask;
                    }
                }

                _waiting.RemoveRange(kept, _waiting.Count - kept);
            }

            foreach (InstanceAsk ask in _ready)
            {
                Entry? entry;
                lock (_gate)
                {
                    _byId.TryGetValue(ask.Prefab.Value, out entry);
                }

                if (entry is null)
                {
                    _world.ReleaseEntities([ask.Root]);
                    continue;
                }

                Build(entry, ask);
            }
        }
        finally
        {
            _stepEntries.Clear();
            _ready.Clear();
        }
    }

    /// <summary>Whether every asset a prefab holds has finished loading, one way or the other.</summary>
    private bool Arrived(List<ulong> held)
    {
        foreach (ulong id in held)
        {
            if (_world.StateOfAsset(id) == AssetState.Loading)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Forgets every load and every instance waiting, as the world is put back as it was - Stop - and
    /// what the loads held is given back by that.
    /// </summary>
    public void Forget()
    {
        lock (_gate)
        {
            _byKey.Clear();
            _byId.Clear();
            _waiting.Clear();
        }
    }

    /// <summary>The one-entity document an instance is, as the editor makes one: an entity naming the prefab.</summary>
    internal static SceneDocument Instancing(string? path, AssetGuid guid)
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset { Name = "prefab", Kind = SceneAssetKind.Prefab, Path = path, Guid = guid });
        document.Entities.Add(new SceneEntity { Prefab = "prefab" });
        return document;
    }

    /// <summary>Starts reading a prefab off the frame: its image out of a pack, or its document and every one it instances out of the folders.</summary>
    private void Begin(Entry entry, AssetDatabase database)
    {
        if (entry.Path is { } path && Packed(path) is ({ } pack, string name))
        {
            entry.Reading = Browser.OffFrame<object>(() => SceneImage.Read(pack.Read(name)!));
            return;
        }

        if (database.Root.Length == 0 || (entry.Path is null && !entry.Guid.Known))
        {
            Fail(entry, entry.Path is null
                ? $"no pack holds {entry.Guid}, and there are no folders to look for it in"
                : $"no pack holds '{entry.Path}', and there are no folders to look for it in");
            return;
        }

        string cache = _world.SceneLoader.Cache;
        var folder = new PrefabFolder(database, cache.Length > 0 ? cache : null);
        string? at = entry.Path;
        AssetGuid id = entry.Guid;
        entry.Reading = Browser.OffFrame<object>(() =>
        {
            // Opened first, so a prefab that cannot be read fails the load with why, rather than
            // being an empty entity the expansion leaves in its place.
            if (folder.Open(id, at, out string why) is null)
            {
                throw new SceneFormatException(why);
            }

            return new Folder(folder, PrefabExpansion.Expand(Instancing(at, id), folder).Document);
        });
    }

    /// <summary>The pack a prefab is in, and what it is called there: a <c>.prefab</c> by its path, a model's beside its mesh.</summary>
    private (Pack Pack, string Name)? Packed(string path)
    {
        if (_world.Packed(path) is ({ } pack, PackEntryKind.Prefab))
        {
            return (pack, path);
        }

        string model = path + Pack.ModelPrefabLabel;
        return _world.Packed(model) is ({ } beside, PackEntryKind.Prefab) ? (beside, model) : null;
    }

    /// <summary>Loads what a prefab is drawn with - what a build of it loads - and holds it while the prefab is.</summary>
    private void Preload(Entry entry)
    {
        AssetDatabase database = _world.SceneLoader.Database;
        IEnumerable<SceneAsset> assets = entry.Read switch
        {
            SceneImage image => image.Assets,
            Folder folder => folder.Expanded.Assets,
            _ => [],
        };

        foreach (SceneAsset asset in assets)
        {
            if (database.Resolve(asset.Guid, asset.Path) is not string path)
            {
                continue;
            }

            try
            {
                ulong id = asset.Kind switch
                {
                    SceneAssetKind.Image => _world.LoadImage(path, database.SettingsOf(path)).Value,
                    SceneAssetKind.Mesh => _world.LoadMesh(path, database.SettingsOf(path)).Value,
                    SceneAssetKind.Material => _world.LoadMaterial(path, database.SettingsOf(path)).Value,
                    _ => Assets.None,
                };

                if (id != Assets.None)
                {
                    entry.Held.Add(id);
                }
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{Name(entry)}: '{path}' could not be loaded: {refused.Message}");
            }
        }
    }

    /// <summary>Builds one instance of a prefab that has loaded, or gives its entity back for one that failed.</summary>
    private void Build(Entry entry, InstanceAsk ask)
    {
        try
        {
            if (entry.State != AssetState.Loaded)
            {
                _world.ReleaseEntities([ask.Root]);
                return;
            }

            AssetDatabase database = _world.SceneLoader.Database;
            SceneImage image = entry.Read switch
            {
                SceneImage packed => packed,
                Folder folder => ImageOf(entry, folder),
                _ => throw new InvalidOperationException($"{Name(entry)} was read as nothing a prefab is"),
            };

            var building = new SceneFile.ImageBuilding(_world, image, ask.Scene, database) { Root = ask.Root, Parent = ask.Parent, LetsGo = true, Known = entry.Components };

            building.Step(static () => false);
            entry.Components = building.Components;
            foreach (string note in building.Result?.Notes ?? [])
            {
                Log.Write(LogSeverity.Warning, Source, $"{Name(entry)}: {note}");
            }

            Place(ask);

            // Which prefab it is, for a server to copy it to its players where its top is Networked.
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_instance_built(_world.CheckedHandle, ask.Root, entry.Guid.Low, entry.Guid.High));
        }
        catch (Exception refused) when (refused is AbyssException or SceneFormatException or InvalidOperationException)
        {
            Log.Write(LogSeverity.Error, Source, $"an instance of {Name(entry)} could not be made: {refused.Message}");
        }
        finally
        {
            Unhold(entry);
        }
    }

    /// <summary>
    /// The image a prefab read from the folders builds its instances from, written as the first is
    /// built: on the frame, laid out as this world lays out its components, what could not be
    /// written exactly said once.
    /// </summary>
    private SceneImage ImageOf(Entry entry, Folder folder)
    {
        if (folder.Image is { } written)
        {
            return written;
        }

        using var bytes = new MemoryStream();
        SceneImageWritten said = SceneImage.Write(_world, Instancing(entry.Path, entry.Guid), folder.Source, bytes);
        foreach (string note in said.Notes)
        {
            Log.Write(LogSeverity.Warning, Source, $"{Name(entry)}: {note}");
        }

        folder.Image = SceneImage.Read(bytes.ToArray());
        return folder.Image;
    }

    /// <summary>Puts an instance's top, built under its parent, where it was asked to be, its scale the prefab's.</summary>
    private void Place(InstanceAsk ask)
    {
        HandlePlacement[] placed = _world.Placements([ask.Root]);
        if (placed.Length == 1)
        {
            _world.SetTransforms([new Placed(ask.Root, ask.Position, ask.Rotation, placed[0].Scale)]);
        }
    }

    /// <summary>Gives back one hold; with the last, the prefab goes and what it held is let go of.</summary>
    private void Unhold(Entry entry)
    {
        lock (_gate)
        {
            if (--entry.Holds > 0 || !_byId.Remove(entry.Id.Value))
            {
                return;
            }

            _byKey.Remove(entry.Key);
            entry.State = AssetState.Unloaded;
        }

        _world.ReleaseHeld(entry.Held);
        entry.Held.Clear();
    }

    private void Fail(Entry entry, string why)
    {
        lock (_gate)
        {
            entry.State = AssetState.Failed;
        }

        Log.Write(LogSeverity.Error, Source, $"{Name(entry)} could not be loaded: {why}");
    }

    private static string Name(Entry entry) => entry.Path ?? entry.Guid.ToString();
}
