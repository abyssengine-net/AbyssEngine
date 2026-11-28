using System.Collections.Concurrent;
using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Somewhere to put work that has to run where the world is.
/// </summary>
/// <remarks>
/// An interface, and a very small one, because it is the only thing in the panels that knows the
/// engine exists. A test supplies one that records what it was given; the shell supplies one that
/// queues it for the frame callback.
/// </remarks>
public interface IEngineGateway
{
    /// <summary>Runs <paramref name="work"/> on the engine thread, inside its next frame.</summary>
    void Post(Action<World> work);
}

/// <summary>
/// The editor's panels, and the one place that moves data between them and the engine.
/// </summary>
/// <remarks>
/// <para>
/// <b>The whole arrangement is two one-way trips.</b> A capture is taken on the engine thread and
/// read here; an edit is made here and posted back. Nothing holds a <see cref="World"/> across the
/// boundary and nothing waits on the other side, so a stalled frame makes the panels stale rather
/// than making the interface hang - which is the behavior an editor wants when the thing it is
/// inspecting is a game that can hitch.
/// </para>
/// <para>
/// <b>Refreshing is asked for, not awaited.</b> <see cref="Refresh"/> shows the capture that has
/// arrived and requests the next one, so the panels always run one capture behind. At ten a second
/// that is invisible, and it is what keeps the interface thread from ever blocking on a frame.
/// </para>
/// </remarks>
public sealed class EditorViewModel : ObservableObject
{
    /// <summary>What the project's engine version is said in the log as; see <see cref="Stamp"/>.</summary>
    private const string StampSource = "project";

    private readonly IEngineGateway _engine;
    private string? _texturesHome;
    private AssetDatabase? _texturesOf;
    private readonly WorldInspector _inspector = new();

    /// <summary>Tells the world's reader whether to list the game's interface: as the hierarchy asks for it, while the game plays.</summary>
    private void ListInterface() => _inspector.ShowInterface = Hierarchy.ShowInterface && Play.IsPlaying;
    private readonly AssetShelf _shelf = new();

    /// <summary>What the picked element holds under the Animation window's clip, by its enum's path, where the Inspector shows the clip's.</summary>
    private readonly Dictionary<(ulong Entity, ComponentId Component, string Path), string> _underClip = [];

    /// <summary>The numbers the picked element holds under the Animation window's clip, by their places, where the Inspector shows the clip's.</summary>
    private readonly Dictionary<(ulong Entity, ComponentId Component, int Offset), FieldValue> _underNumbers = [];

    /// <summary>
    /// Every entity that has been made again as another - a creation done again, a delete undone, a
    /// copy put back, what Stop brought back - and the one it was made again as; see
    /// <see cref="MadeEntity"/>.
    /// Written on the engine thread, read on both.
    /// </summary>
    private readonly ConcurrentDictionary<ulong, ulong> _remade = new();

    /// <summary>What was made or brought back last, to pick once a capture has it.</summary>
    private Pending? _pickWhen;

    /// <summary>
    /// What was under the pointer at the last click in the Scene panel, found on the engine thread and
    /// picked on the interface's; see <see cref="PickInScene"/>.
    /// </summary>
    private ScenePick? _scenePick;

    /// <summary>
    /// What a material file dropped in the Scene panel landed on, found on the engine thread and
    /// given it on the interface's; see <see cref="AssignInScene"/>.
    /// </summary>
    private SceneDrop? _sceneDrop;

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
    private PrefabQuestion? _prefabQuestion;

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
    /// What was seen in a rectangle dragged out in the Scene panel when it last changed, found on the
    /// engine thread and picked on the interface's; see <see cref="PickInBox"/>.
    /// </summary>
    private SceneBox? _sceneBox;

    /// <summary>
    /// While the changes of a <see cref="ManyChange"/> are posted, what each will make or bring back,
    /// to pick all of it together once a capture has it; null otherwise.
    /// </summary>
    private List<Func<ulong>>? _gathering;

    private SaveQuestion? _saveQuestion;
    private NewSceneChoice? _newSceneChoice;
    private DocumentStage? _stage;
    private History? _setAside;

    /// <summary>
    /// How the Scene panel's camera looked at the scene set aside as a prefab or a model was opened on
    /// its own, which leaving it looks again; null otherwise.
    /// </summary>
    private SceneCameraPlace? _sceneView;

    /// <summary>
    /// How the Scene panel's camera looked at the scene set aside while a prefab or a model is open on
    /// its own, which leaving it looks again; null otherwise: what is kept of where the scene was
    /// looked at meanwhile (see <see cref="SceneViews"/>).
    /// </summary>
    public SceneCameraPlace? SceneViewSetAside => _sceneView;

    /// <summary>Whether the prefab or the model just opened on its own is to be picked and framed once its top entity is listed.</summary>
    private bool _framing;

    /// <summary>What the last pick asked the inspector to show; see <see cref="ToInspect"/>.</summary>
    private Action? _toInspect;
    private VersionQuestion? _versionQuestion;
    private RestartQuestion? _restartQuestion;
    private PlayerDataQuestion? _playerDataQuestion;
    private BackupQuestion? _backupQuestion;
    private SceneChangedQuestion? _sceneChangedQuestion;
    private long _shown;
    private int _capturing;
    private string _status = "starting the engine...";

    /// <summary>Wires the panels up to an engine.</summary>
    /// <param name="engine">Where work that touches the world is sent.</param>
    public EditorViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;

        // A file a log line names is under the open game's folder.
        Logs.Home = () => Project.Home;

        // One selection, of whichever kind. Picking an entity puts a file down and picking a file
        // puts an entity down, because an inspector that shows whichever was touched last is an
        // inspector that is never showing what you expected.
        //
        // Neither of these can loop: the clearing call is a no-op when the other list has nothing
        // selected, and when it does have something its event carries the empty value, which
        // takes the branch that clears nothing.
        // A locked inspector goes on showing what it showed; unlocked, it shows what was picked meanwhile.
        Inspector.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(InspectorViewModel.IsLocked) && !Inspector.IsLocked)
            {
                _toInspect?.Invoke();
            }
        };

        Hierarchy.SelectionChanged += entity =>
        {
            // Several picked are each captured, and the inspector edits what they all carry: the one
            // picked last is the one it draws.
            ulong[] others = entity == 0 ? [] : [.. Hierarchy.PickedIds.Where(id => id != entity)];

            // Something else picked before what was made arrived: that is what is wanted now. Not a
            // pick let go of, which is what an undo that took the picked entity away looks like.
            if (_pickWhen is { } pending && entity != 0 && !pending.Entities.Any(each => each() == entity))
            {
                _pickWhen = null;
            }

            if (entity != 0)
            {
                Project.Deselect();
                Mix?.Unpick();
                Animator?.Unpick();
            }

            // Two halves of one click. The panel changes subject now rather than when a capture
            // next lands -- see InspectorViewModel.Inspect(ulong) for why that is the right way
            // round -- and, when that left it with something to fill in, a capture is asked for
            // straight away so it arrives on the next frame rather than at the next tick of the
            // refresh. Held back while the inspector is locked, the capture with it.
            ToInspect(() =>
            {
                _inspector.Selected = entity;
                _inspector.Also = others;
                if (Inspector.Inspect(entity, others))
                {
                    RequestCapture();
                }
            });
        };

        Project.Inspecting += file =>
        {
            if (file is not null)
            {
                Hierarchy.Deselect();
                Mix?.Unpick();
                Animator?.Unpick();
            }

            // A controller picked is what the Animator panel shows, as an entity naming one is.
            if (file is ControllerFileViewModel controller)
            {
                Animator?.FollowFile(controller.Path);
            }

            // A material file's material is read by every capture while it is picked, and one is
            // asked for at once, so its rows come the frame after the click.
            ToInspect(() =>
            {
                Inspector.Inspect(file);
                _inspector.MaterialFile = (file as MaterialFileViewModel)?.AssetPath;
                if (file is MaterialFileViewModel)
                {
                    RequestCapture();
                }
            });
        };

        // A file left with its import settings not applied is asked about, whatever was picked instead.
        Inspector.Left += Left;

        // A change is posted and remembered in one step, so there is no way to make one without
        // the other -- which is the failure an undo stack actually has, rather than a wrong entry.
        Inspector.Changed += change =>
        {
            if (Refused() || Keyed(change) is not { } own)
            {
                return;
            }

            change = Overriding(Unshown(own));
            Post(change, forward: true);
            History.Record(change);
        };

        // An entity dragged somewhere else in the hierarchy, made, renamed, duplicated or deleted
        // there, the same way; made at the top, where the Scene panel looks.
        Hierarchy.MadeAt = MadeAt;
        Hierarchy.Changed += change =>
        {
            if (Refused())
            {
                return;
            }

            Post(change, forward: true);
            History.Record(change);

            // Made from a menu or a key, it is named next; made again by a redo, or of a file
            // dropped, named after it, it is not.
            if (change is CreateChange { What.Dropped: false } && _pickWhen is { } made)
            {
                _pickWhen = made with { Rename = true };
            }
        };

        History.Replay += Replay;

        // A UI document's inspector writes its file at once; what it wrote is kept to take back.
        Project.DocumentEdited += change => History.Record(change);

        // What is copied is kept by the engine as it is now, and what was copied before let go of.
        // Nothing of it is a change: a copy changes nothing in the world.
        Hierarchy.ClipboardChanged += (now, was) =>
        {
            foreach (Clipboard before in was.Where(clip => !clip.IsCut))
            {
                _engine.Post(world => world.ForgetEntities(before.Token));
            }

            foreach (Clipboard copied in now.Where(clip => !clip.IsCut))
            {
                _engine.Post(world => Quietly(() => Keep(world, copied)));
            }
        };

        // The Add Component list is read when it is opened, with the next capture.
        Inspector.AddComponent.CatalogWanted += () =>
        {
            _inspector.WantCatalog();
            RequestCapture();
        };

        // A project's textures imported into its cache, in the background, as its folders are read:
        // a project opened opens its cache, and a folder read again looks at its textures again.
        Textures = new TextureImports(engine);
        Project.Textures = Textures;

        // Its sound clips the same way, those asked to be Vorbis, ADPCM or PCM.
        Clips = new AudioImports(engine);
        Project.Clips = Clips;

        // And the one clip whose inspector lets it be heard.
        Sounds = new SoundPreview(engine, Clips, () => Project.Database);
        Particles = new ParticlePreview(engine);

        // And the layers sprites are drawn in, read as a game opens, as its buses are.
        Sorting = new SortingLayersViewModel(engine);
        Ui = new UiSettingsViewModel(engine, path => Project.IdentityOf(path));
        Time = new TimeSettingsViewModel(engine);
        AddOnSettings = new AddOnSettingsViewModel(engine) { DatabaseOf = () => Project.Database };
        Layers = new LayersViewModel(engine);
        Input = new InputActionsViewModel(engine);
        Input.Changed += change =>
        {
            Post(change, forward: true);
            History.Record(change);
        };
        SettingsPages = new SettingsPagesViewModel(engine)
        {
            PathOf = id => Project.Database.PathOf(id),
            IdOf = path => Project.Database.IdOf(path),
        };
        SettingsPages.Changed += change =>
        {
            Post(change, forward: true);
            History.Record(change);
        };

        // The game's languages and its string tables: what Project Settings' Localization page and
        // the Localization window edit, each edit undone as a file written whole.
        Localization = new LocalizationViewModel(engine)
        {
            TablesOf = () => Project.StringTables,
            LocalizedOf = () => LocalizedAsset.AllIn(Project.Database),
            IdOf = path => Project.Database.IdOf(path),
            MakeTable = () => Project.NewStringTable() is { Done: true } && Project.Picked is AssetEntryViewModel { AssetPath: { } made } ? made : null,
        };
        Localization.Changed += change =>
        {
            Post(change, forward: true);
            History.Record(change);
        };

        // Several tables written together, an import's, undone together.
        Localization.ChangedTogether += (changes, name) => Do(new ManyChange(changes, name));
        SpriteEditor = new SpriteEditorViewModel(() => Project.Database, Textures);
        TilePalette = new TilePaletteViewModel(() => Project.Database, TilePainting, Textures);

        // A tile set's slices written from the palette, read again by a Sprite Editor showing them
        // with nothing of its own to apply.
        TilePalette.Written += image =>
        {
            if (SpriteEditor.Path == image && !SpriteEditor.Changed)
            {
                SpriteEditor.Reread();
            }
        };

        // And the buses every sound plays on, read as a game opens; an effect picked in one is what
        // the inspector shows, one selection with entities and files.
        Mix = new AudioMixViewModel(engine);
        Mix.PickedChanged += picked =>
        {
            if (picked is null)
            {
                ToInspect(() =>
                {
                    if (Inspector.File is BusEffectViewModel)
                    {
                        Inspector.Inspect((InspectedFileViewModel?)null);
                    }
                });
                return;
            }

            Hierarchy.Deselect();
            Project.Deselect();
            ToInspect(() => Inspector.Inspect(Mix.Inspection));
        };

        // Its models' meshes into the same cache, the same way.
        Models = new ModelImports(engine);
        Project.Models = Models;

        // The Animator panel: a controller's states, edited as a list, each edit undone as a
        // material file's is, and a state or a layer picked one selection with the rest.
        Animator = new AnimatorViewModel(engine, () => Project.Database.Root.Length > 0 ? Project.Database.Root : null, () => Project.Database, ClipChoices, () => Play.IsPlaying, ModelChoices, ModelBones);
        Animator.Changed += change =>
        {
            Post(change, forward: true);
            History.Record(change);
        };

        // The Animation window: the picked entity's clips, a clip file's edits written and kept for
        // an undo as the Animator panel's are, and an Animator given where Create asks for one.
        AnimationWindow = new AnimationWindowViewModel(engine, () => Project.Database, () => Project.EventTypes, () => Project.CurveFields, NewFilesFolder, () => Project.Rescan(), Animated)
        {
            CurveTurns = () => Project.CurveTurns,
        };
        AnimationWindow.Changed += change =>
        {
            Post(change, forward: true);
            History.Record(change);
        };
        AnimationWindow.AnimatorWanted += wanted =>
        {
            _animateWhen = wanted;
            Animate();
        };
        Project.ClipOpened += clip =>
        {
            AnimationWindow.FollowFile(clip);
            AnimationWindowShown?.Invoke();
        };
        Project.ClipEdited = change =>
        {
            Post(change, forward: true);
            History.Record(change);
        };
        Project.DataEdited = change =>
        {
            Post(change, forward: true);
            History.Record(change);
        };
        Project.LocalizedEdited = change =>
        {
            Post(change, forward: true);
            History.Record(change);
        };
        Project.LanguagesOf = () => Localization.Enabled ? [.. Localization.Languages.OrderBy(language => language != Localization.Default)] : [];
        Animator.PickedChanged += picked =>
        {
            if (picked is null)
            {
                ToInspect(() =>
                {
                    if (Inspector.File is ControllerStateViewModel or ControllerLayerViewModel)
                    {
                        Inspector.Inspect((InspectedFileViewModel?)null);
                    }
                });
                return;
            }

            Hierarchy.Deselect();
            Project.Deselect();
            Mix.Unpick();
            ToInspect(() => Inspector.Inspect(picked));
        };
        // A stylesheet's rule picked in the Style Sheets panel, shown in the Inspector; each change
        // to a sheet one step of Ctrl+Z. The Project panel keeps the sheet it picked, which is what
        // the panel shows with no document open.
        // The game's interface listed as the hierarchy asks for it, and only while the game plays.
        Play.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(PlayViewModel.IsPlaying))
            {
                ListInterface();
            }
        };
        Hierarchy.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(HierarchyViewModel.ShowInterface))
            {
                ListInterface();
            }
        };

        StyleSheets.AssetRoot = () => Project.Root;
        StyleSheets.InReach = SheetsInReach;
        StyleSheets.Edited += change => History.Record(change);
        StyleSheets.PickedChanged += picked =>
        {
            if (picked is null)
            {
                ToInspect(() =>
                {
                    if (Inspector.File is StyleRuleViewModel)
                    {
                        Inspector.Inspect((InspectedFileViewModel?)null);
                    }
                });
                return;
            }

            Hierarchy.Deselect();
            Mix.Unpick();
            ToInspect(() => Inspector.Inspect(picked));
        };
        Project.ControllerOpened += path =>
        {
            Animator.FollowFile(path);
            AnimatorShown?.Invoke();
        };

        // A string table double-clicked in the Project panel, open in the Localization window.
        Project.StringTableRequested += path =>
        {
            Localization.OpenTable(path);
            LocalizationShown?.Invoke();
        };

        // A slice double-clicked in the Project panel, shown in the Sprite Editor; and the panel's
        // slices shown again as the Sprite Editor writes them.
        Project.SliceOpened += (image, slice) =>
        {
            if (SpriteEditor.Path != image ? OpenSpriteEditor(image) : true)
            {
                SpriteEditor.Pick(slice);
                SpriteEditorShown?.Invoke();
            }
        };
        SpriteEditor.Applied += _ => Project.SlicesChanged();
        Preview = new ModelPreview(engine, Models, () => Project.Database);

        // Every file's identity and where it is, told to the world whenever either database is read,
        // so a material file's image or shader moved or renamed is found by its identity.
        Project.Identified += TellIdentities;

        // And the variants drawing asks the game's shaders for, compiled into the same cache.
        Variants = new ShaderVariants(engine);
        Project.Variants = Variants;
        VariantsPage = new ShaderVariantsPageViewModel(Variants, () => Project.Shaders);
        VersionControl = new VersionControlViewModel(() => Project.PutInTrash);
        Services = new OnlineProjectViewModel(() => Account);
        LargeFiles = new LargeFilesViewModel(VersionControl, Services);
        CloudBuilds = new CloudBuildViewModel(() => Account, Services);
        CrashReport = new CrashReportViewModel(() => Account);

        // And every asset of the game written into the pack a built game reads, from all three.
        Pack = new PackBuilder(engine, Project, Textures, Models, Variants)
        {
            Declared = () => [.. SettingsPages.Pages.Select(page => page.Type)],
            DataAssetTypes = () => Project.DataAssetTypes,
        };

        // And the game built into a folder: that pack, and the executable that plays it beside it.
        Build = new GameBuilder(Project, Pack);

        // And the window that says what goes into a build, and starts one.
        BuildSettings = new BuildSettingsViewModel(Project, Build, Pack);

        // And the Game panel's screenshots, which say what became of each in the status line.
        Screenshots = new ScreenshotViewModel(Project, Say, () => Preferences.Screenshots);
        Video = new VideoViewModel(Project, Say, () => Preferences.Videos);
        Addressables = new AddressablesViewModel(() => Project.Database, () => Project.Home);
        Packages = new PackagesViewModel(() => new PackageRegistry(Preferences.Registry), Project, () => Account);
        ProjectSettings = new ProjectSettingsViewModel(Project)
        {
            Declared = () => SettingsPages.Pages.Select(page => (page.Title, page.FieldNames)),
            Signing = () => Build.Signing,
            BuildPlatform = () => BuildSettings.Platform,
        };

        // And the signing keys sent to the online project's secrets, for its cloud builds.
        CloudKeys = new CloudKeysViewModel(() => Account, Services, () => Build.Signing, () => ProjectSettings.Player);

        // A build sent to the cloud for a store took Player's number, which the store takes once only.
        CloudBuilds.StoreNumberSent += Raise;

        // A build App Store Connect took with Player's build number, which it takes once only.
        Build.Built += built =>
        {
            if (built.Uploaded is { } number && built.Platform is { } platform)
            {
                Raise(platform, number);
            }
        };

        void Raise(GamePlatform platform, int number)
        {
            if (platform == GamePlatform.Android)
            {
                ProjectSettings.RaiseAndroidVersionCode(number);
            }
            else
            {
                ProjectSettings.RaiseIOSBuildNumber(number);
            }
        }

        Project.AudioApplied = (path, settings) => _engine.Post(world => world.UseAudioSettings(path, settings));
        // What the entity the Inspector shows changed of its prefab, read with each capture.
        _inspector.Differences = (world, entity) =>
        {
            AssetDatabase database = Project.Database;
            return SceneFile.Differences(world, entity, database, new PrefabFolder(database), Writing());
        };

        Project.Scanned += () =>
        {
            // A package come or gone first: what is read of it next is read from its folder.
            TellPackages();
            TellAudio();

            // A string table come, gone or written by something else, read again and told.
            Localization.Refresh();

            // A prefab's file may be another now, a variant or not: its name is read again as asked.
            _prefabNames.Clear();
            _prefabNamesAsked.Clear();
            _prefabTargets.Clear();

            if (Project.Home != _texturesHome || !ReferenceEquals(Project.Database, _texturesOf))
            {
                // Another project: the image the Sprite Editor had is not in it.
                if (Project.Home != _texturesHome)
                {
                    SpriteEditor.Close();
                }

                Mix.Open(Project.Home);
                Sorting.Open(Project.Home);
                Ui.Open(Project.Home);
                Time.Open(Project.Home);
                AddOnSettings.Open(Project.Home);
                Layers.Open(Project.Home);
                SettingsPages.Open(Project.Home);
                Localization.Open(Project.Home);
                Input.Open(Project.Home);
                Scene.Snapping.Open(Project.Home);
                _texturesHome = Project.Home;
                _texturesOf = Project.Database;
                Textures.Open(Project.Home, Project.Database, () => Project.Images);
                Models.Open(Project.Home, Project.Database, () => Project.ModelFiles);
                Clips.Open(Project.Home, Project.Database, () => Project.AudioClips);
                Variants.Open(Textures.Cache.Root, Project.Home);
                VersionControl.Open(Project.Home, look: UsesGit);
                Services.Open(Project.Home);
                CloudBuilds.Open(Project.Home);
                CloudKeys.Open(Project.Home);
                return;
            }

            Textures.Sync();
            Models.Sync();
            Clips.Sync();
            VersionControl.Changed();
        };
    }

    /// <summary>The project's textures, imported into its cache in the background; see <see cref="TextureImports"/>.</summary>
    public TextureImports Textures { get; }

    /// <summary>The project's models' meshes, imported into its cache in the background; see <see cref="ModelImports"/>.</summary>
    public ModelImports Models { get; }

    /// <summary>
    /// Imports each of <paramref name="paths"/> again from its file, whatever its import holds:
    /// Reimport. For a file changed in a way the editor cannot see - written over at the same size
    /// and time - or an import that went wrong; a file changed while the editor was closed is
    /// imported again as it opens, and one changed while it is open as it changes.
    /// </summary>
    /// <param name="paths">Models, images and sounds, by their paths under the asset root; anything else is left alone.</param>
    public void Reimport(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        foreach (string path in paths)
        {
            switch (AssetShelf.FlavorOf(path))
            {
                case AssetFlavor.Model:
                    Models.Want(path, fresh: true);
                    break;
                case AssetFlavor.Image:
                    Textures.Reimport(path);
                    break;
                case AssetFlavor.Audio:
                    Clips.Reimport(path);
                    break;
            }
        }

        if (paths.Count > 0)
        {
            Log.Write(LogSeverity.Info, "editor", paths.Count == 1 ? $"importing {paths[0]} again" : $"importing {paths.Count} files again");
        }
    }

    /// <summary>The project's sound clips asked to be Vorbis, ADPCM or PCM, imported into its cache in the background; see <see cref="AudioImports"/>.</summary>
    public AudioImports Clips { get; }

    /// <summary>The sound clip a clip's inspector lets be heard; see <see cref="SoundPreview"/>.</summary>
    public SoundPreview Sounds { get; }

    /// <summary>The particles the Scene panel plays of what is picked while the game is edited; see <see cref="ParticlePreview"/>.</summary>
    public ParticlePreview Particles { get; }

    /// <summary>
    /// The providers of particle colliders the world has registered, as of a moment ago: what an
    /// emitter's Collide With lists. Asked of the world again, a second after it was last, as it is
    /// read; empty until the world first answers.
    /// </summary>
    public IReadOnlyList<ParticleColliderProvider> ParticleColliders()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _collidersAsked) >= 1000 && Interlocked.CompareExchange(ref _collidersAsking, 1, 0) == 0)
        {
            Interlocked.Exchange(ref _collidersAsked, now);
            _engine.Post(world =>
            {
                Volatile.Write(ref _particleColliders, world.Particles.Colliders);
                Volatile.Write(ref _collidersAsking, 0);
            });
        }

        return Volatile.Read(ref _particleColliders);
    }

    private IReadOnlyList<ParticleColliderProvider> _particleColliders = [];

    // When the providers were last asked of the world, and whether that is yet to be answered.
    private long _collidersAsked = long.MinValue / 2;
    private int _collidersAsking;

    /// <summary>The Audio tab: the game's buses, which every sound plays on; see <see cref="AudioMixViewModel"/>.</summary>
    public AudioMixViewModel Mix { get; }

    /// <summary>The Layers page's Sorting Layers: the layers sprites are drawn in; see <see cref="SortingLayersViewModel"/>.</summary>
    public SortingLayersViewModel Sorting { get; }

    /// <summary>Project Settings' UI: the theme every document is styled by, and the screen documents are laid out for.</summary>
    public UiSettingsViewModel Ui { get; }

    /// <summary>Project Settings' Time page: the game's fixed timestep, its largest frame and its time scale.</summary>
    public TimeSettingsViewModel Time { get; }

    /// <summary>Project Settings' Add-ons page: the content address a built game downloads its add-ons from.</summary>
    public AddOnSettingsViewModel AddOnSettings { get; }

    /// <summary>Project Settings' Layers: the project's 32 layers by name.</summary>
    public LayersViewModel Layers { get; }

    /// <summary>The pages of Project Settings that a game's and its packages' code declare, Physics 2D's among them.</summary>
    public SettingsPagesViewModel SettingsPages { get; }

    /// <summary>Project Settings' Localization page and the Localization window: the game's languages and its string tables.</summary>
    public LocalizationViewModel Localization { get; }

    /// <summary>Project Settings' Input page: the game's maps, actions and bindings.</summary>
    public InputActionsViewModel Input { get; }

    /// <summary>The Animator panel: the followed controller's states, edited as a list, and lit as the game plays; see <see cref="AnimatorViewModel"/>.</summary>
    public AnimatorViewModel Animator { get; }

    /// <summary>The Style Sheets panel: the sheets in reach and their rules; see <see cref="StyleSheetsViewModel"/>.</summary>
    public StyleSheetsViewModel StyleSheets { get; } = new();

    private (string File, DateTime Written, IReadOnlyList<string> Sheets) _stageSheets = (string.Empty, default, []);

    /// <summary>
    /// The sheets the Style Sheets panel shows: with a UI document open on its own, those its file
    /// names and the project's theme; otherwise each stylesheet picked in the Project panel.
    /// </summary>
    private IReadOnlyList<string> SheetsInReach()
    {
        if (Stage is { IsUi: true } stage && Project.Root.Length > 0)
        {
            string file = Path.Combine(Project.Root,stage.Path.Replace('/', Path.DirectorySeparatorChar));
            DateTime written = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : default;
            if (_stageSheets.File != file || _stageSheets.Written != written)
            {
                IReadOnlyList<string> named = written == default
                    ? []
                    : [.. UiDocumentFiles.SheetsIn(File.ReadAllText(file)).Select(sheet => sheet.Path)];
                _stageSheets = (file, written, named);
            }

            return Ui.Theme is { Length: > 0 } theme ? [.. _stageSheets.Sheets, theme] : _stageSheets.Sheets;
        }

        return [.. Project.PickedItems
            .OfType<AssetEntryViewModel>()
            .Select(entry => entry.AssetPath)
            .OfType<string>()
            .Where(path => path.EndsWith(StyleSheetFiles.Extension, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>The Animation window: the picked entity's clips, or a clip file's, edited on a timeline; see <see cref="AnimationWindowViewModel"/>.</summary>
    public AnimationWindowViewModel AnimationWindow { get; }

    /// <summary>The Animator the Animation window's Create asked for, until the entity has it.</summary>
    private AnimateRequest? _animateWhen;

    /// <summary>Whether an Animator has been asked for on the entity of <see cref="_animateWhen"/>.</summary>
    private bool _animatorAsked;

    /// <summary>
    /// Gives the entity the Animation window's Create asked for an Animator running its controller: its
    /// Controller slot set once the inspector shows an Animator on it, Add Component's Animator asked
    /// for first where it carries none. Let go of once another entity is picked.
    /// </summary>
    private void Animate()
    {
        if (_animateWhen is not { } wanted)
        {
            return;
        }

        if (Hierarchy.SelectedId != wanted.Entity)
        {
            (_animateWhen, _animatorAsked) = (null, false);
            return;
        }

        if (Inspector.Components.FirstOrDefault(component => component.Name == Abyss.Core.Scenes.ModelPrefab.Animator) is { } animator)
        {
            if (animator.Fields.FirstOrDefault(field => field.Asset == FieldAsset.Controller) is { } controller)
            {
                // A UI element's plays on real time, so a menu animates while the game is paused.
                if (wanted.Unscaled && animator.Fields.FirstOrDefault(field => field.Name == "unscaled_time" && field.IsFlag) is { } unscaled)
                {
                    unscaled.Values[0].Flag = true;
                }

                controller.Refer(wanted.Id);
                (_animateWhen, _animatorAsked) = (null, false);
            }

            return;
        }

        if (!_animatorAsked)
        {
            _animatorAsked = true;
            Inspector.Add(Abyss.Core.Scenes.ModelPrefab.Animator);
        }
    }

    /// <summary>
    /// Where the Animation window's Create makes a clip and a controller, under the assets: the folder
    /// open in the Project panel, where the person is looking - empty for the assets' own - or, while
    /// it is outside them or a package's, the folder the open scene's file is in; null where neither is.
    /// </summary>
    private string? NewFilesFolder()
    {
        FolderViewModel open = Project.Open;
        if (Project.TakesMaterials(open))
        {
            // Under the asset root, or the root itself, which has no path of its own; not a package's.
            string? asset = Project.AssetPathOf(open);
            if (asset is null)
            {
                return string.Empty;
            }

            if (!asset.Contains("://", StringComparison.Ordinal))
            {
                return asset;
            }
        }

        return SceneFolder();
    }

    /// <summary>The open scene's folder under the asset root, or null where no scene is open from a file there.</summary>
    private string? SceneFolder()
    {
        string root = Project.Database.Root;
        string? open = Stage?.Path ?? Hierarchy.Headings.FirstOrDefault(heading => !heading.IsOutside && heading.Path.Length > 0)?.Path;
        if (root.Length == 0 || open is not { } file)
        {
            return null;
        }

        string full = System.IO.Path.IsPathRooted(file) ? file : System.IO.Path.Combine(root, file);
        if (System.IO.Path.GetDirectoryName(full) is not { } folder)
        {
            return null;
        }

        string relative = System.IO.Path.GetRelativePath(root, folder);
        return relative == "." || relative.StartsWith("..", StringComparison.Ordinal) || System.IO.Path.IsPathRooted(relative) ? null
            : relative.Replace('\\', '/');
    }

    /// <summary>Raised when an animator controller is opened, for the Animator panel to be brought forward.</summary>
    public event Action? AnimatorShown;

    /// <summary>The Sprite Editor: an image cut into slices; see <see cref="SpriteEditorViewModel"/>.</summary>
    public SpriteEditorViewModel SpriteEditor { get; }

    /// <summary>The Scene panel's tools that paint a picked Tilemap, and the brush they lay; see <see cref="ViewModels.TilePainting"/>.</summary>
    public TilePainting TilePainting { get; } = new();

    /// <summary>The Tile Palette: the picked Tilemap's tile set, to pick the brush from; see <see cref="TilePaletteViewModel"/>.</summary>
    public TilePaletteViewModel TilePalette { get; }

    /// <summary>Raised when an image is opened in the Sprite Editor, for its panel to be brought forward.</summary>
    public event Action? SpriteEditorShown;

    /// <summary>Raised when a clip file is opened in the Animation window, for its panel to be brought forward.</summary>
    public event Action? AnimationWindowShown;

    /// <summary>Raised when a string table is opened in the Localization window, for its panel to be brought forward.</summary>
    public event Action? LocalizationShown;

    /// <summary>Each model's clip names as its import last said them, by the model's path, with when that was written.</summary>
    private readonly Dictionary<string, (DateTime Written, IReadOnlyList<string> Names)> _clipNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime Written, IReadOnlyList<MeshChoice> Meshes)> _meshNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each model's bones as its import last listed them, by the model's path, with when the import was written.</summary>
    private readonly Dictionary<string, (DateTime Written, IReadOnlyList<MaskBone> Bones)> _modelBones = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The model a model's inspector shows a picture of; see <see cref="ModelPreview"/>.</summary>
    public ModelPreview Preview { get; }

    /// <summary>The variants drawing asks the game's shaders for, compiled into the cache in the background; see <see cref="ShaderVariants"/>.</summary>
    public ShaderVariants Variants { get; }

    /// <summary>Project Settings' Shader Variants: the game's list of them, to look through, take from and add to.</summary>
    public ShaderVariantsPageViewModel VariantsPage { get; }

    /// <summary>Window > Version Control: Git in the editor, and each file's state for the Project panel; see <see cref="VersionControlViewModel"/>.</summary>
    public VersionControlViewModel VersionControl { get; }

    /// <summary>Project Settings' Services: the online project the game is linked to; see <see cref="OnlineProjectViewModel"/>.</summary>
    public OnlineProjectViewModel Services { get; }

    /// <summary>Project Settings > Version Control's Large Files: the game's Git LFS; see <see cref="LargeFilesViewModel"/>.</summary>
    public LargeFilesViewModel LargeFiles { get; }

    /// <summary>Build Settings' Cloud Build: the game built on abyssengine.net's machines; see <see cref="CloudBuildViewModel"/>.</summary>
    public CloudBuildViewModel CloudBuilds { get; }

    /// <summary>Player's Cloud Key: the signing keys sent to the online project's secrets; see <see cref="CloudKeysViewModel"/>.</summary>
    public CloudKeysViewModel CloudKeys { get; }

    /// <summary>
    /// Whether the project is looked at with Git as it opens: on in the editor; off in a build from
    /// the command line, and in a test's editor, which would otherwise run git in every folder it
    /// makes and keep it from being deleted while git runs there.
    /// </summary>
    public bool UsesGit { get; set; }

    /// <summary>The game's assets written into its packs in the background, by a build or by <see cref="BuildPacks"/>; see <see cref="PackBuilder"/>.</summary>
    public PackBuilder Pack { get; }

    /// <summary>Why Build Packs cannot start now, or null when it can: no game open, or a build under way.</summary>
    public string? WhyNotBuildPacks =>
        Project.Home.Length == 0 ? "There is no game open"
        : Pack.Busy ? "The packs are being built"
        : Build.Busy ? "The game is being built"
        : null;

    /// <summary>
    /// Window > Addressables' Build Packs: every pack built again into the game's own builds folder,
    /// beside its executable, which is not built again - what changing a group's content or a scene
    /// needs, at a pack build's pace rather than a whole build's. A pack an earlier build left there is
    /// taken away, as a build there takes it.
    /// </summary>
    /// <returns>Whether it started; <see cref="WhyNotBuildPacks"/> says why not.</returns>
    public bool BuildPacks()
    {
        if (WhyNotBuildPacks is not null)
        {
            return false;
        }

        GameBuilder.Prepare(Project.Home);
        Pack.Start(Path.Combine(GameBuilder.PacksFor(Project.Home), Abyss.Core.Pack.Main), clean: true, addOns: PackBuilder.AddOnsBeside(GameBuilder.FolderFor(Project.Home)));
        return true;
    }

    /// <summary>The game built into a folder, its pack and its executable, in the background; see <see cref="GameBuilder"/>.</summary>
    public GameBuilder Build { get; }

    /// <summary>File > Build Settings: the scenes in the build, and Build and Build And Run; see <see cref="BuildSettingsViewModel"/>.</summary>
    public BuildSettingsViewModel BuildSettings { get; }

    /// <summary>The Game panel's screenshots, by its camera button and F12; see <see cref="ScreenshotViewModel"/>.</summary>
    public ScreenshotViewModel Screenshots { get; }

    /// <summary>The Game panel's videos, by its Record button and Shift+F12; see <see cref="VideoViewModel"/>.</summary>
    public VideoViewModel Video { get; }

    /// <summary>
    /// The size the Game panel draws the game at: Automatic, the panel's own, or a size of the list
    /// (<see cref="ViewSizes"/>), turned or not, the game drawn at it and scaled to fit the panel.
    /// Kept with the layout.
    /// </summary>
    public SizeChoice GameSize { get; } = new();

    /// <summary>The sizes the person typed under Custom, the Game panel's and the screenshots' alike; kept with the layout.</summary>
    public CustomSizes CustomSizes { get; } = new();

    /// <summary>Window > Addressables: every addressable file, by address, with its labels.</summary>
    public AddressablesViewModel Addressables { get; }

    /// <summary>Window > Package Manager: the game's packages and the registry's, installed, exported, removed and made.</summary>
    public PackagesViewModel Packages { get; }

    /// <summary>Help > About: the editor's version and copyright, what it runs on and what it is built on.</summary>
    public AboutViewModel About { get; } = new();

    /// <summary>The manual at this editor's version: Help > Manual and Scripting API, a component's <b>?</b>, and F1.</summary>
    public ManualViewModel Manual { get; } = new();

    /// <summary>The report offered as the editor opens after a session that never ended, and Help > Report a Bug and Show Log Folder.</summary>
    public CrashReportViewModel CrashReport { get; }

    /// <summary>
    /// What a person sets of the editor itself, Edit > Preferences: where the package registry is.
    /// Their own file's, <see cref="EditorPreferences.DefaultFile"/>, unless given another, as a test is.
    /// </summary>
    public EditorPreferences Preferences { get; set; } = new(EditorPreferences.DefaultFile);

    /// <summary>
    /// The editor signed in to the Abyss Engine website, at the right of the bar across the top; see
    /// <see cref="AccountViewModel"/>. Nothing is read of the computer's sign-in until its
    /// <see cref="AccountViewModel.Begin"/>, which the editor calls as it starts and a test does not.
    /// </summary>
    public AccountViewModel Account { get; set; } = new(AbyssSite.FromEnvironment(), SecretStores.ForThisComputer(), AccountViewModel.DeviceName(Environment.MachineName));

    /// <summary>Edit > Project Settings: Player, the game's name, version, icon and window; see <see cref="ProjectSettingsViewModel"/>.</summary>
    public ProjectSettingsViewModel ProjectSettings { get; }

    /// <summary>What is in the world.</summary>
    public HierarchyViewModel Hierarchy { get; } = new();

    /// <summary>What the selected entity carries.</summary>
    public InspectorViewModel Inspector { get; } = new();

    /// <summary>The scene's own controls.</summary>
    public SceneViewModel Scene { get; } = new();

    /// <summary>Play, Pause and Step.</summary>
    public PlayViewModel Play { get; } = new();

    /// <summary>
    /// Whether the game's sounds are muted, as the Game panel's Mute Audio says: they go on, silent.
    /// Told to the world as it changes; kept with the layout.
    /// </summary>
    public bool MuteAudio
    {
        get => _muteAudio;
        set
        {
            if (_muteAudio == value)
            {
                return;
            }

            _muteAudio = value;
            _engine.Post(world => world.Audio.SetMuted(value));
        }
    }

    private bool _muteAudio;

    /// <summary>The project folder, and what the engine has made of the files in it.</summary>
    public ProjectViewModel Project { get; } = new();

    /// <summary>
    /// The scene the editor has open: the one the File menu saves, and whose heading in the
    /// hierarchy offers to. Told by whoever opens it.
    /// </summary>
    public SceneId OpenScene { get; set; }

    /// <summary>
    /// The scene what the hierarchy makes goes into - the open scene, or what is open on its own - as
    /// <see cref="Maker"/> makes it; what a copy pasted at the top with nothing picked goes into.
    /// Null for none said, which leaves a copy in the scene of what was copied.
    /// </summary>
    public Func<SceneId>? MadeIn { get; set; }

    /// <summary>
    /// Why a scene's heading cannot unload it, or null when it can: only while the game plays, and
    /// not the scene that is open, which Stop puts back as it was.
    /// </summary>
    public string? WhyNotUnloaded(SceneHeadingViewModel heading)
    {
        ArgumentNullException.ThrowIfNull(heading);

        if (heading.IsOutside)
        {
            return "What is in no scene is not unloaded with one";
        }

        if (!Play.IsPlaying)
        {
            return "A scene is unloaded while the game plays; Stop puts back what was open";
        }

        if (heading.State == SceneState.Unloading)
        {
            return $"{heading.Name} is being unloaded already";
        }

        return heading.Scene == OpenScene
            ? $"{heading.Name} is the scene that is open, which Stop puts back as it was"
            : null;
    }

    /// <summary>Unloads a scene the game loaded while it plays, and everything in it.</summary>
    /// <returns>Whether it was asked of the world: not where <see cref="WhyNotUnloaded"/> says why not.</returns>
    public bool Unload(SceneHeadingViewModel heading)
    {
        if (WhyNotUnloaded(heading) is not null)
        {
            return false;
        }

        // As a game unloads one: hidden at once, and despawned a slice at a time by the world's loader,
        // which passes over a scene the game unloaded in between.
        SceneId scene = heading.Scene;
        _engine.Post(world => world.SceneLoader.Unload(scene));

        return true;
    }

    /// <summary>
    /// What a person has done, and how to take it back: to the open scene, or, while a document is
    /// open on its own, to it; see <see cref="EnterStage"/>.
    /// </summary>
    public History History { get; private set; } = new();

    /// <summary>The UI document open on its own, the open scene set aside; null while none is.</summary>
    public DocumentStage? Stage
    {
        get => _stage;
        private set => Set(ref _stage, value);
    }

    /// <summary>
    /// Opens a UI document on its own, as a prefab is opened: the open scene set aside - still
    /// loaded, its changes and its history kept - the hierarchy listing the document's elements and
    /// nothing else, and a history of its own, which <see cref="Leave"/> asks about and Ctrl+S saves.
    /// </summary>
    /// <remarks>The editor's to call once the document is built; see <see cref="DocumentStage"/>.</remarks>
    /// <exception cref="InvalidOperationException">A document is open already.</exception>
    public void EnterStage(DocumentStage stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        if (_stage is not null)
        {
            throw new InvalidOperationException($"{_stage.Name} is open already, and is left before another is opened");
        }

        _setAside = History;
        UseHistory(new History());
        Hierarchy.Deselect();
        Hierarchy.StageKind = stage.Kind;
        Hierarchy.Stage = stage.Scene;
        Project.OpenDocument = stage.Path;
        Stage = stage;

        // A prefab is drawn where its entities are, which is nowhere near where the scene was looked
        // at, so it is framed, and the scene looked at again as it was once it is left.
        if (!stage.IsUi)
        {
            _sceneView = Scene.Camera.Kept;
            _framing = true;
        }
    }

    /// <summary>
    /// Whether the Scene panel is to frame what is picked as soon as it knows where that is: the top
    /// entity of a prefab or a model just opened on its own, picked once it is listed. The panel's to
    /// set back once it has framed it. Interface thread.
    /// </summary>
    public bool FrameWanted { get; set; }

    /// <summary>
    /// Why what is picked is not moved, turned or sized - by its handle in the Scene panel, or its
    /// Transform in the Inspector - or null where it is: nothing in a model's prefab, which is looked
    /// at, and not a prefab's top entity, which each instance of it puts where the instance is.
    /// </summary>
    public string? WhyNotTransformed => Stage switch
    {
        { ReadOnly: true } open => $"{open.Name} is a model, whose prefab is looked at and never changed",
        { Kind: StageKind.Prefab } open when Hierarchy.FirstRoot is { } top && Hierarchy.PickedIds.Contains(top.Id)
            => $"{top.Label} is the top of {open.Name}, which each instance puts where the instance is",
        _ => null,
    };

    /// <summary>
    /// Says the document open on its own is at <paramref name="path"/> under the asset root now: moved
    /// or renamed in the Project panel, as Ctrl+S writes it there. Nothing while none is open.
    /// </summary>
    public void MoveStage(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (_stage is { } open && open.Path != path)
        {
            Stage = open with { Path = path };
            Project.OpenDocument = path;
        }
    }

    /// <summary>
    /// Closes the document open on its own, without a question: the scene set aside listed again, and
    /// its history given back as it was. Nothing, while none is open.
    /// </summary>
    /// <remarks>The editor's to call once whatever had to be asked about the document's changes has been.</remarks>
    public void LeaveStage()
    {
        if (_stage is null)
        {
            return;
        }

        Hierarchy.Deselect();
        Hierarchy.Stage = null;
        Project.OpenDocument = null;
        Stage = null;
        UseHistory(_setAside ?? new History());
        _setAside = null;
        _framing = false;
        FrameWanted = false;

        if (_sceneView is { } view)
        {
            _sceneView = null;
            Scene.Camera.PutBack(view);
        }
    }

    /// <summary>
    /// Gives the project's theme the rules the control <paramref name="what"/> is styled by, the
    /// first time one is made: appended to the theme sheet where it has none for its class; or
    /// written into a sheet made for it, <see cref="UiControls.ThemePath"/>, which Project Settings
    /// then names, where it names none. Nothing for what is no control, or with no game open.
    /// </summary>
    /// <remarks>
    /// Not a step of the history: the rules stay as the control is undone, styling nothing until one
    /// is made again, and a sheet is a file a person edits as text.
    /// </remarks>
    /// <returns>The sheet written to, under the asset root; null where nothing was written.</returns>
    public string? StyleControl(NewEntity what)
    {
        ArgumentNullException.ThrowIfNull(what);
        if (UiControls.RulesOf(what) is not { } rules || Project.Root.Length == 0 || !Ui.HasGame)
        {
            return null;
        }

        string theme = Ui.Theme ?? UiControls.ThemePath;
        string file = Path.Combine(Project.Root, theme.Replace('/', Path.DirectorySeparatorChar));
        bool there = File.Exists(file);
        string text = there ? File.ReadAllText(file) : UiControls.ThemeHeader;
        string? written = null;
        if (!there || !UiControls.Styles(text, what))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text.TrimEnd() + "\n" + rules);
            written = theme;
        }

        if (Ui.Theme is null)
        {
            Ui.SetTheme(theme);
        }

        return written;
    }

    /// <summary>Makes <paramref name="history"/> the one changes are recorded in and taken back from.</summary>
    private void UseHistory(History history)
    {
        History.Replay -= Replay;
        History = history;
        History.Replay += Replay;
        Notify(nameof(History));
    }

    /// <summary>
    /// Whether the open scene has changed since it was saved or opened: its heading in the hierarchy
    /// reads <c>orbit*</c>, and what would lose the changes asks first; see <see cref="Leave"/>.
    /// Told by whoever opens it, at every frame.
    /// </summary>
    /// <remarks>
    /// <see cref="History.Unsaved"/>, except while the game plays: what it changes Stop
    /// puts back, so it is unsaved only if it was when Play was pressed.
    /// </remarks>
    public bool SceneUnsaved { get; set; }

    /// <summary>What the open scene is called, as its heading reads; <c>Untitled</c> before the first capture has it.</summary>
    public string OpenSceneName => Hierarchy.HeadingOf(OpenScene)?.Name is { Length: > 0 } name ? name : "Untitled";

    /// <summary>The question being asked about the open scene's changes, or null when none is; see <see cref="Leave"/>.</summary>
    public SaveQuestion? SaveQuestion
    {
        get => _saveQuestion;
        private set => Set(ref _saveQuestion, value);
    }

    /// <summary>
    /// The question being asked about import settings left not applied, or null when none is: asked as
    /// the Inspector stops showing a file whose settings were changed and not applied, and before
    /// quitting; see <see cref="ApplyThen"/>.
    /// </summary>
    public ApplyQuestion? ApplyQuestion
    {
        get => _applyQuestion;
        private set => Set(ref _applyQuestion, value);
    }

    private ApplyQuestion? _applyQuestion;

    /// <summary>
    /// Goes on with something that would lose the import settings the Inspector shows changed and not
    /// applied - quitting - asking first whether to apply them, when there are any: Apply writes them
    /// and goes on once they are written; Revert goes on; Cancel does nothing, and they stay as they are.
    /// </summary>
    /// <param name="before">What it is, as the question ends: <c>before quitting</c>.</param>
    /// <param name="then">What to go on with.</param>
    /// <returns>Whether it went on at once, or asked; false when a question was already up.</returns>
    public bool ApplyThen(string before, Action then)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(then);

        if (ApplyQuestion is not null)
        {
            return false;
        }

        if (Inspector.File is not IImportSettings { Changed: true, Present: true } settings)
        {
            then();
            return true;
        }

        ApplyQuestion = new ApplyQuestion(Unapplied(Inspector.File), before, answer =>
        {
            ApplyQuestion = null;
            switch (answer)
            {
                case ApplyAnswer.Apply:
                    settings.Apply.Execute(null);
                    if (!settings.Changed)
                    {
                        then();
                    }

                    break;
                case ApplyAnswer.Revert:
                    settings.Revert.Execute(null);
                    then();
                    break;
            }
        });

        return true;
    }

    /// <summary>
    /// Asks about a file's import settings changed and not applied as the Inspector stops showing it:
    /// Apply writes them, and goes back to it where they could not be; Revert lets them go; Cancel goes
    /// back to it, picked again as it was. Not for a file gone since, nor while another question is up.
    /// </summary>
    private void Left(InspectedFileViewModel left)
    {
        if (left is not IImportSettings { Changed: true, Present: true } settings || ApplyQuestion is not null)
        {
            return;
        }

        ApplyQuestion = new ApplyQuestion(Unapplied(left), null, answer =>
        {
            ApplyQuestion = null;
            switch (answer)
            {
                case ApplyAnswer.Apply:
                    settings.Apply.Execute(null);
                    if (settings.Changed)
                    {
                        Project.Return(left);
                    }

                    break;
                case ApplyAnswer.Revert:
                    settings.Revert.Execute(null);
                    break;
                case ApplyAnswer.Cancel:
                    Project.Return(left);
                    break;
            }
        });
    }

    /// <summary>What the question about settings not applied names: the file, <c>'models/door.gltf'</c>, or how many.</summary>
    private static string Unapplied(InspectedFileViewModel file) => file switch
    {
        ImportsViewModel images => $"{images.Count} images",
        ModelImportsViewModel models => $"{models.Count} models",
        _ when file.Path.StartsWith("assets/", StringComparison.Ordinal) => $"'{file.Path["assets/".Length..]}'",
        _ => $"'{file.Path}'",
    };

    /// <summary>The New Scene window while it is up, or null; see <see cref="AskNewScene"/>.</summary>
    public NewSceneChoice? NewSceneChoice
    {
        get => _newSceneChoice;
        private set => Set(ref _newSceneChoice, value);
    }

    /// <summary>
    /// Makes a new scene from a template in place of the open one, which no file holds until it is
    /// saved. The editor's to give, since it has the scene; see <see cref="AskNewScene"/>.
    /// </summary>
    public Action<SceneTemplate>? MakeScene { get; set; }

    /// <summary>
    /// Puts up the New Scene window, File > New Scene's: the templates, Basic picked. Create asks
    /// about the open scene's changes, as opening another does, and then makes the new scene from
    /// the template through <see cref="MakeScene"/>; Cancel does nothing.
    /// </summary>
    /// <remarks>
    /// The changes are asked about once a template is chosen, not before the window is up: what
    /// would lose them is the Create, and a Cancel loses nothing.
    /// </remarks>
    /// <returns>Whether the window went up: not while it, or a question about saving, already is.</returns>
    public bool AskNewScene()
    {
        if (NewSceneChoice is not null || SaveQuestion is not null)
        {
            return false;
        }

        NewSceneChoice = new NewSceneChoice(SceneTemplate.All, chosen =>
        {
            NewSceneChoice = null;
            if (chosen is not null)
            {
                Leave(MakingNewScene, () =>
                {
                    MakeScene?.Invoke(chosen);

                    // A scene for sprites opens in the 2D view, ten world units high, as the
                    // scene's camera shows it.
                    if (chosen.TwoD)
                    {
                        Scene.Camera.SetTwoD(true, instant: true);
                        Scene.Camera.LookAt(Vector3.Zero, Quaternion.Identity, SpriteSceneSize, instant: true, orthographic: true);
                    }
                });
            }
        });

        return true;
    }

    /// <summary>How much of a scene made from the 2D template the Scene panel shows, as its Size: half the height, in world units, as its camera shows.</summary>
    public const float SpriteSceneSize = (float)ProjectionRow.StartingSize;

    /// <summary>What making a new scene is called at the end of the question about the open one's changes.</summary>
    public const string MakingNewScene = "before making a new scene";

    /// <summary>
    /// Saves the open scene and then calls what it is given, once it has been saved: asking where to
    /// write it first when it has never been, and never calling it when that is canceled or the save
    /// fails. The editor's to give, since it has the scene; see <see cref="Leave"/>.
    /// </summary>
    public Action<Action>? SaveThen { get; set; }

    /// <summary>
    /// Goes on with something that would lose the open scene's changes - opening another, quitting -
    /// asking first whether to save them, when there are any.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With nothing unsaved it goes on at once. Otherwise <see cref="SaveQuestion"/> asks, and
    /// Save saves through <see cref="SaveThen"/> and goes on once the scene is saved; Don't Save goes
    /// on; Cancel does nothing, and the scene stays open as it is.
    /// </para>
    /// <para>
    /// <b>One question at a time.</b> Asked again while one is up - the window's close button
    /// clicked twice - it is the question already up that is answered, and the second ask does
    /// nothing.
    /// </para>
    /// </remarks>
    /// <param name="before">What it is, as the question ends: <c>before quitting</c>.</param>
    /// <param name="then">What to go on with.</param>
    /// <returns>Whether it went on at once, or asked; false when a question was already up.</returns>
    public bool Leave(string before, Action then)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(then);

        if (SaveQuestion is not null)
        {
            return false;
        }

        if (!SceneUnsaved)
        {
            then();
            return true;
        }

        string? file = Hierarchy.HeadingOf(OpenScene)?.Path is { Length: > 0 } path ? AsShown(path) : null;
        SaveQuestion = new SaveQuestion(OpenSceneName, file, before, answer =>
        {
            SaveQuestion = null;
            switch (answer)
            {
                case SaveAnswer.Save:
                    SaveThen?.Invoke(then);
                    break;
                case SaveAnswer.DontSave:
                    then();
                    break;
            }
        });

        return true;
    }

    /// <summary>The question being asked about the open project's engine version, or null when none is; see <see cref="Stamp"/>.</summary>
    public VersionQuestion? VersionQuestion
    {
        get => _versionQuestion;
        private set => Set(ref _versionQuestion, value);
    }

    /// <summary>
    /// Stamps the open project with this engine's version - <c>settings/project.json</c> - asking
    /// first when it was last opened with another: <see cref="VersionQuestion"/>, whose Open writes
    /// the stamp and whose Quit calls <paramref name="quit"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A project never stamped is stamped</b> without a question, as a new one is. A stamp that
    /// cannot be read is said in the log and written again. A game with no identity is given one
    /// (<see cref="ProjectStamp.Game"/>), which it keeps.
    /// </para>
    /// <para>
    /// <b>Not asked</b> where nobody is there to answer - a build run from a script - and said in the
    /// log instead, as a warning, before it is stamped.
    /// </para>
    /// </remarks>
    /// <param name="ask">Whether to ask about another version, or only say so.</param>
    /// <param name="quit">What Quit does: quits the editor.</param>
    /// <returns>Whether a question is up.</returns>
    public bool Stamp(bool ask, Action quit)
    {
        ArgumentNullException.ThrowIfNull(quit);

        if (Project.Home is not { Length: > 0 } home || VersionQuestion is not null)
        {
            return false;
        }

        ProjectStamp? stamp;
        try
        {
            stamp = ProjectStamp.Read(home);
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            Log.Write(LogSeverity.Warning, StampSource, $"{ProjectStamp.PathName} could not be read, and is written again: {refused.Message}");
            stamp = null;
        }

        // A game with no identity is given one, which every build of it stamps its packs with.
        ProjectAge age = ProjectStamp.AgeOf(stamp);
        AssetGuid game = stamp?.Game is { Known: true } known ? known : new AssetGuid(Guid.NewGuid());
        if (age == ProjectAge.Same)
        {
            if (!stamp!.Game.Known)
            {
                WriteStamp(home, stamp, game);
            }

            return false;
        }

        if (stamp is null)
        {
            WriteStamp(home, stamp, game);
            return false;
        }

        string project = Path.GetFileName(Path.TrimEndingDirectorySeparator(home));
        var question = new VersionQuestion(project, age, stamp.Engine, EngineVersion.Current, open =>
        {
            VersionQuestion = null;
            if (open)
            {
                WriteStamp(home, stamp, game);
                MoveSdk(home);
            }
            else
            {
                quit();
            }
        })
        {
            Sdk = SdkIn(home),
        };

        if (!ask)
        {
            Log.Write(LogSeverity.Warning, StampSource, $"{question.Question} {question.Detail}");
            WriteStamp(home, stamp, game);
            MoveSdk(home);
            return false;
        }

        VersionQuestion = question;
        return true;
    }

    /// <summary>The question being asked about restarting the editor for the game's changed Rust, or null when none is; see <see cref="AskRestart"/>.</summary>
    public RestartQuestion? RestartQuestion
    {
        get => _restartQuestion;
        private set => Set(ref _restartQuestion, value);
    }

    /// <summary>
    /// Asks whether to restart the editor, a build of <paramref name="game"/> having changed its Rust:
    /// <see cref="RestartQuestion"/>, whose Restart calls <paramref name="restart"/> and whose Later
    /// calls <paramref name="later"/>. Not asked a second time while it is up.
    /// </summary>
    /// <param name="game">What the game is called.</param>
    /// <param name="restart">What Restart does: restarts the editor.</param>
    /// <param name="later">What Later does.</param>
    /// <returns>Whether this asked it.</returns>
    public bool AskRestart(string game, Action restart, Action later)
    {
        ArgumentNullException.ThrowIfNull(restart);
        ArgumentNullException.ThrowIfNull(later);

        if (RestartQuestion is not null)
        {
            return false;
        }

        RestartQuestion = new RestartQuestion(game, answer =>
        {
            RestartQuestion = null;
            if (answer)
            {
                restart();
            }
            else
            {
                later();
            }
        });
        return true;
    }

    /// <summary>The question asked before Edit > Player Data clears, or null when none is; see <see cref="AskClearPlayerData"/>.</summary>
    public PlayerDataQuestion? PlayerDataQuestion
    {
        get => _playerDataQuestion;
        private set => Set(ref _playerDataQuestion, value);
    }

    /// <summary>The folder the editor keeps the player's data of the game it plays in, or null with no project open; see <see cref="PlayerData"/>.</summary>
    public string? PlayerDataFolder => Project.Home.Length > 0 ? Abyss.Core.Preferences.InProject(Project.Home) : null;

    /// <summary>
    /// Whether Edit > Player Data can clear now: a project open, and its game not playing, which would write what it
    /// holds back as it stops.
    /// </summary>
    public bool CanClearPlayerData => PlayerDataFolder is not null && !Play.IsPlaying;

    /// <summary>Raised with the folder of the player's data to open in the file manager: Edit > Player Data > Show Folder.</summary>
    public event Action<string>? PlayerDataFolderRequested;

    /// <summary>Edit > Player Data > Show Folder: the folder in the file manager, made where it is not there.</summary>
    public void ShowPlayerData()
    {
        if (PlayerDataFolder is not { } folder)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Say($"the player data folder could not be made: {refused.Message}");
            return;
        }

        PlayerDataFolderRequested?.Invoke(folder);
    }

    /// <summary>
    /// Asks before clearing <paramref name="what"/> of the player's data, Edit > Player Data > Clear Preferences or
    /// Clear All, and on Clear clears it, saying how much went; not asked while it cannot be (see
    /// <see cref="CanClearPlayerData"/>), nor while it is up.
    /// </summary>
    /// <returns>Whether this asked it.</returns>
    public bool AskClearPlayerData(PlayerDataClear what)
    {
        if (!CanClearPlayerData || PlayerDataQuestion is not null)
        {
            return false;
        }

        string folder = PlayerDataFolder!;
        string game = Path.GetFileName(Path.TrimEndingDirectorySeparator(Project.Home));
        PlayerDataQuestion = new PlayerDataQuestion(what, game, clear =>
        {
            PlayerDataQuestion = null;
            if (!clear || Play.IsPlaying)
            {
                return;
            }

            (int deleted, IReadOnlyList<string> problems) = PlayerData.Clear(folder, what);
            string cleared = $"{game}'s {(what == PlayerDataClear.Preferences ? "preferences" : "player data")}";
            string files = deleted == 1 ? "1 file" : $"{deleted} files";
            string said = problems.Count == 0
                ? $"cleared {cleared}: {files}"
                : $"cleared {cleared} but for {problems.Count} of its files: {problems[0]}";
            Log.Write(problems.Count == 0 ? LogSeverity.Info : LogSeverity.Warning, "editor", said);
            Say(said);
        });
        return true;
    }

    /// <summary>The question being asked about a scene's backup as the scene opens, or null when none is; see <see cref="AskBackup"/>.</summary>
    public BackupQuestion? BackupQuestion
    {
        get => _backupQuestion;
        private set => Set(ref _backupQuestion, value);
    }

    /// <summary>
    /// Asks whether to restore the backup of <paramref name="scene"/> written at <paramref name="written"/>:
    /// <see cref="BackupQuestion"/>, whose Restore calls <paramref name="restore"/> and whose Open Saved, or
    /// Discard, calls <paramref name="decline"/>. Not asked a second time while it is up.
    /// </summary>
    /// <param name="scene">What the scene is called; null for one no file holds.</param>
    /// <param name="written">When the backup was written, in UTC.</param>
    /// <param name="restore">What Restore does: opens the backup.</param>
    /// <param name="decline">What the other answer does: deletes the backup, and opens the file.</param>
    /// <returns>Whether this asked it.</returns>
    public bool AskBackup(string? scene, DateTime written, Action restore, Action decline)
    {
        ArgumentNullException.ThrowIfNull(restore);
        ArgumentNullException.ThrowIfNull(decline);

        if (BackupQuestion is not null)
        {
            return false;
        }

        BackupQuestion = new BackupQuestion(scene, written, answer =>
        {
            BackupQuestion = null;
            if (answer)
            {
                restore();
            }
            else
            {
                decline();
            }
        });
        return true;
    }

    /// <summary>The question being asked about the open scene's file written by something else, or null when none is; see <see cref="AskSceneChanged"/>.</summary>
    public SceneChangedQuestion? SceneChangedQuestion
    {
        get => _sceneChangedQuestion;
        private set => Set(ref _sceneChangedQuestion, value);
    }

    /// <summary>
    /// Asks whether to open <paramref name="scene"/> again, its file written by something else while it
    /// has unsaved changes: <see cref="SceneChangedQuestion"/>, whose Reload calls <paramref name="reload"/>
    /// and whose Keep Mine calls <paramref name="keep"/>. Not asked a second time while it is up.
    /// </summary>
    /// <param name="scene">What the scene is called.</param>
    /// <param name="reload">What Reload does: opens the file again.</param>
    /// <param name="keep">What Keep Mine does.</param>
    /// <returns>Whether this asked it.</returns>
    public bool AskSceneChanged(string scene, Action reload, Action keep)
    {
        ArgumentNullException.ThrowIfNull(reload);
        ArgumentNullException.ThrowIfNull(keep);

        if (SceneChangedQuestion is not null)
        {
            return false;
        }

        SceneChangedQuestion = new SceneChangedQuestion(scene, answer =>
        {
            SceneChangedQuestion = null;
            if (answer)
            {
                reload();
            }
            else
            {
                keep();
            }
        });
        return true;
    }

    /// <summary>The version of the engine's SDK a project names, or null for none, or where its files cannot be read.</summary>
    private static string? SdkIn(string home)
    {
        try
        {
            return GameSdk.VersionIn(home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Has a project opened with this engine name its SDK - <c>AbyssEngine.Sdk/0.2.0</c> - where it
    /// named another's, saying so in the log, and when it cannot; its files changed are built again as any
    /// change to its project is.
    /// </summary>
    private static void MoveSdk(string home)
    {
        try
        {
            foreach (string moved in GameSdk.Move(home, EngineVersion.Current))
            {
                Log.Write(LogSeverity.Info, StampSource, $"{Path.GetFileName(moved)} names {GameSdk.Name}/{EngineVersion.Current} now, the engine opening it");
            }
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, StampSource, $"the project's {GameSdk.Name} version could not be moved to {EngineVersion.Current}: {refused.Message}");
        }
    }

    /// <summary>
    /// Writes this engine's stamp into a project, with the game's identity and what else
    /// <paramref name="stamp"/> said, saying in the log when it cannot.
    /// </summary>
    private static void WriteStamp(string home, ProjectStamp? stamp, AssetGuid game)
    {
        try
        {
            ((stamp ?? ProjectStamp.Now) with { Engine = EngineVersion.Current, Game = game }).Write(home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, StampSource, $"{ProjectStamp.PathName} could not be written: {refused.Message}");
        }
    }

    /// <summary>A file as the question shows it: under the project's folder from there, and anywhere else whole.</summary>
    private string AsShown(string path)
    {
        if (Project.Home is not { Length: > 0 } home)
        {
            return path;
        }

        string under = Path.GetRelativePath(home, path);
        return under.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(under)
            ? path
            : under.Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>
    /// Makes the one entity of a document in the open scene, with what it is drawn with, and gives
    /// its id, or zero when it made nothing. Engine thread.
    /// </summary>
    /// <remarks>
    /// The editor's to give, since it has the scene; with none, the hierarchy's Create menu makes
    /// nothing. See <see cref="HierarchyViewModel.Create"/>.
    /// </remarks>
    public Func<World, SceneDocument, ulong>? Maker { get; set; }

    /// <summary>What the engine, the editor and the game have said.</summary>
    public LogViewModel Logs { get; } = new();

    /// <summary>The Profiler: where each frame's time went; see <see cref="ProfilerViewModel"/>.</summary>
    public ProfilerViewModel Profiler { get; } = new();

    /// <summary>What the game's plugins and its packages' put in the editor's menus; see <see cref="PluginMenusViewModel"/>.</summary>
    public PluginMenusViewModel PluginMenus { get; } = new();

    /// <summary>The windows the game's plugins and its packages' give the editor; see <see cref="PluginWindowsViewModel"/>.</summary>
    public PluginWindowsViewModel PluginWindows => _pluginWindows ??= new PluginWindowsViewModel(PluginMenus);

    private PluginWindowsViewModel? _pluginWindows;

    // What a plugin's item did on the engine, to be a step of the undo here.
    private readonly System.Collections.Concurrent.ConcurrentQueue<Change> _doneByPlugins = new();

    /// <summary>
    /// The Scene panel's camera, which an undo of a Tools command leaves where it is, as Stop does:
    /// the editor's, moved every frame. Told by whoever made it; zero for none.
    /// </summary>
    public ulong CameraEntity { get; set; }

    /// <summary>Runs a plugin's Tools command on the engine, as <see cref="RunCommand"/> runs one.</summary>
    public void RunTool(EditorMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Place == EditorMenuPlace.Tools)
        {
            RunCommand(item.Name, world => item.Run(world, 0));
        }
    }

    /// <summary>
    /// Runs a plugin's command called <paramref name="name"/> on the engine - a Tools item's, or a
    /// window's (<see cref="EditorUi.Command"/>) - and makes whatever it did to the world one step of
    /// the undo (<see cref="ToolChange"/>); a command that changed nothing is no step, and the scene
    /// is as it was saved. While the game plays it only runs, as what it does Stop puts back.
    /// </summary>
    public void RunCommand(string name, Action<World> run)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(run);
        if (Play.IsPlaying)
        {
            _engine.Post(world => world.RunCommand(name, run));
            RequestCapture();
            return;
        }

        ulong camera = CameraEntity;
        _engine.Post(world =>
        {
            WorldSnapshot found = world.Snapshot(camera != 0 ? [camera] : []);
            world.RunCommand(name, run);
            if (found.Changed() is null)
            {
                found.Dispose();
                return;
            }

            _doneByPlugins.Enqueue(new ToolChange(name, new KeptWorld(found)));
        });
        RequestCapture();
    }

    /// <summary>
    /// Has a plugin's component item change its component on each of <paramref name="entities"/>,
    /// as one step of the undo, once the engine has done it; an entity it changed nothing on is no
    /// part of it.
    /// </summary>
    public void DoToComponent(IReadOnlyList<ulong> entities, EditorMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(item);
        if (item.Place != EditorMenuPlace.Component || entities.Count == 0 || Refused())
        {
            return;
        }

        ulong[] each = [.. entities];
        _engine.Post(world => Quietly(() =>
        {
            List<Change> changes = [];
            foreach (ulong entity in each)
            {
                ulong now = Now(entity);
                if (world.RunComponentItem(item, now) is { } done && !done.Before.AsSpan().SequenceEqual(done.After))
                {
                    changes.Add(new SceneEditChange(now, item.Component, done.Before, done.After, item.Name));
                }
            }

            if (changes.Count > 0)
            {
                _doneByPlugins.Enqueue(changes.Count == 1 ? changes[0] : new ManyChange(changes, item.Name));
            }

            return true;
        }));
        RequestCapture();
    }

    /// <summary>The line along the bottom of the window.</summary>
    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    /// <summary>
    /// Raised with what is said of something just done, or refused, which the status line holds
    /// long enough to read over its readout; see <see cref="Say"/>.
    /// </summary>
    public event Action<string>? Said;

    /// <summary>Says <paramref name="what"/> in the status line, held there over its readout.</summary>
    private void Say(string what)
    {
        Status = what;
        Said?.Invoke(what);
    }

    /// <summary>How many captures have been shown.</summary>
    /// <remarks>Visible so that a test, or a person, can tell a stalled panel from an idle one.</remarks>
    public long Shown => _shown;

    /// <summary>Shows the latest capture and asks for another. Interface thread.</summary>
    public void Refresh()
    {
        Show();
        RequestCapture();
    }

    /// <summary>
    /// Tells the world how each of the project's sound clips is kept, as their sidecars say, once a
    /// scan has read them: what a clip the game loads from the project's folders is played with.
    /// </summary>
    private void TellAudio()
    {
        AssetDatabase database = Project.Database;
        (string Path, AudioSettings Settings)[] clips =
        [
            .. database.Files
                .Where(file => AudioImport.IsAudio(file.Path))
                .Select(file => (file.Path, database.AudioOf(file.Path).Settings)),
        ];

        if (clips.Length == 0)
        {
            return;
        }

        _engine.Post(world =>
        {
            foreach ((string path, AudioSettings settings) in clips)
            {
                world.UseAudioSettings(path, settings);
            }
        });
    }

    /// <summary>Shows whatever capture has arrived, without asking for another.</summary>
    /// <remarks>
    /// <b>Cheap enough to call every frame, which is the point.</b> A capture that has already
    /// been shown is recognized by its sequence number and costs a comparison; the asset statuses
    /// are a handful of rows. Separating this from <see cref="Refresh"/> is what lets an editor
    /// take captures on a slow cadence and still put one on screen the frame it arrives - which
    /// is the difference between a selection that fills in immediately and one that fills in a
    /// tenth of a second later.
    /// </remarks>
    public void Show()
    {
        // What plugins' items did on the engine since, done there already: each a step of the undo.
        while (_doneByPlugins.TryDequeue(out Change? done))
        {
            History.Record(done);
        }

        // A localized asset made of a file nothing uses asks nothing.
        if (LocalizedAsked is { Counted: true, InOpen: 0, Files.Count: 0 })
        {
            LocalizedAsked = null;
        }

        Apply(_inspector.Latest);
        Project.Apply(_shelf.Latest);
        Textures.Pump();
        Models.Pump();
        Clips.Pump();
        Variants.Pump();
        VersionControl.Pump();
        Services.Pump();
        LargeFiles.Pump();
        CloudBuilds.Pump();
        CloudKeys.Pump();
        Pack.Pump();
        Build.Pump();
        BuildSettings.Pump();
        Account.Pump();
        CrashReport.Pump();
        Packages.Store.Pump();
        Particles.Pump(Hierarchy.PickedIds, Play.IsPlaying);

        // The input actions read again where their file changed on disk, and what Listen heard.
        Input.Poll();
        Input.Step();

        // After the capture, so what the click found is among what the hierarchy holds.
        if (Interlocked.Exchange(ref _scenePick, null) is { } pick)
        {
            Hierarchy.PickInScene(pick.Under, pick.Add, pick.Toggle);
        }

        if (Interlocked.Exchange(ref _sceneDrop, null) is { } drop)
        {
            Assign([drop.Entity], drop.File);
        }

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

            _prefabNames.Clear();
            _prefabNamesAsked.Clear();
            _prefabTargets.Clear();
        }

        if (Interlocked.Exchange(ref _prefabOpening, null) is { } opening)
        {
            if (opening.Path is { } path)
            {
                Project.OpenPrefab(path);
            }
            else
            {
                Say($"{opening.Label}'s prefab was not opened: {opening.Why}");
            }
        }

        // A prefab or a model opened on its own, its top entity listed now: picked, and framed.
        if (_framing && Stage is { IsUi: false } && Hierarchy.FirstRoot is { } top)
        {
            _framing = false;
            Hierarchy.Reveal(top.Id);
            FrameWanted = true;
        }

        if (Interlocked.Exchange(ref _sceneBox, null) is { } box)
        {
            Hierarchy.PickInBox(box.Before, box.Seen, box.How);
        }
    }

    /// <summary>
    /// Picks what a click in the Scene panel at <paramref name="at"/> picks: what is under the
    /// pointer, found along the ray through it, and picked by
    /// <see cref="HierarchyViewModel.PickInScene"/> once <see cref="Show"/> runs next. Interface
    /// thread.
    /// </summary>
    /// <param name="at">Where the click was, from the view's top-left corner.</param>
    /// <param name="size">How big the view is, in the same units.</param>
    /// <param name="add">Whether Shift was held.</param>
    /// <param name="toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    /// <param name="icons">
    /// The entities whose icons are under the pointer, the nearest first: drawn over the scene, so
    /// before anything drawn in it. See <see cref="SceneGizmos.Under"/>.
    /// </param>
    public void PickInScene(
        Vector2 at,
        Vector2 size,
        bool add = false,
        bool toggle = false,
        IReadOnlyList<ulong>? icons = null)
    {
        (Vector3 origin, Vector3 direction) = SceneLens.Ray(Scene.Camera, at, size);
        ulong[] first = icons is null ? [] : [.. icons];

        _engine.Post(world =>
        {
            ulong[] under = [.. first, .. world.CastRay(origin, direction).Select(hit => hit.Entity)];
            Volatile.Write(ref _scenePick, new ScenePick(under, add, toggle));
        });
    }

    /// <summary>
    /// Why the prefab or model at <paramref name="path"/> under the assets cannot be instanced where
    /// things are made now, or null where it can: in the open scene, or in a prefab open on its own that
    /// it is not and does not hold at any depth, which would then hold itself. Never in a UI document or
    /// in a model's prefab, which is looked at.
    /// </summary>
    public string? WhyNotInstanced(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (Stage is not { } stage)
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

        AssetDatabase database = Project.Database;
        string name = Path.GetFileNameWithoutExtension(path);
        AssetGuid open = database.IdOf(stage.Path);
        AssetGuid wanted = database.IdOf(path);
        if (string.Equals(path, stage.Path, StringComparison.OrdinalIgnoreCase) || (wanted.Known && wanted == open))
        {
            return $"{name} is the prefab open, which cannot hold itself";
        }

        return open.Known && Holds(new PrefabFolder(database), wanted, path, open, [])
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
            Say(why);
            return false;
        }

        return Hierarchy.Create(NewEntity.Instance(path, Project.Database.IdOf(path), at), under);
    }

    /// <summary>
    /// Instances the prefab or model at <paramref name="path"/> where it was let go of over the Scene
    /// panel: on what is drawn under the pointer, or the ground where nothing is, in the 3D view; on the
    /// XY plane under the pointer in the 2D one. Found by the engine and made once <see cref="Show"/>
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
            Say(why);
            return;
        }

        if (Scene.Camera.TwoD)
        {
            Instance(path, null, DroppedAt(at, size));
            return;
        }

        (Vector3 origin, Vector3 direction) = SceneLens.Ray(Scene.Camera, at, size);
        Vector3 pivot = Scene.Camera.TargetPivot;
        _engine.Post(world =>
        {
            RayHit[] hits = world.CastRay(origin, direction);
            Vector3 point = hits.Length > 0 ? hits[0].Point : OnGround(origin, direction) ?? pivot;
            Volatile.Write(ref _sceneInstance, new SceneInstance(path, point));
        });
    }

    /// <summary>
    /// How the project writes its scenes, which a prefab made of an entity is written as: the editor's
    /// to say, as the game's build says it.
    /// </summary>
    public Func<SceneWriting> Writing { get; set; } = static () => SceneWriting.Default;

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
        return Stage is { } open ? $"{open.Name} is open: a prefab is made of the scene's entities, so go back to {open.SetAside} first"
            : Play.IsPlaying ? "Stop the game first: what it changed is put back as it stops, and a prefab made of it would not be"
            : !Project.TakesPrefabs(into) ? "A prefab is made in a folder under the assets"
            : rows.Count == 0 ? "Nothing is dragged to make a prefab of"
            : rows.Select(Hierarchy.WhyNotReplaced).FirstOrDefault(why => why is not null);
    }

    /// <summary>
    /// Makes <paramref name="row"/>'s entity and everything under it a prefab in
    /// <paramref name="into"/>, named after it: read by the engine, written there, and an instance of
    /// it put in the entity's place, where it was, once <see cref="Show"/> runs next - one change,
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
    /// <see cref="Show"/> runs next - one change for all of them, which Ctrl+Z takes back, the files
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
            Say(why);
            return false;
        }

        (ulong Entity, string Label)[] made = [.. rows.Select(row => (row.Id, row.Label))];
        AssetDatabase database = Project.Database;
        SceneWriting writing = Writing();
        _engine.Post(world =>
        {
            var reads = new List<PrefabRead>(made.Length);
            foreach ((ulong entity, string label) in made)
            {
                try
                {
                    ulong now = Now(entity);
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
                Say($"{read.Label} was not made a prefab: {read.Why}");
                continue;
            }

            if (Project.NewPrefab(read.Into, AssetFiles.SafeName(read.Label, "Prefab"), SceneJson.ToJson(made.Document)) is not ({ Done: true }, { } path))
            {
                // What the project said of it is said already.
                continue;
            }

            string name = Path.GetFileName(path);
            if (Hierarchy.RowOf(Now(read.Entity)) is not { } row)
            {
                Say($"made {name}; {read.Label} has gone or moved since, so nothing was put in its place");
                continue;
            }

            Transform at = made.Placed;
            replacing.Add((row, NewEntity.Instance(
                path,
                Project.Database.IdOf(path),
                new Vector3(at.TranslationX, at.TranslationY, at.TranslationZ),
                new Quaternion(at.RotationX, at.RotationY, at.RotationZ, at.RotationW),
                new Vector3(at.ScaleX, at.ScaleY, at.ScaleZ))));
            string? variantOf = PrefabMaking.BaseOf(made.Document) is { } based && Project.Database.PathOf(based) is { } of ? Path.GetFileName(of) : null;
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
        if (!Hierarchy.Replace(replacing, title))
        {
            Say($"made {Listed(names.Select(made => made.Name))}; what they were made of has changed since, so nothing was put in their places");
            return;
        }

        string said = names.Count > 1 ? $"made {Listed(names.Select(made => made.Name))}, an instance of each in its place"
            : names[0].Base is { } basis ? $"made {names[0].Name} of {names[0].Label}, a variant of {basis}, an instance of it in its place"
            : $"made {names[0].Name} of {names[0].Label}, an instance of it in its place";
        Say(note is null ? said : $"{said}; {note}");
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
            AssetDatabase database = Project.Database;
            _engine.Post(world =>
            {
                var prefabs = new PrefabFolder(database);
                _prefabTargets[entity] = [.. SceneFile.ApplicableTo(world, Now(entity), database, prefabs)
                    .Select(target => new PrefabTarget(target, database.PathOf(target) is { } at ? Path.GetFileNameWithoutExtension(at) : target.ToString()))];
                if (SceneFile.PrefabOf(world, Now(entity)) is not { } prefab || database.PathOf(prefab) is not { } path)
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
    /// <see cref="Overrides"/> once <see cref="Show"/> runs next. Interface thread.
    /// </summary>
    public void ReadOverrides(EntityViewModel instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ulong entity = instance.Id;
        AssetDatabase database = Project.Database;
        SceneWriting writing = Writing();
        _engine.Post(world =>
        {
            IReadOnlyList<PrefabOverride> items;
            try
            {
                items = SceneFile.OverridesOf(world, Now(entity), database, new PrefabFolder(database), writing) ?? [];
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
        if (Refused() || PlayingRefused())
        {
            return false;
        }

        var change = new RevertOverrideChange(instance.Id, item, title, new RevertedInstance());
        Post(change, forward: true);
        History.Record(change);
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
        if (Refused() || PlayingRefused())
        {
            return false;
        }

        var change = new ApplyChange(instance.Id, item, into.Prefab, $"{title} to {into.Name}", new AppliedPrefab());
        Post(change, forward: true);
        History.Record(change);
        return true;
    }

    /// <summary>Whether the game plays, which an instance's change is not taken back nor applied while it does, said.</summary>
    private bool PlayingRefused()
    {
        if (!Play.IsPlaying)
        {
            return false;
        }

        Say("Stop the game first: a change of an instance is taken back while the game is not playing");
        return true;
    }

    /// <summary>An item of an instance's, of the entity it is about as that is now.</summary>
    private PrefabOverride? Moved(PrefabOverride? item) => item is null ? null : item with { Entity = Now(item.Entity) };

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
        if (Inspector.Entity == 0 || Refused())
        {
            return false;
        }

        // Built again, the instance would be other entities than those Stop puts back as they were.
        if (PlayingRefused())
        {
            return false;
        }

        var change = new RevertChange(Inspector.Entity, component, field, title, new RevertedInstance());
        Post(change, forward: true);
        History.Record(change);
        return true;
    }

    /// <summary>The question being asked about instances dropped on a folder to be made prefabs, or null when none is; see <see cref="DropForPrefabs"/>.</summary>
    public PrefabQuestion? PrefabQuestion
    {
        get => _prefabQuestion;
        private set => Set(ref _prefabQuestion, value);
    }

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
            Say(why);
            return false;
        }

        int instances = rows.Count(row => ReferenceEquals(Hierarchy.InstanceOf(row), row));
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
        : Hierarchy.InstanceOf(row) is null ? $"{row.Label} is not an instance of a prefab, nor in one"
        : Play.IsPlaying ? "Stop the game first: a prefab is opened on its own, the scene set aside, while the game is not playing"
        : null;

    /// <summary>
    /// Opens on its own the prefab of the instance <paramref name="row"/> is the top of, or is in, the
    /// nearest above it, as a double-click on its file opens it: asking first about a prefab open now,
    /// in whose place it opens. A model's instance opens the model, to be looked at. Read by the
    /// engine and opened once <see cref="Show"/> runs next. Interface thread.
    /// </summary>
    /// <returns>Whether the engine was asked which prefab it is: not where <see cref="WhyNotPrefabOpened"/> says why not, said in the status line.</returns>
    public bool OpenPrefab(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (WhyNotPrefabOpened(row) is { } why)
        {
            Say(why);
            return false;
        }

        if (Hierarchy.InstanceOf(row) is not { } instance)
        {
            return false;
        }

        ulong entity = instance.Id;
        string label = instance.Label;
        AssetDatabase database = Project.Database;
        _engine.Post(world =>
        {
            PrefabOpening opening = SceneFile.PrefabOf(world, Now(entity)) is not { } prefab
                ? new PrefabOpening(null, label, "it is no longer an instance of one")
                : database.PathOf(prefab) is { } path
                    ? new PrefabOpening(path, label, null)
                    : new PrefabOpening(null, label, "its prefab's file is not in the project");
            Volatile.Write(ref _prefabOpening, opening);
        });
        return true;
    }

    /// <summary>Where a ray meets the ground, the plane Y is nought on, in front of it and not past the far distance the Scene camera sees; null where it does not.</summary>
    internal static Vector3? OnGround(Vector3 origin, Vector3 direction)
    {
        if (direction.Y >= -1e-6f)
        {
            return null;
        }

        float along = -origin.Y / direction.Y;
        Vector3 point = origin + (direction * along);
        return along > 0f && Vector3.Distance(origin, point) <= GroundReach ? point : null;
    }

    /// <summary>How far a prefab dropped where nothing is drawn may be put along the ground, in world units.</summary>
    private const float GroundReach = 1000f;

    /// <summary>
    /// Makes a sprite drawing an image file, named after it, where it was let go of over the Scene
    /// panel, as dropping the file there does: on the XY plane under the pointer in the 2D view, in
    /// front of the camera where it turns about in the 3D one (<see cref="DroppedAt"/>). One change,
    /// as one made from the 2D Object menu is. Interface thread.
    /// </summary>
    /// <param name="at">Where it was dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="image">The image, by its path under the asset root.</param>
    public void DrawInScene(Vector2 at, Vector2 size, string image)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        Hierarchy.Create(NewEntity.Drawing(image, DroppedAt(at, size)), null);
    }

    /// <summary>
    /// Makes a sprite drawing a slice of an image file, named after the slice, where it was let go of
    /// over the Scene panel, as <see cref="DrawInScene(Vector2, Vector2, string)"/> does an image.
    /// </summary>
    /// <param name="at">Where it was dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="image">The image, by its path under the asset root.</param>
    /// <param name="slice">The slice.</param>
    public void DrawInScene(Vector2 at, Vector2 size, string image, SpriteSlice slice)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        Hierarchy.Create(NewEntity.Drawing(image, slice, DroppedAt(at, size)), null);
    }

    /// <summary>
    /// Makes a sprite that plays images or slices dropped together on the Scene panel, where they
    /// were let go of, as <see cref="DrawInScene(Vector2, Vector2, string)"/> places one: the clip of
    /// them and a controller playing it made beside the first image (<see cref="SpriteAnimation"/>),
    /// and the sprite, showing the first, one change. Interface thread.
    /// </summary>
    /// <param name="at">Where they were dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="frames">What was dragged.</param>
    /// <returns>Whether the sprite was made.</returns>
    public bool AnimateInScene(Vector2 at, Vector2 size, IReadOnlyList<DraggedFrame> frames) =>
        Animate(frames, DroppedAt(at, size), null);

    /// <summary>
    /// Makes a sprite that plays images or slices dropped together on the hierarchy, under
    /// <paramref name="under"/>'s entity, or at the top for none, as
    /// <see cref="AnimateInScene"/> does in the Scene panel.
    /// </summary>
    /// <param name="frames">What was dragged.</param>
    /// <param name="under">The row they were dropped on, or null.</param>
    /// <returns>Whether the sprite was made.</returns>
    public bool Animate(IReadOnlyList<DraggedFrame> frames, EntityViewModel? under) => Animate(frames, default, under);

    /// <summary>
    /// Why the UI document at <paramref name="document"/> under the assets cannot be placed in the one
    /// open on its own, or null where it can: none is open, it is that one, or it holds that one at
    /// any depth, which would then hold itself.
    /// </summary>
    public string? WhyNotPlaced(string document)
    {
        ArgumentException.ThrowIfNullOrEmpty(document);
        if (Stage is not { IsUi: true } stage)
        {
            return "a template is placed in a UI document open on its own";
        }

        AssetDatabase database = Project.Database;
        string name = Path.GetFileNameWithoutExtension(document);
        AssetGuid open = database.IdOf(stage.Path);
        AssetGuid placed = database.IdOf(document);
        if (string.Equals(document, stage.Path, StringComparison.OrdinalIgnoreCase) || (placed.Known && placed == open))
        {
            return $"{name} is the document open, which cannot hold itself";
        }

        return open.Known && Holds(new PrefabFolder(database), placed, document, open, [])
            ? $"{name} holds {Path.GetFileNameWithoutExtension(stage.Path)}, which would then hold itself"
            : null;
    }

    /// <summary>
    /// Places the UI document at <paramref name="document"/> under the assets in the one open on its
    /// own, under <paramref name="under"/>'s element or the top one: an instance of it, named after its
    /// file and picked as it arrives. Whether it was: not where <see cref="WhyNotPlaced"/> says why not.
    /// </summary>
    public bool Place(string document, EntityViewModel? under)
    {
        if (WhyNotPlaced(document) is not null)
        {
            return false;
        }

        string name = Path.GetFileNameWithoutExtension(document);
        return Hierarchy.Create(UiControls.TemplateOf(name.Length > 0 ? name : "Template", document, Project.Database.IdOf(document)), under);
    }

    /// <summary>Whether the document <paramref name="id"/> at <paramref name="path"/> places <paramref name="wanted"/>, at any depth.</summary>
    private static bool Holds(IPrefabSource prefabs, AssetGuid id, string? path, AssetGuid wanted, HashSet<AssetGuid> asked)
    {
        if (!asked.Add(id) || prefabs.Open(id, path, out _) is not { } read)
        {
            return false;
        }

        return read.Assets.Exists(asset =>
            asset.Kind == SceneAssetKind.Prefab && (asset.Guid == wanted || (asset.Guid.Known && Holds(prefabs, asset.Guid, asset.Path, wanted, asked))));
    }

    private bool Animate(IReadOnlyList<DraggedFrame> frames, Vector3 position, EntityViewModel? under)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0 || Hierarchy.WhyNotMadeUnder(under) is not null)
        {
            return false;
        }

        if (SpriteAnimation.Make(Project.Database, frames, out string? why) is not { } made)
        {
            Log.Write(LogSeverity.Warning, "animation", $"No animation was made of the {frames.Count} frames dropped: {why}");
            return false;
        }

        // The files listed, and their identities told to the world (see Project.Identified) before
        // the sprite naming them is made there.
        Project.Rescan();
        Log.Write(LogSeverity.Info, "animation", $"made {made.Clip} of {frames.Count} frames, and {made.Controller} playing it");
        return Hierarchy.Create(NewEntity.Animated(made, position), under);
    }

    /// <summary>The packages the world was last told of, each by id with its folder.</summary>
    private Dictionary<string, string> _packagesTold = new(StringComparer.Ordinal);

    /// <summary>
    /// Puts each package come into the world, from its folder, and takes each gone out, as the
    /// Project panel found them; and says where they are to what saves material files. Nothing for
    /// packages as they were. Interface thread.
    /// </summary>
    private void TellPackages()
    {
        Dictionary<string, string> now = Project.Packages.ToDictionary(package => package.Manifest.Id, package => package.Folder, StringComparer.Ordinal);
        if (now.Count == _packagesTold.Count && now.All(package => _packagesTold.TryGetValue(package.Key, out string? was) && was == package.Value))
        {
            return;
        }

        string[] gone = [.. _packagesTold.Keys.Where(id => !now.ContainsKey(id))];
        (string Id, string Folder)[] come = [.. now.Where(package => !_packagesTold.TryGetValue(package.Key, out string? was) || was != package.Value).Select(package => (package.Key, package.Value))];
        _packagesTold = now;
        Saver.Packages = now;
        _engine.Post(world =>
        {
            foreach (string id in gone)
            {
                world.TakeOutPackage(id);
            }

            foreach ((string id, string folder) in come)
            {
                world.PutPackage(id, folder);
            }
        });
    }

    /// <summary>Tells the world every file's identity and where it is, from both databases. Interface thread.</summary>
    private void TellIdentities()
    {
        List<(string Path, AssetGuid Id)> assets = [.. Project.Database.Files];
        List<(string Path, AssetGuid Id)> shaders = [.. Project.ShaderDatabase.Files];
        _engine.Post(world => world.UseAssetIndex(assets, shaders));
    }

    /// <summary>
    /// Opens an image in the Sprite Editor, and asks for its panel to be brought forward; see
    /// <see cref="SpriteEditorViewModel.Open"/>.
    /// </summary>
    /// <param name="image">The image, by its path under the asset root.</param>
    /// <returns>Whether it opened.</returns>
    public bool OpenSpriteEditor(string image)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        if (!SpriteEditor.Open(image))
        {
            Log.Write(LogSeverity.Warning, "sprite", SpriteEditor.Note);
            return false;
        }

        SpriteEditorShown?.Invoke();
        return true;
    }

    /// <summary>
    /// Shows what of its cell a tile of the slice <paramref name="slice"/> of <paramref name="image"/>
    /// fills, in the Sprite Editor's Shape mode: the image opened there unless it already is, and the
    /// slice picked.
    /// </summary>
    /// <returns>False where the image cannot be read; the log says why.</returns>
    public bool EditSliceShape(string image, ulong slice)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        if (SpriteEditor.Path != image && !OpenSpriteEditor(image))
        {
            return false;
        }

        SpriteEditor.Pick(slice);
        SpriteEditor.Mode = SpriteEditorMode.Shape;
        SpriteEditorShown?.Invoke();
        return true;
    }

    /// <summary>
    /// Where something let go of at <paramref name="at"/> in a Scene view of <paramref name="size"/>
    /// is made: on the XY plane under the pointer in the 2D view, and in front of the camera, where
    /// it turns about, in the 3D one.
    /// </summary>
    internal Vector3 DroppedAt(Vector2 at, Vector2 size)
    {
        FlyCamera camera = Scene.Camera;
        if (!camera.TwoD)
        {
            return camera.TargetPivot;
        }

        (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, at, size);
        return MathF.Abs(direction.Z) < 1e-6f
            ? camera.TargetPivot with { Z = 0f }
            : (origin + (direction * (-origin.Z / direction.Z))) with { Z = 0f };
    }

    /// <summary>
    /// Where what a menu makes at the top of the hierarchy is put, so it is where it is looked at: the
    /// middle of the Scene panel's view - the point its camera turns about in the 3D view, and that
    /// point on the XY plane in the 2D one.
    /// </summary>
    /// <remarks>
    /// Rounded to a power of ten no more than a thousandth of the view's size: the camera's pivot is
    /// found from where it stands, so it is 2.4E-07 where 0 was meant, and a step that small is not
    /// seen at the zoom it was made at.
    /// </remarks>
    internal Vector3 MadeAt()
    {
        FlyCamera camera = Scene.Camera;
        Vector3 middle = camera.TwoD ? camera.TargetPivot with { Z = 0f } : camera.TargetPivot;
        double step = Math.Pow(10d, Math.Floor(Math.Log10(camera.TargetSize / 1000d)));

        // Worked in doubles, so 420 steps of 0.01 is the float nearest 4.2; and + 0 so -0 is 0.
        float Rounded(float value) => (float)((Math.Round(value / step) * step) + 0d);
        return new Vector3(Rounded(middle.X), Rounded(middle.Y), Rounded(middle.Z));
    }

    /// <summary>
    /// Gives the nearest thing drawn under a point of the Scene panel a material file's material,
    /// as dropping the file there does: found by the engine, and given it - remembered, as
    /// <see cref="Assign(IReadOnlyList{ulong}, string)"/> does - once <see cref="Show"/> runs next. Nothing drawn there, nothing
    /// given. Interface thread.
    /// </summary>
    /// <param name="at">Where it was dropped, from the view's top-left corner.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="file">The material file, by its path under the asset root.</param>
    public void AssignInScene(Vector2 at, Vector2 size, string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        (Vector3 origin, Vector3 direction) = SceneLens.Ray(Scene.Camera, at, size);

        _engine.Post(world =>
        {
            foreach (RayHit hit in world.CastRay(origin, direction))
            {
                if (world.MeshOf(hit.Entity) is not null)
                {
                    Volatile.Write(ref _sceneDrop, new SceneDrop(hit.Entity, file));
                    return;
                }
            }
        });
    }

    /// <summary>
    /// Picks what a rectangle dragged out in the Scene panel from <paramref name="from"/> to
    /// <paramref name="to"/> picks: what is seen in it, found by the engine, and picked by
    /// <see cref="HierarchyViewModel.PickInBox"/> once <see cref="Show"/> runs next. Asked again
    /// whenever the rectangle changes, and the last asked is what is picked. Interface thread.
    /// </summary>
    /// <param name="from">Where it was pressed, from the view's top-left corner.</param>
    /// <param name="to">Where the pointer is now, in the same units.</param>
    /// <param name="size">How big the view is.</param>
    /// <param name="how">What it does with what it covers: alone, added with Shift, taken away with Ctrl.</param>
    /// <param name="before">What was picked as it was pressed.</param>
    /// <param name="icons">
    /// The entities whose icons it touches, drawn over the scene and so seen whatever is behind
    /// them. See <see cref="SceneGizmos.Within"/>.
    /// </param>
    public void PickInBox(
        Vector2 from,
        Vector2 to,
        Vector2 size,
        BoxPick how,
        IReadOnlyList<ulong> before,
        IReadOnlyList<ulong>? icons = null)
    {
        ArgumentNullException.ThrowIfNull(before);

        Lens lens = SceneLens.Of(Scene.Camera, size);
        ulong[] was = [.. before];
        ulong[] first = icons is null ? [] : [.. icons];

        _engine.Post(world =>
        {
            ulong[] seen = [.. first, .. world.SeenIn(lens, from, to)];
            Volatile.Write(ref _sceneBox, new SceneBox(was, seen, how));
        });
    }

    /// <summary>
    /// Puts back what was picked as a rectangle in the Scene panel was pressed: Escape during its
    /// drag. Posted after whatever the rectangle asked, so nothing it found comes after. Interface
    /// thread.
    /// </summary>
    /// <param name="before">What was picked as it was pressed.</param>
    public void CancelBox(IReadOnlyList<ulong> before)
    {
        ArgumentNullException.ThrowIfNull(before);

        ulong[] was = [.. before];
        _engine.Post(_ => Volatile.Write(ref _sceneBox, new SceneBox(was, [], BoxPick.Add)));
    }

    /// <summary>
    /// Makes the text of each element given a string of the game's: the entry <paramref name="name"/>
    /// of the table at <paramref name="table"/>, made at its end where it has none, saying
    /// <paramref name="text"/> in the default language. What the Inspector's Localize does: one
    /// change, undone whole. Why not, where it cannot be.
    /// </summary>
    /// <param name="elements">Each element, with the string it says now; null for its own words.</param>
    /// <param name="table">The table's path under the assets.</param>
    /// <param name="name">The entry's name: <c>Play</c>.</param>
    /// <param name="text">What a new entry says in the default language: the element's text.</param>
    public string? Localize(IReadOnlyList<(ulong Entity, StringKey? Was)> elements, string table, string name, string text)
    {
        ArgumentNullException.ThrowIfNull(elements);
        List<Change> changes = [];
        uint id;
        if (Localization.EntriesOf(table).FirstOrDefault(found => found.Key == name) is { } entry)
        {
            id = entry.Id;
        }
        else if (Localization.EntryMade(table, name, text) is { } made)
        {
            changes.Add(made.Change);
            id = made.Id;
        }
        else
        {
            return StringTable.IsKey(name) ? $"No entry {name} can be made in {table}" : $"{name} is no name code can say";
        }

        if (Localization.KeyOf(table, name, id) is not { } key)
        {
            return $"{table} has no identity yet";
        }

        changes.AddRange(elements.Where(element => element.Was != key).Select(element => new LocalizeChange(element.Entity, element.Was, key)));
        if (changes.Count > 0)
        {
            Do(changes.Count == 1 ? changes[0] : new ManyChange(changes, $"localize as {key.Name}"));
        }

        return null;
    }

    /// <summary>
    /// Has a field that names a string of the game's - a <see cref="LocalizedString"/> - name the entry
    /// <paramref name="name"/> of the table at <paramref name="table"/>, made at its end where it has
    /// none, saying nothing yet: what the field's slot does. On every entity picked, one change, undone
    /// whole. Why not, where it cannot be.
    /// </summary>
    /// <param name="field">The field, in the Inspector.</param>
    /// <param name="table">The table's path under the assets.</param>
    /// <param name="name">The entry's name: <c>Play</c>.</param>
    public string? PickString(FieldViewModel field, string table, string name)
    {
        ArgumentNullException.ThrowIfNull(field);
        LocalizationChange? made = null;
        uint id;
        if (Localization.EntriesOf(table).FirstOrDefault(found => found.Key == name) is { } entry)
        {
            id = entry.Id;
        }
        else if (Localization.EntryMade(table, name, string.Empty) is { } making)
        {
            (made, id) = (making.Change, making.Id);
        }
        else
        {
            return StringTable.IsKey(name) ? $"No entry {name} can be made in {table}" : $"{name} is no name code can say";
        }

        if (Localization.KeyOf(table, name, id) is not { } key)
        {
            return $"{table} has no identity yet";
        }

        using (Inspector.Together($"{field.Name} says {key.Name}"))
        {
            if (made is not null)
            {
                Inspector.Raise(made);
            }

            field.Say(key);
        }

        return null;
    }

    /// <summary>Makes the text of each element given its own words again, what it was written as; one change, undone whole.</summary>
    /// <param name="elements">Each element, with the string it says now; null for its own words.</param>
    public void Unlocalize(IReadOnlyList<(ulong Entity, StringKey? Was)> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        List<Change> changes = [.. elements.Where(element => element.Was is not null).Select(element => (Change)new LocalizeChange(element.Entity, element.Was, null))];
        if (changes.Count > 0)
        {
            Do(changes.Count == 1 ? changes[0] : new ManyChange(changes, "stop localizing"));
        }
    }

    /// <summary>
    /// Does a change a panel made, and remembers it, as the inspector's and the hierarchy's are:
    /// posted to the world, and folded into the last while the control that made it is held. What a
    /// dot on a light's or a camera's shape in the Scene panel does. Interface thread.
    /// </summary>
    /// <param name="change">What was done.</param>
    public void Do(Change change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (Refused() || Keyed(change) is not { } own)
        {
            return;
        }

        change = Unshown(own);
        Post(change, forward: true);
        History.Record(change);
    }

    /// <summary>
    /// The capture as the Inspector shows it while the Animation window shows its clip: what the clip
    /// writes of the picked element on the canvas, or of the picked scene object in the Scene view, at
    /// the playhead, in place of its own values, and marked for the Inspector to tint
    /// (<see cref="UiAnimation.Shown"/>, <see cref="SceneAnimation.Shown"/>); the capture as it is
    /// otherwise. What it replaced is kept, so what of an edit is not keyed is undone to the entity's
    /// own value, not the clip's.
    /// </summary>
    private InspectionSnapshot ClipShown(InspectionSnapshot snapshot)
    {
        _underClip.Clear();
        _underNumbers.Clear();
        HashSet<string> animated = new(StringComparer.Ordinal);
        Dictionary<(ComponentId Component, string Field), double[]> angles = [];
        AnimationWindowViewModel window = AnimationWindow;
        if (window is { ShowsClip: true, Document: { } document } && snapshot.Selected != 0
            && window.Animated.FirstOrDefault(each => each.Entity == snapshot.Selected) is { } owner)
        {
            float time = window.Timeline.Time;
            List<ClipCurve> curves = [.. document.Curves.Where(curve => curve.Path == owner.Path && curve.Keys.Count > 0)];
            List<ComponentSnapshot> components = [];
            foreach (ComponentSnapshot component in snapshot.Components)
            {
                (ComponentSnapshot shown, IReadOnlyList<string> marked) = window.IsElement
                    ? UiAnimation.Shown(component, curves.GroupBy(curve => curve.Field, StringComparer.Ordinal)
                        .ToDictionary(group => group.Key, group => (group.First().Sample(time), group.First().Unit), StringComparer.Ordinal))
                    : component.Name == TransformName
                        ? PosedTransform(snapshot.Selected, component, angles)
                        : SceneShown(snapshot.Selected, component, curves.GroupBy(curve => curve.Field, StringComparer.Ordinal)
                            .ToDictionary(group => group.Key, group => group.First().Sample(time), StringComparer.Ordinal), angles);
                components.Add(shown);
                animated.UnionWith(marked);
                foreach (ChoiceSnapshot choice in component.Choices ?? [])
                {
                    if (choice.Value is { } own && marked.Contains($"{component.Name}/{choice.Choice.Path}"))
                    {
                        _underClip[(snapshot.Selected, component.Id, choice.Choice.Path)] = own;
                    }
                }

                // The numbers given the clip's value, by the snapshots put in their place.
                foreach (FieldSnapshot field in component.Fields.Where((field, at) => at < shown.Fields.Count && !ReferenceEquals(field, shown.Fields[at])))
                {
                    int size = field.Kind.SizeOf();
                    for (int at = 0; at < field.Values.Count; at++)
                    {
                        _underNumbers[(snapshot.Selected, component.Id, field.Offset + (at * size))] = field.Values[at];
                    }
                }
            }

            snapshot = snapshot with { Components = components };
        }

        Inspector.Animated = animated;
        Inspector.ClipAngles = angles;
        return snapshot;
    }

    /// <summary>The component an object's place, turn and size are kept in, as the engine names it.</summary>
    private const string TransformName = "Transform";

    /// <summary>
    /// A scene object's transform as the Scene view draws it while the Animation window poses the
    /// scene, each part the clip writes marked, <c>Transform/rotation</c>, so what is edited starts from
    /// what is seen; and the angles the clip keys of its turn, into <paramref name="angles"/>. The capture
    /// flattens a transform, a number a field: <c>rotation.x</c>.
    /// </summary>
    private (ComponentSnapshot Shown, IReadOnlyList<string> Animated) PosedTransform(ulong entity, ComponentSnapshot transform, Dictionary<(ComponentId Component, string Field), double[]> angles)
    {
        if (PlacedOf(entity, transform) is not { } own || AnimationWindow.Posed(own) is not { } posed)
        {
            return (transform, []);
        }

        bool Writes(string part) => new[] { "x", "y", "z" }.Any(axis => AnimationWindow.Animates(entity, $"Transform.{part}.{axis}"));
        (bool moves, bool turns, bool sizes) = (Writes("translation"), Writes("rotation"), Writes("scale"));
        List<FieldSnapshot> fields = [];
        foreach (FieldSnapshot field in transform.Fields)
        {
            double? shown = field.Values.Count != 1 ? null : field.Name switch
            {
                "translation.x" when moves => posed.Translation.X,
                "translation.y" when moves => posed.Translation.Y,
                "translation.z" when moves => posed.Translation.Z,
                "rotation.x" when turns => posed.Rotation.X,
                "rotation.y" when turns => posed.Rotation.Y,
                "rotation.z" when turns => posed.Rotation.Z,
                "rotation.w" when turns => posed.Rotation.W,
                "scale.x" when sizes => posed.Scale.X,
                "scale.y" when sizes => posed.Scale.Y,
                "scale.z" when sizes => posed.Scale.Z,
                _ => null,
            };
            fields.Add(shown is double number ? field with { Values = [FieldValue.Of(number)] } : field);
        }

        if (turns && AnimationWindow.AnglesShown(entity, own.Rotation) is { } keyed)
        {
            angles[(transform.Id, "rotation")] = [keyed.X, keyed.Y, keyed.Z];
        }

        string[] marked = [.. new[] { moves ? "translation" : null, turns ? "rotation" : null, sizes ? "scale" : null }.OfType<string>().Select(part => $"{TransformName}/{part}")];
        return (marked.Length == 0 ? transform : transform with { Fields = fields }, marked);
    }

    /// <summary>
    /// A scene object's component as the Animation window's clip shows it at the playhead: each game's
    /// turn it holds (<see cref="ClipTurn"/>) the rotation the clip keys, its four numbers, its angles as
    /// the curves key them into <paramref name="angles"/>, and its row marked; then the rest the clip
    /// writes of it (<see cref="SceneAnimation.Shown"/>). A turn's angle is never shown as a number of it.
    /// </summary>
    private (ComponentSnapshot Shown, IReadOnlyList<string> Animated) SceneShown(ulong entity, ComponentSnapshot component, Dictionary<string, float> values, Dictionary<(ComponentId Component, string Field), double[]> angles)
    {
        List<string> marked = [];
        List<FieldSnapshot> fields = [.. component.Fields];
        string prefix = component.Name + ".";
        foreach (string game in Project.CurveTurns.Where(turn => turn.StartsWith(prefix, StringComparison.Ordinal)))
        {
            string name = game[prefix.Length..];
            int[] at = [.. new[] { "X", "Y", "Z", "W" }.Select(axis => fields.FindIndex(field => field.Name == $"{name}.{axis}" && field.Values.Count == 1))];
            var turn = ClipTurn.Of(game);
            foreach (string angle in turn.Angles)
            {
                values.Remove(angle);
            }

            if (at.Any(index => index < 0))
            {
                continue;
            }

            float Part(int axis) => (float)fields[at[axis]].Values[0].Number;
            if (AnimationWindow.TurnShown(entity, turn, new Quaternion(Part(0), Part(1), Part(2), Part(3))) is not { } shown)
            {
                continue;
            }

            float[] parts = [shown.Turn.X, shown.Turn.Y, shown.Turn.Z, shown.Turn.W];
            for (int axis = 0; axis < 4; axis++)
            {
                fields[at[axis]] = fields[at[axis]] with { Values = [FieldValue.Of(parts[axis])] };
            }

            angles[(component.Id, name)] = [shown.Angles.X, shown.Angles.Y, shown.Angles.Z];
            marked.Add($"{component.Name}/{name}");
        }

        (ComponentSnapshot rest, IReadOnlyList<string> also) = SceneAnimation.Shown(component with { Fields = fields }, values);
        return (rest, [.. marked, .. also]);
    }

    /// <summary>
    /// An entity's transform as a capture of its Transform read it, a number a field
    /// (<c>translation.x</c>): its translation, rotation and scale; null where any is missing.
    /// </summary>
    private static Placed? PlacedOf(ulong entity, ComponentSnapshot transform)
    {
        float? Number(string name) =>
            transform.Fields.FirstOrDefault(field => field.Name == name && field.Values.Count == 1) is { } found ? (float)found.Values[0].Number : null;
        Vector3? Three(string name) =>
            Number($"{name}.x") is { } x && Number($"{name}.y") is { } y && Number($"{name}.z") is { } z ? new Vector3(x, y, z) : null;
        return Three("translation") is { } at && Three("scale") is { } size
            && Number("rotation.x") is { } rx && Number("rotation.y") is { } ry && Number("rotation.z") is { } rz && Number("rotation.w") is { } rw
            ? new Placed(entity, at, new Quaternion(rx, ry, rz, rw), size)
            : null;
    }

    /// <summary>
    /// The rules of a UI document's sheets setting each field of an element drawn on its canvas, as
    /// the world reads them; see <see cref="ISceneOverlay.CanvasRules"/>. Given by whoever shows the
    /// Scene panel; while none is, nothing is set over a rule.
    /// </summary>
    public Func<ulong, IReadOnlyList<UiRule>>? CanvasRules { get; set; }

    /// <summary>What has been set over a rule, by its element and its property's CSS name, that no capture has shown yet.</summary>
    private readonly HashSet<(ulong Element, string Css)> _overriding = [];

    /// <summary>
    /// A change of the one element of a UI document picked that sets a field a rule of its sheets
    /// sets, given with its setting that over the rule - its <c>UiInline</c> naming the property - as
    /// one change, so what is set is what is drawn, as UI Toolkit's inline styles and a browser's style
    /// attribute are, and Ctrl+Z takes both back. A color made clear gives the rule back instead: no
    /// color of its own, which is what a background's x does.
    /// </summary>
    private Change Overriding(Change change)
    {
        if (Stage is not { IsUi: true } || CanvasRules is not { } rulesOf || Hierarchy.PickedIds is not [ulong element])
        {
            return change;
        }

        IReadOnlyList<UiRule> rules = rulesOf(element);
        if (rules.Count == 0)
        {
            return change;
        }

        var over = new List<string>();
        var back = new List<string>();
        void Set(ComponentId component, string path, string? value)
        {
            foreach (UiRule rule in rules.Where(rule => rule.Component == component && Covers(rule.Path, path)))
            {
                bool clear = value is not null && Clear(value);
                List<string> into = clear ? back : over;
                if ((clear ? rule.Overridden || _overriding.Contains((element, rule.Css)) : !rule.Overridden) && !into.Contains(rule.Css))
                {
                    into.Add(rule.Css);
                }
            }
        }

        foreach (Change each in change is ManyChange many ? many.Changes : [change])
        {
            switch (each)
            {
                case ChoiceChange chosen when chosen.Entity == element:
                    Set(chosen.Component, chosen.Path, chosen.After);
                    break;

                case FieldChange field when field.After.Entity == element && Inspector.PathAt(field.After.Component, field.After.Offset) is { } path:
                    Set(field.After.Component, path, null);
                    break;

                case FieldsChange fields:
                    foreach (FieldEdit edit in fields.After.Where(edit => edit.Entity == element))
                    {
                        if (Inspector.PathAt(edit.Component, edit.Offset) is { } at)
                        {
                            Set(edit.Component, at, null);
                        }
                    }

                    break;

                default:
                    break;
            }
        }

        Change[] inline = [.. new[] { Inline(element, over, set: true), Inline(element, back, set: false) }.OfType<Change>()];
        return inline.Length == 0 ? change : new ManyChange([change, .. inline], change.Name);
    }

    /// <summary>
    /// Has the one element of a UI document picked no longer set <paramref name="rule"/>'s property
    /// over the rule, which is drawn again; its own value is kept beneath the rule. One change.
    /// </summary>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool Revert(UiRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (Stage is not { IsUi: true } || Hierarchy.PickedIds is not [ulong element] || Inline(element, [rule.Css], set: false) is not { } change)
        {
            return false;
        }

        Post(change, forward: true);
        History.Record(change);
        return true;
    }

    /// <summary>
    /// The change that has <paramref name="element"/> set <paramref name="css"/> over its sheets'
    /// rules - or no longer, where not <paramref name="set"/> - or null where that changes nothing.
    /// </summary>
    private Change? Inline(ulong element, IReadOnlyList<string> css, bool set)
    {
        if (css.Count == 0)
        {
            return null;
        }

        ComponentViewModel? inline = Inspector.Components.FirstOrDefault(component => component.Name == NodeEditor.Inline);
        ChoiceViewModel? text = inline?.Choices.FirstOrDefault(choice => choice.Path == "0");
        List<string> names = [.. (text?.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        List<string> held = [.. names, .. _overriding.Where(each => each.Element == element && !names.Contains(each.Css)).Select(each => each.Css)];
        List<string> now = set ? [.. held, .. css.Where(name => !held.Contains(name))] : [.. held.Where(name => !css.Contains(name))];
        if (now.SequenceEqual(held))
        {
            return null;
        }

        foreach (string name in css)
        {
            if (set)
            {
                _overriding.Add((element, name));
            }
            else
            {
                _overriding.Remove((element, name));
            }
        }

        string written = System.Text.Json.Nodes.JsonValue.Create(string.Join(' ', now)).ToJsonString();
        string what = set ? $"set {string.Join(", ", css)} over its rule" : $"{string.Join(", ", css)} back to its rule";
        return inline is null || text is null
            ? new AddComponentChange(element, NodeEditor.Inline, new AddedComponents(), what, [new("0", written)])
            : new ChoiceChange(element, inline.Id, "0", text.Value, written, what);
    }

    /// <summary>
    /// Whether a field at <paramref name="path"/> is the one a rule sets at <paramref name="rule"/>,
    /// or holds it: the numbers of a struct are a row under the struct's name, the clip margin's
    /// <c>overflow_clip_margin</c> holding the <c>overflow_clip_margin.margin</c> a rule sets.
    /// </summary>
    private static bool Covers(string rule, string path) =>
        rule == path || rule.StartsWith(path + ".", StringComparison.Ordinal) || path.StartsWith(rule + ".", StringComparison.Ordinal);

    /// <summary>Whether a value written as JSON is a color holding no alpha: <c>{"Srgba":{...,"alpha":0.0}}</c>.</summary>
    private static bool Clear(string value)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(value);
            return document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                && document.RootElement.EnumerateObject().FirstOrDefault().Value is { ValueKind: System.Text.Json.JsonValueKind.Object } space
                && space.TryGetProperty("alpha", out System.Text.Json.JsonElement alpha)
                && alpha.ValueKind == System.Text.Json.JsonValueKind.Number
                && alpha.GetDouble() == 0d;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// An edit of what the Inspector shows of the Animation window's clip, made with Record off, as
    /// it is undone: to what the element held under the clip; any other as it is.
    /// </summary>
    private Change Unshown(Change change) => change switch
    {
        ChoiceChange choice when _underClip.TryGetValue((choice.Entity, choice.Component, choice.Path), out string? own) => choice with { Before = own },
        FieldChange field => field with { Before = Under(field.Before) },
        FieldsChange fields => fields with { Before = [.. fields.Before.Select(Under)] },
        _ => change,
    };

    /// <summary>A number an edit changed, as the element held it under the Animation window's clip, where the clip showed it.</summary>
    private FieldEdit Under(FieldEdit edit) =>
        _underNumbers.TryGetValue((edit.Entity, edit.Component, edit.Offset), out FieldValue own) ? edit with { Value = own } : edit;

    /// <summary>
    /// Whether changes are refused, as nothing is changed in a model's prefab open on its own: said in
    /// the status line, once each time something tries.
    /// </summary>
    private bool Refused()
    {
        if (Stage is not { ReadOnly: true } stage)
        {
            return false;
        }

        Say($"{stage.Name} is a model's prefab, which its import makes: change it in its import settings, or in a prefab made of an instance of it");
        return true;
    }

    /// <summary>
    /// Keys at the playhead what <paramref name="change"/> changes of an element or a scene object the
    /// Animation window's Animator moves, where the window shows its clip and the clip animates it - or
    /// with Record on, any of it - in place of the change, which the clip would draw over: a length, a
    /// color, a number, a move, a scale and a turn (<see cref="AnimationWindowViewModel.Key"/>,
    /// <see cref="AnimationWindowViewModel.KeyTransform"/>).
    /// </summary>
    /// <returns>What of the change is still the entity's own to make; null where all of it was keyed.</returns>
    private Change? Keyed(Change change)
    {
        AnimationWindowViewModel window = AnimationWindow;
        if (!(window.Recording || window.ShowsClip))
        {
            return change;
        }

        return change switch
        {
            ChoiceChange choice when NameOf(choice.Component) is { } component => KeyedChoice(choice, component),
            FieldChange field when TransformOf(field.After) is { } transform => KeyedTransform(change, transform, [field.After]),
            FieldsChange fields when fields.After.Count > 0 && TransformOf(fields.After[0]) is { } transform => KeyedTransform(change, transform, fields.After),
            FieldsChange fields when GameTurnOf(fields.After) is ({ } component, { } row) => KeyedGameTurn(change, component, row, fields.After),
            FieldChange field => KeyedNumbers(change, [field.Before], [field.After]),
            FieldsChange fields => KeyedNumbers(change, fields.Before, fields.After),
            _ => change,
        };
    }

    /// <summary>
    /// The picked scene object's transform an edit is of, while the Animation window poses the scene and
    /// its clip writes the transform, or Record is on; null for any other, whose edit is as ever.
    /// </summary>
    private ComponentViewModel? TransformOf(FieldEdit edit) =>
        AnimationWindow.PosesScene && edit.Entity == Inspector.Entity && Inspector.Several == 0
        && (AnimationWindow.Recording || TransformFields.Any(field => AnimationWindow.Animates(edit.Entity, field)))
            ? Inspector.Components.FirstOrDefault(component => component.Id == edit.Component && component.Name == TransformName)
            : null;

    /// <summary>Every field of a transform a clip's curve keys: its place's, its turn's angles and its size's.</summary>
    private static readonly string[] TransformFields = [.. SceneAnimation.All.Where(property => property.Component == TransformName).SelectMany(property => property.Fields)];

    /// <summary>
    /// The picked scene object's game turn an edit is of - a component's Quaternion field, whose angles
    /// row wrote all four of its numbers - while the Animation window shows a clip on the scene; null
    /// for any other edit.
    /// </summary>
    private (ComponentViewModel? Component, FieldViewModel? Row) GameTurnOf(IReadOnlyList<FieldEdit> edits)
    {
        if (edits.Count == 0 || !AnimationWindow.ShowsClip || AnimationWindow.IsElement || edits[0].Entity != Inspector.Entity || Inspector.Several != 0
            || Inspector.Components.FirstOrDefault(component => component.Id == edits[0].Component) is not { } component
            || component.Fields.FirstOrDefault(row => row.IsTurn && row.Values.Any(value => value.Offset == edits[0].Offset)) is not { } row
            || !edits.All(edit => edit.Component == component.Id && row.Values.Any(value => value.Offset == edit.Offset))
            || !Project.CurveTurns.Contains($"{component.Name}.{row.Name}", StringComparer.Ordinal))
        {
            return (null, null);
        }

        return (component, row);
    }

    /// <summary>
    /// A game's turn edited in the Inspector while the Animation window shows its clip, keyed as a
    /// transform's rotation is (<see cref="AnimationWindowViewModel.KeyTurn"/>): from what the Inspector
    /// shows, the clip's, to that with <paramref name="edits"/>, at the angles typed. What of it nothing
    /// keys is the entity's own, made on its turn under the clip.
    /// </summary>
    private Change? KeyedGameTurn(Change change, ComponentViewModel component, FieldViewModel row, IReadOnlyList<FieldEdit> edits)
    {
        FieldValueViewModel? Part(string axis) => row.Values.FirstOrDefault(value => string.Equals(value.Label, axis, StringComparison.OrdinalIgnoreCase));
        if (Part("x") is not { } x || Part("y") is not { } y || Part("z") is not { } z || Part("w") is not { } w)
        {
            return change;
        }

        ulong entity = edits[0].Entity;
        FieldValueViewModel[] values = [x, y, z, w];
        float[] shown = [.. values.Select(value => (float)value.Value)];
        float[] own = [.. values.Select(value => _underNumbers.TryGetValue((entity, component.Id, value.Offset), out FieldValue under) ? (float)under.Number : (float)value.Value)];
        float[] edited = [.. shown];
        foreach (FieldEdit edit in edits)
        {
            int at = Array.FindIndex(values, value => value.Offset == edit.Offset);
            if (at >= 0)
            {
                edited[at] = (float)edit.Value.Number;
            }
        }

        static Quaternion Of(float[] parts) => new(parts[0], parts[1], parts[2], parts[3]);
        Vector3? typed = row.Angles is { } angles ? new Vector3((float)angles[0], (float)angles[1], (float)angles[2]) : null;
        (Quaternion scene, bool keyed) = AnimationWindow.KeyTurn(entity, ClipTurn.Of($"{component.Name}.{row.Name}"), Of(own), Of(shown), Quaternion.Normalize(Of(edited)), typed);
        if (!keyed && own.SequenceEqual(shown))
        {
            return change;
        }

        // What of the edit is the entity's own, from its own turn, never the clip's.
        float[] made = [scene.X, scene.Y, scene.Z, scene.W];
        List<int> moved = [.. Enumerable.Range(0, 4).Where(at => made[at] != own[at])];
        if (moved.Count == 0)
        {
            return null;
        }

        FieldEdit Edit(int at, float number) => new(entity, component.Id, values[at].Offset, values[at].Kind, FieldValue.Of(number));
        return new FieldsChange([.. moved.Select(at => Edit(at, own[at]))], [.. moved.Select(at => Edit(at, made[at]))], ((FieldsChange)change).Name);
    }

    /// <summary>
    /// An enum's change keyed, a color whole where any channel changed: what of it no curve keys is the
    /// entity's own, its value under the clip with those channels changed.
    /// </summary>
    private Change? KeyedChoice(ChoiceChange choice, string component)
    {
        IReadOnlyList<RecordedKey> keys = AnimationWindow.IsElement
            ? UiAnimation.KeysOf(component, choice.Path, choice.Before, choice.After)
            : SceneAnimation.KeysOf(component, choice.Path, choice.Before, choice.After);
        if (keys.Count > 1 && keys.All(key => key.Before == key.After))
        {
            return choice;
        }

        IReadOnlySet<string> keyed = AnimationWindow.Key(choice.Entity, keys);
        if (keyed.Count == 0)
        {
            return choice;
        }

        List<RecordedKey> left = [.. keys.Where(key => !keyed.Contains(key.Field) && key.Before != key.After)];
        if (left.Count == 0)
        {
            return null;
        }

        // A color with channels of no curve: those channels changed in its own value.
        string own = _underClip.GetValueOrDefault((choice.Entity, choice.Component, choice.Path)) ?? choice.Before;
        if (UiAnimation.Srgba(own) is not { } parts)
        {
            return null;
        }

        for (int at = 0; at < keys.Count && at < parts.Length; at++)
        {
            if (!keyed.Contains(keys[at].Field))
            {
                parts[at] = keys[at].After;
            }
        }

        return choice with { After = UiAnimation.SrgbaJson(parts) };
    }

    /// <summary>
    /// Numbers changed and keyed, each by the curve that writes it: what no curve keys is the entity's
    /// own, the rest of the change's numbers.
    /// </summary>
    private Change? KeyedNumbers(Change change, IReadOnlyList<FieldEdit> before, IReadOnlyList<FieldEdit> after)
    {
        if (after.Count == 0 || Inspector.Components.FirstOrDefault(component => component.Id == after[0].Component) is not { } component)
        {
            return change;
        }

        List<RecordedKey> keys = NumberKeys(component, before, after);
        IReadOnlySet<string> keyed = AnimationWindow.Key(after[0].Entity, keys);
        if (keyed.Count == 0)
        {
            return change;
        }

        List<int> left = [.. Enumerable.Range(0, Math.Min(before.Count, after.Count)).Where(at => CurveOf(component, after[at]) is not { } field || !keyed.Contains(field))];
        return left.Count == 0 ? null
            : change is FieldsChange fields ? fields with { Before = [.. left.Select(at => before[at])], After = [.. left.Select(at => after[at])] }
            : change;
    }

    /// <summary>
    /// A scene object's transform edited in the Inspector while the Animation window poses the scene,
    /// keyed: from what the Inspector shows, the clip's, to that with <paramref name="edits"/>; a turn at
    /// the angles typed. What of it nothing keys is the scene's own, made on the transform under the
    /// clip, as a turn about X the clip does not key is the object's with none of the clip's turn about Y.
    /// </summary>
    private Change? KeyedTransform(Change change, ComponentViewModel transform, IReadOnlyList<FieldEdit> edits)
    {
        FieldViewModel? Field(string name) => transform.Fields.FirstOrDefault(field => field.Name == name);
        if (Field("translation") is not { Values: [var tx, var ty, var tz] } || Field("rotation") is not { Values: [var rx, var ry, var rz, var rw] }
            || Field("scale") is not { Values: [var sx, var sy, var sz] })
        {
            return change;
        }

        ulong entity = edits[0].Entity;
        FieldValueViewModel[] values = [tx, ty, tz, rx, ry, rz, rw, sx, sy, sz];
        float[] shown = [.. values.Select(value => (float)value.Value)];
        float[] own = [.. values.Select(value => _underNumbers.TryGetValue((entity, transform.Id, value.Offset), out FieldValue under) ? (float)under.Number : (float)value.Value)];
        float[] edited = [.. shown];
        bool turned = false;
        foreach (FieldEdit edit in edits)
        {
            int at = Array.FindIndex(values, value => value.Offset == edit.Offset);
            if (at >= 0)
            {
                edited[at] = (float)edit.Value.Number;
                turned |= at is >= 3 and < 7;
            }
        }

        static Placed Of(ulong entity, float[] numbers) =>
            new(entity, new Vector3(numbers[0], numbers[1], numbers[2]), new Quaternion(numbers[3], numbers[4], numbers[5], numbers[6]), new Vector3(numbers[7], numbers[8], numbers[9]));
        Vector3? typed = turned && Inspector.Sections.SelectMany(section => section.Rows ?? []).OfType<AnglesRow>().FirstOrDefault(row => row.Component == transform.Id) is { } angles
            ? new Vector3((float)angles[0], (float)angles[1], (float)angles[2])
            : null;
        Placed after = Of(entity, edited) with { Rotation = Quaternion.Normalize(Of(entity, edited).Rotation) };
        Placed scene = AnimationWindow.KeyTransform(Of(entity, own), Of(entity, shown), after, typed).Scene;

        // What of the edit is the scene's, from its own transform, never the clip's: each of its numbers
        // that is not what it was under the clip.
        float[] made = [scene.Translation.X, scene.Translation.Y, scene.Translation.Z, scene.Rotation.X, scene.Rotation.Y, scene.Rotation.Z, scene.Rotation.W, scene.Scale.X, scene.Scale.Y, scene.Scale.Z];
        List<int> moved = [.. Enumerable.Range(0, values.Length).Where(at => made[at] != own[at])];
        if (moved.Count == 0)
        {
            return null;
        }

        FieldEdit Edit(int at, float number) => new(entity, transform.Id, values[at].Offset, values[at].Kind, FieldValue.Of(number));
        string name = change is FieldsChange many ? many.Name : ((FieldChange)change).Name;
        return new FieldsChange([.. moved.Select(at => Edit(at, own[at]))], [.. moved.Select(at => Edit(at, made[at]))], name);
    }

    /// <summary>
    /// The keys numbers changed of the picked entity make: a UI element's scale, opacity and its turn
    /// from the two numbers it is kept as, where both changed together; a scene object's number of
    /// one value, by its component's name and its own, <c>PointLight.intensity</c>.
    /// </summary>
    private List<RecordedKey> NumberKeys(ComponentViewModel component, IReadOnlyList<FieldEdit> before, IReadOnlyList<FieldEdit> after)
    {
        float Number(FieldEdit edit) => (float)edit.Value.Number;
        List<RecordedKey> keys = [];
        (float Before, float After)? cos = null, sin = null;
        for (int at = 0; at < after.Count && at < before.Count; at++)
        {
            string? name = Named(component, after[at]);
            switch (component.Name, name)
            {
                case ("UiTransform", "rotation.cos"):
                    cos = (Number(before[at]), Number(after[at]));
                    break;
                case ("UiTransform", "rotation.sin"):
                    sin = (Number(before[at]), Number(after[at]));
                    break;
                default:
                    if (CurveOf(component, after[at]) is { } field && Number(before[at]) != Number(after[at]))
                    {
                        keys.Add(new RecordedKey(field, LengthUnit.Px, Number(before[at]), Number(after[at])));
                    }

                    break;
            }
        }

        if (cos is { } turnedCos && sin is { } turnedSin)
        {
            static float Degrees(float cosine, float sine) => MathF.Atan2(sine, cosine) * 180f / MathF.PI;
            keys.Add(new RecordedKey(
                "UiTransform.rotation", LengthUnit.Px, Degrees(turnedCos.Before, turnedSin.Before), Degrees(turnedCos.After, turnedSin.After)));
        }

        return keys;
    }

    /// <summary>A number of a component by the row it is on and its label: <c>scale.x</c>, <c>intensity</c>.</summary>
    private static string? Named(ComponentViewModel component, FieldEdit edit) =>
        component.Fields.SelectMany(row => row.Values.Select(value => (row, value)))
            .Where(each => each.value.Offset == edit.Offset)
            .Select(each => each.row.Count > 1 ? $"{each.row.Name}.{each.value.Label}" : each.row.Name)
            .FirstOrDefault();

    /// <summary>
    /// The curve that writes a number an edit changed: a UI element's scale, opacity or turn; a scene
    /// object's number of one value, but its transform's, whose turn is keyed as angles. Null for any
    /// other.
    /// </summary>
    private string? CurveOf(ComponentViewModel component, FieldEdit edit) =>
        (component.Name, Named(component, edit), AnimationWindow.IsElement) switch
        {
            ("UiTransform", "scale.x" or "scale.y", true) => $"UiTransform.{Named(component, edit)}",
            ("UiOpacity", "opacity", true) => "UiOpacity.opacity",
            ("UiTransform", "rotation.cos" or "rotation.sin", true) => "UiTransform.rotation",
            (_, { } name, false) when component.Name != TransformName
                && component.Fields.Any(row => row.Count == 1 && row.Name == name) => $"{component.Name}.{name}",
            _ => null,
        };

    /// <summary>A component of the picked entity's by its id, as the engine names it; null for one it does not carry.</summary>
    private string? NameOf(ComponentId component) =>
        Inspector.Components.FirstOrDefault(each => each.Id == component)?.Name;

    /// <summary>
    /// What the Animator on <paramref name="animator"/> moves: it, then everything under it down to
    /// another Animator, each by the names down to it, as the engine finds a curve's.
    /// </summary>
    private IReadOnlyList<UiAnimated> Animated(ulong animator)
    {
        if (Hierarchy.RowOf(animator) is not { } root)
        {
            return [];
        }

        List<UiAnimated> found = [new UiAnimated(animator, string.Empty, root.Label, root.Carries)];
        void Under(ulong at, string path)
        {
            foreach (EntityViewModel child in Hierarchy.ChildrenOf(at))
            {
                if (child.Carries.Contains(Abyss.Core.Scenes.ModelPrefab.Animator, StringComparer.Ordinal))
                {
                    continue;
                }

                string below = path.Length == 0 ? child.Name ?? string.Empty : $"{path}/{child.Name}";
                found.Add(new UiAnimated(child.Id, below, child.Label, child.Carries));
                Under(child.Id, below);
            }
        }

        Under(animator, string.Empty);
        return found;
    }

    /// <summary>
    /// Gives what a handle in the Scene panel is dragging the transforms it has taken them to, at
    /// once, and remembers them as one change with the rest of the drag: a handle writes as it is
    /// drawn, so what is drawn over the scene after it, the outline, is where the scene is drawn.
    /// Engine thread, which the interface is drawn on.
    /// </summary>
    /// <remarks>
    /// The one change written rather than posted, and so the one that is written and remembered here
    /// rather than through <see cref="Post"/>: the same rule, that nothing is changed that is not
    /// remembered, kept the other way round. Undone and done again, it is posted as every change is.
    /// </remarks>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <param name="tool">Which tool did it, which names it: <c>move</c>, <c>rotate</c> or <c>scale</c>.</param>
    /// <param name="before">Each entity's transform before the drag.</param>
    /// <param name="after">Each one's now.</param>
    /// <returns>False, remembering nothing, when the world would not take them: one has gone.</returns>
    public bool Handled(ISceneOverlay overlay, SceneTool tool, IReadOnlyList<Placed> before, IReadOnlyList<Placed> after)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        if (after.Count == 0)
        {
            return false;
        }

        if (AnimationWindow.PosesScene)
        {
            (before, after) = Keyed(overlay, before, after);

            // All of it keyed, so far: nothing of the scene's changes, and the clip's edit is remembered alone.
            if (!_keyedPlaced && before.SequenceEqual(after))
            {
                return true;
            }

            _keyedPlaced = true;
        }

        try
        {
            overlay.Place(after);
        }
        catch (AbyssException)
        {
            return false;
        }

        string done = tool switch
        {
            SceneTool.Move => "move",
            SceneTool.Rotate => "rotate",
            _ => "scale",
        };

        History.Record(new TransformChange(before, after, $"{done} {Named(after)}"));
        return true;
    }

    /// <summary>
    /// What the Scene panel's handles start from: each placement as the Scene view draws it, the
    /// Animation window's clip at the playhead in place of what it writes of an object's transform.
    /// </summary>
    public IReadOnlyList<HandlePlacement> AsDrawn(IReadOnlyList<HandlePlacement> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        return !AnimationWindow.PosesScene
            ? placements
            : [.. placements.Select(each => AnimationWindow.Posed(new Placed(each.Entity, each.Translation, each.Rotation, each.Scale)) is { } posed
                ? each with { Translation = posed.Translation, Rotation = posed.Rotation, Scale = posed.Scale }
                : each)];
    }

    /// <summary>The handle drag the keys of the Animation window's clip were last given for, by the transforms it started from.</summary>
    private IReadOnlyList<Placed>? _keyedFor;

    /// <summary>The clip as it was before that drag keyed it, which Escape puts back.</summary>
    private AnimationClipDocument? _keyedFrom;

    /// <summary>The scene's own transforms as that drag found them, under the clip.</summary>
    private IReadOnlyList<Placed> _keyedOwn = [];

    /// <summary>Whether that drag has changed anything of the scene's, which Escape then puts back too.</summary>
    private bool _keyedPlaced;

    /// <summary>
    /// A handle's drag while the Animation window poses the scene, from the transforms as drawn, with
    /// what it keys taken out (<see cref="AnimationWindowViewModel.KeyTransform"/>): the scene's own
    /// transforms before, as the drag found them, and after, with what nothing keyed of it. A drag let
    /// go of with Escape, given back the transforms it started from, puts the clip and the scene back
    /// as they were.
    /// </summary>
    private (IReadOnlyList<Placed> Before, IReadOnlyList<Placed> After) Keyed(ISceneOverlay overlay, IReadOnlyList<Placed> before, IReadOnlyList<Placed> after)
    {
        if (!ReferenceEquals(before, _keyedFor))
        {
            _keyedFor = before;
            _keyedFrom = AnimationWindow.Document?.Copy();
            _keyedPlaced = false;
            _keyedOwn = [.. before.Select(each => overlay.Placements([each.Entity]) is [var own] ? new Placed(each.Entity, own.Translation, own.Rotation, own.Scale) : each)];
        }

        if (ReferenceEquals(before, after))
        {
            if (_keyedFrom is { } start)
            {
                AnimationWindow.PutBack(start);
            }

            return (_keyedOwn, _keyedOwn);
        }

        List<Placed> scene = [];
        for (int at = 0; at < after.Count; at++)
        {
            Placed own = at < _keyedOwn.Count ? _keyedOwn[at] : after[at];
            Placed from = at < before.Count ? before[at] : after[at];
            scene.Add(AnimationWindow.KeyTransform(own, from, after[at]).Scene);
        }

        return (_keyedOwn, scene);
    }

    /// <summary>What a change of the transforms of <paramref name="placed"/> calls them: the one entity's name, or how many.</summary>
    private string Named(IReadOnlyList<Placed> placed) =>
        placed.Count == 1 ? Hierarchy.LabelOf(placed[0].Entity) ?? "entity" : $"{placed.Count} entities";

    /// <summary>
    /// Why the Entity menu's Align with View and Move to View cannot move what is picked, or null when
    /// they can: nothing is picked, nothing picked has a place in the scene, or what is open on its own
    /// is a model's prefab or a UI document, whose entities are placed elsewhere.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it; null while the panel draws none.</param>
    public string? WhyNotAligned(ISceneOverlay? overlay) =>
        Hierarchy.ReadOnly ? "A model's prefab is changed in the model's import settings"
        : Stage is { IsUi: true } ? "A UI document's elements are placed by its layout"
        : WhyNotViewAligned(overlay);

    /// <summary>Why the Entity menu's Align View to Selected cannot take the Scene view to what is picked, or null when it can.</summary>
    /// <param name="overlay">The world, as the Scene panel reaches it; null while the panel draws none.</param>
    public string? WhyNotViewAligned(ISceneOverlay? overlay) =>
        Hierarchy.PickedIds.Count == 0 ? "Nothing is picked"
        : overlay is null || Movable(overlay).Length == 0 ? "Nothing picked has a place in the scene"
        : null;

    /// <summary>
    /// Puts the topmost of what is picked where the Scene panel's view looks from, turned the way it
    /// looks: Align with View, so a camera sees what the view sees. In the 2D view, which looks
    /// straight at the scene from far off, each goes to the middle of the view instead, keeping its
    /// depth and how it is turned. One change, which one Ctrl+Z puts back.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <returns>False, changing nothing, where it cannot; see <see cref="WhyNotAligned"/>.</returns>
    public bool AlignWithView(ISceneOverlay overlay) =>
        Align(overlay, toMiddle: Scene.Camera.TwoD, what => $"align {what} with view");

    /// <summary>
    /// Moves the topmost of what is picked to the middle of the Scene panel's view, as far in as the
    /// point it turns round, each turned as it was: Move to View. In the 2D view each keeps its depth.
    /// One change, which one Ctrl+Z puts back.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <returns>False, changing nothing, where it cannot; see <see cref="WhyNotAligned"/>.</returns>
    public bool MoveToView(ISceneOverlay overlay) =>
        Align(overlay, toMiddle: true, what => $"move {what} to view");

    /// <summary>
    /// Takes the Scene panel's view to look from where the picked entity is, the way it faces, as a
    /// camera there would: Align View to Selected. Eased there as F frames, its size kept. In the 2D
    /// view, and while the view's turning is locked, it keeps its turn and only moves there. The view
    /// is not the scene's, so nothing is remembered to undo.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <returns>False, moving nothing, where it cannot; see <see cref="WhyNotViewAligned"/>.</returns>
    public bool AlignViewToSelected(ISceneOverlay overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);

        // The entity picked last, where it has a place; else the first of what does.
        IReadOnlyList<HandlePlacement> lead = Hierarchy.SelectedId != 0 ? overlay.Placements([Hierarchy.SelectedId]) : [];
        HandlePlacement[] movable = Movable(overlay);
        if (lead.Count == 0 && movable.Length == 0)
        {
            return false;
        }

        HandlePlacement from = lead.Count > 0 ? lead[0] : movable[0];
        FlyCamera camera = Scene.Camera;
        float size = camera.TargetSize;
        Vector3 at = from.World.Translation;

        if (camera.TwoD)
        {
            camera.LookAt(at with { Z = camera.TargetPivot.Z }, camera.TargetRotation, size);
            return true;
        }

        // LookAt puts the camera as far behind the pivot as its size has it see from: twice the size
        // drawn orthographic (FlyCamera.Distance).
        Quaternion turn = camera.RotationLocked ? camera.TargetRotation : SceneHandles.RotationOf(from.World);
        float distance = camera.Orthographic ? 2f * size : FlyCamera.DistanceFor(size);
        camera.LookAt(at + (Vector3.Transform(-Vector3.UnitZ, turn) * distance), turn, size);
        return true;
    }

    /// <summary>What of what is picked the Scene panel's handles would move: those with a place, each under nothing else picked.</summary>
    private HandlePlacement[] Movable(ISceneOverlay overlay) =>
        [.. overlay.Placements(Hierarchy.PickedIds).Where(each => !each.UnderPicked)];

    /// <summary>
    /// Gives the topmost of what is picked the Scene view's place: where its camera is, turned as it
    /// looks, or the middle of the view, turned as each was. Each is given it in its parent's space,
    /// so where it is in the world is the view's whatever is above it.
    /// </summary>
    private bool Align(ISceneOverlay overlay, bool toMiddle, Func<string, string> named)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        if (WhyNotAligned(overlay) is not null)
        {
            return false;
        }

        FlyCamera camera = Scene.Camera;
        HandlePlacement[] moved = Movable(overlay);
        var before = new Placed[moved.Length];
        var after = new Placed[moved.Length];
        for (int i = 0; i < moved.Length; i++)
        {
            HandlePlacement each = moved[i];
            Vector3 at = toMiddle ? camera.Pivot : camera.Position;
            if (camera.TwoD)
            {
                at.Z = each.World.Translation.Z;
            }

            before[i] = new Placed(each.Entity, each.Translation, each.Rotation, each.Scale);
            after[i] = before[i] with
            {
                Translation = SceneHandles.Local(each.Parent, at - each.Parent.Translation),
                Rotation = toMiddle ? each.Rotation : Quaternion.Normalize(Quaternion.Inverse(SceneHandles.RotationOf(each.Parent)) * camera.Rotation),
            };
        }

        try
        {
            overlay.Place(after);
        }
        catch (AbyssException)
        {
            return false;
        }

        History.Record(new TransformChange(before, after, named(Named(after))));
        return true;
    }

    /// <summary>
    /// Gives what the Rect tool in the Scene panel is dragging the transforms it has taken them to, as
    /// <see cref="Handled"/> does, and the sprites the size or the pivot it has given them, posted;
    /// and remembers all of it as one change with the rest of the drag.
    /// </summary>
    /// <param name="overlay">The world, as the Scene panel reaches it.</param>
    /// <param name="before">What the drag started from.</param>
    /// <param name="after">What it has done.</param>
    /// <param name="done">What it does, which names it: <c>resize</c>, say; see <see cref="SceneHandles.RectDone"/>.</param>
    /// <returns>False, remembering nothing, when the world would not take them: one has gone.</returns>
    public bool Rected(ISceneOverlay overlay, RectState before, RectState after, string done)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        if (after.Placed.Count == 0)
        {
            return false;
        }

        try
        {
            overlay.Place(after.Placed);
        }
        catch (AbyssException)
        {
            return false;
        }

        string what = after.Placed.Count == 1 ? Hierarchy.LabelOf(after.Placed[0].Entity) ?? "entity" : $"{after.Placed.Count} entities";
        string name = $"{done} {what}";
        var changes = new List<Change> { new TransformChange(before.Placed, after.Placed, name) };

        foreach (RectSprite sprite in after.Sprites)
        {
            RectSprite was = before.Sprites.FirstOrDefault(each => each.Entity == sprite.Entity);
            if (was.Entity != sprite.Entity)
            {
                continue;
            }

            if (after.Sized && overlay.Choice(sprite.Entity, SpriteSizeRow.Component, SpriteSizeRow.Path) is { } size)
            {
                changes.Add(new ChoiceChange(sprite.Entity, size.Component, SpriteSizeRow.Path, SceneRect.SizeJson(was.Size), SceneRect.SizeJson(sprite.Size), name));
            }

            if (after.Pivoted
                && overlay.Field(sprite.Entity, ViewModels.SpriteEditor.PivotComponent, $"{PivotRow.Field}.x") is { } x
                && overlay.Field(sprite.Entity, ViewModels.SpriteEditor.PivotComponent, $"{PivotRow.Field}.y") is { } y)
            {
                changes.Add(new FieldsChange(
                    [x with { Value = FieldValue.Of(was.Anchor.X) }, y with { Value = FieldValue.Of(was.Anchor.Y) }],
                    [x with { Value = FieldValue.Of(sprite.Anchor.X) }, y with { Value = FieldValue.Of(sprite.Anchor.Y) }],
                    name));
            }
        }

        // The transforms are written; what else it changes is posted, as the inspector's changes are.
        foreach (Change each in changes.Skip(1))
        {
            Post(each, forward: true);
        }

        History.Record(changes.Count == 1 ? changes[0] : new ManyChange(changes, name));
        return true;
    }

    /// <summary>Shows a capture. Interface thread.</summary>
    /// <remarks>Public so the panels can be driven by a test with no engine behind them.</remarks>
    public void Apply(InspectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (snapshot.Sequence == _shown)
        {
            return;
        }

        _shown = snapshot.Sequence;
        if (snapshot.AnimationEvents is { } events)
        {
            Project.EventTypes = events;
        }

        if (snapshot.ProjectSettings is { } declared)
        {
            SettingsPages.Use(declared);
        }

        if (snapshot.DataAssets is { } kinds)
        {
            Project.DataAssetTypes = kinds;
        }

        if (snapshot.Bakers is { } bakers)
        {
            Models.Bakers = bakers;
        }

        // A model a plugin asked to be baked - a Mesh Collider 3D added of one of its meshes - ticked
        // for it, and baked.
        foreach (BakeWanted wanted in snapshot.BakesWanted ?? [])
        {
            IReadOnlyList<string> ticked = Project.Database.BakesOf(wanted.Model);
            if (!ticked.Contains(wanted.Baker, StringComparer.Ordinal) && Project.Database.SetBakes(wanted.Model, [.. ticked, wanted.Baker]))
            {
                Models.Rebake(wanted.Model);
            }
        }

        if (snapshot.CurveFields is { } fields)
        {
            Project.CurveFields = fields;
            Project.CurveTurns = snapshot.CurveTurns ?? [];
        }

        Hierarchy.Apply(snapshot);

        // The entity a locked inspector is held on gone, despawned or undone: the capture found none to read. The lock
        // comes off, and the panel shows what is picked.
        if (Inspector is { IsLocked: true, Entity: not 0 } && snapshot.Selected == 0 && _inspector.Selected == 0)
        {
            Inspector.IsLocked = false;
        }

        Inspector.Apply(ClipShown(snapshot));

        // The picked entity's Animator naming a controller: what the Animator panel follows.
        if (snapshot is { Selected: not 0 and var animated, Animator.Controller.Known: true } && animated == Hierarchy.SelectedId)
        {
            Animator.FollowEntity(animated, snapshot.SelectedName ?? string.Empty, snapshot.Animator.Controller);
        }

        // And the Animation window, whatever it carries; and the Animator Create asked for, once the
        // capture shows the entity.
        // The Animator above what is picked, where it carries none itself, as a part of what it moves
        // is picked; an element of the document open on its own told as one.
        if (snapshot.Selected == Hierarchy.SelectedId)
        {
            bool element = Stage is { IsUi: true } && Hierarchy.RowOf(snapshot.Selected)?.Carries.Contains("Node", StringComparer.Ordinal) == true;
            bool Sprite(ulong entity) => Hierarchy.RowOf(entity)?.Carries.Contains("Sprite", StringComparer.Ordinal) == true;
            if (snapshot is { Animator: null, AnimatorAbove: { } above })
            {
                AnimationWindow.Follow(above.Entity, above.Name, true, above.Controller, element, Sprite(above.Entity));
            }
            else
            {
                AnimationWindow.Follow(snapshot.Selected, snapshot.SelectedName ?? string.Empty, snapshot.Animator is not null, snapshot.Animator?.Controller ?? AssetGuid.None, element, Sprite(snapshot.Selected));
            }
        }

        Animate();

        // Picked once a capture has it, and named, when it was made to be.
        if (_pickWhen is { } pending
            && pending.Entities.Select(each => each()).ToList() is var entities
            && !entities.Contains(0UL)
            && Hierarchy.Reveal(entities))
        {
            _pickWhen = null;

            if (pending.Rename)
            {
                Hierarchy.BeginRename();
            }
        }

        Notify(nameof(Shown));
    }

    /// <summary>Asks the engine thread for a fresh capture.</summary>
    /// <remarks>
    /// <b>One at a time.</b> Posting a capture every tick regardless would pile them up behind a
    /// frame that is taking a while, and the queue would then be drained all at once into a panel
    /// that only wanted the last of them. The guard clears on the engine thread, when the capture
    /// it was holding has been taken.
    /// </remarks>
    public void RequestCapture()
    {
        if (Interlocked.Exchange(ref _capturing, 1) == 1)
        {
            return;
        }

        _engine.Post(world =>
        {
            try
            {
                _inspector.Capture(world);
                _shelf.Pump(world);
            }
            finally
            {
                Volatile.Write(ref _capturing, 0);
            }
        });
    }

    /// <summary>Selects an entity as though it had been clicked in the list.</summary>
    /// <remarks>
    /// <para>
    /// <b>Through the hierarchy, not around it.</b> Revealing the row there opens whatever subtree
    /// it is inside, clears a search that was hiding it, scrolls it into view, and raises the same
    /// <c>SelectionChanged</c> a click raises - which is what reaches the inspector. Setting the
    /// inspector's selection directly would leave the list highlighting one row while the panel
    /// beside it described another.
    /// </para>
    /// <para>
    /// The fallback is for an entity the list has never heard of: despawned, or past the end of
    /// the page it is showing. The inspector can still show it, and saying nothing at all would be
    /// worse than a panel and a list that disagree.
    /// </para>
    /// </remarks>
    /// <param name="entity">The packed identity to select.</param>
    public void Select(ulong entity)
    {
        if (!Hierarchy.Reveal(entity))
        {
            ToInspect(() =>
            {
                _inspector.Selected = entity;
                _inspector.Also = [];
                if (Inspector.Inspect(entity))
                {
                    RequestCapture();
                }
            });
        }
    }

    /// <summary>
    /// Shows what a pick asks the inspector to, at once unless it is locked; locked, the last such is kept, and shown as
    /// the lock comes off, so the panel then shows what is picked.
    /// </summary>
    private void ToInspect(Action show)
    {
        _toInspect = show;
        if (!Inspector.IsLocked)
        {
            show();
        }
    }

    /// <summary>Posts one of the two writes a change carries. Interface thread.</summary>
    /// <remarks>
    /// Every entity a change names is looked up again on the engine thread, as it is written: one a
    /// creation made may have been made again since, as another; see <see cref="MadeEntity"/>.
    /// </remarks>
    private void Post(Change change, bool forward)
    {
        switch (change)
        {
            case FieldChange field:
                FieldEdit value = forward ? field.After : field.Before;
                _engine.Post(world => _inspector.Apply(world, value with { Entity = Now(value.Entity) }));
                break;

            // A material read out of a material file is saved to it as it is written, and found by
            // the file's path.
            case SurfaceChange surface:
                MaterialEdit described = forward ? surface.After : surface.Before;
                _engine.Post(world =>
                {
                    MaterialEdit now = described with { Material = Filed(world, surface.File, described.Material) };
                    _inspector.Apply(world, now);
                    Saver.Save(world, now.Material);
                });
                break;

            case ShaderValueChange shaded:
                ShaderValueEdit words = forward ? shaded.After : shaded.Before;
                _engine.Post(world =>
                {
                    ShaderValueEdit now = words with { Material = Filed(world, shaded.File, words.Material) };
                    _inspector.Apply(world, now);
                    Saver.Save(world, now.Material);
                });
                break;

            case ShaderDrawChange redrawn:
                ShaderDrawEdit drawing = forward ? redrawn.After : redrawn.Before;
                _engine.Post(world =>
                {
                    ShaderDrawEdit now = drawing with { Material = Filed(world, redrawn.File, drawing.Material) };
                    _inspector.Apply(world, now);
                    Saver.Save(world, now.Material);
                });
                break;

            // The file written whole and read again: what it runs may be another kind of material
            // now, which only reading it again can make it.
            case MaterialFileChange filed:
                string text = forward ? filed.After : filed.Before;
                _engine.Post(world => Quietly(() => Reread(world, filed.Path, text)));
                RequestCapture();
                break;

            // The controller written whole, shown as it is now, and read again by every animator
            // naming it.
            // The game's actions written whole and told to the world, a playing game keeping its players'.
            case InputFileChange input:
                Input.Write(forward ? input.After : input.Before);
                break;

            // A page of settings code declares, its file written whole and told to the world.
            case SettingsFileChange settled:
                SettingsPages.Apply(settled, forward);
                break;

            // The game's localization, its settings or a string table, written whole and told to the world.
            case LocalizationChange localized:
                Localization.Apply(localized, forward);
                break;

            // A data asset's file written whole, read again the next time a game asks for it.
            case DataAssetFileChange data:
                WriteDataAsset(data.Path, forward ? data.After : data.Before);
                break;

            // A localized asset's file written whole, and the worlds told the file each language shows.
            case LocalizedFileChange localized:
                WriteLocalized(localized.Path, forward ? localized.After : localized.Before);
                break;

            // Files written whole by a UI document's inspector or the Style Sheets panel, written again,
            // and the document and the sheets read again.
            case FilesChange files:
                foreach (FileText file in files.Files)
                {
                    File.WriteAllText(file.File, forward ? file.After : file.Before);
                }

                (Inspector.File as UiDocumentFileViewModel)?.Reread();
                StyleSheets.Reread();
                break;

            case ControllerFileChange controlled:
                if (Animator.Write(controlled.Path, forward ? controlled.After : controlled.Before))
                {
                    _engine.Post(world => Quietly(() => Reload(world, controlled.Path)));
                }

                AnimationWindow.Saved(controlled.Path);
                break;

            // The clip written whole, shown as it is now, and read again into every clip loaded of it.
            case AnimationClipFileChange clipped:
                if (AnimationWindow.Write(clipped.Path, forward ? clipped.After : clipped.Before))
                {
                    string path = clipped.Path;
                    _engine.Post(world =>
                    {
                        try
                        {
                            world.ReloadAnimationClip(path);
                        }
                        catch (AbyssException refused)
                        {
                            Log.Write(LogSeverity.Warning, "animation", $"{path} could not be read again: {refused.Message}");
                        }
                    });
                }

                break;

            case AssignChange assigned:
                _engine.Post(world => Quietly(() => Assign(world, assigned, forward)));
                RequestCapture();
                break;

            case MeshChange meshed:
                _engine.Post(world => Quietly(() => GiveMesh(world, meshed, forward)));
                RequestCapture();
                break;

            // The whole world as the command found it or left it, what came back as others followed
            // as what Stop brings back is.
            case ToolChange tool:
                ulong camera = CameraEntity;
                _engine.Post(world => Respawned(tool.Kept.Swap(world, camera != 0 ? [camera] : []).Respawned));
                RequestCapture();
                break;

            // The whole component, as its handle left it or as it was before.
            case SceneEditChange edited:
                byte[] bytes = forward ? edited.After : edited.Before;
                _engine.Post(world => Quietly(() =>
                {
                    world.WriteComponent(Now(edited.Entity), edited.Component, 0, bytes);
                    return true;
                }));
                break;

            // All of them in one piece of work, so no frame sees half of them.
            case FieldsChange many:
                IReadOnlyList<FieldEdit> values = forward ? many.After : many.Before;
                _engine.Post(world =>
                {
                    foreach (FieldEdit value in values)
                    {
                        _inspector.Apply(world, value with { Entity = Now(value.Entity) });
                    }
                });
                break;

            // Each transform whole, as the handle wrote it, all of them at once; and the inspector
            // shown what they hold now on the next frame, rather than at the next tick.
            case TransformChange handled:
                IReadOnlyList<Placed> placed = forward ? handled.After : handled.Before;
                _engine.Post(world => world.SetTransforms([.. placed.Select(each => each with { Entity = Now(each.Entity) })]));
                RequestCapture();
                break;

            // A component on and off, which changes what the entity is: asked for a capture at
            // once, so the panel shows it the frame after rather than a tenth of a second later.
            case AddComponentChange added when forward:
                _engine.Post(world => Quietly(() => Add(world, added with { Entity = Now(added.Entity) })));
                RequestCapture();
                break;

            case AddComponentChange added:
                _engine.Post(world => Quietly(() =>
                {
                    ulong entity = Now(added.Entity);

                    // What the add put on, in the order it did, and then what Bevy has worked out
                    // since that was not there before - see AddedComponents.
                    foreach (ComponentId brought in added.Brought.Ids)
                    {
                        world.RemoveComponent(entity, brought);
                    }

                    foreach (ComponentId since in world.ComponentsOf(entity))
                    {
                        if (!added.Brought.HadBefore(since) && (world.TraitsOf(since) & ComponentTraits.Computed) != 0)
                        {
                            world.RemoveComponent(entity, since);
                        }
                    }

                    return true;
                }));
                RequestCapture();
                break;

            case RemoveComponentChange removed when forward:
                _engine.Post(world => Quietly(() =>
                {
                    ulong entity = Now(removed.Entity);
                    int taken = world.TakeComponents(entity, [.. removed.Components], removed.Token);

                    foreach (ComponentId along in removed.Along)
                    {
                        world.RemoveComponent(entity, along);
                    }

                    return taken > 0;
                }));
                RequestCapture();
                break;

            case RemoveComponentChange removed:
                _engine.Post(world => Quietly(() => world.PutBackComponents(Now(removed.Entity), removed.Token) > 0));
                RequestCapture();
                break;

            // An entity gone by the time either arrives is not an error: the next capture says so.
            // Asked for at once, so a row renamed where it is reads its new name the frame after.
            case NameChange named:
                string? name = forward ? named.After : named.Before;
                _engine.Post(world => Quietly(() => world.SetEntityName(Now(named.Entity), name)));
                RequestCapture();
                break;

            // The element filled from the string it says on that side, or its own words again.
            case LocalizeChange localized:
                StringKey? said = forward ? localized.After : localized.Before;
                _engine.Post(world => Quietly(() =>
                {
                    UiElement element = world.Ui.ElementOf(Now(localized.Entity));
                    if (said is { } key)
                    {
                        element.Localize(key);
                    }
                    else
                    {
                        element.Unlocalize();
                    }

                    return true;
                }));
                RequestCapture();
                break;

            case ActiveChange switched:
                bool active = forward ? switched.After : switched.Before;
                _engine.Post(world => Quietly(() => world.SetActive(Now(switched.Entity), active)));
                break;

            // Undone where it had none, its Visibility is taken off again.
            case VisibilityChange seen:
                EntityVisibility? visibility = forward ? seen.After : seen.Before;
                _engine.Post(world => Quietly(() => world.SetVisibility(Now(seen.Entity), visibility)));
                break;

            // What was under it, put on its layer too, is given back the layer each was on, found
            // the first time it was done.
            case LayerChange layered:
                _engine.Post(world =>
                {
                    if (forward)
                    {
                        layered.Were.Layers ??= layered.Below.ToDictionary(id => id, id => Layer(world, Now(id)));
                        Quietly(() => world.SetLayer(Now(layered.Entity), layered.After));
                        foreach (ulong below in layered.Below)
                        {
                            Quietly(() => world.SetLayer(Now(below), layered.After));
                        }
                    }
                    else
                    {
                        Quietly(() => world.SetLayer(Now(layered.Entity), layered.Before));
                        foreach ((ulong below, int was) in layered.Were.Layers ?? [])
                        {
                            Quietly(() => world.SetLayer(Now(below), was));
                        }
                    }
                });
                break;

            // Done the first time with where it is in the world kept, and what that made recorded;
            // after that, undone and done again to exactly what was recorded. See MovedFrom.
            case MoveChange moved:
                _engine.Post(world => Quietly(() => Move(world, moved, forward)));
                RequestCapture();
                break;

            // By name, never at an offset: an enum's fields sit wherever its variant puts them.
            case ChoiceChange chosen:
                string json = forward ? chosen.After : chosen.Before;
                _engine.Post(world => Quietly(() =>
                {
                    ulong entity = Now(chosen.Entity);

                    // A sprite's size: what follows it on the entity, as the plugins say, from the
                    // size it was drawn at to the size it is now, however the change says it.
                    bool resized = chosen.Path == SpriteSizeRow.Path && world.NameOf(chosen.Component) == SpriteSizeRow.Component;
                    Vector2 from = resized ? DrawnSize(world, entity) : default;
                    world.SetChoice(entity, chosen.Component, chosen.Path, json);
                    if (resized)
                    {
                        world.FollowSpriteResize(entity, from, DrawnSize(world, entity));
                    }

                    return true;
                }));
                break;

            // Made, and picked once a capture has it; or taken out of the world again.
            case CreateChange created when forward:
                _engine.Post(world => Quietly(() => Make(world, created)));
                PickWhen(() => created.Made.Entity);
                RequestCapture();
                break;

            case CreateChange created:
                _engine.Post(world => Quietly(() => Unmake(world, created)));
                RequestCapture();
                break;

            // Taken out of the world with what is under it; or put back where it was, and picked
            // once a capture has it, since it is what was being looked at when it went.
            case DeleteChange deleted when forward:
                _engine.Post(world => Quietly(() => Delete(world, deleted)));
                RequestCapture();
                break;

            case DeleteChange deleted:
                _engine.Post(world => Quietly(() => PutBack(world, deleted.Token, deleted.Taken) != 0));
                PickWhen(() => deleted.Taken.Back);
                RequestCapture();
                break;

            // Its entities made the scene's own, and what that took and gave remembered; undone,
            // given back, so it is the instance it was.
            // Taken back the first time, which learns what the instance was and is; built again of
            // the one or the other after that, the entities it made named as what they were.
            case RevertChange reverting:
                AssetDatabase revertIn = Project.Database;
                SceneWriting revertAs = Writing();
                _engine.Post(world => Quietly(() =>
                {
                    var prefabs = new PrefabFolder(revertIn);
                    PrefabRefreshed rebuilt;
                    try
                    {
                        if (reverting.Reverted.Done is { } done)
                        {
                            rebuilt = PrefabRefresh.Rebuild(world, Now(done.Root), forward ? done.After : done.Before, revertIn, prefabs);
                        }
                        else if (forward && SceneFile.Revert(world, Now(reverting.Entity), reverting.Component, reverting.Field, revertIn, prefabs, revertAs) is { } first)
                        {
                            reverting.Reverted.Done = first;
                            rebuilt = first.Rebuilt;
                        }
                        else
                        {
                            return false;
                        }
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SceneFormatException)
                    {
                        // A prefab that cannot be read now: the instance stays as it is.
                        return false;
                    }

                    Respawned(rebuilt.Remade);
                    return true;
                }));
                RequestCapture();
                break;

            // As a value's own Revert is, for what the Overrides list takes back.
            case RevertOverrideChange overridden:
                AssetDatabase overriddenIn = Project.Database;
                SceneWriting overriddenAs = Writing();
                _engine.Post(world => Quietly(() =>
                {
                    var prefabs = new PrefabFolder(overriddenIn);
                    PrefabRefreshed rebuilt;
                    try
                    {
                        if (overridden.Reverted.Done is { } done)
                        {
                            rebuilt = PrefabRefresh.Rebuild(world, Now(done.Root), forward ? done.After : done.Before, overriddenIn, prefabs);
                        }
                        else if (forward && SceneFile.Revert(world, Now(overridden.Root), Moved(overridden.Item), overriddenIn, prefabs, overriddenAs) is { } first)
                        {
                            overridden.Reverted.Done = first;
                            rebuilt = first.Rebuilt;
                        }
                        else
                        {
                            return false;
                        }
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SceneFormatException)
                    {
                        return false;
                    }

                    Respawned(rebuilt.Remade);
                    return true;
                }));
                RequestCapture();
                break;

            // Read the first time, which learns what the prefab's file held and is to hold; the file
            // written, and the scene's instances brought up to date with it as the interface hears.
            // Undone, the instance is built again with what it did once they are.
            case ApplyChange applying:
                AssetDatabase applyIn = Project.Database;
                SceneWriting applyAs = Writing();
                _engine.Post(world => Quietly(() =>
                {
                    var prefabs = new PrefabFolder(applyIn);
                    PrefabApplied? done = applying.Applied.Done;
                    try
                    {
                        if (done is null)
                        {
                            done = forward ? SceneFile.ApplyTo(world, Now(applying.Root), Moved(applying.Item), applying.Into, applyIn, prefabs, applyAs) : null;
                            if (done is null)
                            {
                                return false;
                            }

                            applying.Applied.Done = done;
                        }

                        File.WriteAllText(done.File, forward ? done.After : done.Before);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SceneFormatException)
                    {
                        return false;
                    }

                    if (!forward)
                    {
                        _afterWritten.Enqueue(later => Quietly(() =>
                        {
                            Respawned(PrefabRefresh.Rebuild(later, Now(applying.Root), done.Instance, applyIn, new PrefabFolder(applyIn)).Remade);
                            return true;
                        }));
                    }

                    Volatile.Write(ref _prefabsWritten, 1);
                    return true;
                }));
                RequestCapture();
                break;

            case UnpackChange unpacked when forward:
                _engine.Post(world => Quietly(() =>
                {
                    unpacked.Unpacked.Done = PrefabUnpack.Unpack(
                        world, Now(unpacked.Entity), unpacked.Completely, new PrefabFolder(Project.Database));
                    return unpacked.Unpacked.Done is not null;
                }));
                RequestCapture();
                break;

            case UnpackChange unpacked:
                _engine.Post(world => Quietly(() =>
                {
                    if (unpacked.Unpacked.Done is { } done)
                    {
                        PrefabUnpack.Repack(world, Now(unpacked.Entity), done, Now);
                    }

                    return true;
                }));
                RequestCapture();
                break;

            // Copied beside what it copies the first time, and put back where it was after that; and
            // picked once a capture has it, as a creation is. Undone, the copy is taken out, as a
            // delete takes an entity out.
            case DuplicateChange duplicated when forward:
                _engine.Post(world => Quietly(() =>
                    duplicated.Copy.Done ? Recopy(world, duplicated.Token, duplicated.Copy) : Copy(world, duplicated)));
                PickWhen(() => duplicated.Copy.Entity);
                RequestCapture();
                break;

            case DuplicateChange duplicated:
                _engine.Post(world => Quietly(() => Uncopy(world, duplicated.Token, duplicated.Copy)));
                RequestCapture();
                break;

            // What was copied, pasted the first time and put back where it was after that, and picked
            // once a capture has it; undone, the copy is taken out, as a duplicate's is.
            case PasteChange pasted when forward:
                _engine.Post(world => Quietly(() =>
                    pasted.Copy.Done ? Recopy(world, pasted.Token, pasted.Copy) : Paste(world, pasted)));
                PickWhen(() => pasted.Copy.Entity);
                RequestCapture();
                break;

            case PasteChange pasted:
                _engine.Post(world => Quietly(() => Uncopy(world, pasted.Token, pasted.Copy)));
                RequestCapture();
                break;

            // Each in turn, and undone the other way round; what they make or bring back is picked
            // together once a capture has all of it.
            case ManyChange many:
                List<Func<ulong>> picks = [];
                _gathering = picks;
                try
                {
                    foreach (Change each in forward ? many.Changes : many.Changes.Reverse())
                    {
                        Post(each, forward);
                    }
                }
                finally
                {
                    _gathering = null;
                }

                if (picks.Count > 0)
                {
                    _pickWhen = new Pending(picks, Rename: false);
                }

                break;

            default:
                break;
        }
    }

    /// <summary>
    /// Picks what <paramref name="entity"/> says once a capture has it, with whatever else the change
    /// it is part of makes or brings back.
    /// </summary>
    private void PickWhen(Func<ulong> entity)
    {
        if (_gathering is { } gathering)
        {
            gathering.Add(entity);
            return;
        }

        _pickWhen = new Pending([entity], Rename: false);
    }

    /// <summary>Puts a change back, or does it again. Interface thread.</summary>
    /// <remarks>
    /// <para>
    /// <b>The panel stops holding what it asked for</b>, as an undo means the world is about to report
    /// something different on purpose, which a hold would refuse for three seconds. <b>And the entity is
    /// revealed</b>, as undoing a change to something off screen looks like nothing happening.
    /// </para>
    /// <para>
    /// A surface has no entity to reveal: it is an asset, shared by however many entities are
    /// drawn with it, and picking one of them to show would be picking arbitrarily. Nor has a
    /// creation, or a duplicate: done again, what it made is picked once it is there, and undone,
    /// there is nothing; nor a delete, the other way round.
    /// </para>
    /// </remarks>
    private void Replay(Change change, bool forward)
    {
        // What was set over a rule and no capture has shown yet is forgotten, whichever history -
        // the scene's or a document's - takes a change back or does it again.
        _overriding.Clear();
        Inspector.Release();
        Post(change, forward);
        TilePainting.Replayed(change, forward);

        List<ulong> entities = [.. Named(change).Select(Now)];
        if (entities.Count == 1)
        {
            Select(entities[0]);
        }
        else if (entities.Count > 1)
        {
            Hierarchy.Reveal(entities);
        }
    }

    /// <summary>The entities a change was done to that undoing or doing it again shows; see <see cref="Replay"/>.</summary>
    private static IEnumerable<ulong> Named(Change change) => change switch
    {
        FieldChange field => [field.Entity],
        FieldsChange many => [many.Entity],
        NameChange named => [named.Entity],
        AddComponentChange added => [added.Entity],
        RemoveComponentChange removed => [removed.Entity],
        ActiveChange switched => [switched.Entity],
        LayerChange layered => [layered.Entity],
        ChoiceChange chosen => [chosen.Entity],
        SceneEditChange edited => [edited.Entity],
        RevertChange reverting => [reverting.Entity],
        RevertOverrideChange overridden => [overridden.Root],
        ApplyChange applying => [applying.Root],
        MoveChange moved => [moved.Entity],
        TransformChange handled => handled.After.Select(each => each.Entity),
        ManyChange many => many.Changes.SelectMany(Named),
        _ => [],
    };

    /// <summary>
    /// Tells the editor which entities were made again as others - what Stop brought back, an
    /// instance built again of its prefab - so that what was done to them, and is undone after,
    /// finds them, and what was picked of them stays picked. Any thread.
    /// </summary>
    /// <param name="back">Each as its old id and its new one; see <see cref="SnapshotRestore.Respawned"/>.</param>
    public void Respawned(IEnumerable<(ulong Was, ulong Is)> back)
    {
        ArgumentNullException.ThrowIfNull(back);

        (ulong Was, ulong Is)[] remade = [.. back];
        foreach ((ulong was, ulong now) in remade)
        {
            _remade[was] = now;
        }

        Hierarchy.Remade(remade);
    }

    /// <summary>
    /// The entity <paramref name="entity"/> is now: itself, or what it was made again as, and what
    /// that was made again as in turn.
    /// </summary>
    /// <remarks>
    /// Bounded by how many there are, as a walk up the hierarchy is: Bevy never gives an id out
    /// twice, so no chain comes back on itself, and this makes sure.
    /// </remarks>
    private ulong Now(ulong entity)
    {
        for (int step = 0; entity != 0 && step <= _remade.Count && _remade.TryGetValue(entity, out ulong now); step++)
        {
            entity = now;
        }

        return entity;
    }

    /// <summary>
    /// Makes what a creation asked for, where it asked, and records what it made; done again, it is
    /// another entity, and everything that named the one it was names this one. Engine thread.
    /// </summary>
    /// <remarks>
    /// Under a parent the world will not have it under any more, it is made at the top rather than
    /// not at all; the capture after it shows where it went.
    /// </remarks>
    private bool Make(World world, CreateChange created)
    {
        if (Maker is not { } make)
        {
            return false;
        }

        ulong parent = Now(created.To.Parent);
        ulong entity = make(world, created.What.Document(created.Called, parent == 0, created.At));
        if (entity == 0)
        {
            return false;
        }

        // What a plugin's item gives what it makes, before it is placed, so it goes with it.
        if (created.What.Fill is { } fill)
        {
            try
            {
                fill(world, entity);
            }
            catch (Exception failed) when (failed is not OutOfMemoryException)
            {
                Log.Write(LogSeverity.Warning, "editor", $"{created.Called} could not be filled by the plugin that made it: {failed.Message}");
            }
        }

        if (parent != 0 || created.To.Before != 0)
        {
            try
            {
                world.Place(entity, parent, Now(created.To.Before), keepWorld: false);
            }
            catch (AbyssException refused) when (refused.Status is AbyssStatus.InvalidPlacement or AbyssStatus.EntityNotFound)
            {
                // Left where it was made, at the top.
            }
        }

        // What it was made as before, or what that has been made again as since - brought back by
        // an undone delete - is this now.
        if (created.Made.Record(entity) is not 0 and ulong was && Now(was) is ulong last && last != entity)
        {
            _remade[last] = entity;
        }

        return true;
    }

    /// <summary>Takes what a creation made out of the world, and what is under it with it. Engine thread.</summary>
    private bool Unmake(World world, CreateChange created)
    {
        ulong entity = Now(created.Made.Entity);
        if (entity == 0)
        {
            return false;
        }

        created.Made.Gone();

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(entity);
        world.Apply(commands);
        return true;
    }

    /// <summary>
    /// Takes a deleted entity and what is under it out of the world, kept by the engine to be put
    /// back, and records where it was. Engine thread.
    /// </summary>
    /// <remarks>
    /// What the engine could not keep is said once, the first time, since an undo brings the entity
    /// back without it: a Rust component that owns something and is not reflected. Refused for the
    /// engine's own, which the hierarchy never offers, and kept quiet, as a despawn is.
    /// </remarks>
    private bool Delete(World world, DeleteChange deleted)
    {
        bool first = !deleted.Taken.Done;

        if (Take(world, Now(deleted.Entity), deleted.Token, deleted.Taken) is not { } kept)
        {
            return false;
        }

        if (first && kept.Unkept.Count > 0)
        {
            Log.Write(
                LogSeverity.Warning,
                "editor",
                $"{deleted.Title} is deleted, and an undo brings it back without what {string.Join(", ", kept.Unkept)} " +
                "held, which cannot be kept: a Rust component that owns something and is not reflected");
        }

        return true;
    }

    /// <summary>
    /// Takes an entity and what is under it out of the world, kept under <paramref name="token"/>,
    /// and records in <paramref name="taken"/> where it was and what it carried. Engine thread.
    /// </summary>
    /// <returns>What the engine kept, or null for the engine's own, which it does not take.</returns>
    private static TakenReport? Take(World world, ulong entity, ulong token, DeletedEntity taken)
    {
        TakenEntities went;
        try
        {
            went = world.TakeEntities(entity, token);
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.InvalidPlacement)
        {
            return null;
        }

        TakenReport kept = world.ReportTaken(token);
        taken.Record(went.Was, kept.Components);
        return kept;
    }

    /// <summary>
    /// Puts what is kept under <paramref name="token"/> back, each as another entity, where it was:
    /// under its parent before the sibling it came before, last there if that sibling has gone since,
    /// and last at the top if the parent has. Everything that named them names these. Engine thread.
    /// </summary>
    /// <returns>The entity the one taken first is back as, or zero when nothing is kept.</returns>
    private ulong PutBack(World world, ulong token, DeletedEntity taken)
    {
        IReadOnlyList<(ulong Was, ulong Is)> back = world.PutBackEntities(token);
        if (back.Count == 0)
        {
            return 0;
        }

        foreach ((ulong was, ulong now) in back)
        {
            _remade[was] = now;
        }

        // What a component of the scene's names among them, a joint's other body, names them again;
        // and what they name that came back before them, as another of several deleted together
        // does as the undo puts them back one after another, is named as it is now.
        world.Repoint(back);
        if (_remade.Count > back.Count)
        {
            world.Repoint([.. _remade.Select(pair => (pair.Key, Now(pair.Value)))], [.. back.Select(pair => pair.Is)]);
        }

        ulong entity = back[0].Is;
        PlaceNearest(world, entity, taken.Was);
        taken.Returned(entity);
        return entity;
    }

    /// <summary>
    /// Puts <paramref name="entity"/> where <paramref name="place"/> says, as it is now, or last under
    /// its parent if the sibling it goes before has gone, or last at the top if the parent has; with
    /// <paramref name="keepWorld"/>, where it is in the world stays.
    /// </summary>
    private void PlaceNearest(World world, ulong entity, Placement place, bool keepWorld = false)
    {
        foreach (Placement at in (Placement[])[new(Now(place.Parent), Now(place.Before)), new(Now(place.Parent), 0), new(0, 0)])
        {
            try
            {
                world.Place(entity, at.Parent, at.Before, keepWorld);
                return;
            }
            catch (AbyssException refused) when (refused.Status is AbyssStatus.InvalidPlacement or AbyssStatus.EntityNotFound)
            {
                // Somewhere nearer the top, then.
            }
        }
    }

    /// <summary>
    /// Copies an entity and what is under it, puts the copy right after it among its siblings,
    /// names it, and records it. Engine thread.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The engine keeps them where they are and puts what it kept back as new entities, which is a
    /// copy; what it kept is let go of at once. Each copy leaves behind the name a scene file knows
    /// its original by, but inside a copy of a prefab's instance, and a save gives it its own; see
    /// <see cref="SceneFile.Copied"/>.
    /// </para>
    /// <para>
    /// What the engine could not keep is said, since the copy is made without it: a Rust component
    /// that owns something and is not reflected. Refused for the engine's own, which the hierarchy
    /// never offers, and kept quiet, as a despawn is.
    /// </para>
    /// </remarks>
    private bool Copy(World world, DuplicateChange duplicated)
    {
        TakenEntities kept;
        try
        {
            kept = world.KeepEntities(Now(duplicated.Entity), duplicated.Token);
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.InvalidPlacement)
        {
            return false;
        }

        IReadOnlyList<(ulong Was, ulong Is)> copies;
        TakenReport report;
        try
        {
            copies = world.PutBackEntities(duplicated.Token);
            report = world.ReportTaken(duplicated.Token);
        }
        finally
        {
            world.ForgetEntities(duplicated.Token);
        }

        if (copies.Count == 0)
        {
            return false;
        }

        ulong copy = copies[0].Is;
        SceneFile.Copied(world, [.. copies.Select(pair => pair.Is)]);

        // Right after what it copies, or before the copy of the one after it duplicated with it; see
        // DuplicateChange.Before.
        PlaceNearest(world, copy, duplicated.Before is { Entity: not 0 } next ? new Placement(kept.Was.Parent, next.Entity) : kept.Was);

        if (duplicated.Called is { } called)
        {
            world.SetEntityName(copy, called);
        }

        duplicated.Copy.Made(copy);

        if (report.Unkept.Count > 0)
        {
            Log.Write(
                LogSeverity.Warning,
                "editor",
                $"{duplicated.Title} is duplicated without what {string.Join(", ", report.Unkept)} held, which " +
                "cannot be copied: a Rust component that owns something and is not reflected");
        }

        return true;
    }

    /// <summary>
    /// Takes the copy a duplicate or a paste made out of the world, kept under <paramref name="token"/>
    /// to be put back. Engine thread.
    /// </summary>
    private bool Uncopy(World world, ulong token, CopiedEntity copied)
    {
        ulong copy = Now(copied.Entity);
        if (copy == 0 || Take(world, copy, token, copied.Taken) is null)
        {
            return false;
        }

        copied.Gone();
        return true;
    }

    /// <summary>
    /// Puts the copy a duplicate or a paste made back where it was, as a delete's undo does. Engine
    /// thread.
    /// </summary>
    private bool Recopy(World world, ulong token, CopiedEntity copied)
    {
        ulong copy = PutBack(world, token, copied.Taken);
        if (copy == 0)
        {
            return false;
        }

        copied.Made(copy);
        return true;
    }

    /// <summary>
    /// Keeps what was copied, as it is now, and records where it was and what it carried. Engine
    /// thread.
    /// </summary>
    /// <remarks>
    /// What the engine could not keep is said, since a paste is made without it: a Rust component that
    /// owns something and is not reflected. Refused for the engine's own, which the hierarchy never
    /// offers, and kept quiet, as a despawn is: nothing is pasted then.
    /// </remarks>
    private bool Keep(World world, Clipboard copied)
    {
        TakenEntities kept;
        try
        {
            kept = world.KeepEntities(Now(copied.Entity), copied.Token);
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.InvalidPlacement)
        {
            return false;
        }

        TakenReport report = world.ReportTaken(copied.Token);
        copied.Record(kept.Was, report.Components);

        if (report.Unkept.Count > 0)
        {
            Log.Write(
                LogSeverity.Warning,
                "editor",
                $"{copied.Title} is copied without what {string.Join(", ", report.Unkept)} held, which " +
                "cannot be copied: a Rust component that owns something and is not reflected");
        }

        return true;
    }

    /// <summary>
    /// Puts a copy of what was copied where a paste asked, names it and records it. Engine thread.
    /// </summary>
    /// <remarks>
    /// Kept to where it is in the world, it is put under what the entity copied was under first, so
    /// that where it is in the world is where that was, as its transform says under it; then moved.
    /// Each copy leaves behind the name a scene file knows its original by, as a duplicate's does;
    /// see <see cref="SceneFile.Copied"/>.
    /// </remarks>
    private bool Paste(World world, PasteChange pasted)
    {
        IReadOnlyList<(ulong Was, ulong Is)> copies = world.PutBackEntities(pasted.From.Token);
        if (copies.Count == 0)
        {
            return false;
        }

        ulong copy = copies[0].Is;
        SceneFile.Copied(world, [.. copies.Select(pair => pair.Is)]);

        if (pasted.KeepWorld)
        {
            PlaceNearest(world, copy, new Placement(pasted.From.Was.Parent, 0));
        }

        PlaceNearest(world, copy, new Placement(pasted.Parent, 0), pasted.KeepWorld);

        if (pasted.Called is { } called)
        {
            world.SetEntityName(copy, called);
        }

        // At the top, into the scene it was pasted in rather than the one it was copied from, which
        // may be closed since; under an entity it is in that one's.
        if (pasted.Parent == 0 && (pasted.Into ?? MadeIn?.Invoke()) is { } into && world.SceneOf(copy) != into)
        {
            IntoScene(world, copy, into);
        }

        pasted.Copy.Made(copy);
        return true;
    }

    /// <summary>Puts an entity with no parent, and everything under it, in <paramref name="scene"/>, or in none. Engine thread.</summary>
    private static void IntoScene(World world, ulong entity, SceneId scene)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.MoveToScene(entity, scene);
        world.Apply(commands);
    }

    /// <summary>
    /// Lets go of what was copied when the game's scripts built again moved a component it carried, as
    /// the history forgets a delete that carried one, and says whether it did.
    /// </summary>
    /// <param name="moves">Each component registered again, and where its values went.</param>
    /// <param name="gone">Each component the rebuilt scripts no longer declare.</param>
    public bool ForgetCopied(IReadOnlyList<ComponentMove> moves, IReadOnlyCollection<ComponentId> gone)
    {
        ArgumentNullException.ThrowIfNull(moves);
        ArgumentNullException.ThrowIfNull(gone);

        if (!Hierarchy.Clipboard.Any(copied => !copied.IsCut
                && copied.Components.Any(component => gone.Contains(component) || moves.Any(move => move.From == component))))
        {
            return false;
        }

        Hierarchy.ForgetClipboard();
        return true;
    }

    /// <summary>The size an entity's sprite is drawn at: the size it is given, or its image's; nothing for one with no sprite. Engine thread.</summary>
    private static Vector2 DrawnSize(World world, ulong entity) =>
        world.Placements([entity]) is [var placed] ? placed.SpriteSize : default;

    /// <summary>
    /// Puts a component on, and records what the entity gained - the component, and whatever Bevy
    /// brought with it - so that undoing takes off exactly that. Engine thread.
    /// </summary>
    private static bool Add(World world, AddComponentChange added)
    {
        if (world.ComponentByName(added.Component) is not { } component)
        {
            return false;
        }

        HashSet<uint> before = [.. world.ComponentsOf(added.Entity).Select(id => id.Value)];

        if (!world.AddComponent(added.Entity, component))
        {
            return false;
        }

        // What it starts as other than its default; one the engine refuses leaves the default.
        foreach ((string path, string value) in added.Choices ?? [])
        {
            try
            {
                world.SetChoice(added.Entity, component, path, value);
            }
            catch (AbyssException)
            {
            }
        }

        // What the plugins fill it with from the entity: a collider the size of its sprite.
        world.FillAddedInEditor(added.Entity, component);

        added.Brought.Record(before, [.. world.ComponentsOf(added.Entity).Where(id => !before.Contains(id.Value))]);
        return true;
    }

    /// <summary>Does a move, undoes it, or does it again; see <see cref="MovedFrom"/>. Engine thread.</summary>
    /// <remarks>
    /// A place the world no longer lets it go - something under it moved, or went, since the drop
    /// was decided - is refused and kept quiet, as a despawn is: the capture after it shows where
    /// everything is.
    /// </remarks>
    private bool Move(World world, MoveChange moved, bool forward)
    {
        ulong entity = Now(moved.Entity);

        try
        {
            if (!moved.From.Done)
            {
                if (!forward)
                {
                    return false;
                }

                Transform? before = world.ReadTransform(entity);
                SceneId wasIn = world.SceneOf(entity);
                Placement was = world.Place(entity, Now(moved.To.Parent), Now(moved.To.Before), moved.KeepWorld);
                if (moved.To.Parent == 0 && moved.Into is { } into && world.SceneOf(entity) != into)
                {
                    IntoScene(world, entity, into);
                }

                moved.From.Record(was, before, world.ReadTransform(entity), wasIn);
                return true;
            }

            Placement to = forward ? moved.To : moved.From.Was;
            world.Place(entity, Now(to.Parent), Now(to.Before), keepWorld: false);

            // At the top, in the scene it went into, or back in the one it was in.
            if (to.Parent == 0 && (forward ? moved.Into : moved.From.WasIn) is { } scene && world.SceneOf(entity) != scene)
            {
                IntoScene(world, entity, scene);
            }

            if ((forward ? moved.From.After : moved.From.Before) is Transform transform)
            {
                world.WriteTransform(entity, transform);
            }

            return true;
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.InvalidPlacement)
        {
            return false;
        }
    }

    /// <summary>What saves a material file's material to its file as it is edited; its root is the game's asset root.</summary>
    public MaterialFileSaver Saver { get; } = new();

    /// <summary>
    /// What Create Localized Asset found using the file it made a localized asset of, which the editor
    /// asks whether to have use the localized asset instead (<see cref="UseLocalizedThere"/>) once the
    /// open scenes' uses are counted; null while nothing is asked.
    /// </summary>
    public LocalizedQuestion? LocalizedAsked { get; private set; }

    /// <summary>
    /// Makes a localized asset of <paramref name="entry"/>'s file beside it, picked, as its menu's Create
    /// Localized Asset does (<see cref="ProjectViewModel.NewLocalizedAsset"/>); and, where the game is
    /// not playing, finds what uses the file, to ask whether that uses the localized asset instead
    /// (<see cref="LocalizedAsked"/>). Interface thread.
    /// </summary>
    /// <returns>What happened, or null for a file that is no image, sound or font under the assets.</returns>
    public FileChange? CreateLocalized(AssetEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string? source = entry.AssetPath;
        FileChange? change = Project.NewLocalizedAsset(entry);
        if (change is not { Done: true } || source is null || Project.Picked is not AssetEntryViewModel { AssetPath: { } made })
        {
            return change;
        }

        Say(change.Said);
        AssetDatabase database = Project.Database;
        var from = new LocalizedFile(source, database.IdOf(source));
        var to = new LocalizedFile(made, database.IdOf(made));
        if (Play.IsPlaying)
        {
            return change;
        }

        IReadOnlyList<string> open = Hierarchy.ScenePaths;
        List<FileText> files = LocalizedUses.InFiles(database, from, to, open);
        var asked = new LocalizedQuestion(from, to, files) { Places = [.. files.Select(file => Path.GetFileName(file.File))], Open = open.Count > 0 ? [.. open.Select(Path.GetFileName).OfType<string>()] : ["the open scene"] };
        LocalizedAsked = asked;
        _engine.Post(world =>
        {
            try
            {
                asked.InOpen = LocalizedUses.CountInWorld(world, from, to);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "assets", $"what uses {source} in the open scenes could not be found: {refused.Message}");
                asked.InOpen = 0;
            }
        });
        return change;
    }

    /// <summary>
    /// Has everything <see cref="LocalizedAsked"/> found use the localized asset instead of the file it
    /// was made of, as one step of the undo: the open scenes' entities, and the files on the disk,
    /// written now. Interface thread.
    /// </summary>
    public void UseLocalizedThere()
    {
        if (LocalizedAsked is not { Counted: true } asked)
        {
            return;
        }

        LocalizedAsked = null;
        if (Play.IsPlaying)
        {
            return;
        }

        string name = $"use {Path.GetFileName(asked.To.Path)}";
        List<FileText> written = [];
        foreach (FileText file in asked.Files)
        {
            try
            {
                File.WriteAllText(file.File, file.After);
                written.Add(file);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Warning, "assets", $"{file.File} could not be written to use {asked.To.Path}: {refused.Message}");
            }
        }

        FilesChange? files = written.Count > 0 ? new FilesChange(written, name) : null;
        (Inspector.File as UiDocumentFileViewModel)?.Reread();
        StyleSheets.Reread();
        _engine.Post(world => Quietly(() =>
        {
            List<Change> changes = asked.InOpen > 0 ? LocalizedUses.UseInWorld(world, asked.From, asked.To, name) : [];
            if (files is not null)
            {
                changes.Add(files);
            }

            if (changes.Count > 0)
            {
                _doneByPlugins.Enqueue(changes.Count == 1 ? changes[0] : new ManyChange(changes, name));
            }

            return true;
        }));
        RequestCapture();
        int places = asked.Everywhere.Count;
        Say($"{places} {(places == 1 ? "file uses" : "files use")} {Path.GetFileName(asked.To.Path)} now");
    }

    /// <summary>Asks nothing more of the localized asset just made: what uses its file goes on using it.</summary>
    public void OnlyCreateLocalized() => LocalizedAsked = null;

    /// <summary>
    /// Gives entities a material file's material, and remembers it, as a drop of the file on them
    /// does. Interface thread.
    /// </summary>
    /// <param name="entities">Who is given it; one drawn with nothing is left as it is.</param>
    /// <param name="file">The material file, by its path under the asset root.</param>
    public void Assign(IReadOnlyList<ulong> entities, string file)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentException.ThrowIfNullOrEmpty(file);

        if (entities.Count == 0)
        {
            return;
        }

        // UI elements are drawn only by a material running a game's shader: one of Bevy's own surface
        // given to nothing but elements is no change, and nothing is remembered of it.
        if (entities.All(entity => Hierarchy.RowOf(entity)?.Carries.Contains("Node", StringComparer.Ordinal) == true) && RunsSurface(file))
        {
            Log.Write(LogSeverity.Warning, "material", $"{file} runs Bevy's own surface, which draws meshes: a UI element is drawn by a material running a UI shader");
            return;
        }

        Do(new AssignChange([.. entities], file, new AssignedFrom(), $"material {(file.IndexOf('#', StringComparison.Ordinal) is var hash and >= 0 ? file[(hash + 1)..] : Path.GetFileNameWithoutExtension(file))}"));
    }

    /// <summary>Whether the material file at <paramref name="file"/> under the assets runs Bevy's own surface; not for one that cannot be read, which the engine says of as it is given.</summary>
    private bool RunsSurface(string file)
    {
        try
        {
            return MaterialFiles.ShaderOf(File.ReadAllText(Path.Combine(Project.Root, file.Replace('/', Path.DirectorySeparatorChar)))).Path is null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Gives entities a mesh, and remembers it, as a mesh picked in the inspector's Mesh slot does;
    /// what each is drawn with stays. Interface thread.
    /// </summary>
    /// <param name="entities">Who is given it; one carrying no <c>Mesh3d</c> is left as it is.</param>
    /// <param name="key">The mesh, as a scene names it: a built-in mesh's name, or a model's mesh's path and label.</param>
    public void SetMesh(IReadOnlyList<ulong> entities, string key)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentException.ThrowIfNullOrEmpty(key);

        if (entities.Count == 0)
        {
            return;
        }

        Do(new MeshChange([.. entities], key, new MeshedFrom(), $"mesh {MeshShown(key)}"));
    }

    /// <summary>
    /// Every mesh the inspector's Mesh slot offers: the built-in ones, in the 3D Object menu's
    /// order, then each model's under the assets, a primitive each, as its import found them.
    /// </summary>
    public IReadOnlyList<MeshChoice> MeshChoices()
    {
        var choices = new List<MeshChoice>(NewEntity.Objects.Select(made => new MeshChoice(made.Mesh!, made.Mesh!)));
        foreach (string model in Project.ModelFiles)
        {
            choices.AddRange(MeshesOf(model) ?? []);
        }

        return choices;
    }

    /// <summary>
    /// What the Mesh slot calls a mesh: a built-in one by its name, a model's as <c>model › mesh</c>
    /// as its list does, and none as <c>None</c>.
    /// </summary>
    public string MeshShown(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        int hash = key.IndexOf('#', StringComparison.Ordinal);
        if (key.Length == 0)
        {
            return "None";
        }

        if (hash < 0)
        {
            return key;
        }

        string model = key[..hash];
        return MeshesOf(model)?.FirstOrDefault(choice => choice.Key == key)?.Shown
            ?? $"{Path.GetFileNameWithoutExtension(model)} › {key[(hash + 1)..]}";
    }

    /// <summary>A model's first mesh, which dropping the model on the Mesh slot gives.</summary>
    public string FirstMeshOf(string model)
    {
        ArgumentException.ThrowIfNullOrEmpty(model);
        return MeshesOf(model) is [MeshChoice first, ..] ? first.Key : AssetShelf.FirstPrimitive(model);
    }

    /// <summary>
    /// A model's meshes as the Mesh slot offers them, a primitive each, by what its import found
    /// in it; null for one not imported yet. Read again only when its import is.
    /// </summary>
    private IReadOnlyList<MeshChoice>? MeshesOf(string model)
    {
        if (Models.ArtifactOf(model) is not { } artifact || Models.IsImporting(model))
        {
            return null;
        }

        DateTime written;
        try
        {
            written = File.GetLastWriteTimeUtc(ModelImporter.DescriptionOf(artifact));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }

        if (_meshNames.TryGetValue(model, out (DateTime Written, IReadOnlyList<MeshChoice> Meshes) known) && known.Written == written)
        {
            return known.Meshes;
        }

        try
        {
            string stem = Path.GetFileNameWithoutExtension(model);
            var meshes = new List<MeshChoice>();
            ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(artifact));
            for (int at = 0; at < described.Meshes.Count; at++)
            {
                ModelMesh mesh = described.Meshes[at];
                foreach (ModelPrimitive primitive in mesh.Primitives)
                {
                    // A mesh of several primitives names each by its material too, as the entities
                    // the model's prefab makes for them are named.
                    string name = mesh.Primitives.Count > 1 ? primitive.Name : mesh.Name ?? primitive.Name;
                    meshes.Add(new MeshChoice($"{model}#{primitive.Label}", $"{stem} › {name}"));
                }
            }

            _meshNames[model] = (written, meshes);
            return meshes;
        }
        catch (Exception unread) when (unread is AbyssException or IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// A data asset's file written, by its path under the assets - in its inspector or outside the
    /// editor: the world reads it again the next time a game asks for it, and its inspector, where it
    /// is shown, shows what it says now. Interface thread.
    /// </summary>
    public void DataAssetSaved(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        AssetGuid id = Project.Database.IdOf(path);
        if (id.Known)
        {
            _engine.Post(world => world.ForgetData(id));
        }

        if (Inspector.File is DataAssetFileViewModel shown
            && shown.Asset == path
            && Project.Database.FileOf(path) is { } file
            && File.Exists(file))
        {
            // Shown again even as it was written from here: what its rows hold for the edit is let go
            // of as the file says it, as a capture lets go of an entity's.
            shown.Load(File.ReadAllText(file));
        }
    }

    /// <summary>
    /// Writes a localized asset's file whole, as an edit or its undo leaves it: the inspector showing
    /// it shows it as it is, and the worlds are told the file each language shows.
    /// </summary>
    private void WriteLocalized(string path, string text)
    {
        if (Project.Database.FileOf(path) is not { } file)
        {
            return;
        }

        try
        {
            File.WriteAllText(file, text);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, "assets", $"{path} could not be written: {refused.Message}");
            return;
        }

        if (Inspector.File is LocalizedAssetViewModel shown && shown.Asset == path && shown.Text != text)
        {
            shown.Reread(text);
        }

        Project.ReadLocalized(path);
        Localization.Refresh();
    }

    /// <summary>Writes a data asset's file whole, as an edit or its undo leaves it, and has it read again.</summary>
    private void WriteDataAsset(string path, string text)
    {
        if (Project.Database.FileOf(path) is not { } file)
        {
            return;
        }

        try
        {
            File.WriteAllText(file, text);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, "assets", $"{path} could not be written: {refused.Message}");
            return;
        }

        DataAssetSaved(path);
    }

    /// <summary>
    /// Reads a material file again after something other than the editor saved it - a code editor,
    /// a version-control checkout - and says so in the log. Interface thread.
    /// </summary>
    /// <remarks>
    /// One the editor saved itself says what is already in the world, and is not read again.
    /// </remarks>
    /// <param name="path">The file, by its path under the asset root.</param>
    public void MaterialSaved(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (Saver.Read(path) is not { } text || Saver.Wrote(path, text))
        {
            return;
        }

        _engine.Post(world =>
        {
            try
            {
                if (world.ReloadMaterial(path) is not null)
                {
                    Log.Write(LogSeverity.Info, "material", $"read {path} again");
                }
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "material", $"{path} could not be read again: {refused.Message}");
            }
        });
        RequestCapture();
    }

    /// <summary>Has every animator naming a controller read it again. Engine thread.</summary>
    private static bool Reload(World world, string path)
    {
        try
        {
            world.ReloadController(path);
            return true;
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, "animation", $"{path} could not be read again: {refused.Message}");
            return false;
        }
    }

    /// <summary>
    /// A clip file written: every clip loaded of it is read again, so what plays it plays it as it is
    /// now. Interface thread.
    /// </summary>
    /// <param name="path">The file, by its path under the asset root.</param>
    public void AnimationClipSaved(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        AnimationWindow.Saved(path);
        _engine.Post(world =>
        {
            try
            {
                world.ReloadAnimationClip(path);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "animation", $"{path} could not be read again: {refused.Message}");
            }
        });
    }

    /// <summary>
    /// A controller file written by something other than the editor: the Animator panel and the
    /// Animation window show it as it is, and every animator naming it reads it again. Interface
    /// thread.
    /// </summary>
    public void ControllerSaved(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        AnimationWindow.Saved(path);
        if (Animator.Saved(path))
        {
            _engine.Post(world => Quietly(() => Reload(world, path)));
        }
    }

    /// <summary>
    /// Every clip a state can play: each model's under the assets, by what its import found in it,
    /// read again only when its import has; then each clip file's.
    /// </summary>
    private IReadOnlyList<ClipChoice> ClipChoices()
    {
        var choices = new List<ClipChoice>();
        foreach (string model in Project.ModelFiles)
        {
            if (Models.ArtifactOf(model) is not { } artifact || Models.IsImporting(model))
            {
                continue;
            }

            DateTime written;
            try
            {
                written = File.GetLastWriteTimeUtc(ModelImporter.DescriptionOf(artifact));
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException)
            {
                continue;
            }

            if (!_clipNames.TryGetValue(model, out (DateTime Written, IReadOnlyList<string> Names) known) || known.Written != written)
            {
                try
                {
                    IReadOnlyList<string> names = [.. Abyss.Core.Scenes.ModelDescription.Read(ModelImporter.DescriptionOf(artifact)).Clips.Select(clip => clip.Name)];
                    known = (written, names);
                    _clipNames[model] = known;
                }
                catch (Exception unread) when (unread is AbyssException or IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    continue;
                }
            }

            AssetGuid id = Project.Database.IdOf(model);
            string forModel = Project.Database.ClipsOf(model).Skeleton is { Known: true } skeleton && Project.Database.PathOf(skeleton) is { } other ? other : model;
            choices.AddRange(known.Names.Select(name => new ClipChoice($"{model}#{name}", id, name) { For = forModel }));
        }

        choices.AddRange(Project.AnimationClips.Select(clip => new ClipChoice(clip, Project.Database.IdOf(clip), System.IO.Path.GetFileNameWithoutExtension(clip))));
        return choices;
    }

    /// <summary>Every model under the assets a mask's bones can be ticked on.</summary>
    private IReadOnlyList<ModelChoice> ModelChoices() =>
        [.. Project.ModelFiles.Select(model => new ModelChoice(model, Project.Database.IdOf(model)))];

    /// <summary>
    /// A model's bones - every node of it - in its tree's order, each followed by those under it, as
    /// its import found them; none for a model not imported yet. Read again only when its import is.
    /// </summary>
    private IReadOnlyList<MaskBone> ModelBones(string model)
    {
        if (Models.ArtifactOf(model) is not { } artifact)
        {
            return [];
        }

        try
        {
            string described = ModelImporter.DescriptionOf(artifact);
            DateTime written = File.GetLastWriteTimeUtc(described);
            if (_modelBones.TryGetValue(model, out (DateTime Written, IReadOnlyList<MaskBone> Bones) known) && known.Written == written)
            {
                return known.Bones;
            }

            Abyss.Core.Scenes.ModelDescription read = Abyss.Core.Scenes.ModelDescription.Read(described);
            var bones = new List<MaskBone>();
            void Walk(int node, int depth)
            {
                int at = bones.Count;
                bones.Add(new MaskBone(read.Nodes[node].Name, depth, at + 1));
                foreach (int child in read.Nodes[node].Children)
                {
                    Walk(child, depth + 1);
                }

                bones[at] = bones[at] with { End = bones.Count };
            }

            foreach (int root in read.Roots)
            {
                Walk(root, 0);
            }

            _modelBones[model] = (written, bones);
            return bones;
        }
        catch (Exception unread) when (unread is AbyssException or IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>Writes a material file and reads it again. Engine thread.</summary>
    private bool Reread(World world, string path, string text)
    {
        Saver.Write(path, text);

        try
        {
            world.ReloadMaterial(path);
            return true;
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, "material", $"{path} could not be read again: {refused.Message}");
            return false;
        }
    }

    /// <summary>
    /// The material a change was made to, as it is now: a material file's found again by the
    /// file's path, since a file switched between Bevy's own surface and a shader since is another
    /// material; any other as it was. Engine thread.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="file">The material file, by its path under the asset root, or empty.</param>
    /// <param name="material">The material the change was made to.</param>
    private static MaterialId Filed(World world, string file, MaterialId material)
    {
        if (file.Length == 0)
        {
            return material;
        }

        try
        {
            return world.LoadMaterial(file);
        }
        catch (AbyssException)
        {
            // A file that can no longer be read: the write goes where it went, and is refused or not there.
            return material;
        }
    }

    /// <summary>
    /// Gives entities a material file's material, the first time recording what each had; or gives
    /// each back what it had. Engine thread.
    /// </summary>
    private bool Assign(World world, AssignChange assigned, bool forward)
    {
        CommandBuffer commands = world.CreateCommandBuffer();

        if (forward)
        {
            MaterialId material;
            try
            {
                material = world.LoadMaterial(assigned.File);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "material", $"{assigned.File} could not be given: {refused.Message}");
                return false;
            }

            List<Drawn> before = [];
            foreach (ulong entity in assigned.Entities)
            {
                // Drawn with something, or carrying a mesh or a material component to be - a Mesh
                // Material 3D from Add Component holds a material the engine did not make - or a UI
                // element, which only a material running a game's shader draws.
                ulong now = Now(entity);
                MaterialId had = world.MaterialOf(now) ?? default;
                bool element = IsElement(world, now);
                if (had.Value == 0 && world.MeshCarried(now) is null && !CarriesMaterial(world, now) && !element)
                {
                    continue;
                }

                if (element && !material.RunsShader)
                {
                    Log.Write(LogSeverity.Warning, "material", $"{assigned.File} runs Bevy's own surface, which draws meshes: a UI element is drawn by a material running a UI shader");
                    continue;
                }

                string file = had.Value == 0 ? string.Empty : world.PathOf(had);
                before.Add(new Drawn(entity, had, MaterialFiles.Is(file) ? file : string.Empty));
                commands.SetMaterial(now, material);
            }

            if (assigned.From.Before.Count == 0)
            {
                assigned.From.Record(before);
            }
        }
        else
        {
            foreach (Drawn had in assigned.From.Before)
            {
                ulong now = Now(had.Entity);
                if (had.File.Length == 0 && had.Material.Value == 0)
                {
                    // What it held the engine did not make, and comes back as a component's
                    // default does: none, or what it carried taken off.
                    Unmaterial(world, now);
                    continue;
                }

                MaterialId material = had.File.Length > 0 ? world.LoadMaterial(had.File) : had.Material;
                commands.SetMaterial(now, material);
            }
        }

        world.Apply(commands);
        return true;
    }

    /// <summary>Whether an entity carries a material component, whatever it holds. Engine thread.</summary>
    private static bool CarriesMaterial(World world, ulong entity)
    {
        ComponentId[] carried = world.ComponentsOf(entity);
        return carried.Any(id => world.NameOf(id) is MeshMaterialEditor.Standard or MeshMaterialEditor.Shaded);
    }

    /// <summary>Whether an entity is a UI element, laid out by Bevy's interface. Engine thread.</summary>
    private static bool IsElement(World world, ulong entity) =>
        world.ComponentByName("Node") is { } node && world.ComponentsOf(entity).Contains(node);

    /// <summary>
    /// Gives an entity back the material component it had before a material was given: Bevy's own
    /// surface's, holding what a component's default holds, where it carried one. Engine thread.
    /// </summary>
    private static void Unmaterial(World world, ulong entity)
    {
        // A UI element had none: its material component goes.
        if (IsElement(world, entity))
        {
            if (world.ComponentByName(UiMaterialEditor.Component) is { } node)
            {
                world.RemoveComponent(entity, node);
            }

            return;
        }

        foreach (string name in (string[])[MeshMaterialEditor.Standard, MeshMaterialEditor.Shaded])
        {
            if (world.ComponentByName(name) is { } id)
            {
                world.RemoveComponent(entity, id);
            }
        }

        if (world.ComponentByName(MeshMaterialEditor.Standard) is { } standard)
        {
            world.AddComponent(entity, standard);
        }
    }

    /// <summary>
    /// Gives entities a mesh, the first time recording what each carried; or gives each back what
    /// it carried. What each is drawn with stays. Engine thread.
    /// </summary>
    private bool GiveMesh(World world, MeshChange meshed, bool forward)
    {
        CommandBuffer commands = world.CreateCommandBuffer();

        if (forward)
        {
            MeshId? found;
            try
            {
                found = Resolve(world, meshed.Key);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "mesh", $"{meshed.Key} could not be given: {refused.Message}");
                return false;
            }

            if (found is not MeshId mesh)
            {
                Log.Write(LogSeverity.Warning, "mesh", $"{meshed.Key} could not be given: no mesh is called that");
                return false;
            }

            List<Meshed> before = [];
            foreach (ulong entity in meshed.Entities)
            {
                ulong now = Now(entity);
                if (world.MeshCarried(now) is not MeshId had)
                {
                    continue;
                }

                before.Add(new Meshed(entity, had));
                commands.SetMesh(now, mesh, default);
            }

            meshed.From.Record(before);
        }
        else
        {
            foreach (Meshed had in meshed.From.Before)
            {
                commands.SetMesh(Now(had.Entity), had.Mesh, default);
            }
        }

        world.Apply(commands);
        return true;
    }

    /// <summary>
    /// A mesh by what a scene names it: a built-in one's name, or a model's mesh's path and label;
    /// null for a name nothing has. Engine thread.
    /// </summary>
    private static MeshId? Resolve(World world, string key) =>
        key.Contains('#', StringComparison.Ordinal) ? world.LoadMesh(key) : world.MeshByName(key);

    /// <summary>Makes a write whose only expected failure is an entity that has gone since it was asked for.</summary>
    /// <remarks>
    /// Only that one is kept quiet. Anything else goes on to the engine thread's queue, which says
    /// it failed: a panic under the write, above all, which this once kept as quiet as a despawn.
    /// </remarks>
    /// <summary>The layer an entity is on, Default for one gone.</summary>
    private static int Layer(World world, ulong entity)
    {
        try
        {
            return world.LayerOf(entity);
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            return LayerSettings.Default;
        }
    }

    private static void Quietly(Func<bool> write)
    {
        try
        {
            write();
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            // The entity was despawned in between. The capture after this one no longer lists it.
        }
    }

    /// <summary>Entities to pick once a capture has them, and whether to start naming the one then.</summary>
    /// <param name="Entities">Each entity, or zero until it is there: what was made, or what came back.</param>
    /// <param name="Rename">Whether it is named next, as what a person made is.</param>
    private readonly record struct Pending(IReadOnlyList<Func<ulong>> Entities, bool Rename);

    /// <summary>A click in the Scene panel, and what was under the pointer.</summary>
    /// <param name="Under">The entities under it, topmost first.</param>
    /// <param name="Add">Whether Shift was held.</param>
    /// <param name="Toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    private sealed record ScenePick(IReadOnlyList<ulong> Under, bool Add, bool Toggle);

    /// <summary>A material file dropped in the Scene panel, and what it landed on.</summary>
    /// <param name="Entity">The nearest thing drawn under where it was dropped.</param>
    /// <param name="File">The material file, by its path under the asset root.</param>
    private sealed record SceneDrop(ulong Entity, string File);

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

    /// <summary>A rectangle in the Scene panel, and what was seen in it.</summary>
    /// <param name="Before">What was picked as it was pressed.</param>
    /// <param name="Seen">The entities seen in it.</param>
    /// <param name="How">What it does with them.</param>
    private sealed record SceneBox(IReadOnlyList<ulong> Before, IReadOnlyList<ulong> Seen, BoxPick How);
}
