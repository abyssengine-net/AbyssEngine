using System.Collections.Concurrent;
using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;
using Abyss.Tooling;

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
/// Data moves in two one-way trips: a capture is taken on the engine thread and read here, and an
/// edit is made here and posted back. Nothing holds a <see cref="World"/> across the boundary or
/// waits on the other side, so a stalled frame makes the panels stale instead of hanging the
/// interface. <see cref="Refresh"/> shows the capture that has arrived and requests the next, so the
/// panels run one capture behind, which at ten a second is not visible.
/// </remarks>
public sealed class EditorViewModel
{

    private readonly IEngineGateway _engine;
    private string? _texturesHome;
    private AssetDatabase? _texturesOf;
    private readonly WorldInspector _inspector = new();

    /// <summary>Tells the world's reader whether to list the game's interface: as the hierarchy asks for it, while the game plays.</summary>
    private void ListInterface() => _inspector.ShowInterface = Hierarchy.ShowInterface && Play.IsPlaying;
    private readonly AssetShelf _shelf = new();

    /// <summary>
    /// Every entity that has been made again as another - a creation done again, a delete undone, a
    /// copy put back, what Stop brought back - and the one it was made again as; see
    /// <see cref="MadeEntity"/>.
    /// Written on the engine thread, read on both.
    /// </summary>
    private readonly ConcurrentDictionary<ulong, ulong> _remade = new();

    /// <summary>What was made or brought back last, to pick once a capture has it.</summary>
    private Pending? _pickWhen;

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
    private long _shown;
    private int _capturing;
    private string _status = "starting the engine...";

    /// <summary>Instancing prefabs, making them of entities, an instance's overrides, and opening one on its own.</summary>
    public PrefabActions Prefabs { get; }

    /// <summary>What the Scene panel's clicks, drops, rectangles and handles do.</summary>
    public SceneViewActions SceneActions { get; }

    /// <summary>What is done to a Terrain's file from its Inspector; see <see cref="TerrainEditing"/>.</summary>
    public TerrainEditing Terrains { get; }

    /// <summary>The Scene panel's brushes that sculpt and paint the picked Terrain; see <see cref="ViewModels.TerrainPainting"/>.</summary>
    public TerrainPainting TerrainPainting { get; }

    /// <summary>The questions the editor asks before it goes on with something that would lose work.</summary>
    public EditorQuestions Questions { get; }

    /// <summary>What of the picked UI element is set over its style sheets' rules.</summary>
    public UiRuleOverrides RuleOverrides { get; }

    /// <summary>What an Inspector edit does while the Animation window shows its clip.</summary>
    internal ClipKeying Keying { get; }

    /// <summary>What writes the editor's changes into the world.</summary>
    internal ChangeWriter Changes { get; }

    /// <summary>
    /// How the project writes its scenes, which a prefab made of an entity is written as: the editor's
    /// to say, as the game's build says it.
    /// </summary>
    public Func<SceneWriting> Writing { get; set; } = static () => SceneWriting.Default;

    /// <summary>Wires the panels up to an engine.</summary>
    /// <param name="engine">Where work that touches the world is sent.</param>
    public EditorViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
        Prefabs = new PrefabActions(this, engine);
        SceneActions = new SceneViewActions(this, engine);
        Terrains = new TerrainEditing(this, engine);
        TerrainPainting = new TerrainPainting(this, engine);
        Questions = new EditorQuestions(this);
        RuleOverrides = new UiRuleOverrides(this);
        Keying = new ClipKeying(this);
        Changes = new ChangeWriter(this, engine, _inspector);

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
        Inspector.Unlocked += () => _toInspect?.Invoke();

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
        Inspector.Left += Questions.Left;

        // A change is posted and remembered in one step, so there is no way to make one without
        // the other -- which is the failure an undo stack actually has, rather than a wrong entry.
        Inspector.Changed += change =>
        {
            if (Refused() || Keying.Keyed(change) is not { } own)
            {
                return;
            }

            change = RuleOverrides.Overriding(Keying.Unshown(own));
            Commit(change);
        };

        // An entity dragged somewhere else in the hierarchy, made, renamed, duplicated or deleted
        // there, the same way; made at the top, where the Scene panel looks.
        Hierarchy.Edits.MadeAt = MadeAt;
        Hierarchy.Edits.LookAction = LookAction;
        Hierarchy.Edits.Changed += change =>
        {
            if (Refused())
            {
                return;
            }

            // A control made from a UI document's menu, the first of its kind, brings its rules to
            // the theme, and an undo takes them away with it.
            if (change is CreateChange { What.Dropped: false, Styled: null } create && Stage is { IsUi: true }
                && RulesFor(create.What) is { } rules)
            {
                change = create with { Styled = rules };
            }

            Commit(change);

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
        Hierarchy.Edits.ClipboardChanged += (now, was) =>
        {
            foreach (Clipboard before in was.Where(clip => !clip.IsCut))
            {
                _engine.Post(world => world.ForgetEntities(before.Token));
            }

            foreach (Clipboard copied in now.Where(clip => !clip.IsCut))
            {
                _engine.Post(world => ChangeWriter.Quietly(() => Changes.Keep(world, copied)));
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
        MaterialPictures = new MaterialThumbnails(engine, Textures.IsImporting, Project.ShaderKindOf);
        Project.MaterialPictures = MaterialPictures;

        // Its sound clips the same way, those asked to be Vorbis, ADPCM or PCM.
        Clips = new AudioImports(engine);
        Project.Clips = Clips;

        // And the files the game's and packages' importers read, by the world, which runs them.
        Files = new FileImports(engine);
        Project.Files = Files;

        // And the one clip whose inspector lets it be heard.
        Sounds = new SoundPreview(engine, Clips, () => Project.Database);
        Particles = new ParticlePreview(engine);

        // And the layers sprites are drawn in, read as a game opens, as its buses are.
        Sorting = new SortingLayersViewModel(engine);
        Ui = new UiSettingsViewModel(engine, path => Project.IdentityOf(path));
        Time = new TimeSettingsViewModel(engine);
        Multiplayer = new MultiplayerSettingsViewModel();
        AddOnSettings = new AddOnSettingsViewModel(engine) { DatabaseOf = () => Project.Database };
        Layers = new LayersViewModel(engine);
        Input = new InputActionsViewModel(engine);
        Input.Changed += Commit;
        SettingsPages = new SettingsPagesViewModel(engine)
        {
            PathOf = id => Project.Database.PathOf(id),
            IdOf = path => Project.Database.IdOf(path),
        };
        SettingsPages.Changed += Commit;

        // The game's languages and its string tables: what Project Settings' Localization page and
        // the Localization window edit, each edit undone as a file written whole.
        Localization = new LocalizationViewModel(engine)
        {
            TablesOf = () => Project.StringTables,
            LocalizedOf = () => LocalizedAsset.AllIn(Project.Database),
            IdOf = path => Project.Database.IdOf(path),
            MakeTable = () => Project.Making.NewStringTable() is { Done: true } && Project.Picked is AssetEntryViewModel { AssetPath: { } made } ? made : null,
        };
        Localization.Changed += Commit;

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
        Animator.Changed += Commit;

        // The Animation window: the picked entity's clips, a clip file's edits written and kept for
        // an undo as the Animator panel's are, and an Animator given where Create asks for one.
        AnimationWindow = new AnimationWindowViewModel(engine, () => Project.Database, () => Project.EventTypes, () => Project.CurveFields, NewFilesFolder, () => Project.Rescan(), Animated)
        {
            CurveTurns = () => Project.CurveTurns,
            PictureFileOf = image => Project.PictureFileOf(image),
            SheetOf = image => Project.SheetOf(image),
        };
        AnimationWindow.Changed += Commit;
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
        Project.ClipEdited = Commit;
        Project.RenderTextureEdited = Commit;
        Project.DataEdited = Commit;
        Project.LocalizedEdited = Commit;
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
        Play.PlayingChanged += ListInterface;
        Hierarchy.ShowInterfaceChanged += ListInterface;

        StyleSheets.AssetRoot = () => Project.Root;
        StyleSheets.InReach = SheetsInReach;
        StyleSheets.SoundFiles = () => [.. Project.Database.Files.Select(file => file.Path).Where(AudioImport.IsAudio)];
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
        var stage = new PreviewStage(engine, EditorPreview.Inspector);
        Preview = new ModelPreview(engine, Models, () => Project.Database) { Stage = stage };
        MaterialPreview = new MaterialPreview(engine, stage, () => Preferences, () => Project.Database, Project.ShaderKindOf);

        // Every file's identity and where it is, told to the world whenever either database is read,
        // so a material file's image or shader moved or renamed is found by its identity; and again
        // as an import changes what it made, whose sounds and data assets have identities of their own.
        Project.Identified += TellIdentities;
        Files.Remade += TellIdentities;

        // And the variants drawing asks the game's shaders for, compiled into the same cache.
        Variants = new ShaderVariants(engine);
        Project.Variants = Variants;
        VariantsPage = new ShaderVariantsPageViewModel(Variants, () => Project.Shaders);
        VersionControl = new VersionControlViewModel(() => Project.PutInTrash);
        Services = new OnlineProjectViewModel(() => Account);
        LargeFiles = new LargeFilesViewModel(VersionControl, Services);
        CloudBuilds = new CloudBuildViewModel(() => Account, Services) { Unsettled = () => SettingsPages.Unsettled };
        CrashReport = new CrashReportViewModel(() => Account);

        // And every asset of the game written into the pack a built game reads, from all three.
        Pack = new PackBuilder(engine, Project, Textures, Models, Variants)
        {
            Declared = () => [.. SettingsPages.Pages.Select(page => page.Type)],
            DataAssetTypes = () => Project.DataAssetTypes,
        };

        // And the game built into a folder: that pack, and the executable that plays it beside it; a build for a store
        // numbered by the website, for the game's online project.
        Build = new GameBuilder(Project, Pack);
        Build.StoreNumber = new StoreNumbers(() => Account, () => Services.Linked, name => Build.Environment(name)).AskAsync;

        // And the window that says what goes into a build, and starts one.
        BuildSettings = new BuildSettingsViewModel(Project, Build, Pack) { Unsettled = () => SettingsPages.Unsettled };

        // And the Game panel's screenshots, which say what became of each in the status line.
        Screenshots = new ScreenshotViewModel(Project, Say, () => Preferences.Screenshots);
        Video = new VideoViewModel(Project, Say, () => Preferences.Videos);
        Addressables = new AddressablesViewModel(() => Project.Database, () => Project.Home);
        Packages = new PackagesViewModel(() => new PackageRegistry(Preferences.Registry), Project, () => Account) { Profiles = () => BuildSettings.Profiles };
        Packages.Preferences = () => Preferences;
        StoreSounds = new StoreSounds(engine, () => Packages.Store.MediaFiles);
        StoreVideo = new StoreVideo(engine, () => Packages.Store.MediaFiles);
        StoreModel = new StoreModel(engine, () => Packages.Store.MediaFiles);
        ProjectSettings = new ProjectSettingsViewModel(Project)
        {
            Declared = () => SettingsPages.Pages.Select(page => new DeclaredPage(page.Type.File, page.Title, page.Type.Parent, page.FieldNames)),
            BuildPlatform = () => BuildSettings.Platform,
            Profiles = () => BuildSettings.Profiles,
            ProfileChanged = BuildSettings.ProfileChanged,
            StoreNumbers = new StoreNumbersViewModel(() => Account, () => Services.Linked),
        };
        BuildSettings.Publishing.Signing = () => Build.Signing;

        // And the signing keys sent to the online project's secrets, for its cloud builds.
        CloudKeys = new CloudKeysViewModel(() => Account, Services, () => Build.Signing, () => BuildSettings.Shown);

        // A build sent to the cloud for a store took Player's number, which the store takes once only.
        CloudBuilds.StoreNumberSent += Raise;

        // A build App Store Connect took with Player's build number, which it takes once only.
        Build.Built += built =>
        {
            // A build for a store took the website's next number: Player shows the one after.
            ProjectSettings.StoreNumbers?.AskAgain();
            if (built.Uploaded is { } number && built.Platform is not null)
            {
                Raise(Build.Profile, number);
            }
        };

        // Raised where the build took it from: the profile's own number, or Player's.
        void Raise(BuildProfile profile, int number)
        {
            if (BuildProfiles.PlatformOf(profile) == GamePlatform.Android)
            {
                ProjectSettings.RaiseAndroidVersionCode(number, profile);
            }
            else
            {
                ProjectSettings.RaiseIOSBuildNumber(number, profile);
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
            Prefabs.ForgetNames();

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
                Multiplayer.Open(Project.Home);
                AddOnSettings.Open(Project.Home);
                Layers.Open(Project.Home);
                SettingsPages.Open(Project.Home);
                BuildSettings.Reload();
                Localization.Open(Project.Home);
                Input.Open(Project.Home);
                Scene.Snapping.Open(Project.Home);
                _texturesHome = Project.Home;
                _texturesOf = Project.Database;
                Textures.Open(Project.Home, Project.Database, () => Project.Images);
                Models.Open(Project.Home, Project.Database, () => Project.ModelFiles);
                MaterialPictures.Open(Project.Home, Project.Database);
                Clips.Open(Project.Home, Project.Database, () => Project.AudioClips);
                Files.Open(Project.Home, Project.Database, () => Project.Database.Files.Select(file => file.Path));
                Variants.Open(Textures.Cache.Root, Project.Home);
                VersionControl.Open(Project.Home, look: UsesGit);
                Services.Open(Project.Home);
                CloudBuilds.Open(Project.Home);
                CloudKeys.Open(Project.Home);
                return;
            }

            Textures.Sync();
            Models.Sync();
            MaterialPictures.Sync();
            Clips.Sync();
            Files.Sync();
            VersionControl.Changed();
        };
    }

    /// <summary>The project's textures, imported into its cache in the background; see <see cref="TextureImports"/>.</summary>
    public TextureImports Textures { get; }

    /// <summary>The project's models' meshes, imported into its cache in the background; see <see cref="ModelImports"/>.</summary>
    public ModelImports Models { get; }

    /// <summary>The project's materials drawn on spheres for their tiles; see <see cref="MaterialThumbnails"/>.</summary>
    public MaterialThumbnails MaterialPictures { get; }

    /// <summary>
    /// Imports each of <paramref name="paths"/> again from its file, whatever its import holds:
    /// Reimport. For a file changed in a way the editor cannot see - written over at the same size
    /// and time - or an import that went wrong; a file changed while the editor was closed is
    /// imported again as it opens, and one changed while it is open as it changes.
    /// </summary>
    /// <param name="paths">Models, images, sounds and files an importer reads, by their paths under the asset root; anything else is left alone.</param>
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
                case AssetFlavor.Imported:
                    Files.Reimport(path);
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

    /// <summary>The project's files of the kinds the game's and packages' importers read, imported into its cache in the background; see <see cref="FileImports"/>.</summary>
    public FileImports Files { get; }

    /// <summary>The sound clip a clip's inspector lets be heard; see <see cref="SoundPreview"/>.</summary>
    public SoundPreview Sounds { get; }

    /// <summary>The sounds of the store page the Package Manager shows, played as its gallery's playlist; see <see cref="StoreSounds"/>.</summary>
    public StoreSounds StoreSounds { get; }

    /// <summary>The video of the store page the Package Manager shows, played on its gallery's stage; see <see cref="StoreVideo"/>.</summary>
    public StoreVideo StoreVideo { get; }

    /// <summary>The model of the store page the Package Manager shows, turned on its gallery's stage; see <see cref="StoreModel"/>.</summary>
    public StoreModel StoreModel { get; }

    /// <summary>The particles the Scene panel plays of what is picked while the game is edited; see <see cref="ParticlePreview"/>.</summary>
    public ParticlePreview Particles { get; }

    /// <summary>
    /// The providers of colliders the world has registered, as of a moment ago: what a particle
    /// emitter's Collide With lists. Asked of the world again, a second after it was last, as it is
    /// read; empty until the world first answers.
    /// </summary>
    public IReadOnlyList<ColliderProvider> ColliderProviders()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _collidersAsked) >= 1000 && Interlocked.CompareExchange(ref _collidersAsking, 1, 0) == 0)
        {
            Interlocked.Exchange(ref _collidersAsked, now);
            _engine.Post(world =>
            {
                Volatile.Write(ref _colliderProviders, world.Colliders.Providers);
                Volatile.Write(ref _collidersAsking, 0);
            });
        }

        return Volatile.Read(ref _colliderProviders);
    }

    private IReadOnlyList<ColliderProvider> _colliderProviders = [];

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

    /// <summary>Project Settings' Multiplayer page: how many players Play plays with, and whether they connect by themselves.</summary>
    public MultiplayerSettingsViewModel Multiplayer { get; }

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

    // Each model's clip names, meshes and bones by the model's path, with the import description they
    // were made of; see MadeOf.
    private readonly Dictionary<string, (ModelDescription From, IReadOnlyList<string> Made)> _clipNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (ModelDescription From, IReadOnlyList<MeshChoice> Made)> _meshNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (ModelDescription From, IReadOnlyList<MaskBone> Made)> _modelBones = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The model a model's inspector shows a picture of; see <see cref="ModelPreview"/>.</summary>
    public ModelPreview Preview { get; }

    /// <summary>The material a material file's inspector shows a picture of; see <see cref="ViewModels.MaterialPreview"/>.</summary>
    public MaterialPreview MaterialPreview { get; }

    /// <summary>
    /// Whether the preview at the foot of a file's inspector is folded away to its row, giving the
    /// file's settings the room: one for every kind of file previewed, so folding one folds them all.
    /// Folded, nothing is drawn or heard there.
    /// </summary>
    public bool PreviewFolded { get; set; }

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

    /// <summary>Why Build Packs cannot start now, or null when it can: no game open, a build under way, or files being imported, whose imports it packs.</summary>
    public string? WhyNotBuildPacks =>
        Project.Home.Length == 0 ? "There is no game open"
        : Pack.Busy ? "The packs are being built"
        : Build.Busy ? "The game is being built"
        : Files.Busy ? "Files are being imported"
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
        private set
        {
            if (Assignment.Changed(ref _stage, value) && value is not null)
            {
                StageOpened?.Invoke(value);
            }
        }
    }

    /// <summary>Raised when a document is opened on its own, for its panels to be brought forward.</summary>
    public event Action<DocumentStage>? StageOpened;

    /// <summary>
    /// Opens a UI document on its own, as a prefab is opened: the open scene set aside - still
    /// loaded, its changes and its history kept - the hierarchy listing the document's elements and
    /// nothing else, and a history of its own, which <see cref="EditorQuestions.Leave"/> asks about and Ctrl+S saves.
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
    /// What making the control <paramref name="what"/> gives the project's theme, the first time one
    /// is made: its rules appended to the theme sheet where it has none for its class; or written into
    /// a sheet made for it, <see cref="UiControls.ThemePath"/>, which Project Settings then names,
    /// where it names none. Null for what is no control, with no game open, or where the theme has
    /// its rules already.
    /// </summary>
    /// <remarks>
    /// Done and undone with the control (<see cref="CreateChange.Styled"/>, <see cref="Restyle"/>), so
    /// undoing the first control of a kind leaves the theme as it was.
    /// </remarks>
    public ThemeRules? RulesFor(NewEntity what)
    {
        ArgumentNullException.ThrowIfNull(what);
        if (UiControls.RulesOf(what) is not { } rules || Project.Root.Length == 0 || !Ui.HasGame)
        {
            return null;
        }

        string theme = Ui.Theme ?? UiControls.ThemePath;
        string file = SheetFile(theme);
        string? before = File.Exists(file) ? File.ReadAllText(file) : null;
        string after = before is not null && UiControls.Styles(before, what)
            ? before
            : (before ?? UiControls.ThemeHeader).TrimEnd() + "\n" + rules;
        bool named = Ui.Theme is null;
        return after == before && !named ? null : new ThemeRules(theme, before, after, named);
    }

    /// <summary>
    /// Writes the rules a control gave the theme, forwards, or takes them away, backwards: the sheet's
    /// text, and Project Settings naming it where that came with them. Nothing where the sheet no
    /// longer says what the other way left: an edit made to it since outside the editor stays.
    /// </summary>
    /// <param name="theme">What the control gave the theme.</param>
    /// <param name="forward">Whether it is done, rather than undone.</param>
    internal void Restyle(ThemeRules theme, bool forward)
    {
        ArgumentNullException.ThrowIfNull(theme);
        string file = SheetFile(theme.Sheet);
        string? now = File.Exists(file) ? File.ReadAllText(file) : null;
        if (now != (forward ? theme.Before : theme.After))
        {
            return;
        }

        // Named after the sheet is there, and no longer before it goes, so the game is never told
        // of a theme that has no file.
        if (theme.Named && !forward)
        {
            Ui.SetTheme(null);
        }

        string? text = forward ? theme.After : theme.Before;
        if (text is null)
        {
            File.Delete(file);
        }
        else if (text != now)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        if (theme.Named && forward)
        {
            Ui.SetTheme(theme.Sheet);
        }
    }

    /// <summary>A sheet's file, from its path under the asset root.</summary>
    private string SheetFile(string sheet) => Path.Combine(Project.Root, sheet.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Makes <paramref name="history"/> the one changes are recorded in and taken back from.</summary>
    private void UseHistory(History history)
    {
        History.Replay -= Replay;
        History = history;
        History.Replay += Replay;
    }

    /// <summary>
    /// Whether the open scene has changed since it was saved or opened: its heading in the hierarchy
    /// reads <c>orbit*</c>, and what would lose the changes asks first; see <see cref="EditorQuestions.Leave"/>.
    /// Told by whoever opens it, at every frame.
    /// </summary>
    /// <remarks>
    /// <see cref="History.Unsaved"/>, except while the game plays: what it changes Stop
    /// puts back, so it is unsaved only if it was when Play was pressed.
    /// </remarks>
    public bool SceneUnsaved { get; set; }

    /// <summary>
    /// The errors of the last build of the game's scripts, as the compiler wrote them; empty while the last
    /// one built, or none has. Told by whoever builds them.
    /// </summary>
    public IReadOnlyList<string> ScriptErrors { get; set; } = [];

    /// <summary>
    /// Whether the game's scripts are being built, or are about to be as a package changed a moment ago; told by
    /// whoever builds them, each frame.
    /// </summary>
    public bool ScriptsBuilding { get; set; }

    /// <summary>Raised with each build of the game's scripts asked for outside the menus - by an AI agent - for whoever builds them to do and answer; see <see cref="BuildScripts"/>.</summary>
    public event Action<EditorRequest>? ScriptsRequested;

    /// <summary>
    /// Asks for the game's scripts to be built and loaded, as File > Refresh does. Any thread; answered once the
    /// build has finished - built or not, which <see cref="ScriptErrors"/> says then - or refused.
    /// </summary>
    /// <returns>What came of it, as the status line says it; faulted with an <see cref="InvalidOperationException"/> saying why not.</returns>
    public Task<string> BuildScripts()
    {
        var request = new EditorRequest();
        if (ScriptsRequested is { } builder)
        {
            builder(request);
        }
        else
        {
            request.Refuse("this editor has no game whose scripts it builds");
        }

        return request.Answer;
    }

    /// <summary>Work done once each frame until it is done, such as an AI agent's input; see <see cref="ViewModels.EveryFrame"/>.</summary>
    public EveryFrame EveryFrame { get; } = new();

    /// <summary>What the open scene is called, as its heading reads; <c>Untitled</c> before the first capture has it.</summary>
    public string OpenSceneName => Hierarchy.HeadingOf(OpenScene)?.Name is { Length: > 0 } name ? name : "Untitled";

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
    /// Makes the one entity of a document in the open scene, with what it is drawn with, and gives
    /// its id, or zero when it made nothing. Engine thread.
    /// </summary>
    /// <remarks>
    /// The editor's to give, since it has the scene; with none, the hierarchy's Create menu makes
    /// nothing. See <see cref="HierarchyEdits.Create"/>.
    /// </remarks>
    public Func<World, SceneDocument, ulong>? Maker { get; set; }

    /// <summary>What the engine, the editor and the game have said.</summary>
    public LogViewModel Logs { get; } = new();

    /// <summary>What AI agents do with the editor, and where they reach it; see <see cref="AgentActivity"/>.</summary>
    public AgentActivity Agents { get; } = new();

    /// <summary>Saving and opening scenes asked for outside the File menu, which the editor answers; see <see cref="ViewModels.SceneFiles"/>.</summary>
    public SceneFiles SceneFiles { get; } = new();

    /// <summary>
    /// What the editor waits on the developer to answer, as it asks it: the first of its questions in the order it
    /// shows them, which keep every click from the rest of the editor until answered; null while it asks nothing.
    /// </summary>
    public string? Asking =>
        Questions.NewSceneChoice is not null ? "New Scene: which template the new scene is made from"
        : Questions.ApplyQuestion is { } apply ? $"{apply.Said} {apply.Question}"
        : Questions.SaveQuestion is { } save ? save.Question
        : Questions.VersionQuestion is { } version ? $"{version.Title}: {version.Question}"
        : Questions.RestartQuestion is { } restart ? $"{restart.Title}: {restart.Question}"
        : Questions.PlayerDataQuestion is { } data ? $"{data.Title}: {data.Question}"
        : Questions.BackupQuestion is { } backup ? $"{backup.Title}: {backup.Question}"
        : Questions.SceneChangedQuestion is { } changed ? $"{changed.Title}: {changed.Question}"
        : Prefabs.PrefabQuestion is { } prefab ? $"{prefab.Title}: {prefab.Question}"
        : LocalizedAsked is { Counted: true, Everywhere.Count: > 0 } localized
            ? $"Localized Asset: whether {Path.GetFileName(localized.To.Path)} is used where {Path.GetFileName(localized.From.Path)} is"
        : Project.Deleting.Count > 0 ? Project.DeleteQuestion
        : null;

    /// <summary>
    /// Does a change an AI agent asked for, as the Inspector and the Hierarchy do theirs: posted to the world and
    /// remembered as one undo step named for the agent, <c>Agent: delete Cube</c>, so the Edit menu says whose it
    /// was. Interface thread.
    /// </summary>
    /// <param name="change">What the agent asked for.</param>
    /// <param name="values">
    /// Whether it sets an entity's values, as the Inspector does, which is refused while the Animation window keys
    /// what is set into its clip: an agent's entity is seldom the one the window shows.
    /// </param>
    /// <returns>Why nothing was done, as a model's prefab open on its own changes nothing; null where it was done.</returns>
    public string? DoForAgent(Change change, bool values = false)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (WhyRefused() is { } why)
        {
            return why;
        }

        // A document's elements hold what its rules give them, which an edit overrides for the element picked
        // (RuleOverrides), where an agent's edit names an element of its own.
        if (Stage is { IsUi: true } document)
        {
            return $"{document.Name}, a UI document, is open on its own, and agents edit scenes and prefabs: ask the developer to go back to {document.SetAside}";
        }

        // The Inspector's edits are keyed then, from what it shows of the entity picked (ClipKeying.Keyed), and the
        // scene shows the clip's values in place of the entities' own.
        if (values && (AnimationWindow.Recording || AnimationWindow.ShowsClip))
        {
            return AnimationWindow.Recording
                ? "the Animation window records, keying what is set into its clip: ask the developer to stop recording first"
                : "the Animation window shows its clip on the scene, which keys what is set into the clip: ask the developer to stop previewing it first";
        }

        Commit(new ManyChange(change is ManyChange many ? many.Changes : [change], $"{AgentStep}{change.Name}"));
        return null;
    }

    /// <summary>
    /// Does a change of an asset's file an AI agent asked for - a material's, a data asset's - as the Inspector does
    /// its own: written, and remembered as one undo step named for the agent. Whatever is open in the scene's place,
    /// as the file is no part of it. Interface thread.
    /// </summary>
    /// <param name="change">What the agent asked for.</param>
    public void DoAssetForAgent(Change change)
    {
        ArgumentNullException.ThrowIfNull(change);

        // The Inspector showing the file holds what it last asked the world for, as a value typed stays until the
        // world reports it back; the world is about to report the agent's.
        Inspector.Release();
        Commit(new ManyChange([change], $"{AgentStep}{change.Name}"));
    }

    /// <summary>What the name of each undo step an agent made starts with: <c>Agent: </c>.</summary>
    public const string AgentStep = "Agent: ";

    /// <summary>The Profiler: where each frame's time went; see <see cref="ProfilerViewModel"/>.</summary>
    public ProfilerViewModel Profiler { get; } = new();

    /// <summary>What the game's plugins and its packages' put in the editor's menus; see <see cref="PluginMenusViewModel"/>.</summary>
    public PluginMenusViewModel PluginMenus { get; } = new();

    /// <summary>The windows the game's plugins and its packages' give the editor; see <see cref="PluginWindowsViewModel"/>.</summary>
    public PluginWindowsViewModel PluginWindows => _pluginWindows ??= new PluginWindowsViewModel(PluginMenus);

    private PluginWindowsViewModel? _pluginWindows;

    // What a plugin's item, or the editor's own work on the engine, did there, to be a step of the undo here.
    private readonly System.Collections.Concurrent.ConcurrentQueue<Change> _doneByPlugins = new();

    /// <summary>Makes <paramref name="change"/>, done on the engine, a step of the undo once the interface thread shows the next capture. Engine thread.</summary>
    internal void DoneOnEngine(Change change) => _doneByPlugins.Enqueue(change);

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
        _engine.Post(world => ChangeWriter.Quietly(() =>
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
        }));
        RequestCapture();
    }

    /// <summary>The line along the bottom of the window.</summary>
    public string Status
    {
        get => _status;
        set => _status = value;
    }

    /// <summary>
    /// Raised with what is said of something just done, or refused, which the status line holds
    /// long enough to read over its readout; see <see cref="Say"/>.
    /// </summary>
    public event Action<string>? Said;

    /// <summary>Says <paramref name="what"/> in the status line, held there over its readout.</summary>
    internal void Say(string what)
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
        MaterialPictures.Pump();
        Clips.Pump();
        Files.Pump();
        Variants.Pump();
        VersionControl.Pump();
        Services.Pump();
        LargeFiles.Pump();
        CloudBuilds.Pump();
        CloudKeys.Pump();
        ProjectSettings.StoreNumbers?.Pump();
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
        SceneActions.Land();

        Prefabs.Land();

        // A prefab or a model opened on its own, its top entity listed now: picked, and framed.
        if (_framing && Stage is { IsUi: false } && Hierarchy.FirstRoot is { } top)
        {
            _framing = false;
            Hierarchy.Reveal(top.Id);
            FrameWanted = true;
        }

        SceneActions.LandBox();
    }

    /// <summary>An item of an instance's, of the entity it is about as that is now.</summary>
    internal PrefabOverride? Moved(PrefabOverride? item) => item is null ? null : item with { Entity = Now(item.Entity) };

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
    /// Makes a sprite that plays images or slices dropped together on the hierarchy, under
    /// <paramref name="under"/>'s entity, or at the top for none, as
    /// <see cref="SceneViewActions.AnimateInScene"/> does in the Scene panel.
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
        return Hierarchy.Edits.Create(UiControls.TemplateOf(name.Length > 0 ? name : "Template", document, Project.Database.IdOf(document)), under);
    }

    /// <summary>Whether the document <paramref name="id"/> at <paramref name="path"/> places <paramref name="wanted"/>, at any depth.</summary>
    internal static bool Holds(IPrefabSource prefabs, AssetGuid id, string? path, AssetGuid wanted, HashSet<AssetGuid> asked)
    {
        if (!asked.Add(id) || prefabs.Open(id, path, out _) is not { } read)
        {
            return false;
        }

        return read.Assets.Exists(asset =>
            asset.Kind == SceneAssetKind.Prefab && (asset.Guid == wanted || (asset.Guid.Known && Holds(prefabs, asset.Guid, asset.Path, wanted, asked))));
    }

    internal bool Animate(IReadOnlyList<DraggedFrame> frames, Vector3 position, EntityViewModel? under)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0 || Hierarchy.Edits.WhyNotMadeUnder(under) is not null)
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
        return Hierarchy.Edits.Create(NewEntity.Animated(made, position), under);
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

    /// <summary>Tells the world every file's identity and where it is, from both databases, and what imports made that has one of its own. Interface thread.</summary>
    private void TellIdentities()
    {
        List<(string Path, AssetGuid Id)> assets = [.. Project.Database.Files, .. Project.Database.Parts];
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
    /// The game's Look action, by its identity, which a camera shot made in the hierarchy is turned by:
    /// <c>Player/Look</c>, or the one action called Look of a game with no Player map's; zero for none,
    /// or one that is not a vector.
    /// </summary>
    internal ulong LookAction()
    {
        InputActions actions = Input.Actions;
        InputAction? look = actions.Map(InputActions.PlayerMap)?.Action("Look")
            ?? actions.AllActions.Where(action => action.Name == "Look").Take(2).ToList() switch
            {
                [InputAction only] => only,
                _ => null,
            };
        return look is { Type: ActionType.Vector2 } ? look.Id : 0;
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

    /// <summary>Posts a change a panel made to the world and records it for undo, with no checks: those are the caller's.</summary>
    internal void Commit(Change change)
    {
        Changes.Post(change, forward: true);
        History.Record(change);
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
        if (Refused() || Keying.Keyed(change) is not { } own)
        {
            return;
        }

        change = Keying.Unshown(own);
        Commit(change);
    }

    /// <summary>
    /// Whether changes are refused, as nothing is changed in a model's prefab open on its own: said in
    /// the status line, once each time something tries.
    /// </summary>
    internal bool Refused()
    {
        if (WhyRefused() is not { } why)
        {
            return false;
        }

        Say(why);
        return true;
    }

    /// <summary>Why changes are refused, as nothing is changed in a model's prefab open on its own; null where they are not.</summary>
    private string? WhyRefused() =>
        Stage is { ReadOnly: true } stage
            ? $"{stage.Name} is a model's prefab, which its import makes: change it in its import settings, or in a prefab made of an instance of it"
            : null;

    /// <summary>A component of the picked entity's by its id, as the engine names it; null for one it does not carry.</summary>
    internal string? NameOf(ComponentId component) =>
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

        if (snapshot.SettingsProblems is { } problems)
        {
            SettingsPages.UseProblems(problems);
        }

        if (snapshot.DataAssets is { } kinds)
        {
            Project.DataAssetTypes = kinds;
        }

        if (snapshot.Bakers is { } bakers)
        {
            Models.Bakers = bakers;
        }

        if (snapshot.Importers is { } importers)
        {
            Files.Importers = importers;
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

        Inspector.Apply(Keying.ClipShown(snapshot));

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
                Hierarchy.Edits.BeginRename();
            }
        }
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
    /// It goes through the hierarchy, which opens the row's subtree, clears a search hiding it, scrolls
    /// to it and raises the <c>SelectionChanged</c> that reaches the Inspector; setting the Inspector
    /// directly would leave the list showing another selection. An entity the list does not hold
    /// (despawned, or past the page it shows) is still shown in the Inspector.
    /// </remarks>
    /// <param name="entity">The packed entity id.</param>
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
        RuleOverrides.Forget();
        Inspector.Release();
        Changes.Post(change, forward);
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
        ResetComponentChange reset => [reset.Entity],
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
    public ulong Now(ulong entity)
    {
        for (int step = 0; entity != 0 && step <= _remade.Count && _remade.TryGetValue(entity, out ulong now); step++)
        {
            entity = now;
        }

        return entity;
    }

    /// <summary>Records that <paramref name="was"/> was made again as <paramref name="now"/>. Engine thread.</summary>
    internal void Remade(ulong was, ulong now) => _remade[was] = now;

    /// <summary>How many entities have been made again as others.</summary>
    internal int RemadeCount => _remade.Count;

    /// <summary>Each entity made again as another, with what that is now.</summary>
    internal IEnumerable<(ulong Was, ulong Is)> RemadeNow() => _remade.Select(pair => (pair.Key, Now(pair.Value)));

    /// <summary>Picks what <paramref name="entities"/> say once a capture has them.</summary>
    internal void PickOnceCaptured(IReadOnlyList<Func<ulong>> entities) => _pickWhen = new Pending(entities, Rename: false);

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

        if (!Hierarchy.Edits.Clipboard.Any(copied => !copied.IsCut
                && copied.Components.Any(component => gone.Contains(component) || moves.Any(move => move.From == component))))
        {
            return false;
        }

        Hierarchy.Edits.ForgetClipboard();
        return true;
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
    /// Localized Asset does (<see cref="ProjectMaking.NewLocalizedAsset"/>); and, where the game is
    /// not playing, finds what uses the file, to ask whether that uses the localized asset instead
    /// (<see cref="LocalizedAsked"/>). Interface thread.
    /// </summary>
    /// <returns>What happened, or null for a file that is no image, sound or font under the assets.</returns>
    public FileChange? CreateLocalized(AssetEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string? source = entry.AssetPath;
        FileChange? change = Project.Making.NewLocalizedAsset(entry);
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
        _engine.Post(world => ChangeWriter.Quietly(() =>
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

        // UI elements and sprites are drawn only by a material running a game's shader: one of Bevy's
        // own surface given to nothing but them is no change, and nothing is remembered of it.
        bool Carries(ulong entity, string component) => Hierarchy.RowOf(entity)?.Carries.Contains(component, StringComparer.Ordinal) == true;
        if (entities.All(entity => Carries(entity, "Node") || Carries(entity, ViewModels.SpriteEditor.Component)) && RunsSurface(file))
        {
            string drawn = entities.All(entity => Carries(entity, "Node")) ? "a UI element is drawn by a material running a UI shader"
                : entities.All(entity => Carries(entity, ViewModels.SpriteEditor.Component)) ? "a sprite is drawn by a material running a sprite shader"
                : "a UI element or a sprite is drawn by a material running its own kind of shader";
            Log.Write(LogSeverity.Warning, "material", $"{file} runs Bevy's own surface, which draws meshes: {drawn}");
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

        // And each an importer made, as its file and its label name it.
        choices.AddRange(Project.ImportedMeshParts.Select(made => new MeshChoice(made, MeshShown(made))));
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
            ?? $"{Path.GetFileNameWithoutExtension(model)} › {ModelLabels.Named(key[(hash + 1)..])}";
    }

    /// <summary>
    /// A model's first mesh, which dropping the model on the Mesh slot gives: as its import found it,
    /// or as its sidecar keeps it while it is imported again; null for a model no import has named a
    /// mesh of, as a mesh is known by its name in the file.
    /// </summary>
    public string? FirstMeshOf(string model)
    {
        ArgumentException.ThrowIfNullOrEmpty(model);
        return MeshesOf(model) is [MeshChoice first, ..] ? first.Key
            : Project.Database.MeshPartsOf(model) is [string part, ..] ? $"{model}#{part}"
            : null;
    }

    /// <summary>
    /// A model's meshes as the Mesh slot offers them, a primitive each, by what its import found
    /// in it; null for one not imported yet. Read again only when its import is.
    /// </summary>
    private IReadOnlyList<MeshChoice>? MeshesOf(string model) => Models.IsImporting(model) ? null : MadeOf(_meshNames, model, described =>
    {
        string stem = Path.GetFileNameWithoutExtension(model);
        var meshes = new List<MeshChoice>();
        foreach (ModelMesh mesh in described.Meshes)
        {
            foreach (ModelPrimitive primitive in mesh.Primitives)
            {
                // A mesh of several primitives names each by its material too, as the entities
                // the model's prefab makes for them are named.
                string name = mesh.Primitives.Count > 1 ? primitive.Name : mesh.Name ?? primitive.Name;
                meshes.Add(new MeshChoice($"{model}#{primitive.Label}", $"{stem} › {name}"));
            }
        }

        return meshes;
    });

    /// <summary>
    /// What <paramref name="make"/> makes of a model's import description, kept in <paramref name="made"/>
    /// until the description is read again; null where the model has none yet.
    /// </summary>
    private IReadOnlyList<T>? MadeOf<T>(Dictionary<string, (ModelDescription From, IReadOnlyList<T> Made)> made, string model, Func<ModelDescription, IReadOnlyList<T>> make)
    {
        if (Models.DescriptionOf(model) is not { } described)
        {
            return null;
        }

        if (!made.TryGetValue(model, out (ModelDescription From, IReadOnlyList<T> Made) known) || !ReferenceEquals(known.From, described))
        {
            known = (described, make(described));
            made[model] = known;
        }

        return known.Made;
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
    internal void WriteLocalized(string path, string text)
    {
        if (!WroteWhole(path, text))
        {
            return;
        }

        if (Inspector.File is LocalizedAssetViewModel shown && shown.Asset == path && shown.Text != text)
        {
            shown.Reread(text);
        }

        Project.ReadLocalized(path);
        Localization.Refresh();
    }

    /// <summary>Writes a render texture's file whole, as an edit or its undo leaves it, and has its picture made again.</summary>
    internal void WriteRenderTexture(string path, string text)
    {
        if (WroteWhole(path, text))
        {
            RenderTextureSaved(path);
        }
    }

    /// <summary>
    /// A render texture's file written, here or elsewhere: its picture made again as it now says, for
    /// every camera drawing into it and everything showing it. Interface thread.
    /// </summary>
    /// <param name="path">The file, by its path under the asset root.</param>
    public void RenderTextureSaved(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _engine.Post(world =>
        {
            try
            {
                world.ReloadRenderTexture(path);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "render", $"{path} could not be read again: {refused.Message}");
            }
        });
    }

    /// <summary>Writes a data asset's file whole, as an edit or its undo leaves it, and has it read again.</summary>
    internal void WriteDataAsset(string path, string text)
    {
        if (WroteWhole(path, text))
        {
            DataAssetSaved(path);
        }
    }

    /// <summary>Writes <paramref name="text"/> as the whole file of the asset at <paramref name="path"/>; false where it has no file, or could not be written, which the log says.</summary>
    private bool WroteWhole(string path, string text)
    {
        if (Project.Database.FileOf(path) is not { } file)
        {
            return false;
        }

        try
        {
            File.WriteAllText(file, text);
            return true;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, "assets", $"{path} could not be written: {refused.Message}");
            return false;
        }
    }

    /// <summary>
    /// Reads a material file again after something other than the editor saved it - a code editor,
    /// a version-control checkout - and says so in the log. Interface thread.
    /// </summary>
    /// <remarks>
    /// One the editor saved itself says what is already in the world, and is not read again. Its
    /// picture is drawn again whoever saved it, as an edit in its inspector changes it as much.
    /// </remarks>
    /// <param name="path">The file, by its path under the asset root.</param>
    public void MaterialSaved(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        MaterialPictures.Sync(path);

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
    internal static bool Reload(World world, string path)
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
        ReloadClip(path);
    }

    /// <summary>Has every clip loaded of the file at <paramref name="path"/> read again, saying in the log where one cannot be.</summary>
    internal void ReloadClip(string path) =>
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
            _engine.Post(world => ChangeWriter.Quietly(() => Reload(world, path)));
        }
    }

    /// <summary>
    /// Every clip a state can play: each model's under the assets, by what its import found in it,
    /// read again only when its import has; then each clip file's; then each an importer made.
    /// </summary>
    private IReadOnlyList<ClipChoice> ClipChoices()
    {
        var choices = new List<ClipChoice>();
        foreach (string model in Project.ModelFiles)
        {
            if (Models.IsImporting(model) || MadeOf(_clipNames, model, described => [.. described.Clips.Select(clip => clip.Name)]) is not { } names)
            {
                continue;
            }

            AssetGuid id = Project.Database.IdOf(model);
            string forModel = Project.Database.ClipsOf(model).Skeleton is { Known: true } skeleton && Project.Database.PathOf(skeleton) is { } other ? other : model;
            choices.AddRange(names.Select(name => new ClipChoice($"{model}#{name}", id, name) { For = forModel }));
        }

        choices.AddRange(Project.AnimationClips.Select(clip => new ClipChoice(clip, Project.Database.IdOf(clip), System.IO.Path.GetFileNameWithoutExtension(clip))));

        // And each one an importer made, named as a model's clip is, by its file and its label.
        foreach (string made in Project.ImportedClipParts)
        {
            string file = AssetDatabase.Source(made);
            choices.Add(new ClipChoice(made, Project.Database.IdOf(file), AssetDatabase.Label(made) ?? made) { For = file });
        }

        return choices;
    }

    /// <summary>Every model under the assets a mask's bones can be ticked on.</summary>
    private IReadOnlyList<ModelChoice> ModelChoices() =>
        [.. Project.ModelFiles.Select(model => new ModelChoice(model, Project.Database.IdOf(model)))];

    /// <summary>
    /// A model's bones - every node of it - in its tree's order, each followed by those under it, as
    /// its import found them; none for a model not imported yet. Read again only when its import is.
    /// </summary>
    private IReadOnlyList<MaskBone> ModelBones(string model) => MadeOf(_modelBones, model, described =>
    {
        var bones = new List<MaskBone>();
        void Walk(int node, int depth)
        {
            int at = bones.Count;
            bones.Add(new MaskBone(described.Nodes[node].Name, depth, at + 1));
            foreach (int child in described.Nodes[node].Children)
            {
                Walk(child, depth + 1);
            }

            bones[at] = bones[at] with { End = bones.Count };
        }

        foreach (int root in described.Roots)
        {
            Walk(root, 0);
        }

        return bones;
    }) ?? [];

    /// <summary>Entities to pick once a capture has them, and whether to start naming the one then.</summary>
    /// <param name="Entities">Each entity, or zero until it is there: what was made, or what came back.</param>
    /// <param name="Rename">Whether it is named next, as what a person made is.</param>
    private readonly record struct Pending(IReadOnlyList<Func<ulong>> Entities, bool Rename);

}
