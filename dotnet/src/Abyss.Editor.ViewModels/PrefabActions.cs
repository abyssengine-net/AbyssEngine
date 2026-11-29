using System.Collections.Concurrent;
using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The editor's prefab actions: instancing a prefab or a model, making prefabs of entities, reading,
/// applying and reverting an instance's overrides, and opening a prefab on its own.
/// </summary>
public sealed class PrefabActions
{
    private readonly EditorViewModel _editor;
    private readonly IEngineGateway _engine;

    internal PrefabActions(EditorViewModel editor, IEngineGateway engine)
    {
        _editor = editor;
        _engine = engine;
    }

    /// <summary>
    /// What the engine read and wrote of prefabs since the last frame, taken on the interface thread
    /// as the editor shows the world: an instance dropped in the Scene panel made, prefabs read written,
    /// an instance's overrides read, a prefab written brought up to date, and a prefab asked for opened.
    /// </summary>
    internal void Land()
    {
        if (Interlocked.Exchange(ref _sceneInstance, null) is { } placed)
        {
            Instance(placed.Prefab, null, placed.At);
        }

        if (Interlocked.Exchange(ref _prefabsRead, null) is { } reads)
        {
            WritePrefabs(reads);
        }

        if (Interlocked.Exchange(ref _overridesRead, null) is { } overrides)
        {
            Overrides = overrides;
        }

        // A prefab's file written by an Apply or its undo: the scene's instances brought up to date
        // first, and then what was waiting for that.
        if (Interlocked.Exchange(ref _prefabsWritten, 0) == 1)
        {
            PrefabsWritten?.Invoke();
            while (_afterWritten.TryDequeue(out Action<World>? then))
            {
                _engine.Post(then);
            }

            ForgetNames();
        }

        if (Interlocked.Exchange(ref _prefabOpening, null) is { } opening)
        {
            if (opening.Path is { } path)
            {
                _editor.Project.OpenPrefab(path);
            }
            else
            {
                _editor.Say($"{opening.Label}'s prefab was not opened: {opening.Why}");
            }
        }
    }

    /// <summary>Forgets each instance's prefab names and apply targets, read again as asked.</summary>
    internal void ForgetNames()
    {
        _prefabNames.Clear();
        _prefabNamesAsked.Clear();
        _prefabTargets.Clear();
    }

    /// <summary>
    /// Says, on the engine thread, that an Apply or its undo wrote a prefab's file, with what to do on
    /// the engine thread once the scene's instances are brought up to date, if anything.
    /// </summary>
    internal void Written(Action<World>? then = null)
    {
        if (then is not null)
        {
            _afterWritten.Enqueue(then);
        }

        Volatile.Write(ref _prefabsWritten, 1);
    }


    /// <summary>
    /// Where a prefab dropped in the Scene panel is to be instanced, found on the engine thread and made
    /// on the interface's; see <see cref="InstanceInScene"/>.
    /// </summary>
    private SceneInstance? _sceneInstance;

    /// <summary>
    /// An entity dragged onto a folder of the Project panel, read on the engine thread as a prefab's
    /// file says it and written on the interface's; see <see cref="MakePrefab"/>.
    /// </summary>
    private IReadOnlyList<PrefabRead>? _prefabsRead;
    private PrefabOpening? _prefabOpening;

    /// <summary>What each instance's prefab is called, by the instance's row, as the engine read it; see <see cref="PrefabNamed"/>.</summary>
    private readonly ConcurrentDictionary<ulong, PrefabNames> _prefabNames = new();

    /// <summary>The instances the engine has been asked about, on the interface thread; see <see cref="PrefabNamed"/>.</summary>
    private readonly HashSet<ulong> _prefabNamesAsked = [];

    /// <summary>What each instance's changes can be applied to, by the instance's row, as the engine read it with its names; see <see cref="ApplyTargetsOf"/>.</summary>
    private readonly ConcurrentDictionary<ulong, IReadOnlyList<PrefabTarget>> _prefabTargets = new();

    /// <summary>The list of what an instance did of its prefab, read by the engine and not yet taken; see <see cref="ReadOverrides"/>.</summary>
    private InstanceOverrides? _overridesRead;

    /// <summary>Set on the engine thread as an Apply or its undo writes a prefab's file; see <see cref="PrefabsWritten"/>.</summary>
    private int _prefabsWritten;

    /// <summary>What is done on the engine thread once the scene's instances are brought up to date with a prefab written: an undone Apply's instance built again with what it did.</summary>
    private readonly ConcurrentQueue<Action<World>> _afterWritten = new();

    /// <summary>
    /// Why the prefab or model at <paramref name="path"/> under the assets cannot be instanced where
    /// things are made now, or null where it can: in the open scene, or in a prefab open on its own that
    /// it is not and does not hold at any depth, which would then hold itself. Never in a UI document or
    /// in a model's prefab, which is looked at.
    /// </summary>
    public string? WhyNotInstanced(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (_editor.Stage is not { } stage)
        {
            return null;
        }

        if (stage.IsUi)
        {
            return $"{stage.Name} is open: a prefab is put in a scene or in a prefab, so go back to {stage.SetAside} first";
        }

        if (stage.ReadOnly)
        {
            return $"{stage.Name} is a model's prefab, which is looked at and never changed";
        }

        AssetDatabase database = _editor.Project.Database;
        string name = Path.GetFileNameWithoutExtension(path);
        AssetGuid open = database.IdOf(stage.Path);
        AssetGuid wanted = database.IdOf(path);
        if (string.Equals(path, stage.Path, StringComparison.OrdinalIgnoreCase) || (wanted.Known && wanted == open))
        {
            return $"{name} is the prefab open, which cannot hold itself";
        }

        return open.Known && EditorViewModel.Holds(new PrefabFolder(database), wanted, path, open, [])
            ? $"{name} holds {Path.GetFileNameWithoutExtension(stage.Path)}, which would then hold itself"
            : null;
    }

    /// <summary>
    /// Instances the prefab or model at <paramref name="path"/> under the assets where things are made
    /// now - under <paramref name="under"/>'s entity, or at the top - named after its file, at
    /// <paramref name="at"/>: one change, picked as it arrives. Whether it was: not where
    /// <see cref="WhyNotInstanced"/> says why not, said in the status line. Interface thread.
    /// </summary>
    public bool Instance(string path, EntityViewModel? under, Vector3 at = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (WhyNotInstanced(path) is { } why)
        {
            _editor.Say(why);
            return false;
        }

        return _editor.Hierarchy.Edits.Create(NewEntity.Instance(path, _editor.Project.Database.IdOf(path), at), under);
    }

    /// <summary>
    /// Instances the prefab or model at <paramref name="path"/> where it was let go of over the Scene
    /// panel: on what is drawn under the pointer, or the ground where nothing is, in the 3D view; on the
    /// XY plane under the pointer in the 2D one. Found by the engine and made once <see cref="EditorViewModel.Show"/>
    /// runs next. Interface thread.
    /// </summary>
    /// <param name="at">Where it was dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="path">The prefab or the model, under the asset root.</param>
    public void InstanceInScene(Vector2 at, Vector2 size, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (WhyNotInstanced(path) is { } why)
        {
            _editor.Say(why);
            return;
        }

        if (_editor.Scene.Camera.TwoD)
        {
            Instance(path, null, _editor.DroppedAt(at, size));
            return;
        }

        (Vector3 origin, Vector3 direction) = SceneLens.Ray(_editor.Scene.Camera, at, size);
        Vector3 pivot = _editor.Scene.Camera.TargetPivot;
        _engine.Post(world =>
        {
            RayHit[] hits = world.CastRay(origin, direction);
            Vector3 point = hits.Length > 0 ? hits[0].Point : EditorViewModel.OnGround(origin, direction) ?? pivot;
            Volatile.Write(ref _sceneInstance, new SceneInstance(path, point));
        });
    }

    /// <summary>
    /// Why the entities of <paramref name="rows"/>, dragged from the hierarchy onto
    /// <paramref name="into"/>, cannot be made prefabs there, or null where they can: of the open
    /// scene's, while the game is not playing, into a folder under the assets, each one that can be
    /// put in its place; said of the first that cannot.
    /// </summary>
    public string? WhyNotMadePrefab(IReadOnlyList<EntityViewModel> rows, FolderViewModel into)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(into);
        return _editor.Stage is { } open ? $"{open.Name} is open: a prefab is made of the scene's entities, so go back to {open.SetAside} first"
            : _editor.Play.IsPlaying ? "Stop the game first: what it changed is put back as it stops, and a prefab made of it would not be"
            : !_editor.Project.TakesPrefabs(into) ? "A prefab is made in a folder under the assets"
            : rows.Count == 0 ? "Nothing is dragged to make a prefab of"
            : rows.Select(_editor.Hierarchy.Edits.WhyNotReplaced).FirstOrDefault(why => why is not null);
    }

    /// <summary>
    /// Makes <paramref name="row"/>'s entity and everything under it a prefab in
    /// <paramref name="into"/>, named after it: read by the engine, written there, and an instance of
    /// it put in the entity's place, where it was, once <see cref="EditorViewModel.Show"/> runs next - one change,
    /// which Ctrl+Z takes back, the file staying. Interface thread.
    /// </summary>
    /// <remarks>
    /// An instance dragged is made a prefab of what it is now; see <see cref="PrefabMaking"/>.
    /// </remarks>
    /// <returns>Whether the engine was asked to read it: not where <see cref="WhyNotMadePrefab"/> says why not, said in the status line.</returns>
    public bool MakePrefab(EntityViewModel row, FolderViewModel into)
    {
        ArgumentNullException.ThrowIfNull(row);
        return MakePrefabs([row], into);
    }

    /// <summary>
    /// Makes each of <paramref name="rows"/>' entities, with everything under it, a prefab of its
    /// own in <paramref name="into"/>, named after it, a number after a name a file has already: read
    /// by the engine, written there, and an instance of each put in its entity's place once
    /// <see cref="EditorViewModel.Show"/> runs next - one change for all of them, which Ctrl+Z takes back, the files
    /// staying. Several dragged from the hierarchy at once are what is picked there, none under
    /// another (<see cref="HierarchyViewModel.Dragged"/>). Interface thread.
    /// </summary>
    /// <param name="rows">What is made prefabs.</param>
    /// <param name="into">The folder they are made in.</param>
    /// <param name="variants">Whether an instance among them is made a variant of its prefab rather than an original; see <see cref="PrefabMaking.CaptureVariant"/>.</param>
    /// <returns>Whether the engine was asked to read them: not where <see cref="WhyNotMadePrefab"/> says why not, said in the status line.</returns>
    public bool MakePrefabs(IReadOnlyList<EntityViewModel> rows, FolderViewModel into, bool variants = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(into);
        if (WhyNotMadePrefab(rows, into) is { } why)
        {
            _editor.Say(why);
            return false;
        }

        (ulong Entity, string Label)[] made = [.. rows.Select(row => (row.Id, row.Label))];
        AssetDatabase database = _editor.Project.Database;
        SceneWriting writing = _editor.Writing();
        _engine.Post(world =>
        {
            var reads = new List<PrefabRead>(made.Length);
            foreach ((ulong entity, string label) in made)
            {
                try
                {
                    ulong now = _editor.Now(entity);
                    var prefabs = new PrefabFolder(database);
                    reads.Add(new PrefabRead(
                        entity,
                        label,
                        into,
                        variants && SceneFile.PrefabOf(world, now) is not null
                            ? PrefabMaking.CaptureVariant(world, now, database, prefabs, writing)
                            : PrefabMaking.Capture(world, now, database, prefabs, writing),
                        null));
                }
                catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException or SceneFormatException)
                {
                    reads.Add(new PrefabRead(entity, label, into, null, error.Message));
                }
            }

            Volatile.Write(ref _prefabsRead, reads);
        });
        return true;
    }

    /// <summary>
    /// Writes the prefab each entity was read as into the folder they were let go of on, and puts an
    /// instance of each in its entity's place, where the entity was, as one change: what the engine
    /// read once <see cref="MakePrefabs"/> asked. One that could not be read, or whose file could not
    /// be written, is said and left as it was. Interface thread.
    /// </summary>
    private void WritePrefabs(IReadOnlyList<PrefabRead> reads)
    {
        var replacing = new List<(EntityViewModel Row, NewEntity With)>(reads.Count);
        var names = new List<(string Name, string Label, string? Base)>(reads.Count);
        string? note = null;

        foreach (PrefabRead read in reads)
        {
            if (read.Made is not { } made)
            {
                _editor.Say($"{read.Label} was not made a prefab: {read.Why}");
                continue;
            }

            if (_editor.Project.Making.NewPrefab(read.Into, AssetFiles.SafeName(read.Label, "Prefab"), SceneJson.ToJson(made.Document)) is not ({ Done: true }, { } path))
            {
                // What the project said of it is said already.
                continue;
            }

            string name = Path.GetFileName(path);
            if (_editor.Hierarchy.RowOf(_editor.Now(read.Entity)) is not { } row)
            {
                _editor.Say($"made {name}; {read.Label} has gone or moved since, so nothing was put in its place");
                continue;
            }

            Transform at = made.Placed;
            replacing.Add((row, NewEntity.Instance(
                path,
                _editor.Project.Database.IdOf(path),
                new Vector3(at.TranslationX, at.TranslationY, at.TranslationZ),
                new Quaternion(at.RotationX, at.RotationY, at.RotationZ, at.RotationW),
                new Vector3(at.ScaleX, at.ScaleY, at.ScaleZ))));
            string? variantOf = PrefabMaking.BaseOf(made.Document) is { } based && _editor.Project.Database.PathOf(based) is { } of ? Path.GetFileName(of) : null;
            names.Add((name, read.Label, variantOf));
            note ??= made.Notes.Count > 0 ? made.Notes[0] : null;
        }

        if (replacing.Count == 0)
        {
            return;
        }

        string title = replacing.Count > 1 ? $"make {replacing.Count} prefabs"
            : names[0].Base is null ? $"make {names[0].Label} a prefab"
            : $"make {names[0].Label} a prefab variant";
        if (!_editor.Hierarchy.Edits.Replace(replacing, title))
        {
            _editor.Say($"made {Listed(names.Select(made => made.Name))}; what they were made of has changed since, so nothing was put in their places");
            return;
        }

        string said = names.Count > 1 ? $"made {Listed(names.Select(made => made.Name))}, an instance of each in its place"
            : names[0].Base is { } basis ? $"made {names[0].Name} of {names[0].Label}, a variant of {basis}, an instance of it in its place"
            : $"made {names[0].Name} of {names[0].Label}, an instance of it in its place";
        _editor.Say(note is null ? said : $"{said}; {note}");
    }

    /// <summary>
    /// What the prefab the instance <paramref name="instance"/> is the top of is called, and the one it
    /// is a variant of: what the Inspector's Prefab row says. Null until the engine has been asked,
    /// once, and its file read; asked again after the project is scanned, as a file may have changed.
    /// </summary>
    public PrefabNames? PrefabNamed(EntityViewModel instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (_prefabNames.TryGetValue(instance.Id, out PrefabNames? names))
        {
            return names;
        }

        if (_prefabNamesAsked.Add(instance.Id))
        {
            ulong entity = instance.Id;
            AssetDatabase database = _editor.Project.Database;
            _engine.Post(world =>
            {
                var prefabs = new PrefabFolder(database);
                _prefabTargets[entity] = [.. SceneFile.ApplicableTo(world, _editor.Now(entity), database, prefabs)
                    .Select(target => new PrefabTarget(target, database.PathOf(target) is { } at ? Path.GetFileNameWithoutExtension(at) : target.ToString()))];
                if (SceneFile.PrefabOf(world, _editor.Now(entity)) is not { } prefab || database.PathOf(prefab) is not { } path)
                {
                    return;
                }

                string? basis = new PrefabFolder(database).Open(prefab, path, out _) is { } document
                    && PrefabMaking.BaseOf(document) is { } based
                    && database.PathOf(based) is { } of
                        ? Path.GetFileNameWithoutExtension(of)
                        : null;
                _prefabNames[entity] = new PrefabNames(Path.GetFileNameWithoutExtension(path), basis);
            });
        }

        return null;
    }

    /// <summary>
    /// The prefabs what the instance <paramref name="instance"/> is the top of did can be applied to:
    /// its own, then each it is a variant of in turn; none for a model's instance. Null until the
    /// engine has been asked, as <see cref="PrefabNamed"/> asks it.
    /// </summary>
    public IReadOnlyList<PrefabTarget>? ApplyTargetsOf(EntityViewModel instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        PrefabNamed(instance);
        return _prefabTargets.TryGetValue(instance.Id, out IReadOnlyList<PrefabTarget>? targets) ? targets : null;
    }

    /// <summary>
    /// What an instance did of its prefab, as its Overrides list shows it, once <see cref="ReadOverrides"/>
    /// has had the engine read it; null before. Interface thread.
    /// </summary>
    public InstanceOverrides? Overrides { get; private set; }

    /// <summary>
    /// Has the engine read what the instance <paramref name="instance"/> is the top of did of its prefab:
    /// <see cref="Overrides"/> once <see cref="EditorViewModel.Show"/> runs next. Interface thread.
    /// </summary>
    public void ReadOverrides(EntityViewModel instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ulong entity = instance.Id;
        AssetDatabase database = _editor.Project.Database;
        SceneWriting writing = _editor.Writing();
        _engine.Post(world =>
        {
            IReadOnlyList<PrefabOverride> items;
            try
            {
                items = SceneFile.OverridesOf(world, _editor.Now(entity), database, new PrefabFolder(database), writing) ?? [];
            }
            catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException or SceneFormatException)
            {
                items = [];
            }

            Volatile.Write(ref _overridesRead, new InstanceOverrides(entity, items));
        });
    }

    /// <summary>
    /// Raised on the interface thread once an Apply, or its undo, has written a prefab's file: the scene's
    /// instances are to be brought up to date with it at once, before anything posted after, rather than
    /// once the editor's watcher of prefabs hears the file written again.
    /// </summary>
    public event Action? PrefabsWritten;

    /// <summary>
    /// Takes back <paramref name="item"/> of what the instance <paramref name="instance"/> is the top of
    /// did of its prefab, or all of it for null, as its Overrides list and Revert All do: one change,
    /// which Ctrl+Z puts back. Interface thread.
    /// </summary>
    /// <param name="instance">The instance's top.</param>
    /// <param name="item">What is taken back, or null for all of it.</param>
    /// <param name="title">What it is, for what the change is called: <c>Lid's Transform</c>.</param>
    /// <returns>Whether it was asked: not where a change is refused now, nor while the game plays.</returns>
    public bool RevertOverride(EntityViewModel instance, PrefabOverride? item, string title)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(title);
        if (_editor.Refused() || PlayingRefused())
        {
            return false;
        }

        var change = new RevertOverrideChange(instance.Id, item, title, new RevertedInstance());
        _editor.Commit(change);
        return true;
    }

    /// <summary>
    /// Applies <paramref name="item"/> of what the instance <paramref name="instance"/> is the top of did,
    /// or all of it for null, to <paramref name="into"/>, one of <see cref="ApplyTargetsOf"/>: the prefab's
    /// file written with it, and every instance of it brought up to date - one change, which Ctrl+Z
    /// takes back, the file and the instance as they were. Interface thread.
    /// </summary>
    /// <param name="instance">The instance's top.</param>
    /// <param name="item">What is applied, or null for all of it.</param>
    /// <param name="into">The prefab it is applied to.</param>
    /// <param name="title">What it is, for what the change is called: <c>Position</c>.</param>
    /// <returns>Whether it was asked: not where a change is refused now, nor while the game plays.</returns>
    public bool ApplyOverride(EntityViewModel instance, PrefabOverride? item, PrefabTarget into, string title)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(into);
        ArgumentNullException.ThrowIfNull(title);
        if (_editor.Refused() || PlayingRefused())
        {
            return false;
        }

        var change = new ApplyChange(instance.Id, item, into.Prefab, $"{title} to {into.Name}", new AppliedPrefab());
        _editor.Commit(change);
        return true;
    }

    /// <summary>Whether the game plays, which an instance's change is not taken back nor applied while it does, said.</summary>
    private bool PlayingRefused()
    {
        if (!_editor.Play.IsPlaying)
        {
            return false;
        }

        _editor.Say("Stop the game first: a change of an instance is taken back while the game is not playing");
        return true;
    }

    /// <summary>
    /// Takes back what the entity the Inspector shows changed of its prefab in
    /// <paramref name="component"/>'s <paramref name="field"/>, as the teal mark on its row offers: the
    /// instance built again with the prefab's value there and every other change it made - one
    /// change, which Ctrl+Z puts back. Interface thread.
    /// </summary>
    /// <param name="component">The component's name.</param>
    /// <param name="field">The field's name, or what the names of several begin with: <c>translation</c>.</param>
    /// <param name="title">What the row is called, for what the change is called: <c>Position</c>.</param>
    /// <returns>Whether it was asked: not with nothing inspected, nor where a change is refused now.</returns>
    public bool RevertToPrefab(string component, string field, string title)
    {
        ArgumentException.ThrowIfNullOrEmpty(component);
        ArgumentException.ThrowIfNullOrEmpty(field);
        ArgumentNullException.ThrowIfNull(title);
        if (_editor.Inspector.Entity == 0 || _editor.Refused())
        {
            return false;
        }

        // Built again, the instance would be other entities than those Stop puts back as they were.
        if (PlayingRefused())
        {
            return false;
        }

        var change = new RevertChange(_editor.Inspector.Entity, component, field, title, new RevertedInstance());
        _editor.Commit(change);
        return true;
    }

    /// <summary>The question being asked about instances dropped on a folder to be made prefabs, or null when none is; see <see cref="DropForPrefabs"/>.</summary>
    public PrefabQuestion? PrefabQuestion { get; private set; }

    /// <summary>
    /// What <paramref name="rows"/> dropped on <paramref name="into"/> make: where any is the top of an
    /// instance of a prefab, <see cref="PrefabQuestion"/> asks whether each such is made a variant of
    /// its prefab or an original, and <see cref="MakePrefabs"/> makes them as answered; where none is,
    /// originals, unasked. Interface thread.
    /// </summary>
    /// <returns>Whether anything was asked or made: not where <see cref="WhyNotMadePrefab"/> says why not, said in the status line, nor while the question is up.</returns>
    public bool DropForPrefabs(IReadOnlyList<EntityViewModel> rows, FolderViewModel into)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(into);
        if (WhyNotMadePrefab(rows, into) is { } why)
        {
            _editor.Say(why);
            return false;
        }

        int instances = rows.Count(row => ReferenceEquals(_editor.Hierarchy.Edits.InstanceOf(row), row));
        if (instances == 0)
        {
            return MakePrefabs(rows, into);
        }

        if (PrefabQuestion is not null)
        {
            return false;
        }

        (string question, string detail) = rows.Count == 1
            ? ($"{rows[0].Label} is an instance of a prefab.", $"A variant follows that prefab and keeps what {rows[0].Label} changed. An original is a prefab on its own.")
            : (instances == rows.Count ? $"The {rows.Count} dragged are instances of prefabs."
                : instances == 1 ? $"One of the {rows.Count} dragged is an instance of a prefab."
                : $"{instances} of the {rows.Count} dragged are instances of prefabs.",
                "A variant follows its prefab and keeps what its instance changed. An original is a prefab on its own, as what is not an instance is made either way.");
        PrefabQuestion = new PrefabQuestion(question, detail, answer =>
        {
            PrefabQuestion = null;
            if (answer is { } kind)
            {
                MakePrefabs(rows, into, kind == PrefabKind.Variant);
            }
        });
        return true;
    }

    /// <summary>Names as a person lists them: <c>a</c>, <c>a and b</c>, <c>a, b and c</c>.</summary>
    private static string Listed(IEnumerable<string> names)
    {
        string[] all = [.. names];
        return all.Length <= 1 ? string.Concat(all) : $"{string.Join(", ", all[..^1])} and {all[^1]}";
    }

    /// <summary>
    /// Why the prefab of the instance <paramref name="row"/> is the top of, or is in, cannot be
    /// opened on its own, or null where it can: there is one, and the game is not playing.
    /// </summary>
    public string? WhyNotPrefabOpened(EntityViewModel? row) =>
        row is null ? "Nothing is picked"
        : _editor.Hierarchy.Edits.InstanceOf(row) is null ? $"{row.Label} is not an instance of a prefab, nor in one"
        : _editor.Play.IsPlaying ? "Stop the game first: a prefab is opened on its own, the scene set aside, while the game is not playing"
        : null;

    /// <summary>
    /// Opens on its own the prefab of the instance <paramref name="row"/> is the top of, or is in, the
    /// nearest above it, as a double-click on its file opens it: asking first about a prefab open now,
    /// in whose place it opens. A model's instance opens the model, to be looked at. Read by the
    /// engine and opened once <see cref="EditorViewModel.Show"/> runs next. Interface thread.
    /// </summary>
    /// <returns>Whether the engine was asked which prefab it is: not where <see cref="WhyNotPrefabOpened"/> says why not, said in the status line.</returns>
    public bool OpenPrefab(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (WhyNotPrefabOpened(row) is { } why)
        {
            _editor.Say(why);
            return false;
        }

        if (_editor.Hierarchy.Edits.InstanceOf(row) is not { } instance)
        {
            return false;
        }

        ulong entity = instance.Id;
        string label = instance.Label;
        AssetDatabase database = _editor.Project.Database;
        _engine.Post(world =>
        {
            PrefabOpening opening = SceneFile.PrefabOf(world, _editor.Now(entity)) is not { } prefab
                ? new PrefabOpening(null, label, "it is no longer an instance of one")
                : database.PathOf(prefab) is { } path
                    ? new PrefabOpening(path, label, null)
                    : new PrefabOpening(null, label, "its prefab's file is not in the project");
            Volatile.Write(ref _prefabOpening, opening);
        });
        return true;
    }

    /// <summary>An entity read to be made a prefab, and where it is to be written.</summary>
    /// <param name="Entity">The entity, as it was when it was dragged.</param>
    /// <param name="Label">What the hierarchy called it, which the prefab is named after.</param>
    /// <param name="Into">The folder it was let go of on.</param>
    /// <param name="Made">What the prefab's file says, and where the entity was; null where it could not be read.</param>
    /// <param name="Why">Why it could not be read; null where it was.</param>
    private sealed record PrefabRead(ulong Entity, string Label, FolderViewModel Into, MadePrefab? Made, string? Why);

    /// <summary>The prefab an instance is of, by its path under the asset root, read by the engine for Open Prefab; or why it is not opened.</summary>
    private sealed record PrefabOpening(string? Path, string Label, string? Why);

    /// <summary>A prefab or a model dropped in the Scene panel, and where it is to be made.</summary>
    /// <param name="Prefab">The prefab or the model, by its path under the asset root.</param>
    /// <param name="At">Where it is made, in the world.</param>
    private sealed record SceneInstance(string Prefab, Vector3 At);
}
