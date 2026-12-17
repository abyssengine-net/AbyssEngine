using System.Globalization;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The model of a store page's gallery as the Package Manager shows it on its stage: its poster until it is asked for;
/// then downloaded, the first time, imported as a project's model is, and shown in the engine's Package Manager preview
/// (<see cref="EditorPreview.PackageManager"/>), turned by dragging and moved in and out by the wheel.
/// </summary>
/// <remarks>
/// <para>
/// Its import is kept beside its download, in a folder of the importer's version (<see cref="ModelImporter.Version"/>),
/// so an editor with another importer imports it again. The world is told of it under a path in a package no file is
/// of (<see cref="Package"/>), and reads its meshes and textures from the import as it reads a project's model's: no
/// file of the project's or of a package's has that path.
/// </para>
/// <para>
/// Interface thread, but for the import, which runs on a thread of its own, and the work posted to the engine.
/// </para>
/// </remarks>
public sealed class StoreModel
{
    /// <summary>The most a model's file downloads: the store keeps none larger.</summary>
    public const long MostBytes = 50_000_000;

    /// <summary>The package a model is shown as a file of: the engine's own publisher's, which publishes none by this id.</summary>
    internal const string Package = "abyss.store";

    /// <summary>Where the camera starts round a model: a little to the side and above, as the Inspector's does.</summary>
    private const float DefaultYaw = 30f;

    private const float DefaultPitch = 15f;

    private readonly IEngineGateway _engine;
    private readonly Func<StoreMediaFiles> _files;
    private readonly object _gate = new();

    // The imports running, by the file each writes: a model asked for again while its import runs waits for that one
    // rather than writing the same files at once.
    private readonly Dictionary<string, Task<Prepared>> _imports = new(StringComparer.Ordinal);

    private Task<string>? _fetching;
    private Task<Prepared>? _preparing;

    // Whether anything was posted to the engine since it was last let go of: what letting go of it has to undo.
    private bool _posted;

    // Touched only by work posted to the engine.
    private ulong _root;
    private IReadOnlyDictionary<string, ulong> _parts = new Dictionary<string, ulong>();

    // Written on both threads, under _gate.
    private bool _showing;
    private string? _problem;

    // How many times a model was let go of, under _gate: a build posted before one of them shows nothing.
    private int _released;

    /// <param name="engine">Where the model is built and shown.</param>
    /// <param name="files">Where its file is downloaded to, and its import kept.</param>
    public StoreModel(IEngineGateway engine, Func<StoreMediaFiles> files)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(files);
        _engine = engine;
        _files = files;
        Stage = new PreviewStage(engine, EditorPreview.PackageManager);
    }

    /// <summary>The engine's Package Manager preview, and its light.</summary>
    public PreviewStage Stage { get; }

    /// <summary>The instance's root once it is built, or zero. Engine thread only.</summary>
    internal ulong Instance => _root;

    /// <summary>The instance's entities by their names, as its build named them. Engine thread only.</summary>
    internal IReadOnlyDictionary<string, ulong> Parts => _parts;

    /// <summary>The model on the stage; null for none.</summary>
    public StoreMedia? Shown { get; private set; }

    /// <summary>Whether it is being downloaded.</summary>
    public bool Fetching => _fetching is not null;

    /// <summary>Whether it is being imported, or read where it was imported before.</summary>
    public bool Importing => _preparing is not null;

    /// <summary>Whether the preview shows it, to be drawn in place of its poster.</summary>
    public bool Showing
    {
        get
        {
            lock (_gate)
            {
                return _showing;
            }
        }
    }

    /// <summary>Why it could not be shown; null where it could.</summary>
    public string? Problem
    {
        get
        {
            lock (_gate)
            {
                return _problem;
            }
        }
    }

    /// <summary>Degrees round the model the camera is, from in front.</summary>
    public float Yaw { get; private set; } = DefaultYaw;

    /// <summary>Degrees above it.</summary>
    public float Pitch { get; private set; } = DefaultPitch;

    /// <summary>How many times as far as it takes to see all of it.</summary>
    public float Zoom { get; private set; } = 1f;

    /// <summary>
    /// Shows <paramref name="model"/> on the stage, once a frame while it is drawn; another, or null, lets go of what was
    /// shown. A download or an import that came is taken on to the next step.
    /// </summary>
    /// <param name="model">The gallery's model on the stage, or null for none.</param>
    public void Follow(StoreMedia? model)
    {
        if (model?.Id != Shown?.Id)
        {
            Release();
            Shown = model;
        }

        if (model is not null)
        {
            Land();
        }
    }

    /// <summary>Downloads it where it is not kept, imports it, and shows it: what a click on its poster asks.</summary>
    public void Show()
    {
        if (Shown is not { } model || Fetching || Importing || Showing)
        {
            return;
        }

        lock (_gate)
        {
            _problem = null;
        }

        _fetching = _files().FetchAsync(KeyOf(model), model.Url, ".glb", MostBytes);
        Land();
    }

    /// <summary>Lets go of the model shown, if there is one: nothing is shown after.</summary>
    public void Release()
    {
        Shown = null;
        _fetching = null;
        _preparing = null;
        (Yaw, Pitch, Zoom) = (DefaultYaw, DefaultPitch, 1f);
        lock (_gate)
        {
            _released++;
            _showing = false;
            _problem = null;
        }

        if (!_posted)
        {
            return;
        }

        _posted = false;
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

            world.AdoptPreview(EditorPreview.PackageManager, 0);
        });
    }

    /// <summary>
    /// Turns the camera round the model by a drag of <paramref name="across"/> and <paramref name="down"/> pixels: the
    /// model turns with the pointer, and a drag down shows it from further above.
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

    /// <summary>Puts the camera back where it starts, framing the model afresh.</summary>
    public void ResetView()
    {
        (Yaw, Pitch, Zoom) = (DefaultYaw, DefaultPitch, 1f);
        Send();
        _engine.Post(world => world.ReframePreview(EditorPreview.PackageManager));
    }

    /// <summary>What names a model's file among the store's media.</summary>
    private static string KeyOf(StoreMedia model) => $"model:{model.Id}";

    private void Send()
    {
        if (!Showing)
        {
            return;
        }

        (float yaw, float pitch, float zoom) = (Yaw, Pitch, Zoom);
        _engine.Post(world => world.OrbitPreview(EditorPreview.PackageManager, yaw, pitch, zoom));
    }

    /// <summary>Takes a download that came on to its import, and an import that came on to the stage.</summary>
    private void Land()
    {
        if (_fetching is { IsCompleted: true } fetched)
        {
            _fetching = null;
            if (fetched.IsCompletedSuccessfully)
            {
                StoreMediaFiles files = _files();
                string file = fetched.Result;
                string name = Path.GetFileNameWithoutExtension(file);
                string artifact = Path.Combine(files.Folder, "models", ModelImporter.Version.ToString(CultureInfo.InvariantCulture), name + ModelImporter.Extension);
                string path = PackagePath.Join(Package, $"models/{name}.glb");
                AssetGuid id = AssetGuid.Parse(name);
                foreach (string done in _imports.Where(running => running.Value.IsCompleted).Select(running => running.Key).ToList())
                {
                    _imports.Remove(done);
                }

                if (!_imports.TryGetValue(artifact, out Task<Prepared>? importing))
                {
                    importing = Task.Run(() => Prepare(file, artifact, path, id));
                    _imports[artifact] = importing;
                }

                _preparing = importing;
            }
            else
            {
                Refused(fetched.Exception?.InnerException?.Message ?? "It could not be downloaded.");
            }
        }

        if (_preparing is { IsCompleted: true } prepared)
        {
            _preparing = null;
            if (!prepared.IsCompletedSuccessfully)
            {
                Refused($"The model could not be imported: {prepared.Exception?.InnerException?.Message}");
            }
            else if (prepared.Result.Problem is { } problem)
            {
                Refused(problem);
            }
            else
            {
                Build(prepared.Result);
            }
        }
    }

    /// <summary>
    /// Imports the model's file, where it was not imported by this importer before, and makes its prefab of what the
    /// import says: on a thread of its own, as an import reads the whole file.
    /// </summary>
    private static Prepared Prepare(string file, string artifact, string path, AssetGuid id)
    {
        string described = ModelImporter.DescriptionOf(artifact);
        ModelDescription description;
        try
        {
            if (!File.Exists(artifact) || !File.Exists(described))
            {
                ModelImporter.Import(file, ImportSettings.NothingSaid, artifact);
            }

            description = ModelDescription.Read(described);
        }
        catch (Exception failed) when (failed is AbyssException or IOException or InvalidDataException)
        {
            return new Prepared(path, artifact, null, $"The model could not be imported: {Unnamed(failed, file)}");
        }

        // A file beside the model is none of the store's: a .glb carries its images inside it.
        SceneDocument prefab = ModelPrefab.Build(description, path, id, keepHierarchy: false, _ => AssetGuid.None, notes: []);
        return new Prepared(path, artifact, prefab, null);
    }

    /// <summary>
    /// Why <paramref name="failed"/>, without the file it names, whose name is a hash nobody knows: what the engine says
    /// after naming the file, where it names it so, and otherwise all it says, the file called the model.
    /// </summary>
    private static string Unnamed(Exception failed, string file)
    {
        string said = failed is AbyssException refused ? refused.Detail : failed.Message;
        string named = $"`{file}` could not be imported: ";
        int at = said.IndexOf(named, StringComparison.Ordinal);
        return at >= 0 ? said[(at + named.Length)..] : said.Replace(file, "the model", StringComparison.Ordinal);
    }

    /// <summary>Has the engine build the model's instance and show it in the Package Manager's preview.</summary>
    private void Build(Prepared prepared)
    {
        int released;
        lock (_gate)
        {
            released = _released;
        }

        (float yaw, float pitch, float zoom) = (Yaw, Pitch, Zoom);
        bool lit = Stage.Lit;
        _posted = true;
        _engine.Post(world =>
        {
            lock (_gate)
            {
                if (released != _released)
                {
                    return;
                }
            }

            try
            {
                ModelImporter.Use(world, prepared.Path, prepared.Artifact);
            }
            catch (Exception unread) when (unread is AbyssException or IOException or InvalidDataException)
            {
                Refused($"The model's import could not be read: {Unnamed(unread, prepared.Artifact)}");
                return;
            }

            SceneLoad load = SceneFile.Apply(world, prepared.Prefab!, SceneId.None, AssetDatabase.Empty);
            if (load.Entities.Count == 0)
            {
                Refused("It holds nothing to show.");
                return;
            }

            _root = load.Entities[0];
            _parts = load.Named;
            world.AdoptPreview(EditorPreview.PackageManager, _root);
            world.OrbitPreview(EditorPreview.PackageManager, yaw, pitch, zoom);
            world.LightPreview(EditorPreview.PackageManager, lit);
            lock (_gate)
            {
                _showing = released == _released;
            }
        });
    }

    /// <summary>Says why it could not be shown, its poster shown again, to be asked for again; from either thread.</summary>
    private void Refused(string why)
    {
        lock (_gate)
        {
            _showing = false;
            _problem = why;
        }
    }

    /// <summary>
    /// A model imported, ready to be built: the path the world knows it by, its import, and its prefab; or why it could
    /// not be imported, and no prefab.
    /// </summary>
    private sealed record Prepared(string Path, string Artifact, SceneDocument? Prefab, string? Problem);
}
