using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The model a model's inspector shows a picture of: an instance of its prefab, apart from every
/// scene, held where its picked clip's playhead is, and turned round by dragging.
/// </summary>
/// <remarks>
/// <para>
/// <b>Apart, in the same world.</b> The instance is built from the prefab the model's import made,
/// into no scene, and handed to the engine's preview (<see cref="World.AdoptPreview"/>): the
/// hierarchy does not list it, a scene does not save it, Play's snapshot does not keep it, and only
/// the preview's camera draws it. It is built again when the model's import changes, and let go of
/// when the inspector shows something else.
/// </para>
/// <para>
/// <b>Held, not played.</b> The picked clip is posed at the playhead's time
/// (<see cref="World.Pose"/>), whatever the game's clock does, so the timeline alone moves it; with
/// none picked, the instance is built again, as the model was bound.
/// </para>
/// <para>
/// <b>On its Skeleton</b>, where the model names one (<see cref="ImportViewModel.Skeleton"/>): an
/// animation exported on its own has no mesh to show, so the instance is that model's, and the
/// clips are the inspected model's, played on it as an animator over it plays them.
/// </para>
/// </remarks>
public sealed class ModelPreview
{
    private const string Source = "preview";

    private readonly IEngineGateway _engine;
    private readonly ModelImports _models;
    private readonly Func<AssetDatabase> _database;

    // Touched only by work posted to the engine.
    private ulong _root;
    private IReadOnlyDictionary<string, ulong> _parts = new Dictionary<string, ulong>();
    private readonly Dictionary<string, ClipId> _clips = new(StringComparer.Ordinal);

    private string? _path;
    private string? _clipsOf;
    private int _version = -1;
    private (string Clip, float Time)? _posed;

    /// <summary>Makes the preview for an editor.</summary>
    /// <param name="engine">Where the instance is built and posed.</param>
    /// <param name="models">The project's model imports, whose prefabs are instanced.</param>
    /// <param name="database">The project's assets, as they are when an instance is built.</param>
    public ModelPreview(IEngineGateway engine, ModelImports models, Func<AssetDatabase> database)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(database);
        _engine = engine;
        _models = models;
        _database = database;
    }

    /// <summary>The instance's root once it is built, or zero. Engine thread only.</summary>
    internal ulong Instance => _root;

    /// <summary>The instance's entities by their names, as its build named them. Engine thread only.</summary>
    internal IReadOnlyDictionary<string, ulong> Parts => _parts;

    /// <summary>The model shown, by its path, or null.</summary>
    public string? Shown => _path;

    /// <summary>Why nothing is shown, in words; empty while the model is.</summary>
    public string Status { get; private set; } = string.Empty;

    /// <summary>Degrees round the model the camera is, from in front.</summary>
    public float Yaw { get; private set; } = 30f;

    /// <summary>Degrees above it.</summary>
    public float Pitch { get; private set; } = 15f;

    /// <summary>How many times as far as it takes to see all of it.</summary>
    public float Zoom { get; private set; } = 1f;

    /// <summary>
    /// Shows the model <paramref name="model"/> is the inspector of, posed as its timeline says,
    /// once a frame while its picture is drawn; null, or anything not a model, lets go of what was
    /// shown.
    /// </summary>
    /// <param name="model">The model's inspector, or null.</param>
    public void Follow(ImportViewModel? model)
    {
        if (model is not { IsModel: true })
        {
            Release();
            return;
        }

        string path = model.Skeleton ?? model.Path;
        if (_models.ArtifactOf(path) is not { } artifact || _models.IsImporting(path))
        {
            // The one shown stays while it is imported again; another model's is let go of.
            if (_path != path)
            {
                Release();
            }

            Status = _models.ProblemOf(path) is not null ? "Not shown: it could not be imported." : "Shown once it is imported.";
            return;
        }

        Status = string.Empty;
        int version = _models.VersionOf(path);

        // A clip unpicked has the instance built again, as the model was bound.
        bool unposed = model.Timeline.Clip is null && _posed is not null;
        if (_path != path || _version != version || unposed || _clipsOf != model.Path)
        {
            Build(path, artifact, version);
            _clipsOf = model.Path;
        }

        Pose(model.Timeline);
    }

    /// <summary>Lets go of the model shown, if there is one.</summary>
    public void Release()
    {
        Status = string.Empty;
        if (_path is null)
        {
            return;
        }

        _path = null;
        _clipsOf = null;
        _version = -1;
        _posed = null;
        LetGo();
    }

    /// <summary>
    /// Turns the camera round the model by a drag of <paramref name="across"/> and
    /// <paramref name="down"/> pixels: the model turns with the pointer, and a drag down shows it from
    /// further above.
    /// </summary>
    /// <param name="across">Pixels to the right.</param>
    /// <param name="down">Pixels down.</param>
    public void Orbit(float across, float down)
    {
        if (!float.IsFinite(across) || !float.IsFinite(down))
        {
            return;
        }

        Yaw = ((Yaw + (across * 0.5f)) % 360f + 360f) % 360f;
        Pitch = Math.Clamp(Pitch + (down * 0.5f), -89f, 89f);
        Send();
    }

    /// <summary>Moves the camera in, for a wheel turned away, or out, by <paramref name="notches"/>.</summary>
    /// <param name="notches">How far the wheel turned: positive away from the person.</param>
    public void ZoomBy(float notches)
    {
        if (!float.IsFinite(notches) || notches == 0f)
        {
            return;
        }

        Zoom = Math.Clamp(Zoom * MathF.Pow(0.9f, notches), 0.2f, 5f);
        Send();
    }

    private void Send()
    {
        (float yaw, float pitch, float zoom) = (Yaw, Pitch, Zoom);
        _engine.Post(world => world.OrbitPreview(yaw, pitch, zoom));
    }

    /// <summary>Builds the model's instance afresh, letting go of the one before.</summary>
    private void Build(string path, string artifact, int version)
    {
        if (_path is not null)
        {
            LetGo();
        }

        _path = path;
        _version = version;
        _posed = null;

        string prefab = ModelImporter.PrefabOf(artifact);
        AssetDatabase database = _database();
        (float yaw, float pitch, float zoom) = (Yaw, Pitch, Zoom);
        _engine.Post(world =>
        {
            SceneDocument document;
            try
            {
                using FileStream stream = File.OpenRead(prefab);
                document = SceneJson.Read(stream);
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or SceneFormatException)
            {
                Log.Write(LogSeverity.Warning, Source, $"{path} is not shown: its prefab could not be read: {unread.Message}");
                return;
            }

            SceneLoad load = SceneFile.Apply(world, document, SceneId.None, database);
            if (load.Entities.Count == 0)
            {
                return;
            }

            _root = load.Entities[0];
            _parts = load.Named;
            world.AdoptPreview(_root);
            world.OrbitPreview(yaw, pitch, zoom);
        });
    }

    /// <summary>Despawns the instance and lets go of the clips it was posed with.</summary>
    private void LetGo() =>
        _engine.Post(world =>
        {
            if (_root != 0)
            {
                CommandBuffer commands = world.CreateCommandBuffer();
                commands.Despawn(_root);
                world.Apply(commands);
                _root = 0;
                _parts = new Dictionary<string, ulong>();
            }

            world.AdoptPreview(0);
            foreach (ClipId clip in _clips.Values)
            {
                world.Release(clip);
            }

            _clips.Clear();
        });

    /// <summary>Holds the instance where the timeline's playhead is, or builds it again as it was bound.</summary>
    private void Pose(ClipTimeline timeline)
    {
        (string Clip, float Time)? wanted = timeline.Clip is { } clip ? (clip.Name, timeline.Time) : null;
        if (wanted == _posed)
        {
            return;
        }

        if (wanted is not { } pose)
        {
            return;
        }

        _posed = pose;
        string path = _clipsOf!;
        _engine.Post(world =>
        {
            if (_root == 0)
            {
                return;
            }

            try
            {
                if (!_clips.TryGetValue(pose.Clip, out ClipId id))
                {
                    id = world.LoadClip($"{path}#{pose.Clip}");
                    _clips[pose.Clip] = id;
                }

                world.Pose(_root, id, pose.Time);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{path}#{pose.Clip} could not be shown: {refused.Message}");
            }
        });
    }
}
