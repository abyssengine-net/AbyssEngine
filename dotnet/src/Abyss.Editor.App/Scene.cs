using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.App;

/// <summary>
/// The scene the editor has open, and the camera looking at it.
/// </summary>
/// <remarks>
/// <para>
/// Opened from a file, saved to one, and added to by what the hierarchy makes. What a scene holds is
/// the game's business: nothing here names a component a game declares.
/// </para>
/// <para>
/// Everything here lives on the engine thread. The methods the interface calls -
/// <see cref="Make"/>, above all - are only ever reached through
/// <see cref="Host.Post"/>, so they run inside a frame on the thread that owns the world.
/// </para>
/// </remarks>
internal sealed class Scene
{
    /// <summary>How far back the camera starts from a scene.</summary>
    /// <remarks>
    /// A guess, and a stated one: the editor cannot yet measure what a scene from a file covers,
    /// so the camera starts far enough back for a room's worth - the sample game's circles, for one.
    /// </remarks>
    private const float Unmeasured = 14f;

    private readonly ComponentType<Transform> _transform;
    private readonly ulong _camera;
    private readonly World _world;

    /// <summary>
    /// Which scene the entities belong to, which is how the editor finds them again.
    /// </summary>
    /// <remarks>
    /// A mark on the entities, not a list kept here, so saving asks the world what is in the scene:
    /// an entity something else spawns into it is saved, and one that dies is not.
    /// </remarks>
    private SceneId _scene;

    /// <summary>The scene the editor has open: the one its File menu opens into and saves.</summary>
    public SceneId Id => _scene;

    /// <summary>
    /// Follows the open scene to the entity it is back as, if Stop brought it back: a game that
    /// loaded another scene in its place unloaded it, and Stop puts it back under a new id, as it
    /// puts back everything a game took away.
    /// </summary>
    public void Respawned(IEnumerable<(ulong Was, ulong Is)> back)
    {
        foreach ((ulong was, ulong now) in back)
        {
            if (was == _scene.Value)
            {
                _scene = new SceneId(now);
                return;
            }
        }
    }

    /// <summary>Starts an empty scene.</summary>
    /// <remarks>
    /// The renderer's camera and light are not listed: they are the engine's. The Scene panel looks
    /// through the camera, which is how the scene is seen and no part of it; the light lights a
    /// scene with none of its own and stands aside for one that has. A game's camera and light are
    /// ones its scene brings.
    /// </remarks>
    public Scene(World world)
    {
        _world = world;
        _transform = world.Transform();
        _scene = world.CreateScene();
        _camera = world.RenderEntities()?.Camera ?? 0;
    }

    /// <summary>The camera the editor looks through, or zero in a world that does not render.</summary>
    /// <remarks>
    /// The editor's rather than the scene's: it is moved every frame to where the Scene panel's
    /// camera says, and pointed at whichever window the panel is in, so Stop leaves it alone. The
    /// engine marks it as its own, so the hierarchy does not list it and the game's cameras, which
    /// the Game panel shows, are every other one.
    /// </remarks>
    public ulong Camera => _camera;

    /// <summary>How far back along +Z the camera starts, looking at the origin, to see the whole scene.</summary>
    public float Framed => Unmeasured;

    /// <summary>Ends the frame: the change tick moves on, and the camera is put where the Scene panel's is, projecting as it does.</summary>
    /// <param name="position">Where the camera is.</param>
    /// <param name="rotation">Which way it looks.</param>
    /// <param name="projection">How it projects.</param>
    /// <remarks>What moves the scene is the game, which <see cref="PlayMode"/> runs while it plays.</remarks>
    public void Step(Vector3 position, Quaternion rotation, in SceneProjection projection)
    {
        _world.Tick();
        PlaceCamera(position, rotation);

        if (_camera != 0 && _projected != projection)
        {
            _world.SetCameraProjection(projection);
            _projected = projection;
        }
    }

    /// <summary>How the camera was last asked to project, so one that has not changed is not asked again.</summary>
    private SceneProjection? _projected;

    /// <summary>What every file under the asset root is called, as opposed to where it is.</summary>
    /// <remarks>
    /// <para>
    /// <b>Scanned once, here, because this is where the asset root is known.</b> A scene saved
    /// through it names its models by identity as well as by path, and a scene opened through it
    /// finds them again after somebody has moved them - which is the difference between a level
    /// that survives being tidied up and one that quietly empties.
    /// </para>
    /// <para>
    /// A scan that cannot be done at all is not a reason to refuse to start: the database is then
    /// empty, and scenes follow the paths alone.
    /// </para>
    /// </remarks>
    public static AssetDatabase Assets { get; private set; } = AssetDatabase.Empty;

    /// <summary>Scans the asset root, giving anything new an identity. Called once at startup.</summary>
    /// <remarks>
    /// <b>Called rather than left to a static initializer</b>, which is not a style preference: a
    /// type with no static constructor is <c>beforefieldinit</c>, so the runtime may defer its
    /// initializers until a static member is first <i>read</i> - and creating a scene does not
    /// count. Left to one, nothing would be scanned, and nothing would show it until a file was
    /// moved, which is exactly the failure the identities exist to prevent.
    /// </remarks>
    public static void ScanAssets() => Assets = Scan();

    /// <summary>Scans the asset root, or gives up quietly if it cannot be scanned.</summary>
    private static AssetDatabase Scan()
    {
        try
        {
            return AssetDatabase.Open(Host.AssetRoot);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return AssetDatabase.Empty;
        }
    }

    /// <summary>How the game's project says its scenes are written; see <see cref="GameBuild.Writing"/>.</summary>
    /// <remarks>
    /// The last a build said, kept while a build fails: a project file that does not build still
    /// says what it said.
    /// </remarks>
    public SceneWriting Writing { get; set; } = SceneWriting.Default;

    /// <summary>Writes the scene's entities to a file.</summary>
    /// <remarks>
    /// <b>Which entities those are is a question for the world, not for this class.</b> Everything
    /// the scene spawned is in it, so the camera, the light and Bevy's own window entity are not,
    /// and nothing here has to remember which is which. Written, the scene is called what the file
    /// is called, as the hierarchy's header shows it.
    /// </remarks>
    public SceneCapture Save(string path)
    {
        // Against each prefab as its instances were built of it, which is what tells what the scene
        // changed in them from what the prefab has changed since.
        SceneCapture captured = SceneFile.Save(_world, SceneFile.EntitiesIn(_world, _scene), path, Assets, Built.Before(new PrefabFolder(Assets)), Writing);
        _world.SceneSavedAs(_scene, SceneFile.NameOf(path), path);
        Know(path);
        return captured;
    }

    /// <summary>When the scene's file was written as the editor last read or wrote it, in UTC; null for a scene no file holds.</summary>
    private DateTime? _known;

    /// <summary>Says the scene's file at <paramref name="file"/> is as the editor has it now: opened, saved, or asked about.</summary>
    public void Know(string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        _known = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : null;
    }

    /// <summary>
    /// Whether <paramref name="file"/>, the scene's, was written since the editor last read or wrote it:
    /// by a pull, a merge, another program. A move or a rename keeps when it was written, so it is not.
    /// </summary>
    public bool ChangedOnDisk(string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        try
        {
            return _known is { } known && File.Exists(file) && File.GetLastWriteTimeUtc(file) != known;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The scene's entities captured as <see cref="Save"/> writes them, for a backup: nothing is written
    /// and the scene is called what it was, so the document can be written anywhere, on any thread.
    /// </summary>
    public SceneDocument Capture() =>
        SceneFile.Capture(_world, SceneFile.EntitiesIn(_world, _scene), Assets, Built.Before(new PrefabFolder(Assets)), Writing).Document;

    /// <summary>Makes an entity in the open scene, as a file would say it, and gives its id.</summary>
    /// <param name="document">
    /// The entity, what it is called and what it carries, with what it is drawn with; see
    /// <see cref="Abyss.Editor.ViewModels.NewEntity.Document"/>.
    /// </param>
    /// <remarks>
    /// <para>
    /// <b>A one-entity document, as an instance is</b>, built the way a file's entities are: marked
    /// as this scene's, so saving writes it, and last among the entities with no parent, so what
    /// was made last is listed last.
    /// </para>
    /// <para>
    /// <b>An instance is built of its prefab</b>: a UI template placed in the document open on its
    /// own, read as the document's own templates are.
    /// </para>
    /// </remarks>
    /// <returns>The entity, or zero when nothing was made.</returns>
    public ulong Make(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        SceneLoad made = SceneFile.Apply(_world, document, Document ?? _scene, Assets, Document is null ? Prefabs() : DocumentPrefabs());
        return made.Entities.Count > 0 ? made.Entities[0] : 0;
    }

    /// <summary>
    /// The file open on its own: the draft scene a UI document's elements are in, or the scene a
    /// prefab's or a model's entities are in, which what the hierarchy makes goes into in place of the
    /// scene set aside; null while none is open.
    /// </summary>
    public SceneId? Document { get; private set; }

    /// <summary>The scene what the hierarchy makes goes into: what is open on its own, or the open scene.</summary>
    public SceneId MadeIn => Document ?? _scene;

    /// <summary>
    /// Whether what is open on its own is a prefab or a model's prefab: an ordinary scene, drawn in the
    /// Scene panel as any is, while the scene set aside is the draft, so nothing of it is drawn,
    /// picked or met by a system meanwhile.
    /// </summary>
    private bool _prefabOpen;

    /// <summary>
    /// Builds the prefab at <paramref name="path"/> under the asset root - a <c>.prefab</c>, or a
    /// model, whose prefab its import made - into a scene of its own, the open scene made a draft
    /// meanwhile, as it is given back when the prefab is closed; see <see cref="PrefabStage"/>.
    /// </summary>
    /// <returns>The scene its entities are in.</returns>
    /// <exception cref="InvalidOperationException">A file is open on its own already, or the prefab could not be read.</exception>
    public SceneId OpenPrefab(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (Document is not null)
        {
            throw new InvalidOperationException("a file is open on its own already, and is closed before another is opened");
        }

        DocumentBuilt.Clear();
        _documentUnread.Clear();
        SceneId made = PrefabStage.Open(_world, path, Assets, DocumentPrefabs(), _scene);
        Document = made;
        _prefabOpen = true;
        return made;
    }

    /// <summary>
    /// Writes the prefab open on its own to <paramref name="path"/>, against each prefab it holds as
    /// its instances were built of it, as the scene is written.
    /// </summary>
    /// <exception cref="InvalidOperationException">No prefab is open.</exception>
    public SceneCapture SavePrefab(string path)
    {
        SceneId open = _prefabOpen && Document is { } document ? document : throw new InvalidOperationException("no prefab is open");
        return PrefabStage.Save(_world, open, path, Assets, DocumentBuilt.Before(new PrefabFolder(Assets)), Writing);
    }

    /// <summary>Builds the UI document at <paramref name="path"/> into a draft scene, the scene left as it is.</summary>
    /// <param name="path">The document, on the ordinary filesystem.</param>
    /// <returns>The draft scene, and the class its file names.</returns>
    /// <exception cref="InvalidOperationException">A document is open already.</exception>
    public (SceneId Scene, string? Class) OpenDocument(string path)
    {
        if (Document is not null)
        {
            throw new InvalidOperationException("a document is open already, and is closed before another is opened");
        }

        DocumentBuilt.Clear();
        _documentUnread.Clear();
        (SceneId made, string? named) = UiDocumentDraft.Open(_world, path, Assets, DocumentPrefabs());
        Document = made;
        return (made, named);
    }

    /// <summary>Writes the UI document open on its own to <paramref name="path"/>, its class <paramref name="uiClass"/>.</summary>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    public SceneCapture SaveDocument(string path, string? uiClass)
    {
        SceneId document = Document ?? throw new InvalidOperationException("no document is open");
        return UiDocumentDraft.Save(_world, document, path, Assets, DocumentBuilt.Before(new PrefabFolder(Assets)), Writing, uiClass);
    }

    /// <summary>
    /// Takes the file open on its own out of the world: a UI document and its canvas with it, or a
    /// prefab, the scene set aside a scene again. Nothing, while none is open.
    /// </summary>
    public void CloseDocument()
    {
        if (Document is not { } document)
        {
            return;
        }

        if (_prefabOpen)
        {
            PrefabStage.Close(_world, document, _scene);
        }
        else
        {
            _world.HideUiCanvas();
            _world.UnloadScene(document);
        }

        Document = null;
        _prefabOpen = false;
        DocumentBuilt.Clear();
        _documentUnread.Clear();
    }

    /// <summary>
    /// The prefabs the open scene's instances were built of, as they were then; see
    /// <see cref="BuiltPrefabs"/>.
    /// </summary>
    private static readonly BuiltPrefabs Built = new();

    /// <summary>Where prefabs come from: this project's folder, each kept as it is read.</summary>
    /// <remarks>
    /// A new folder each time, deliberately. A source reads each file once so that twenty instances
    /// of a lamp are one read; keeping one for the life of the editor would instead mean a prefab
    /// somebody edited never being re-read. What a build read is kept by <see cref="Built"/>,
    /// which is what tells it changed.
    /// </remarks>
    private static IPrefabSource Prefabs() => Built.Reading(new PrefabFolder(Assets));

    /// <summary>
    /// The templates the instances in the document open on its own were built of, as they were
    /// then: its own, apart from the scene's, which is set aside with what it was built of while the
    /// document is open; see <see cref="BuiltPrefabs"/>.
    /// </summary>
    private static readonly BuiltPrefabs DocumentBuilt = new();

    /// <summary>
    /// Why each prefab the open scene's instances were built of could not be read when it was last
    /// looked at, so each is said once, and again only once what is wrong with it changes.
    /// </summary>
    private readonly Dictionary<AssetGuid, string> _unread = [];

    /// <summary>The same of the templates of the document open on its own.</summary>
    private readonly Dictionary<AssetGuid, string> _documentUnread = [];

    /// <summary>
    /// What to say of the prefabs that could not be read now, as <paramref name="said"/> did not say it
    /// last: their instances keep what they were built of. <paramref name="said"/> becomes what is wrong now.
    /// </summary>
    internal static List<string> Newly(Dictionary<AssetGuid, string> said, List<(AssetGuid Prefab, string Why)> unread)
    {
        List<string> told = [.. unread
            .Where(each => !said.TryGetValue(each.Prefab, out string? was) || was != each.Why)
            .Select(each => $"instances of a prefab keep what they were built of: {each.Why}")];
        said.Clear();
        foreach ((AssetGuid prefab, string why) in unread)
        {
            said[prefab] = why;
        }

        return told;
    }

    /// <summary>Where the document open on its own reads its templates: this project's folder, each kept as it is read.</summary>
    private static IPrefabSource DocumentPrefabs() => DocumentBuilt.Reading(new PrefabFolder(Assets));

    /// <summary>
    /// Builds again every template placed in the document open on its own that changed since it was
    /// built - its file written while the document is open - keeping what the document changed in
    /// each; null where none changed, or no document is open.
    /// </summary>
    public PrefabRefreshed? RefreshDocumentPrefabs()
    {
        if (Document is not { } document)
        {
            return null;
        }

        var current = new PrefabFolder(Assets);
        List<(AssetGuid Prefab, string Why)> unread = [];
        IReadOnlyList<AssetGuid> changed = DocumentBuilt.Changed(current, unread);
        List<string> told = Newly(_documentUnread, unread);
        if (changed.Count == 0)
        {
            return told.Count == 0 ? null : new PrefabRefreshed(0, [], told);
        }

        PrefabRefreshed refreshed = PrefabRefresh.Refresh(_world, document, changed, DocumentBuilt.Before(current), DocumentBuilt.Reading(current), Assets);
        refreshed = refreshed with { Notes = [.. told, .. refreshed.Notes] };
        foreach (AssetGuid id in changed)
        {
            if (current.Open(id, null, out _) is SceneDocument now)
            {
                DocumentBuilt.Settle(id, now);
            }
        }

        return refreshed;
    }

    /// <summary>
    /// Builds again every instance in the open scene of a prefab that changed since it was built -
    /// a model imported again, a <c>.prefab</c> written - keeping what the scene changed in each;
    /// null where none changed.
    /// </summary>
    public PrefabRefreshed? RefreshPrefabs()
    {
        var current = new PrefabFolder(Assets);
        List<(AssetGuid Prefab, string Why)> unread = [];
        IReadOnlyList<AssetGuid> changed = Built.Changed(current, unread);
        List<string> told = Newly(_unread, unread);
        if (changed.Count == 0)
        {
            return told.Count == 0 ? null : new PrefabRefreshed(0, [], told);
        }

        PrefabRefreshed refreshed = PrefabRefresh.Refresh(_world, _scene, changed, Built.Before(current), Built.Reading(current), Assets);
        refreshed = refreshed with { Notes = [.. told, .. refreshed.Notes] };
        foreach (AssetGuid id in changed)
        {
            if (current.Open(id, null, out _) is SceneDocument now)
            {
                Built.Settle(id, now);
            }
        }

        return refreshed;
    }

    /// <summary>
    /// Replaces the scene's entities with the ones in a file, read before anything is unloaded: a
    /// file this build does not read leaves the scene as it was.
    /// </summary>
    /// <exception cref="SceneFormatException">The file is not a scene this build reads, and nothing changed.</exception>
    public SceneLoad Open(string path) => Open(SceneFile.Read(path), path);

    /// <summary>
    /// Replaces the scene's entities with the ones of <paramref name="document"/>, which
    /// <see cref="SceneFile.Read"/> read from <paramref name="path"/>.
    /// </summary>
    /// <remarks>
    /// Applying a scene only ever adds, so removing what is already there is done here - and
    /// "what is already there" is a question with an answer: everything in this scene, which is
    /// unloaded with it. The camera and the light are untouched, because they never were. Where the
    /// document cannot be built, what is open after is an empty scene.
    /// </remarks>
    public SceneLoad Open(SceneDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);

        _world.UnloadScene(_scene);
        Built.Clear();
        _unread.Clear();

        SceneLoad loaded;
        try
        {
            loaded = SceneFile.Open(_world, document, path, Assets, Prefabs());
        }
        catch
        {
            // What was open has gone either way, so what is open is an empty scene, as at a start.
            _scene = _world.CreateScene();
            throw;
        }

        _scene = loaded.Scene;
        Know(path);
        return loaded;
    }

    /// <summary>
    /// Replaces the scene's entities with a new scene's, made from <paramref name="document"/>: a
    /// scene no file holds yet, Untitled until it is saved.
    /// </summary>
    /// <remarks>What was open goes as it does when a file is opened; see <see cref="Open"/>.</remarks>
    public SceneLoad New(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        _world.UnloadScene(_scene);
        Built.Clear();
        _known = null;
        _unread.Clear();
        _scene = _world.CreateScene();
        return SceneFile.Apply(_world, document, _scene, Assets);
    }

    /// <summary>
    /// Puts the engine's camera where the Scene panel's is, writing its transform alone, and only
    /// when it has moved.
    /// </summary>
    /// <remarks>
    /// <b>One entity, not a query.</b> A query that may write every transform marks every one of them
    /// changed as it is let go of, and Bevy then marks, places and sends to the GPU again everything
    /// in the scene: a hundred thousand pyramids standing still cost as much as moving, every frame,
    /// paused or not. A write to one entity's field marks that entity alone.
    /// </remarks>
    private void PlaceCamera(Vector3 position, Quaternion rotation)
    {
        if (_camera == 0 || (_placed is { } placed && placed.Position == position && placed.Rotation == rotation))
        {
            return;
        }

        ReadOnlySpan<float> values = [rotation.X, rotation.Y, rotation.Z, rotation.W, position.X, position.Y, position.Z];
        for (int at = 0; at < values.Length; at++)
        {
            // The rotation's four numbers, then the translation's three: Transform's own order.
            _world.WriteComponent(_camera, _transform.Id, at * sizeof(float), MemoryMarshal.AsBytes(values.Slice(at, 1)));
        }

        _placed = (position, rotation);
    }

    /// <summary>Where the camera was last put, so a camera that has not moved is not written again.</summary>
    private (Vector3 Position, Quaternion Rotation)? _placed;
}
