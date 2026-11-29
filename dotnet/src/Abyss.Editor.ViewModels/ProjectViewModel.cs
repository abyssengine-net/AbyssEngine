using System.Collections.ObjectModel;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One file in the project.</summary>
public sealed class AssetEntryViewModel : ProjectItemViewModel
{
    private AssetStatus? _status;

    internal AssetEntryViewModel(string path, string? assetPath)
        : base(path, System.IO.Path.GetFileName(path))
    {
        Folder = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/') ?? string.Empty;
        AssetPath = assetPath;
    }

    /// <summary>The folder it sits in, from the project's folder as <see cref="ProjectItemViewModel.Path"/> is.</summary>
    public string Folder { get; }

    /// <summary>
    /// Where it is under the asset root, which is what the engine loads it by and a scene calls it;
    /// null for a file of another top-level folder, which the engine does not read.
    /// </summary>
    public string? AssetPath { get; }

    /// <summary>What kind of asset this is, as far as its name says, and for a package's native library the folder it is in.</summary>
    public AssetFlavor Flavor => AssetShelf.FlavorOf(Path);

    /// <summary>Whether it is a C# script, which is built into the game and opens in a code editor.</summary>
    public bool IsScript => Flavor == AssetFlavor.Script;

    /// <summary>Whether it is a shader, WESL or WGSL, which a material runs and which opens in a code editor.</summary>
    public bool IsShader => Flavor == AssetFlavor.Shader;

    /// <summary>Whether it is a material file, which says what shader a material runs and its values.</summary>
    public bool IsMaterial => Flavor == AssetFlavor.Material;

    /// <summary>Whether it is a sound clip.</summary>
    public bool IsAudio => Flavor == AssetFlavor.Audio;

    /// <summary>Whether it is a scene, which opens in place of the one that is open.</summary>
    public bool IsScene => Flavor == AssetFlavor.Scene;

    /// <summary>Whether it is an animator controller, which opens in the Animator panel.</summary>
    public bool IsController => Flavor == AssetFlavor.Controller;

    /// <summary>Whether it is a clip file, which a controller's state plays.</summary>
    public bool IsAnimationClip => Flavor == AssetFlavor.AnimationClip;

    /// <summary>Whether it is a UI document, which a UI Document shows and which opens in a code editor.</summary>
    public bool IsUiDocument => Flavor == AssetFlavor.UiDocument;

    /// <summary>Whether it is a stylesheet, which the UI documents naming it are styled by and which opens in a code editor.</summary>
    public bool IsStyleSheet => Flavor == AssetFlavor.StyleSheet;

    /// <summary>Whether it is a string table, which the Localization window edits.</summary>
    public bool IsStringTable => Flavor == AssetFlavor.StringTable;

    /// <summary>Whether it is a localized asset, whose files the inspector edits.</summary>
    public bool IsLocalized => Flavor == AssetFlavor.Localized;

    /// <summary>
    /// What a localized asset is, as its default's kind says - a localized image, sound or font - read
    /// from the file as the project is scanned, and again only once it has been written since; null
    /// for any other file, and one whose default is no image, sound or font.
    /// </summary>
    public LocalizedKind? Localizes { get; private set; }

    /// <summary>When the file <see cref="Localizes"/> was read from was last written.</summary>
    private DateTime _localizedRead;

    /// <summary>Reads what a localized asset is from <paramref name="file"/>, its path on the disk, where the file has been written since it was last read, or <paramref name="again"/> whatever.</summary>
    internal void ReadLocalized(string file, bool again = false)
    {
        if (!IsLocalized || AssetPath is null)
        {
            return;
        }

        try
        {
            DateTime written = File.GetLastWriteTimeUtc(file);
            if (written == _localizedRead && !again)
            {
                return;
            }

            _localizedRead = written;
            Localizes = LocalizedAsset.Parse(File.ReadAllText(file)).Kind;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
        {
            Localizes = null;
        }
    }

    /// <summary>Whether it is a crate's Rust, its code or its manifest, which the build links into the game's library and which opens in a code editor.</summary>
    public bool IsRust => Flavor == AssetFlavor.Rust;

    /// <summary>Whether it is a package's native library, built for one platform, which the game's build puts beside the game for the package's C# to call.</summary>
    public bool IsNativeLibrary => Flavor == AssetFlavor.NativeLibrary;

    /// <summary>Whether it is a script of the game's page, which its <c>[JSImport]</c> methods call in a web build and which opens in a code editor.</summary>
    public bool IsWebScript => Flavor == AssetFlavor.WebScript;

    /// <summary>Whether it is a data asset, a struct's values of a kind code declares.</summary>
    public bool IsDataAsset => Flavor == AssetFlavor.DataAsset;

    /// <summary>Whether it is a font, which a stylesheet draws text in by naming it in an <c>@font-face</c> rule.</summary>
    public bool IsFont => Flavor == AssetFlavor.Font;

    /// <summary>Whether it is a text file, a note or a license a build writes into the game's notices.</summary>
    public bool IsText => Flavor == AssetFlavor.Text;

    /// <summary>
    /// Whether it is a prefab whose top is an instance of another prefab: a variant of that one,
    /// drawn with an icon of its own. Read from the file as the project is scanned, and again only
    /// once the file has been written since.
    /// </summary>
    public bool IsVariant { get; private set; }

    /// <summary>When the file <see cref="IsVariant"/> was read from was last written.</summary>
    private DateTime _variantRead;

    /// <summary>Reads whether it is a variant from <paramref name="file"/>, its path on the disk, where the file has been written since it was last read.</summary>
    internal void ReadVariant(string file)
    {
        if (Flavor != AssetFlavor.Prefab || AssetPath is null)
        {
            return;
        }

        try
        {
            DateTime written = File.GetLastWriteTimeUtc(file);
            if (written == _variantRead)
            {
                return;
            }

            _variantRead = written;
            IsVariant = Abyss.Core.Scenes.PrefabMaking.BaseOf(Abyss.Core.Scenes.SceneJson.Parse(File.ReadAllText(file))) is not null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Abyss.Core.Scenes.SceneFormatException)
        {
            IsVariant = false;
        }
    }

    /// <inheritdoc/>
    public override bool IsFolder => false;

    /// <summary>What a search's <c>t:</c> finds this file as.</summary>
    /// <remarks>
    /// <para>
    /// A file carries no components, so the hierarchy's <c>t:</c> is asked about what the file
    /// is instead: <c>t:image</c> finds the textures. Each kind also answers to a class's name: an
    /// image is Texture2D as well, so <c>t:texture</c> finds it too, and a script is a MonoScript.
    /// </para>
    /// <para>
    /// The others are the words this engine uses: a glTF file is a model and holds meshes, a scene
    /// file is a SceneAsset as well, and a prefab file is instanced. A file the engine cannot read
    /// is no kind at all, and any <c>t:</c> leaves it out.
    /// </para>
    /// </remarks>
    public IReadOnlyList<string> Kinds => Flavor switch
    {
        AssetFlavor.Image => ["Image", "Texture2D"],
        AssetFlavor.Model => ["Model", "Mesh"],
        AssetFlavor.Scene => ["Scene", "SceneAsset"],
        AssetFlavor.Prefab => ["Prefab"],
        AssetFlavor.Script => ["Script", "MonoScript"],
        AssetFlavor.Shader => ["Shader"],
        AssetFlavor.Material => ["Material"],
        AssetFlavor.Audio => ["Audio", "AudioClip"],
        AssetFlavor.Controller => ["Controller", "AnimatorController"],
        AssetFlavor.AnimationClip => ["AnimationClip", "Animation"],
        AssetFlavor.UiDocument => ["UiDocument", "VisualTreeAsset"],
        AssetFlavor.StyleSheet => ["StyleSheet", "Css"],
        AssetFlavor.Rust => ["Rust", "Crate"],
        AssetFlavor.NativeLibrary => ["NativeLibrary", "Plugin"],
        AssetFlavor.WebScript => ["WebScript", "JavaScript"],
        AssetFlavor.DataAsset => ["DataAsset", "ScriptableObject"],
        AssetFlavor.Font => ["Font"],
        AssetFlavor.Text => ["Text", "TextAsset"],
        AssetFlavor.StringTable => ["StringTable", "Strings"],
        AssetFlavor.Localized => ["Localized", "LocalizedAsset"],
        _ => [],
    };

    /// <summary>Whether the engine can load it: a kind of file it reads, under the asset root.</summary>
    /// <remarks>
    /// The engine reads images, glTF geometry, scenes and prefabs, and a project full of sounds and
    /// animations shows them and says it cannot open them. Listing only what works would hide the
    /// gap; listing everything and marking it is the honest version of the same panel.
    /// </remarks>
    public bool Loadable => AssetPath is not null && Flavor is AssetFlavor.Image or AssetFlavor.Model or AssetFlavor.Prefab or AssetFlavor.Material or AssetFlavor.Scene or AssetFlavor.Audio;

    /// <summary>Whether the engine or the editor uses it: a file of a kind it reads, which the panel draws plainly rather than faint.</summary>
    public bool Usable => Loadable || IsScript || IsShader || (IsController && AssetPath is not null) || (IsAnimationClip && AssetPath is not null) || (IsUiDocument && AssetPath is not null) || (IsStyleSheet && AssetPath is not null) || IsRust || IsWebScript || (IsDataAsset && AssetPath is not null) || (IsFont && AssetPath is not null) || (IsText && AssetPath is not null) || (IsStringTable && AssetPath is not null) || (IsLocalized && AssetPath is not null);

    /// <summary>
    /// Whether there is anything to do with it from its row: open a prefab or a model on its own, a
    /// scene, a script, a shader, a controller, a clip, a UI document, a style sheet, a crate's Rust, a
    /// script of the game's page, or an image, a sound or a text file in the system's program for it.
    /// A material and a data asset are edited in the inspector, so none.
    /// </summary>
    public bool HasAction => Instanceable || (IsScene && Loadable) || IsScript || IsShader || (IsController && AssetPath is not null) || (IsAnimationClip && AssetPath is not null) || (IsUiDocument && AssetPath is not null) || (IsStyleSheet && AssetPath is not null) || (IsStringTable && AssetPath is not null) || IsRust || IsWebScript || OpensOutside;

    /// <summary>
    /// Whether it opens in the system's program for its kind, as a double-click in the file manager opens
    /// it: an image, a sound or a text file of the project's, to paint, edit or write it there.
    /// </summary>
    public bool OpensOutside => AssetPath is not null && Flavor is AssetFlavor.Image or AssetFlavor.Audio or AssetFlavor.Text;

    /// <summary>
    /// Whether this file is a prefab that can be built inside the scene that is open - a prefab, or a
    /// model, whose prefab its import makes - by Instance in Scene or by dragging it there; its row's
    /// action opens it on its own.
    /// </summary>
    public bool Instanceable => Loadable && Flavor is AssetFlavor.Prefab or AssetFlavor.Model;

    /// <summary>What the status line calls its row's action: Open, whatever it opens in.</summary>
    public string ActionName => "Open";

    /// <summary>What the engine has said about it, if it has been asked.</summary>
    public AssetStatus? Status
    {
        get => _status;
        internal set
        {
            if (Set(ref _status, value))
            {
                Notify(nameof(Report));
            }
        }
    }

    /// <summary>How strongly the row is drawn: a file there is nothing to do with is dimmed, but not a package's native library, which the game does use.</summary>
    public double Emphasis => Usable || IsNativeLibrary ? 0.9 : 0.45;

    /// <summary>What the row says about the file's state, in words.</summary>
    public override string Report => Status switch
    {
        null when IsScript => "a C# script, built into the game: opens in the code editor",
        null when IsShader => "a shader, which a material runs: opens in the code editor",
        null when IsRust => "Rust, which the build links into the game's library with the engine: opens in the code editor",
        null when IsWebScript => "JavaScript of the game's page, which its [JSImport] methods call in a web build: opens in the code editor",
        null when IsNativeLibrary => $"a native library for {AssetShelf.PlatformOfLibrary(Path)}, which a game built there has beside it for its package's C# to call",
        null when AssetPath is null && Flavor != AssetFlavor.Unknown => "not under assets, where the engine loads from",
        null when IsDataAsset => "a data asset: its fields are in the inspector, and dropped on a slot of its kind it is named there",
        null when IsFont => "a font: a stylesheet draws text in it by naming it in an @font-face rule",
        null when IsText => "a text file: imported as a license, a build writes it into the game's third-party notices",
        null when IsStringTable => "a string table: the game's strings in each of its languages; opens in the Localization window",
        null when IsLocalized => Localizes is { } kind
            ? $"a localized {LocalizedAsset.NameOf(kind)}: shows the file of the language the game is shown in; its files are in the inspector"
            : "a localized asset whose default is no image, sound or font: its files are in the inspector",
        null when !Loadable && !IsController && !IsAnimationClip && !IsUiDocument && !IsStyleSheet && !IsLocalized => "not something the engine reads yet",
        null when Flavor == AssetFlavor.Prefab => "a prefab: opens on its own to be edited; dragged into the Hierarchy or the Scene panel, it is instanced there",
        null when IsScene => "a scene: opens in place of the one that is open",
        null when Flavor == AssetFlavor.Model => "a model: opens on its own to be looked at; dragged into the Hierarchy or the Scene panel, its prefab is instanced there",
        null when IsMaterial => "a material: what it runs is in the inspector, and dropped on an object it draws it",
        null when IsController => "an animator controller: opens in the Animator panel, and dropped on an Animator it runs it",
        null when IsAnimationClip => "an animation clip: a controller's state plays it, and a sprite shows its frames",
        null when IsUiDocument => "a UI document: a UI Document shows it as the game plays; opens in the code editor",
        null when IsStyleSheet => "a stylesheet: the UI documents naming it are styled by it; opens in the code editor",
        null => "an image: loads as a texture",
        { Complaint: { Length: > 0 } complaint } => complaint,
        { State: AssetState.Loading } => "loading...",
        { State: AssetState.Loaded, Id: var id } => $"loaded as {Assets.Describe(id)}",
        { State: AssetState.Failed } => "failed to load",
        _ => string.Empty,
    };
}

/// <summary>
/// The project's folders, and what the engine has made of the files in them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two columns</b>: the folders as a tree down the left, the open folder's contents on the
/// right as icons that a slider makes bigger or smaller and, all the way to the left, turns into a
/// list. The contents' folders come before their files. Above them is the path to the open
/// folder, a button for each folder along it, and a search that looks through every folder; below
/// them, what is picked, what the engine makes of it and the button that loads it.
/// </para>
/// <para>
/// <b>More than one folder at the top</b>: the assets, and beside them a game's scripts. Each is a
/// folder of its own on the disk, side by side in the project's folder, and what is in one is not
/// moved into another from here.
/// </para>
/// <para>
/// <b>Scanning is this panel's own work and the engine knows nothing about it.</b> The engine
/// resolves a path against its asset root; what files exist under that root is a question for
/// whoever is browsing, and keeping it here means the panel can be tested against a folder a test
/// made.
/// </para>
/// </remarks>
public sealed class ProjectViewModel : ObservableObject
{
    /// <summary>How big the icons start, as the slider has it: 48 pixels.</summary>
    public const int DefaultIconSize = 25;

    /// <summary>Below this the slider shows a list rather than icons.</summary>
    /// <remarks>
    /// The list is at the slider's left end, with a few steps of room, because a slider's last
    /// step is a hard place to stop a drag on.
    /// </remarks>
    public const int ListBelow = 8;

    /// <summary>The smallest icon, in logical pixels, just past the list.</summary>
    public const float SmallestIcon = 32f;

    /// <summary>The biggest icon, in logical pixels, at the slider's other end.</summary>
    public const float BiggestIcon = 96f;

    private readonly ObservableCollection<AssetEntryViewModel> _entries = [];
    private readonly Dictionary<string, AssetEntryViewModel> _byPath = [];
    private AssetDatabase _database = AssetDatabase.Empty;
    private AssetDatabase _shaderDatabase = AssetDatabase.Empty;
    private string? _shadersFolder;

    /// <summary>What is picked on the right, in the order it was picked; the last is <see cref="Picked"/>.</summary>
    private readonly List<ProjectItemViewModel> _picks = [];

    /// <summary>
    /// The path of what was clicked last, which a Shift+click picks from.
    /// </summary>
    private string _anchor = string.Empty;

    private InspectedFileViewModel? _inspected;
    private string _root = string.Empty;
    private string _home = string.Empty;
    private string _assets = string.Empty;
    private IReadOnlyList<string> _beside = [];
    private IReadOnlyList<InstalledPackage> _packages = [];
    private string? _showing;

    /// <summary>Why each folder of the packages folder that is not a package is not, as said last.</summary>
    private HashSet<string> _refused = [];

    /// <summary>Every top-level folder read, the project's and each package's, from the project's folder.</summary>
    private List<string> _allTops = [];
    private FolderViewModel _tree = new(string.Empty, string.Empty, null);
    private FolderViewModel _open;
    private string _search = string.Empty;
    private bool _locked;
    private EntityQuery _query = EntityQuery.None;
    private ProjectItemViewModel[] _contents = [];
    private int _iconSize = DefaultIconSize;
    private List<string> _folders = [];
    private readonly List<string> _hovering = [];
    private ProjectItemViewModel? _renaming;
    private string _renameText = string.Empty;
    private IReadOnlyList<ProjectItemViewModel> _deleting = [];
    private IReadOnlyList<string> _held = [];
    private bool _heldCut;

    /// <summary>Creates an empty browser.</summary>
    public ProjectViewModel()
    {
        _open = _tree;
        Entries = new ReadOnlyObservableCollection<AssetEntryViewModel>(_entries);
        Act = new RelayCommand(() => RequestAction(Selected), () => Selected is { HasAction: true });
    }

    /// <summary>
    /// Raised when the selected file changes, with what the inspector shows of it: how it says it
    /// should be read, or a script.
    /// </summary>
    /// <remarks>
    /// <b>The panel announces the selection rather than drawing what comes of it.</b> A file's
    /// import settings belong in the inspector, which shows whatever is picked - so this browser's
    /// job ends at saying which file, and <see cref="EditorViewModel"/> decides what is inspected.
    /// Null is a file being deselected, which happens both when somebody clicks away and when an
    /// entity is picked instead.
    /// </remarks>
    public event Action<InspectedFileViewModel?>? Inspecting;

    /// <summary>
    /// Raised when somebody asks for a prefab, or a model's, to be built inside the open scene: its
    /// right-click menu's Instance in Scene.
    /// </summary>
    /// <remarks>
    /// <b>A different event from <see cref="PrefabRequested"/>, because it is a different verb.</b>
    /// Opening a prefab shows it on its own, to edit; instancing it puts entities in the scene, which is
    /// a change somebody can then take back or save.
    /// </remarks>
    public event Action<string>? InstanceRequested;

    /// <summary>
    /// Raised when a prefab or a model is to be opened on its own, by its path under the asset root and
    /// whether it is a model, whose prefab is looked at and never changed: what its row's action does.
    /// </summary>
    public event Action<string, bool>? PrefabRequested;

    /// <summary>
    /// Asks for the prefab or the model at <paramref name="path"/>, under the asset root, to be
    /// opened on its own, as a double-click on its file does: <see cref="PrefabRequested"/>, a model
    /// to be looked at.
    /// </summary>
    public void OpenPrefab(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        PrefabRequested?.Invoke(path, AssetShelf.FlavorOf(path) == AssetFlavor.Model);
    }

    /// <summary>Asks for a prefab or a model to be instanced in the open scene: its right-click menu's Instance in Scene.</summary>
    public void Instance(AssetEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry is { Instanceable: true, AssetPath: { } path })
        {
            InstanceRequested?.Invoke(path);
        }
    }

    /// <summary>
    /// Raised when somebody asks for a scene to be opened in place of the one that is open, with the
    /// whole path of its file: what a double-click on a scene does, as File > Open does with one picked.
    /// </summary>
    public event Action<string>? SceneRequested;

    /// <summary>
    /// Raised when somebody asks for a UI document to be opened on its own, the open scene set aside,
    /// with its path under the asset root: what a double-click on one does.
    /// </summary>
    public event Action<string>? DocumentRequested;

    /// <summary>A string table was asked to be opened in the Localization window, by its path under the assets.</summary>
    public event Action<string>? StringTableRequested;

    /// <summary>
    /// Raised when a UI document's inspector wrote its file, and maybe its script's, with what each
    /// held before and after: for the editor to keep, to take back and to do again.
    /// </summary>
    public event Action<FilesChange>? DocumentEdited;

    /// <summary>
    /// The UI document open on its own, by its path under the asset root, whose inspector changes
    /// nothing meanwhile; null while none is. Told by the editor.
    /// </summary>
    public string? OpenDocument { get; set; }

    /// <summary>
    /// Raised when somebody asks for a file to be opened in a program: a script, a shader, a style
    /// sheet or a crate's Rust, or an image or a sound; with the whole path of its file.
    /// </summary>
    /// <remarks>
    /// Open on one does what a double-click on it does: opens it in the code editor, or in the
    /// system's program for an image or a sound. Which program that is, is the editor's business, not
    /// the browser's.
    /// </remarks>
    public event Action<string>? OpenRequested;

    /// <summary>Raised when somebody opens an animator controller, with its path under the asset root: for the Animator panel to show it.</summary>
    public event Action<string>? ControllerOpened;

    /// <summary>
    /// Raised when a slice is opened - double-clicked - with its image's path under the asset root
    /// and the slice's identity, for the Sprite Editor to show it.
    /// </summary>
    public event Action<string, ulong>? SliceOpened;

    /// <summary>
    /// Raised when somebody asks to see a file or a folder in the platform's own file manager, with
    /// its whole path; see <see cref="Reveal"/>.
    /// </summary>
    public event Action<string>? RevealRequested;

    /// <summary>
    /// Asks for <paramref name="item"/> to be shown in the platform's file manager, picked in the
    /// folder it is in, as the context menu's Show in Explorer does; the open folder for null.
    /// </summary>
    /// <remarks>
    /// Where a file is on the disk is somewhere else's business too: a program to open it with is
    /// chosen there, a file is sent from there. Which program shows it is the editor's to say.
    /// </remarks>
    /// <returns>Whether there was a project to show anything of.</returns>
    public bool Reveal(ProjectItemViewModel? item)
    {
        if (_home.Length == 0)
        {
            return false;
        }

        RevealRequested?.Invoke(OnDisk((item is null ? null : FileOf(item))?.Path ?? _open.Path));
        return true;
    }

    /// <summary>
    /// Asks for the file or folder at <paramref name="path"/>, whole, to be shown in the platform's file manager:
    /// one the panel does not list, as the game's <c>settings/project.json</c>.
    /// </summary>
    /// <returns>Whether there was a project, and the file there, to show.</returns>
    public bool RevealOnDisk(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (_home.Length == 0 || (!File.Exists(path) && !Directory.Exists(path)))
        {
            return false;
        }

        RevealRequested?.Invoke(path);
        return true;
    }

    /// <summary>
    /// What Copy Path copies of <paramref name="items"/>: the whole path on the disk of each, a line
    /// each; a slice's is its image's, a model's part's its model's.
    /// </summary>
    /// <param name="items">What is copied, in the order given.</param>
    public string PathsOnDisk(IEnumerable<ProjectItemViewModel> items) =>
        string.Join(Environment.NewLine, items.Select(item => OnDisk(FileOf(item).Path)));

    /// <summary>
    /// What Copy Relative Path copies of <paramref name="items"/>: the path of each from the project's
    /// folder, as the browser has it - <c>assets/models/door.fbx</c> - a line each; a slice's is its
    /// image's, a model's part's its model's.
    /// </summary>
    /// <param name="items">What is copied, in the order given.</param>
    public string PathsInProject(IEnumerable<ProjectItemViewModel> items) =>
        string.Join(Environment.NewLine, items.Select(item => FileOf(item).Path));

    /// <summary>The file or folder <paramref name="item"/> is on the disk: a slice's image, a model's part's model, or itself.</summary>
    private static ProjectItemViewModel FileOf(ProjectItemViewModel item) =>
        item is SliceEntryViewModel slice ? slice.Image : item is ModelPartViewModel part ? part.Model : item;

    /// <summary>The files found in the top-level folders, in path order.</summary>
    public ReadOnlyObservableCollection<AssetEntryViewModel> Entries { get; }

    /// <summary>Instances the selected file when it is a prefab or a model, or opens it.</summary>
    public RelayCommand Act { get; }

    /// <summary>What the button reads, which says which of those it will do.</summary>
    public string FileActionName => Selected?.ActionName ?? "Open";

    /// <summary>The asset root being browsed.</summary>
    public string Root
    {
        get => _root;
        private set => Set(ref _root, value);
    }

    /// <summary>
    /// The folder the top-level folders are in, which every <see cref="ProjectItemViewModel.Path"/>
    /// starts from: the game's, or the editor's own; empty with nothing browsed.
    /// </summary>
    public string Home => _home;

    /// <summary>The project's files, their identities and how each is read: its packages' too, each named after its id.</summary>
    public AssetDatabase Database => _database;

    /// <summary>The game's packages, each a folder of its <c>packages</c> folder, by id.</summary>
    public IReadOnlyList<InstalledPackage> Packages => _packages;

    /// <summary>
    /// The package whose folders the panel shows as it shows the project's - its <c>assets</c>,
    /// <c>shaders</c> and <c>scripts</c> - by id; null while it shows the project's own.
    /// </summary>
    public string? Showing => _showing;

    /// <summary>A package's name, by its id; its id for one the game has not.</summary>
    public string PackageNameOf(string id) =>
        _packages.FirstOrDefault(package => package.Manifest.Id == id) is { } package ? package.Manifest.DisplayName : id;

    /// <summary>What the panel shows, as its switch reads it: the project's name, or the package's.</summary>
    public string ShowingName => _packages.FirstOrDefault(package => package.Manifest.Id == _showing) is { } shown
        ? shown.Manifest.DisplayName
        : Path.GetFileName(_home);

    /// <summary>
    /// Shows the folders of the package <paramref name="id"/> as the panel's own - or the project's,
    /// for null - picking nothing; a package the game has not is not shown.
    /// </summary>
    public void Show(string? id)
    {
        if (id == _showing || (id is not null && !_packages.Any(package => package.Manifest.Id == id)))
        {
            return;
        }

        _showing = id;
        Picked = null;
        Grow(_allTops, _folders);
        Notify(nameof(Showing));
        Notify(nameof(ShowingName));
    }

    /// <summary>The project's texture imports, which a texture's inspector shows and Apply asks of; null for none.</summary>
    public TextureImports? Textures { get; set; }

    /// <summary>
    /// The project's model imports, which a model's inspector shows and Apply asks of; null for none.
    /// A model opened in the panel shows its parts again as it is imported again.
    /// </summary>
    public ModelImports? Models
    {
        get => _models;
        set
        {
            if (_models is not null)
            {
                _models.PrefabMade -= ModelMade;
            }

            _models = value;
            if (value is not null)
            {
                value.PrefabMade += ModelMade;
            }
        }
    }

    private ModelImports? _models;

    /// <summary>Shows a model's parts again, where it is opened in the panel, as its import has made it again.</summary>
    private void ModelMade(AssetGuid id)
    {
        if (_database.PathOf(id) is { } path && _unfolded.Contains(path))
        {
            Refill();
        }
    }

    /// <summary>The project's sound clip imports, which a clip's inspector shows and Apply asks of; null for none.</summary>
    public AudioImports? Clips { get; set; }

    /// <summary>Pictures of the project's images and their slices, which their tiles show in place of an icon.</summary>
    public ProjectThumbnails Thumbnails { get; } = new();

    /// <summary>
    /// The picture of an image or a slice of one, as its tile shows it: at once, or null while it is
    /// read - its icon shown meanwhile - and for anything that is not an image. Read again once the
    /// image is imported again (<see cref="TextureImports.VersionOf"/>), as after its file changes.
    /// </summary>
    public Thumbnail? ThumbnailOf(ProjectItemViewModel item)
    {
        if (_database.Root.Length == 0)
        {
            return null;
        }

        (AssetEntryViewModel? image, (int, int, int, int)? region) = item switch
        {
            AssetEntryViewModel { Flavor: AssetFlavor.Image } file => (file, ((int, int, int, int)?)null),
            SliceEntryViewModel slice => (slice.Image, (slice.Slice.X, slice.Slice.Y, slice.Slice.Width, slice.Slice.Height)),
            _ => (null, null),
        };

        if (image?.AssetPath is not { } asset)
        {
            return null;
        }

        string version = (Textures?.VersionOf(asset) ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Thumbnails.Of(item.Path, System.IO.Path.Combine(_database.Root, asset), version, region);
    }

    /// <summary>The project's shaders' compiled variants, which a shader's inspector lists, or null with none.</summary>
    public ShaderVariants? Variants { get; set; }

    /// <summary>The folders were read, at a scan or a rescan that found something come or gone.</summary>
    public event Action? Scanned;

    /// <summary>The top-level folders, as the tree starts with them: the assets, then any beside them.</summary>
    public IReadOnlyList<FolderViewModel> Tops => _tree.Folders;

    /// <summary>
    /// Where each top-level folder is on the disk, whole, for watching: the project's, and its
    /// <c>packages</c> folder, where there is one, so a package's files and a package come or gone are
    /// seen whichever is shown.
    /// </summary>
    /// <remarks>
    /// And the game's <c>rust</c> folder, shown or not, as one with nothing in it is hidden and a
    /// file put there shows it; where it is not on the disk yet it is watched for (see
    /// <see cref="ProjectWatcher.Follow"/>). Its <c>web</c> folder so too, shown once it is there.
    /// </remarks>
    public IReadOnlyList<string> TopPaths => [
        .. _allTops.Where(top => BaseOf(top).Length == 0).Select(OnDisk)
            .Concat(_beside.Contains(PackageFiles.Rust) && _home.Length > 0 ? [OnDisk(PackageFiles.Rust)] : Array.Empty<string>())
            .Concat(_beside.Contains(WebFolder) && _home.Length > 0 ? [OnDisk(WebFolder)] : Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase),
        .. _beside.Count > 0 && Directory.Exists(OnDisk(GamePackages.FolderName)) ? [OnDisk(GamePackages.FolderName)] : Array.Empty<string>()];

    /// <summary>The folder whose contents are shown; the assets until somebody opens another.</summary>
    public FolderViewModel Open => _open;

    /// <summary>What the panel says of the whole project.</summary>
    public string Summary => _entries.Count switch
    {
        0 when _home.Length == 0 => "no project folder",
        0 => "no files",
        1 => "1 file",
        var many => $"{many} files",
    };

    /// <summary>What is typed in the search box.</summary>
    /// <remarks>
    /// <para>
    /// <b>The hierarchy's syntax, asked of files</b>: every word has to be in the file's name, and
    /// <c>t:</c> asks what the file is (see <see cref="AssetEntryViewModel.Kinds"/>), so
    /// <c>t:image logo</c> is every image with "logo" in its name. See <see cref="EntityQuery"/>.
    /// </para>
    /// <para>
    /// <b>A search looks through every folder</b>, whichever is open, and shows files alone: it is
    /// the whole project, always.
    /// </para>
    /// </remarks>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                _query = EntityQuery.Parse(_search);
                Notify(nameof(Searching));
                Refill();
            }
        }
    }

    /// <summary>Whether a search is showing, rather than the open folder.</summary>
    /// <remarks>
    /// False for <c>t:</c> on its own, which asks nothing yet: somebody is still typing, and the
    /// folder stays in view rather than flashing to an empty result between two keystrokes.
    /// </remarks>
    public bool Searching => !_query.IsEmpty;

    /// <summary>What the search found, out of how many files there are, as the path bar says it.</summary>
    public string Found =>
        $"Found {_contents.Length:N0} of {_entries.Count:N0} {(_entries.Count == 1 ? "file" : "files")}, in every folder";

    /// <summary>
    /// What is shown on the right: the open folder's folders and then its files, or what the search
    /// found. Replaced rather than changed, so a panel walking it can open a folder mid-walk.
    /// </summary>
    public IReadOnlyList<ProjectItemViewModel> Contents => _contents;

    /// <summary>What the right side says when there is nothing in it.</summary>
    public string Empty => Searching
        ? "Nothing in the project matches the search."
        : _home.Length == 0 ? "There is no project folder." : "This folder is empty.";

    /// <summary>The file being looked at: the one picked, when it is all that is picked.</summary>
    /// <remarks>
    /// What the inspector shows and <see cref="Act"/> acts on. Setting it picks that file alone, as
    /// <see cref="Picked"/> does; null picks nothing.
    /// </remarks>
    public AssetEntryViewModel? Selected
    {
        get => _picks is [AssetEntryViewModel file] ? file : null;
        set => Picked = value;
    }

    /// <summary>
    /// What was picked last on the right, a file or a folder: the one looked at among several
    /// picked.
    /// </summary>
    /// <remarks>
    /// Setting it picks that alone, as a plain click does; null picks nothing. A folder is picked to
    /// be opened, and has nothing for the inspector, so picking one alone deselects the file - and
    /// says so to the inspector, as clicking away does.
    /// </remarks>
    public ProjectItemViewModel? Picked
    {
        get => _picks.Count > 0 ? _picks[^1] : null;
        set => Pick(value is null ? [] : [value], value?.Path ?? _anchor);
    }

    /// <summary>Everything picked on the right, in the order it was picked; the last is <see cref="Picked"/>.</summary>
    public IReadOnlyList<ProjectItemViewModel> PickedItems => _picks;

    /// <summary>How many files and folders are picked, in words: <c>3 files and 1 folder</c>.</summary>
    public string PickedCount => PickedItemsViewModel.Counted(_picks);

    /// <summary>Whether <paramref name="item"/> is one of what is picked, which is drawn highlighted.</summary>
    public bool IsPicked(ProjectItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _picks.Contains(item);
    }

    /// <summary>
    /// Picks what a click on <paramref name="item"/> picks: that alone; with
    /// <paramref name="toggle"/> - Ctrl, or Cmd on a Mac - it added to what is picked, or taken away
    /// when it is picked; with <paramref name="range"/> - Shift - what is shown between it and what
    /// is picked.
    /// </summary>
    /// <remarks>
    /// The rule the hierarchy picks by, which this panel's icons and list pick by too; see
    /// <see cref="Picking"/>. What is shown is the open folder's contents, or what a search found.
    /// </remarks>
    /// <param name="item">What was clicked.</param>
    /// <param name="toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    /// <param name="range">Whether Shift was held.</param>
    public void Click(ProjectItemViewModel item, bool toggle = false, bool range = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        Pick(Resolve(Clicked(item, toggle, range, keep: false)), item.Path);
    }

    /// <summary>
    /// Picks what a right-click on <paramref name="item"/> picks, which a menu then acts on: what is
    /// picked, when the item is one of it, and otherwise what a click picks.
    /// </summary>
    /// <remarks>
    /// A right-click picks as a drag begins, keeping what is picked when the item is one of it.
    /// </remarks>
    public void Press(ProjectItemViewModel item, bool toggle = false, bool range = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        Pick(Resolve(Clicked(item, toggle, range, keep: true)), item.Path);
    }

    /// <summary>
    /// What a drag begun on <paramref name="item"/> carries, in the order shown: what is picked, when
    /// the item is one of it, or what a click on it would pick; nothing in a folder among them, which
    /// goes with it. What is picked does not change until it is let go of.
    /// </summary>
    /// <remarks>
    /// What is picked is kept for a drag begun on one of it, and the click picks on the release if
    /// nothing was dragged. Nothing in a folder dragged is carried on its own, as the folder takes
    /// it along.
    /// </remarks>
    public IReadOnlyList<ProjectItemViewModel> Dragged(ProjectItemViewModel item, bool toggle = false, bool range = false)
    {
        ArgumentNullException.ThrowIfNull(item);

        List<string> dragged = Clicked(item, toggle, range, keep: true);
        return dragged.Contains(item.Path, StringComparer.Ordinal) ? Outermost(Resolve(dragged)) : [item];
    }

    /// <summary>
    /// Picks everything shown on the right, in the order shown.
    /// </summary>
    public void PickAll() => Pick([.. _contents], _anchor);

    /// <summary>
    /// Picks what a rectangle dragged out over the items picks: what it touches,
    /// <paramref name="covered"/>, with what was picked as it was pressed, <paramref name="before"/>,
    /// as <paramref name="how"/> says - alone; added, with Shift; or with Ctrl, or Cmd on a Mac, each
    /// added or taken away, as a Ctrl+click adds one or takes it away. What was looked at as it was
    /// pressed is looked at still, while it is picked; and a Shift+click after picks from the last.
    /// </summary>
    /// <remarks>
    /// What it touches is picked in the order shown, which is the order a drag carries it in. Asked
    /// again as the rectangle changes, each time from <paramref name="before"/>.
    /// </remarks>
    /// <param name="before">What was picked as the rectangle was pressed, in the order it was.</param>
    /// <param name="covered">What it touches, in any order.</param>
    /// <param name="how">What it does with it.</param>
    public void PickInBox(IReadOnlyList<ProjectItemViewModel> before, IReadOnlyList<ProjectItemViewModel> covered, BoxPick how)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(covered);

        var touched = new HashSet<string>(covered.Select(item => item.Path), StringComparer.Ordinal);
        List<string> picks = Picking.Boxed(
            [.. before.Select(item => item.Path)],
            [.. _contents.Select(shown => shown.Path).Where(touched.Contains)],
            how);

        Pick(Resolve(picks), picks.Count > 0 ? picks[^1] : _anchor);
    }

    /// <summary>What a click on <paramref name="item"/> picks, by path; see <see cref="Picking"/>.</summary>
    private List<string> Clicked(ProjectItemViewModel item, bool toggle, bool range, bool keep) =>
        Picking.Clicked([.. _contents.Select(shown => shown.Path)], [.. _picks.Select(picked => picked.Path)], _anchor, item.Path, toggle, range, keep);

    /// <summary>
    /// The rows of <paramref name="paths"/>, leaving out what has gone: the rows shown and picked
    /// too, which are the browser's own.
    /// </summary>
    private List<ProjectItemViewModel> Resolve(IEnumerable<string> paths) => [.. paths.Select(At).OfType<ProjectItemViewModel>()];

    /// <summary>The row of a path from the project's folder, a file's, a slice's shown or a folder's, or null if there is none.</summary>
    private ProjectItemViewModel? At(string path) =>
        _byPath.TryGetValue(path, out AssetEntryViewModel? file) ? file
        : _sliceItems.TryGetValue(path, out SliceEntryViewModel? slice) ? slice
        : _partItems.TryGetValue(path, out ModelPartViewModel? part) ? part
        : FolderAt(path);

    /// <summary>
    /// Picks <paramref name="picks"/>, in that order, the last looked at, with <paramref name="anchor"/>
    /// what a Shift+click picks from; and says so, once, if anything changed - to the inspector too,
    /// when what it shows has.
    /// </summary>
    private void Pick(IReadOnlyList<ProjectItemViewModel> picks, string anchor)
    {
        _anchor = anchor;

        if (picks.SequenceEqual(_picks))
        {
            return;
        }

        List<ProjectItemViewModel> before = [.. _picks];
        _picks.Clear();
        foreach (ProjectItemViewModel item in picks)
        {
            if (!_picks.Contains(item))
            {
                _picks.Add(item);
            }
        }

        InspectedFileViewModel? inspected = Inspect();
        bool shown = !ReferenceEquals(inspected, _inspected);

        // What a file's settings left not applied were picked by, which the question about them picks again on Cancel.
        if (shown && _inspected is IImportSettings { Changed: true })
        {
            _left = (_inspected, before);
        }
        Inspected = inspected;
        Notify(nameof(FileActionName));

        if (shown)
        {
            Inspecting?.Invoke(_inspected);
        }

        NotifyPicked();
    }

    /// <summary>
    /// What of <paramref name="items"/> is not in a folder among them, which takes it along, in the
    /// order the browser shows them: folders, then files, by where they are.
    /// </summary>
    private static List<ProjectItemViewModel> Outermost(IEnumerable<ProjectItemViewModel> items)
    {
        List<ProjectItemViewModel> all = [.. items];
        return
        [
            .. all
                .Where(item => !all.Any(other => other.IsFolder && item.Path.StartsWith(other.Path + "/", StringComparison.OrdinalIgnoreCase)))
                .OrderBy(item => item.IsFolder ? 0 : 1)
                .ThenBy(item => item.Path, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>
    /// What an edit of what is picked acts on, or <paramref name="item"/> alone where one is said: never
    /// a slice, which is not a file.
    /// </summary>
    private IReadOnlyList<ProjectItemViewModel> Them(ProjectItemViewModel? item) =>
        item is null ? Outermost([.. _picks.Where(picked => picked is not (SliceEntryViewModel or ModelPartViewModel))]) : item is SliceEntryViewModel or ModelPartViewModel ? [] : [item];

    /// <summary>The images and models opened in the Project panel, their slices or parts shown beside them, by their paths under the asset root.</summary>
    private readonly HashSet<string> _unfolded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The slices an image is cut into, as its sidecar says: none for anything but an image of the
    /// Sprite type cut Multiple.
    /// </summary>
    /// <param name="file">The file.</param>
    public IReadOnlyList<Abyss.Core.SpriteSlice> SlicesOf(AssetEntryViewModel file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file is { Flavor: AssetFlavor.Image, AssetPath: { } path }
            && _database.SettingsOf(path).TextureType == Abyss.Core.ImportTextureType.Sprite
            && _database.SpritesOf(path) is { Cut: true } sheet
                ? sheet.Slices
                : [];
    }

    /// <summary>Whether an image's slices, or a model's parts, are shown beside it.</summary>
    /// <param name="file">The image or the model.</param>
    public bool IsUnfolded(AssetEntryViewModel file) => file.AssetPath is { } path && _unfolded.Contains(path);

    /// <summary>Shows an image's slices or a model's parts beside it, or hides them: the arrow on its icon.</summary>
    /// <param name="file">The image or the model.</param>
    /// <param name="open">Whether they are shown.</param>
    public void Unfold(AssetEntryViewModel file, bool open)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.AssetPath is not { } path || (open ? !_unfolded.Add(path) : !_unfolded.Remove(path)))
        {
            return;
        }

        if (!open)
        {
            // What was picked of its slices or its parts goes with them.
            List<ProjectItemViewModel> kept = [.. _picks.Where(picked => !(picked is SliceEntryViewModel slice && ReferenceEquals(slice.Image, file)) && !(picked is ModelPartViewModel part && ReferenceEquals(part.Model, file)))];
            if (kept.Count != _picks.Count)
            {
                Pick(kept, kept.Count > 0 ? kept[^1].Path : string.Empty);
            }
        }

        Refill();
    }

    /// <summary>Shows again what the open folder holds, as an image's slices have changed.</summary>
    public void SlicesChanged() => Refill();

    /// <summary>
    /// What the inspector shows of the selected file, or <c>null</c> if nothing is selected.
    /// </summary>
    /// <remarks>
    /// Built here, because this is the panel that knows which file, which database and which
    /// game; shown in the inspector, because that is where an importer belongs, and a script's
    /// assembly and text. <see cref="Inspecting"/> is how it gets there.
    /// </remarks>
    public InspectedFileViewModel? Inspected
    {
        get => _inspected;
        private set
        {
            if (Set(ref _inspected, value))
            {
                Notify(nameof(Import));
                Notify(nameof(Script));
            }
        }
    }

    /// <summary>How the selected file says it should be read, or null when that is not what is shown.</summary>
    public ImportViewModel? Import => _inspected as ImportViewModel;

    /// <summary>The selected script, or null when that is not what is shown.</summary>
    public ScriptViewModel? Script => _inspected as ScriptViewModel;

    /// <summary>What the button beside the picked item reads: Open for a folder, as <see cref="FileActionName"/> for a file.</summary>
    public string ActionName => Picked is FolderViewModel ? "Open" : FileActionName;

    /// <summary>
    /// Whether that button does anything: a folder opens, a prefab or a model is instanced, a file with
    /// something to open it opens; one at a time, so not with several picked.
    /// </summary>
    public bool CanAct => _picks is [FolderViewModel] or [AssetEntryViewModel { HasAction: true }];

    /// <summary>
    /// Whether the picked item's action is offered at all: when it does something, or would with one
    /// picked of several; a material, a data asset and a file the engine does not read have none.
    /// </summary>
    public bool OffersAction => CanAct || _picks.Count > 1;

    /// <summary>Why that button does nothing with several picked, or null.</summary>
    public string? WhyNotActed => _picks.Count > 1 ? "Several are picked, and one is opened at a time" : null;

    /// <summary>
    /// How big the icons are, as the slider has it: from zero, which is a list, to a hundred.
    /// </summary>
    public int IconSize
    {
        get => _iconSize;
        set
        {
            if (Set(ref _iconSize, Math.Clamp(value, 0, 100)))
            {
                Notify(nameof(IsList));
                Notify(nameof(IconPixels));
            }
        }
    }

    /// <summary>Whether the contents are a list, one line to an item, rather than icons.</summary>
    public bool IsList => _iconSize < ListBelow;

    /// <summary>How big an icon is drawn, in logical pixels, at the slider's size.</summary>
    public float IconPixels => MathF.Round(SmallestIcon + ((BiggestIcon - SmallestIcon) * _iconSize / 100f));

    /// <summary>Stops looking at a file, because something else is being looked at instead.</summary>
    /// <remarks>
    /// What the editor calls when an entity is picked. A no-op when nothing is selected, so the
    /// two lists can clear each other without either of them bouncing back.
    /// </remarks>
    public void Deselect() => Picked = null;

    /// <summary>Shows what is in a folder, as a click on it in the tree or along the path does.</summary>
    /// <remarks>
    /// Opens the tree down to it, so the folder being shown is always a row somebody can see, ends
    /// a search, and lets go of what was picked, which is not in the folder now shown. The project's
    /// own folder, above the top-level ones, is not somewhere the browser goes.
    /// </remarks>
    public void OpenFolder(FolderViewModel folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        if (folder.Parent is null)
        {
            return;
        }

        for (FolderViewModel? above = folder.Parent; above is not null; above = above.Parent)
        {
            above.IsExpanded = true;
        }

        Picked = null;
        bool moved = Set(ref _open, folder, nameof(Open));

        if (_search.Length > 0)
        {
            // Refills for the folder, too.
            Search = string.Empty;
        }
        else if (moved)
        {
            Refill();
        }
    }

    /// <summary>
    /// Opens the folder a file is in and picks the file, as a scene heading's Show in Project asks.
    /// </summary>
    /// <param name="path">Where the file is: on the disk, or under the asset root.</param>
    /// <returns>Whether the file is one this panel lists; nothing changes when it is not.</returns>
    public bool ShowFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (_home.Length == 0)
        {
            return false;
        }

        string full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(_root, path));
        string relative = Path.GetRelativePath(_home, full).Replace(Path.DirectorySeparatorChar, '/');
        int slash = relative.LastIndexOf('/');

        if (slash < 0
            || !_byPath.TryGetValue(relative, out AssetEntryViewModel? file)
            || ShownFolderOf(relative[..slash]) is not { } folder)
        {
            return false;
        }

        OpenFolder(folder);
        Pick([file], file.Path);
        return true;
    }

    /// <summary>
    /// What a click on a slot naming it last showed - a file, or a slice of an image - which the panel
    /// marks for a moment where it is; null for none. See <see cref="Ping"/>.
    /// </summary>
    public ProjectItemViewModel? Pinged { get; private set; }

    /// <summary>How many times something has been shown so: each a new number, which the panel scrolls to once.</summary>
    public int Pings { get; private set; }

    /// <summary>
    /// Shows where a file, or a slice of an image, is - the folder it is in opened, an image unfolded
    /// for its slice - and marks it for a moment, picking nothing, so the inspector shows what it
    /// showed: what a click on a slot naming it asks.
    /// </summary>
    /// <param name="path">Where the file is under the asset root; a part of a model, after a <c>#</c>, shows the model.</param>
    /// <param name="slice">The slice of the image to show, or null for the file.</param>
    /// <returns>
    /// Whether the file is shown: false for one this panel does not list, and, while it is locked, for one in another
    /// folder than the one it shows; nothing changes then.
    /// </returns>
    public bool Ping(string path, ulong? slice = null)
    {
        if (Listed(path) is not ({ } file, { } folder) || (IsLocked && !ReferenceEquals(folder, _open)))
        {
            return false;
        }

        Browse(folder);
        ProjectItemViewModel found = file;
        if (slice is { } id && SlicesOf(file).Any(each => each.Id == id))
        {
            if (!IsUnfolded(file))
            {
                Unfold(file, true);
            }

            found = _contents.OfType<SliceEntryViewModel>().FirstOrDefault(each => ReferenceEquals(each.Image, file) && each.Slice.Id == id) ?? found;
        }

        Pinged = found;
        Pings++;
        Notify(nameof(Pinged));
        Notify(nameof(Pings));
        return true;
    }

    /// <summary>
    /// Shows a file, or a slice of an image, as <see cref="Ping"/> does, and picks it, so the inspector
    /// shows it: what a double-click on a slot naming it asks. Locked, a file in another folder is picked
    /// where it is, the panel staying in the folder it shows.
    /// </summary>
    /// <returns>Whether the file is one this panel lists; nothing changes when it is not.</returns>
    public bool Locate(string path, ulong? slice = null)
    {
        if (Ping(path, slice) && Pinged is { } found)
        {
            Pick([found], found.Path);
            return true;
        }

        if (IsLocked && Listed(path) is ({ } file, _))
        {
            Pick([file], file.Path);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the panel stays in the folder it shows while a file elsewhere is shown, the padlock at its top right: a
    /// click on a slot naming a file in another folder, and a file made from elsewhere, leave it where it is.
    /// </summary>
    public bool IsLocked
    {
        get => _locked;
        set => Set(ref _locked, value);
    }

    /// <summary>
    /// A file this panel lists, by its path under the asset root - a part of a model, after a <c>#</c>, the model -
    /// and the folder it is in; null for one it does not.
    /// </summary>
    private (AssetEntryViewModel File, FolderViewModel Folder)? Listed(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int part = path.IndexOf('#', StringComparison.Ordinal);
        string named = part < 0 ? path : path[..part];
        if (_home.Length == 0 || named.Length == 0 || Path.IsPathRooted(named))
        {
            return null;
        }

        string relative = Path.GetRelativePath(_home, Path.GetFullPath(Path.Combine(_root, named))).Replace(Path.DirectorySeparatorChar, '/');
        int slash = relative.LastIndexOf('/');
        return slash >= 0 && _byPath.TryGetValue(relative, out AssetEntryViewModel? file) && ShownFolderOf(relative[..slash]) is { } folder
            ? (file, folder)
            : null;
    }

    /// <summary>
    /// Shows what is in <paramref name="folder"/> as <see cref="OpenFolder"/> does, but keeps what is
    /// picked, so the inspector goes on showing it.
    /// </summary>
    private void Browse(FolderViewModel folder)
    {
        for (FolderViewModel? above = folder.Parent; above is not null; above = above.Parent)
        {
            above.IsExpanded = true;
        }

        bool moved = Set(ref _open, folder, nameof(Open));
        if (_search.Length > 0)
        {
            // Refills for the folder, too.
            Search = string.Empty;
        }
        else if (moved)
        {
            Refill();
        }
    }

    /// <summary>
    /// What Reimport imports again for <paramref name="items"/>: each of them that is a model, an
    /// image or a sound, and each under one that is a folder, by its path under the asset root, each
    /// once, in the panel's order.
    /// </summary>
    public IReadOnlyList<string> ReimportableIn(IEnumerable<ProjectItemViewModel> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        ProjectItemViewModel[] asked = [.. items];
        return [.. _entries
            .Where(entry => entry.AssetPath is not null && entry.Flavor is AssetFlavor.Model or AssetFlavor.Image or AssetFlavor.Audio)
            .Where(entry => asked.Any(item => item.IsFolder
                ? entry.Path.StartsWith(item.Path + "/", StringComparison.OrdinalIgnoreCase)
                : string.Equals(entry.Path, item.Path, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => entry.AssetPath!)
            .Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Where an item of the panel is under the asset root - a file's or a folder's - or null for one outside it, or the root itself.</summary>
    public string? AssetPathOf(ProjectItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return AssetPathOf(item.Path);
    }

    /// <summary>Opens the folder a folder is in and picks it there, so the inspector shows it.</summary>
    /// <param name="path">Where the folder is: on the disk, or under the asset root.</param>
    /// <returns>Whether the folder is one this panel lists; nothing changes when it is not.</returns>
    public bool ShowFolder(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (_home.Length == 0)
        {
            return false;
        }

        string full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(_root, path));
        string relative = Path.GetRelativePath(_home, full).Replace(Path.DirectorySeparatorChar, '/');
        if (FolderAt(relative) is not { Parent: { } parent } folder)
        {
            return false;
        }

        OpenFolder(parent);
        Pick([folder], folder.Path);
        return true;
    }

    /// <summary>
    /// Does what a double-click on an item does, and what the button beside a picked one does:
    /// opens a folder, loads or instances a file, or opens a script.
    /// </summary>
    /// <param name="item">What was double-clicked, or null to do nothing.</param>
    public void Activate(ProjectItemViewModel? item)
    {
        switch (item)
        {
            case FolderViewModel folder:
                OpenFolder(folder);
                break;
            case AssetEntryViewModel { IsController: true, AssetPath: { } controller } file:
                Picked = file;
                ControllerOpened?.Invoke(controller);
                break;
            case AssetEntryViewModel { IsAnimationClip: true, AssetPath: { } clip } file:
                Picked = file;
                ClipOpened?.Invoke(clip);
                break;
            case AssetEntryViewModel file:
                Picked = file;
                RequestAction(file);
                break;
            case SliceEntryViewModel { Image.AssetPath: { } image } slice:
                SliceOpened?.Invoke(image, slice.Slice.Id);
                break;
        }
    }

    /// <summary>Reads the folder and lists what is in it.</summary>
    /// <remarks>
    /// A missing or unreadable folder empties the list rather than throwing. An editor pointed at
    /// a project that has been moved should say there is nothing there, not fail to open.
    /// </remarks>
    public void Scan(string root) => Scan(root, AssetDatabase.Empty);

    /// <summary>Reads the folder and lists what is in it, with what each file is called.</summary>
    /// <param name="root">The asset root.</param>
    /// <param name="database">
    /// What every file under the root is called and how it says it should be read. Without one the
    /// panel lists files and shows no import settings, which is what it did before they existed.
    /// </param>
    public void Scan(string root, AssetDatabase database) => Scan(root, database, []);

    /// <summary>
    /// Reads the asset root and the folders beside it that are shown too, and lists what is in
    /// them, with what each asset is called.
    /// </summary>
    /// <param name="root">The asset root, the first top-level folder.</param>
    /// <param name="database">
    /// What every file under the root is called and how it says it should be read. Without one the
    /// panel lists files and shows no import settings.
    /// </param>
    /// <param name="beside">
    /// The names of folders in the same folder as the asset root that are top-level folders too,
    /// after it: a game's <c>scripts</c>. One that is not there is not shown.
    /// </param>
    /// <exception cref="ArgumentException">A name in <paramref name="beside"/> is not a folder's name alone.</exception>
    /// <remarks>
    /// <para>
    /// Read again, the tree keeps which folders were open and which one was being looked at, by
    /// path - the Refresh that re-reads it is somebody wanting to see what changed, not to be sent
    /// back to the top.
    /// </para>
    /// <para>
    /// <b>And what was picked stays picked</b>, while it is still there: a file keeps its row, the
    /// same one, so the inspector showing its import settings - and anything half-edited in them -
    /// is not replaced because another file arrived in the folder. A different root or database is
    /// a different project, and lets go of it.
    /// </para>
    /// </remarks>
    public void Scan(string root, AssetDatabase database, IReadOnlyList<string> beside)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(beside);

        foreach (string name in beside)
        {
            if (name is null or "" or "." or ".." || name.IndexOfAny(['/', '\\']) >= 0)
            {
                throw new ArgumentException($"'{name}' is not the name of a folder beside the asset root.", nameof(beside));
            }
        }

        bool again = root == _root && ReferenceEquals(database, _database) && beside.SequenceEqual(_beside, StringComparer.Ordinal);
        Root = root;
        _database = database;
        _beside = [.. beside];

        // The folder the asset root is in holds the others; one with nothing above it, a drive's
        // own, has no name to show and is browsed as no project at all.
        string whole = root.Length > 0 ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) : string.Empty;
        _assets = Path.GetFileName(whole);
        _home = _assets.Length > 0 ? Path.GetDirectoryName(whole) ?? string.Empty : string.Empty;

        (List<string> tops, List<string> found, List<string> folders) = Read();
        _allTops = tops;

        // A package come or gone: the database knows its files from now on, each given its
        // identity, as the asset root's are; and one gone is no longer shown.
        if (_database.UsePackages(_packages.Select(package => (package.Manifest.Id, Path.Combine(package.Folder, GameAssetsFolder)))))
        {
            _database.Refresh();
        }

        // And the namespace each is in, which its keys are in.
        _database.NamePackages(_packages.ToDictionary(package => package.Manifest.Id, package => package.Manifest.Namespace, StringComparer.Ordinal));

        if (_showing is not null && !_packages.Any(package => package.Manifest.Id == _showing))
        {
            _showing = null;
            Notify(nameof(Showing));
        }

        Notify(nameof(ShowingName));

        // Rebuilt rather than spliced, unlike the hierarchy: a folder is re-read when somebody
        // asks or something on the disk changed, not ten times a second. The rows of files still
        // there are the same rows, which is what keeps a selection and a load's status.
        Dictionary<string, AssetEntryViewModel> before = again ? new(_byPath) : [];
        List<string> picked = again ? [.. _picks.Select(item => item.Path)] : [];

        if (!again)
        {
            Picked = null;
        }

        _entries.Clear();
        _byPath.Clear();
        _uiMaterials = null;

        foreach (string path in found)
        {
            AssetEntryViewModel entry = before.TryGetValue(path, out AssetEntryViewModel? kept) ? kept : new AssetEntryViewModel(path, AssetPathOf(path));
            entry.ReadVariant(Path.Combine(_home, path));
            entry.ReadLocalized(Path.Combine(_home, path));
            _byPath[path] = entry;
            _entries.Add(entry);
        }

        _folders = folders;
        Grow(tops, folders);

        // Each picked as it is now in the tree just grown, while it is still there: a file's own row,
        // and a folder's new one.
        if (again)
        {
            Pick([.. picked.Select(At).OfType<ProjectItemViewModel>()], _anchor);
        }

        // And what is being named or asked about, likewise: a folder's row is new each time, and
        // something else can change the disk while a name is typed.
        Renaming = again ? Same(_renaming) : null;
        Deleting = again ? [.. _deleting.Select(Same).OfType<ProjectItemViewModel>()] : [];

        // A script still picked is still shown, as it now reads.
        if (again)
        {
            Script?.Reread();
        }

        // And the shaders' identities with the assets', which a scan of the assets has read already.
        ReadShaders();
        Identified?.Invoke();

        Notify(nameof(Summary));
        Scanned?.Invoke();
    }

    /// <summary>
    /// Reads the folder again if anything in it has come or gone, giving what is new its identity,
    /// as the editor does when the disk says something changed.
    /// </summary>
    /// <returns>Whether anything had, and the browser was read again.</returns>
    /// <remarks>
    /// <b>Nothing changed is nothing done</b>, not even the asset database's read of every sidecar:
    /// the watcher that calls this hears the editor's own writes too - the sidecar a new file is
    /// given, a copy the browser has just made - and reading again for each would be work for
    /// nothing.
    /// </remarks>
    public bool Rescan()
    {
        if (_home.Length == 0)
        {
            return false;
        }

        (_, List<string> found, List<string> folders) = Read();

        if (found.SequenceEqual(_entries.Select(entry => entry.Path), StringComparer.Ordinal)
            && folders.SequenceEqual(_folders, StringComparer.Ordinal))
        {
            // A file edited has not come or gone, and a script shown is read again all the same.
            Script?.Reread();
            return false;
        }

        // A file that is new has no sidecar yet; this gives it one, and keeps every other.
        _database.Refresh();
        Scan(_root, _database, _beside);
        return true;
    }

    /// <summary>
    /// Reads every sidecar again where one of <paramref name="sidecars"/>, written since, says what the
    /// asset database does not hold - a merge, a tool or a person changed an identity, an address or
    /// import settings - and the browser with them; what imports from the files then sees what they say.
    /// </summary>
    /// <param name="sidecars">The sidecars written, relative to the asset root with <c>/</c> between names.</param>
    /// <returns>Whether one did, and everything was read again.</returns>
    /// <remarks>The editor's own writes say what the database holds, so they are nothing done.</remarks>
    public bool Reread(IReadOnlyList<string> sidecars)
    {
        ArgumentNullException.ThrowIfNull(sidecars);

        if (_home.Length == 0 || !sidecars.Any(sidecar =>
            sidecar.EndsWith(AssetDatabase.Sidecar, StringComparison.OrdinalIgnoreCase)
            && !_database.Holds(sidecar[..^AssetDatabase.Sidecar.Length])))
        {
            return false;
        }

        _database.Refresh();
        Scan(_root, _database, _beside);
        return true;
    }

    /// <summary>What a drag from the desktop said: files coming over the window, dropped, or taken away.</summary>
    /// <param name="drops">What the engine reported since the last frame, in order.</param>
    /// <returns>What copying what was dropped did, or null if nothing was dropped.</returns>
    /// <remarks>
    /// <b>What is dropped goes into the open folder</b>, the one the right side of the browser is
    /// showing, wherever over the editor it was let go of: the platform says which files and not
    /// where (see <see cref="World.ReadFileDrops"/>). What is dropped is copied into the project;
    /// the whole editor is this panel's target, and <see cref="Hovering"/> says so while the files
    /// are on their way.
    /// </remarks>
    public CopyReport? Take(IReadOnlyList<FileDrop> drops)
    {
        ArgumentNullException.ThrowIfNull(drops);

        List<string>? dropped = null;
        int hovering = _hovering.Count;

        foreach (FileDrop drop in drops)
        {
            switch (drop.Kind)
            {
                case FileDropKind.Hovered when !_hovering.Contains(drop.Path):
                    _hovering.Add(drop.Path);
                    break;
                case FileDropKind.Dropped:
                    (dropped ??= []).Add(drop.Path);
                    _hovering.Clear();
                    break;
                case FileDropKind.Canceled:
                    _hovering.Clear();
                    break;
            }
        }

        if (_hovering.Count != hovering)
        {
            Notify(nameof(Hovering));
        }

        return dropped is null ? null : CopyIn(dropped);
    }

    /// <summary>The files being dragged over the editor from the desktop, and not yet dropped.</summary>
    public IReadOnlyList<string> Hovering => _hovering;

    /// <summary>Where what is dropped goes, as the path reads: the open folder, from its top-level folder's name.</summary>
    public string DropTarget => Where(_open.Path);

    /// <summary>
    /// Copies files and folders into the open folder, reads the project again, and picks the first
    /// copy, so what arrived is what is looked at.
    /// </summary>
    /// <param name="sources">Absolute paths, from anywhere; see <see cref="AssetCopy.Into"/>.</param>
    public CopyReport CopyIn(IReadOnlyList<string> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        if (_home.Length == 0)
        {
            return new CopyReport([], [.. sources.Select(source => $"{Path.GetFileName(source)} has nowhere to go: there is no project folder")]);
        }

        CopyReport report = AssetCopy.Into(_home, _open.Path, sources);

        if (report.Copied.Count > 0)
        {
            Rescan();

            string first = report.Copied[0];
            Picked = _byPath.TryGetValue(first, out AssetEntryViewModel? file) ? file : FolderAt(first);
        }

        return report;
    }

    /// <summary>
    /// The folder at a path from the project's folder - <c>assets/models</c>, or a package's,
    /// <c>packages/acme.demo/scripts</c> - or null if the tree has none there. The tree is the
    /// project's folders or the package's shown (<see cref="Showing"/>), so a path in the other is in none.
    /// </summary>
    public FolderViewModel? FolderAt(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string shown = ShownBase;
        if (path == shown)
        {
            return _tree;
        }

        if (BaseOf(path) != shown)
        {
            return null;
        }

        FolderViewModel? folder = _tree;
        foreach (string name in (shown.Length == 0 ? path : path[(shown.Length + 1)..]).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            folder = folder.Folders.FirstOrDefault(inner => inner.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (folder is null)
            {
                return null;
            }
        }

        return folder;
    }

    /// <summary>
    /// What puts a whole path in the platform's trash, throwing <see cref="IOException"/> when it
    /// does not: <see cref="Abyss.Core.Trash.Put"/>, which the editor gives it. Without one, nothing
    /// can be deleted, which is what a test that never meant to fill somebody's Recycle Bin wants.
    /// </summary>
    public Action<string>? PutInTrash { get; set; }

    /// <summary>What the platform calls where a deleted file goes.</summary>
    public string TrashName { get; set; } = Abyss.Core.Trash.Name;

    /// <summary>
    /// What a new script is made from, and where, which the editor gives it once a game is open;
    /// null where none can be made.
    /// </summary>
    public ScriptTemplate? Scripts { get; set; }

    /// <summary>
    /// What the editor knows of a game's scripts that their text does not say, which the inspector
    /// shows for a script picked; null with no game, where a script is shown without it.
    /// </summary>
    public ScriptReading? Reading { get; set; }

    /// <summary>Why no script can be made in the open folder, or null where one can.</summary>
    /// <remarks>
    /// Only in a game's <c>scripts</c>: its C# is kept apart from what the engine loads, and a
    /// script is not moved from one to the other either (<see cref="CanMove(ProjectItemViewModel, FolderViewModel)"/>).
    /// </remarks>
    public string? WhyNoScript => Scripts is not { } scripts || _home.Length == 0
        ? "No game is open, and a script is made in a game's scripts"
        : !TakesScripts(_open)
            ? $"A script is made in the {scripts.Folder} folder, beside the assets"
            : null;

    /// <summary>
    /// The top-level folder a game's shaders are in, which the editor gives once a game is open; null
    /// where none can be made. Given, its files are given identities.
    /// </summary>
    public string? ShadersFolder
    {
        get => _shadersFolder;
        set
        {
            _shadersFolder = value;
            ReadShaders();
            Identified?.Invoke();
        }
    }

    /// <summary>
    /// The game's shaders' identities: a database on its shaders folder, which gives each file there
    /// a sidecar as the asset root's gives every asset, so a material file names its shader by
    /// identity as well as by path. Empty with no shaders folder.
    /// </summary>
    public AssetDatabase ShaderDatabase => _shaderDatabase;

    /// <summary>
    /// Either database was read again: a file's identity, or where it is, may have changed. What the
    /// world is told of every file's identity is told again.
    /// </summary>
    public event Action? Identified;

    /// <summary>
    /// The identity of a file as a material file names it: by its path under the asset root, or a
    /// game's shader by its path under <c>shaders/</c> - a package's either way after its id; see
    /// <see cref="PackagePath.ShaderNamed"/>. <see cref="AssetGuid.None"/> for one with none.
    /// </summary>
    public AssetGuid IdentityOf(string named)
    {
        ArgumentNullException.ThrowIfNull(named);
        return PackagePath.ShaderIn(named) is { } shader
            ? _shaderDatabase.IdOf(shader)
            : _database.IdOf(named);
    }

    /// <summary>Reads the shaders folders' identities again, the game's and each package's, giving a file that is new its sidecar.</summary>
    private void ReadShaders()
    {
        string? folder = ShadersFolder is { } shaders && _home.Length > 0 ? Path.Combine(_home, shaders) : null;
        if (folder is null || !Directory.Exists(folder))
        {
            _shaderDatabase = AssetDatabase.Empty;
            return;
        }

        try
        {
            if (!string.Equals(_shaderDatabase.Root, Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase))
            {
                _shaderDatabase = AssetDatabase.Open(folder);
            }

            _shaderDatabase.UsePackages(_packages.Select(package => (package.Manifest.Id, Path.Combine(package.Folder, ShadersFolder!))));
            _shaderDatabase.Refresh();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _shaderDatabase = AssetDatabase.Empty;
        }
    }

    /// <summary>Why no shader can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only in a game's <c>shaders</c>, which is the folder the engine reads shaders from.</remarks>
    public string? WhyNoShader => ShadersFolder is not { } shaders || _home.Length == 0
        ? "No game is open, and a shader is made in a game's shaders"
        : !TakesShaders(_open)
            ? $"A shader is made in the {shaders} folder, beside the assets"
            : null;

    /// <summary>Whether a shader can be made in <paramref name="folder"/>: it is in the game's <c>shaders</c>.</summary>
    public bool TakesShaders(FolderViewModel folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return ShadersFolder is { } shaders && _home.Length > 0 && KindOf(folder.Path).Equals(shaders, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The folder of a game's scripts for its page, beside its assets, whose <c>.js</c> files its
    /// <c>[JSImport]</c> methods call and a web build loads before the game starts.
    /// </summary>
    public const string WebFolder = PackageFiles.Web;

    /// <summary>Why no script of the page can be made, or null where one can.</summary>
    /// <remarks>
    /// The game's, in its <c>web</c> folder, or the package's shown, in the package's, which a web
    /// build puts in a folder of the package's id: each made with its folder where it is not there.
    /// </remarks>
    public string? WhyNoWebScript => _home.Length == 0 || !_beside.Contains(WebFolder)
        ? "No game is open, and a script of its page is made in its web folder"
        : null;

    /// <summary>The folder under <paramref name="folder"/> whose path is <paramref name="path"/>, a package's shown among them; null where there is none.</summary>
    private static FolderViewModel? FolderWithPath(FolderViewModel folder, string path)
    {
        foreach (FolderViewModel inner in folder.Folders)
        {
            if (inner.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
            {
                return inner;
            }

            if (path.StartsWith(inner.Path + "/", StringComparison.OrdinalIgnoreCase) && FolderWithPath(inner, path) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The <c>web</c> folder of what is shown, the game or the package, as the panel names it.</summary>
    private string WebFolderShown => ShownBase.Length == 0 ? WebFolder : $"{ShownBase}/{WebFolder}";

    /// <summary>
    /// Makes a script of the page, as the Create menu's Web Script does: in the folder of the
    /// <c>web</c> of what is shown, the game or the package, that is open, or in that <c>web</c>
    /// itself, made where it is not there, which is then opened; then picks it and starts typing its
    /// name, the name of the class whose <c>[JSImport]</c> methods call it (see
    /// <see cref="WebScriptTemplate"/>).
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoWebScript"/>.</returns>
    public FileChange? NewWebScript()
    {
        if (WhyNoWebScript is not null)
        {
            return null;
        }

        Search = string.Empty;

        string folder = BaseOf(_open.Path) == ShownBase && KindOf(_open.Path).Equals(WebFolder, StringComparison.OrdinalIgnoreCase) ? _open.Path : WebFolderShown;
        string made = string.Empty;
        string? why;
        try
        {
            Directory.CreateDirectory(OnDisk(folder));
            why = AssetFiles.MakeFile(_home, folder, AssetFiles.NewWebScriptName, ".js", WebScriptTemplate.Text, out made);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            why = error.Message;
        }

        string said = why is null
            ? $"made the script of the page {Where(made)}"
            : $"no script of the page was made in {Where(folder)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, folder, made, said, why is null), null);
        if (change.Done)
        {
            if (!IsLocked && FolderWithPath(_tree, folder) is { } shown && !ReferenceEquals(shown, _open))
            {
                Browse(shown);
            }

            if (At(made) is { } file)
            {
                Pick([file], made);
                BeginRename(Picked);
            }
        }

        return change;
    }

    /// <summary>The <c>rust</c> folder of what is shown, the game or the package, as the panel names it.</summary>
    private string CrateFolder => ShownBase.Length == 0 ? PackageFiles.Rust : $"{ShownBase}/{PackageFiles.Rust}";

    /// <summary>Why no crate can be made for what is shown, the game or the package picked above the tree, or null where one can.</summary>
    /// <remarks>A game's Rust, and a package's, is one crate in its <c>rust</c> folder, which the build links into the game's library.</remarks>
    public string? WhyNoCrate => _home.Length == 0 || !_beside.Contains(PackageFiles.Rust)
        ? "No game is open, and a crate is made in a game's rust folder or a package's"
        : File.Exists(OnDisk($"{CrateFolder}/Cargo.toml"))
            ? $"{ShowingName} has a crate already, in {CrateFolder}"
            : null;

    /// <summary>
    /// Makes the crate of what is shown, the game or the package picked above the tree, as the
    /// Create menu's Rust Crate does: its manifest and a library with one plugin, named after it
    /// (see <see cref="RustCrateTemplate"/>); and picks its library, which then opens in the code
    /// editor as any Rust does. The build links it into the game's library at once.
    /// </summary>
    /// <returns>What happened, or null where no crate can be made; see <see cref="WhyNoCrate"/>.</returns>
    public FileChange? NewCrate()
    {
        if (WhyNoCrate is not null)
        {
            return null;
        }

        Search = string.Empty;

        string folder = CrateFolder;
        string crate = RustCrateTemplate.NameFor(_showing ?? Path.GetFileName(_home));
        string manifest = $"{folder}/Cargo.toml";
        string library = $"{folder}/src/lib.rs";
        string? why = null;
        try
        {
            // The library first: one there already stops it with nothing written, the manifest after
            // it being what makes the folder a crate.
            Directory.CreateDirectory(OnDisk($"{folder}/src"));
            foreach ((string path, string text) in (ReadOnlySpan<(string, string)>)[(library, RustCrateTemplate.Library(crate)), (manifest, RustCrateTemplate.Manifest(crate))])
            {
                using var file = new FileStream(OnDisk(path), FileMode.CreateNew, FileAccess.Write);
                using var writer = new StreamWriter(file);
                writer.Write(text);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            why = File.Exists(OnDisk(library)) ? $"{library} is there already" : error.Message;
        }

        string said = why is null
            ? $"made the crate {crate} in {Where(folder)}"
            : $"no crate was made in {Where(folder)}: {why}";

        return Finish(new FileChange(FileChangeKind.Made, folder, library, said, why is null), why is null ? library : null);
    }

    /// <summary>Why no material can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where the engine loads a material from.</remarks>
    public string? WhyNoMaterial => _home.Length == 0
        ? "No project is open, and a material is made in its assets"
        : !TakesMaterials(_open)
            ? $"A material is made in the {_assets} folder"
            : null;

    /// <summary>Why no noise texture can be made in the open folder, or null where one can: as for a material, in the assets.</summary>
    public string? WhyNoNoise => _home.Length == 0
        ? "No project is open, and a noise texture is made in its assets"
        : !TakesMaterials(_open)
            ? $"A noise texture is made in the {_assets} folder"
            : null;

    /// <summary>Why no animator controller can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where an Animator's controller is read from.</remarks>
    public string? WhyNoController => _home.Length == 0
        ? "No project is open, and an animator controller is made in its assets"
        : !TakesMaterials(_open)
            ? $"An animator controller is made in the {_assets} folder"
            : null;

    /// <summary>Why no UI document can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a UI Document's document is read from.</remarks>
    public string? WhyNoUiDocument => _home.Length == 0
        ? "No project is open, and a UI document is made in its assets"
        : !TakesMaterials(_open)
            ? $"A UI document is made in the {_assets} folder"
            : null;

    /// <summary>Why no string table can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a game's strings are read from.</remarks>
    public string? WhyNoStringTable => _home.Length == 0
        ? "No project is open, and a string table is made in its assets"
        : !TakesMaterials(_open)
            ? $"A string table is made in the {_assets} folder"
            : null;

    /// <summary>Why no stylesheet can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a document's stylesheets are read from.</remarks>
    public string? WhyNoStyleSheet => _home.Length == 0
        ? "No project is open, and a stylesheet is made in its assets"
        : !TakesMaterials(_open)
            ? $"A stylesheet is made in the {_assets} folder"
            : null;

    /// <summary>Why no clip file can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a clip is read from.</remarks>
    public string? WhyNoAnimationClip => _home.Length == 0
        ? "No project is open, and an animation clip is made in its assets"
        : !TakesMaterials(_open)
            ? $"An animation clip is made in the {_assets} folder"
            : null;

    /// <summary>Why no scene can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a scene is opened and built from.</remarks>
    public string? WhyNoScene => _home.Length == 0
        ? "No project is open, and a scene is made in its assets"
        : !TakesScenes(_open)
            ? $"A scene is made in the {_assets} folder"
            : null;

    /// <summary>Whether a scene can be made in <paramref name="folder"/>: it is under the assets.</summary>
    public bool TakesScenes(FolderViewModel folder) => TakesMaterials(folder);

    /// <summary>Whether a prefab can be made in <paramref name="folder"/>: it is under the assets.</summary>
    public bool TakesPrefabs(FolderViewModel folder) => TakesMaterials(folder);

    /// <summary>
    /// Makes a prefab in <paramref name="into"/> holding <paramref name="text"/>, called
    /// <paramref name="name"/> - numbered where that is taken - and picks it: what an entity dragged
    /// from the hierarchy onto a folder makes.
    /// </summary>
    /// <returns>
    /// What happened, said as every change is, and the prefab under the asset root where it was made;
    /// null where no prefab is made in that folder, see <see cref="TakesPrefabs"/>.
    /// </returns>
    public (FileChange Change, string? Prefab)? NewPrefab(FolderViewModel into, string name, string text)
    {
        ArgumentNullException.ThrowIfNull(into);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(text);
        if (!TakesPrefabs(into))
        {
            return null;
        }

        string? why = AssetFiles.MakeFile(_home, into.Path, name, Abyss.Core.Scenes.SceneFile.PrefabExtension, text, out string made);
        string said = why is null
            ? $"made the prefab {Where(made)}"
            : $"no prefab was made in {Where(into.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, into.Path, made, said, why is null), made);
        return (change, change.Done ? AssetPathOf(made) : null);
    }

    /// <summary>
    /// Why no variant of <paramref name="entry"/> can be made beside it, or null where one can: it is a
    /// prefab or a model, with an identity to be named by, in a folder under the assets.
    /// </summary>
    public string? WhyNoVariant(AssetEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return !entry.Instanceable || entry.AssetPath is not { } path ? $"{entry.Name} is not a prefab or a model, which a variant is made of"
            : !_database.IdOf(path).Known ? $"{entry.Name} has no identity yet for a variant to name it by"
            : FolderAt(entry.Folder) is not { } folder || !TakesPrefabs(folder) ? "A prefab is made in a folder under the assets"
            : null;
    }

    /// <summary>
    /// Makes a variant of the prefab or model <paramref name="entry"/> beside it, picks it, and starts
    /// typing its name: <c>Chest Variant.prefab</c>, an instance of it that changes nothing yet, which
    /// follows it from then on.
    /// </summary>
    /// <returns>What happened, or null where no variant of it can be made; see <see cref="WhyNoVariant"/>.</returns>
    public FileChange? NewVariant(AssetEntryViewModel entry)
    {
        if (WhyNoVariant(entry) is not null)
        {
            return null;
        }

        Search = string.Empty;
        string basis = entry.AssetPath!;
        string? why = AssetFiles.MakeFile(
            _home,
            entry.Folder,
            $"{Path.GetFileNameWithoutExtension(entry.Name)} Variant",
            Abyss.Core.Scenes.SceneFile.PrefabExtension,
            Abyss.Core.Scenes.SceneJson.ToJson(Abyss.Core.Scenes.PrefabMaking.NewVariant(_database.IdOf(basis), basis)),
            out string made);
        string said = why is null
            ? $"made the prefab variant {Where(made)}, of {entry.Name}"
            : $"no variant of {entry.Name} was made in {Where(entry.Folder)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, entry.Folder, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>Whether a material can be made in <paramref name="folder"/>: it is under the assets.</summary>
    public bool TakesMaterials(FolderViewModel folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return _home.Length > 0 && KindOf(folder.Path).Equals(BaseOf(folder.Path).Length == 0 ? _assets : GameAssetsFolder, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Every material file under the assets, by its path there, in order: what an entity's
    /// Material slot offers.
    /// </summary>
    public IReadOnlyList<string> Materials =>
        [.. _entries.Where(entry => entry.IsMaterial && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>
    /// Every material file under the assets running a UI element's shader, by its path there, in
    /// order: what a UI element's Material slot lists. Worked out from the files at most once a
    /// second, as it is asked for every frame a slot is drawn, and again after a scan.
    /// </summary>
    public IReadOnlyList<string> UiMaterials
    {
        get
        {
            if (_uiMaterials is { } kept && System.Diagnostics.Stopwatch.GetElapsedTime(_uiMaterialsAt) < TimeSpan.FromSeconds(1))
            {
                return kept;
            }

            _uiMaterialsAt = System.Diagnostics.Stopwatch.GetTimestamp();
            _uiMaterials = [.. Materials.Where(DrawsUi)];
            return _uiMaterials;
        }
    }

    private IReadOnlyList<string>? _uiMaterials;
    private long _uiMaterialsAt;

    /// <summary>
    /// Whether the material file at <paramref name="material"/> under the assets runs a UI element's
    /// shader: the one it names, found by its identity in the shaders folder where it has moved.
    /// </summary>
    private bool DrawsUi(string material)
    {
        try
        {
            if (_database.FileOf(material) is not { } file)
            {
                return false;
            }

            (string? shader, AssetGuid id) = MaterialFiles.ShaderOf(File.ReadAllText(file));
            if (shader is null || PackagePath.ShaderIn(shader) is not { } inFolder)
            {
                return false;
            }

            // The game's beside the project where no shaders folder is read, as in a project shown
            // before its game is open.
            string found = id.Known && _shaderDatabase.Resolve(id, inFolder) is { } moved ? moved : inFolder;
            string? source = _shaderDatabase.FileOf(found) ?? (PackagePath.Split(found).Package is null ? OnDisk(PackagePath.ShaderNamed(found)) : null);
            return source is not null && ShaderKinds.Of(File.ReadAllText(source)) == ShaderKind.Ui;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Every sound clip under the assets, by its path there, in order: what a build packs as one.</summary>
    public IReadOnlyList<string> AudioClips =>
        [.. _entries.Where(entry => entry.IsAudio && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>
    /// Every image under the assets, by its path there, in order: what a material file's texture
    /// slots offer.
    /// </summary>
    public IReadOnlyList<string> Images =>
        [.. _entries.Where(entry => entry.Flavor == AssetFlavor.Image && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>
    /// Every image under the assets but those imported as a Cubemap or as a 3D texture, in order: what a
    /// sprite's, a material's or a tile set's slot offers, since nothing but a sky draws a cubemap and
    /// nothing but a fog volume a 3D texture.
    /// </summary>
    public IReadOnlyList<string> FlatImages => [.. Images.Where(image => !IsCubemap(image) && !IsVolume(image))];

    /// <summary>Every image under the assets imported as a 3D texture, in order: what a fog volume's slot offers.</summary>
    public IReadOnlyList<string> Volumes => [.. Images.Where(IsVolume)];

    /// <summary>Whether the image at <paramref name="path"/> under the assets is imported as a 3D texture.</summary>
    public bool IsVolume(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Database.SettingsOf(path).IsVolume;
    }

    /// <summary>Every image under the assets imported as a Cubemap, in order: what a skybox's slot offers.</summary>
    public IReadOnlyList<string> Cubemaps => [.. Images.Where(IsCubemap)];

    /// <summary>Whether the image at <paramref name="path"/> under the assets is imported as a Cubemap.</summary>
    public bool IsCubemap(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Database.SettingsOf(path).TextureType == ImportTextureType.Cubemap;
    }

    /// <summary>Every localized asset of a kind under the assets, by its path there, in order: what a slot of that kind offers beside the files of it.</summary>
    public IReadOnlyList<string> LocalizedOf(LocalizedKind kind) =>
        [.. _entries.Where(entry => entry.IsLocalized && entry.Localizes == kind && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>What the localized asset at <paramref name="path"/> under the assets is, by its default's kind; null for a path that is no localized asset, or one whose default is none of them.</summary>
    public LocalizedKind? LocalizedKindOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _entries.FirstOrDefault(entry => entry.IsLocalized && string.Equals(entry.AssetPath, path, StringComparison.OrdinalIgnoreCase))?.Localizes;
    }

    /// <summary>
    /// Every prefab and model under the assets, by its path there, in order: what a field naming a
    /// prefab offers.
    /// </summary>
    public IReadOnlyList<string> Prefabs =>
        [.. _entries.Where(entry => entry.Flavor is AssetFlavor.Prefab or AssetFlavor.Model && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>Every scene under the assets, by its path there, in order: what a field naming a scene offers.</summary>
    public IReadOnlyList<string> Scenes =>
        [.. _entries.Where(entry => entry.IsScene && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>Every animator controller under the assets, by its path there, in order: what an Animator's Controller slot offers.</summary>
    public IReadOnlyList<string> Controllers =>
        [.. _entries.Where(entry => entry.IsController && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>The file last left with import settings not applied, and what was picked to show it; see <see cref="Return"/>.</summary>
    private (InspectedFileViewModel File, List<ProjectItemViewModel> Picks)? _left;

    /// <summary>
    /// Shows <paramref name="file"/> again, as it was left - its settings not applied as they were -
    /// with what was picked to show it picked again: what the question about those settings does on
    /// Cancel, whatever was picked since, an entity or another file.
    /// </summary>
    /// <param name="file">What the inspector showed.</param>
    public void Return(InspectedFileViewModel file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (_left is { } left && ReferenceEquals(left.File, file))
        {
            _picks.Clear();
            _picks.AddRange(left.Picks.Where(item => At(item.Path) is not null));
            _anchor = _picks.Count > 0 ? _picks[^1].Path : string.Empty;
        }

        _left = null;
        Inspected = file;
        Notify(nameof(FileActionName));
        Inspecting?.Invoke(_inspected);
        NotifyPicked();
    }

    /// <summary>
    /// The kinds of data asset the game's and its packages' code declare, as the world last described
    /// them: what Create offers, and what a data asset's inspector shows its fields by.
    /// </summary>
    public IReadOnlyList<DataAssetType> DataAssetTypes
    {
        get => _dataAssetTypes;
        set
        {
            _dataAssetTypes = value ?? [];

            // A data asset shown has its kind's rows as they were: shown again, as its kind is now.
            if (_inspected is DataAssetFileViewModel)
            {
                Inspected = Inspect();
                Inspecting?.Invoke(_inspected);
            }
        }
    }

    private IReadOnlyList<DataAssetType> _dataAssetTypes = [];

    /// <summary>Told an edit a data asset's inspector made, for the editor to write and keep for an undo.</summary>
    public Action<Change>? DataEdited { get; set; }

    /// <summary>Told each edit of a localized asset's files in the inspector, made a change, for the editor to write and keep for an undo.</summary>
    public Action<Change>? LocalizedEdited { get; set; }

    /// <summary>The game's languages, its default first, which a localized asset's inspector has a row for each of but the default; none where it is not localized.</summary>
    public Func<IReadOnlyList<Language>> LanguagesOf { get; set; } = static () => [];

    /// <summary>The kind a data asset's file says it is, as the world registered it; null for one no script declares.</summary>
    public DataAssetType? DataAssetTypeOf(string text) =>
        DataAssetFile.TypeOf(text) is { } named ? DataAssetTypes.FirstOrDefault(type => type.Name == named) : null;

    /// <summary>
    /// Every file under the assets ending in <paramref name="ending"/>, by its path there, in order -
    /// or, for none, every file the engine has no kind of its own for: what a <see cref="FileRef"/>'s
    /// slot offers.
    /// </summary>
    public IReadOnlyList<string> FilesEnding(string? ending) =>
        [.. _entries
            .Where(entry => entry.AssetPath is not null && (ending is null ? entry.Flavor == AssetFlavor.Unknown : entry.AssetPath.EndsWith(ending, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => entry.AssetPath!)
            .Order(GameFirst)];

    /// <summary>
    /// Every data asset of the kind <paramref name="type"/> names - its struct's full name - under the
    /// assets, by its path there, in order: what a slot of that kind offers.
    /// </summary>
    public IReadOnlyList<string> DataAssets(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return [.. _entries
            .Where(entry => entry.IsDataAsset && entry.AssetPath is not null && KindOfData(entry.Path) == type)
            .Select(entry => entry.AssetPath!)
            .Order(GameFirst)];
    }

    /// <summary>The kind a data asset's file says it is, by its struct's full name; null for a file that does not say.</summary>
    public string? DataAssetKindOf(AssetEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.IsDataAsset ? KindOfData(entry.Path) : null;
    }

    /// <summary>The kind a data asset's file says it is, read once for each time the file is written.</summary>
    private string? KindOfData(string path)
    {
        string file = OnDisk(path);
        try
        {
            DateTime written = File.GetLastWriteTimeUtc(file);
            if (_dataKinds.TryGetValue(file, out (DateTime Written, string? Kind) kept) && kept.Written == written)
            {
                return kept.Kind;
            }

            string? kind = File.Exists(file) ? DataAssetFile.TypeOf(File.ReadAllText(file)) : null;
            _dataKinds[file] = (written, kind);
            return kind;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The kind each data asset's file says it is, by its whole path, as it was last written.</summary>
    private readonly Dictionary<string, (DateTime Written, string? Kind)> _dataKinds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Why no data asset can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a game reads one from.</remarks>
    public string? WhyNoDataAsset => _home.Length == 0
        ? "No project is open, and a data asset is made in its assets"
        : !TakesMaterials(_open)
            ? $"A data asset is made in the {_assets} folder"
            : null;

    /// <summary>
    /// Makes a data asset of <paramref name="type"/> in the open folder, what one starts as, called
    /// after its kind - <c>NewPhysicsMaterial2D</c> - numbered where that is taken, and renames it at
    /// once, as Create's other files are.
    /// </summary>
    public FileChange? NewDataAsset(DataAssetType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (WhyNoDataAsset is not null)
        {
            return null;
        }

        Search = string.Empty;
        string named = "New" + new string([.. type.Title.Where(char.IsLetterOrDigit)]);
        string? why = AssetFiles.MakeFile(_home, _open.Path, named, DataAssetFile.Extension, DataAssetFile.New(type), out string made);
        string said = why is null
            ? $"made the {type.Title} {Where(made)}"
            : $"no {type.Title} was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>Every UI document under the assets, by its path there, in order: what a UI Document's Document slot offers.</summary>
    public IReadOnlyList<string> UiDocuments =>
        [.. _entries.Where(entry => entry.IsUiDocument && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>Every string table under the game's own assets, by its path there, in order: what the Localization window lists, and a pack holds each language of.</summary>
    public IReadOnlyList<string> StringTables =>
        [.. _entries.Where(entry => entry.IsStringTable && entry.AssetPath is { } path && !path.Contains("://", StringComparison.Ordinal)).Select(entry => entry.AssetPath!).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Every stylesheet under the assets, by its path there, in order: what a document's Style Sheets and the project's theme offer, and what a pack holds.</summary>
    public IReadOnlyList<string> StyleSheets =>
        [.. _entries.Where(entry => entry.IsStyleSheet && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>Every font under the assets, by its path there, in order: what a pack holds where a stylesheet names it.</summary>
    public IReadOnlyList<string> Fonts =>
        [.. _entries.Where(entry => entry.IsFont && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>Every clip file under the assets, by its path there, in order: what a controller's state can play beside a model's clips.</summary>
    public IReadOnlyList<string> AnimationClips =>
        [.. _entries.Where(entry => entry.IsAnimationClip && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>Every model under the assets, by its path there, in order: what is imported into the cache.</summary>
    public IReadOnlyList<string> ModelFiles =>
        [.. _entries.Where(entry => entry.Flavor == AssetFlavor.Model && entry.AssetPath is not null).Select(entry => entry.AssetPath!).Order(GameFirst)];

    /// <summary>
    /// Every shader in the game's shaders, by its path in that folder, then each package's after its
    /// id, in order: what a material's Shader list offers after Bevy's own surface.
    /// </summary>
    public IReadOnlyList<string> Shaders => ShadersFolder is not { } shaders
        ? []
        : [.. _entries
            .Where(entry => entry.IsShader && KindOf(entry.Path).Equals(shaders, StringComparison.OrdinalIgnoreCase))
            .Select(entry => InShaders(entry.Path))
            .Order(GameFirst)];

    /// <summary>Whether a script can be made in <paramref name="folder"/>: it is in the game's <c>scripts</c>.</summary>
    public bool TakesScripts(FolderViewModel folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return Scripts is { } scripts && _home.Length > 0 && KindOf(folder.Path).Equals(scripts.Folder, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Raised when the browser has changed the project's files - moved, renamed, made or deleted
    /// one - or was asked to and could not, with what happened in words.
    /// </summary>
    /// <remarks>
    /// After the browser has read the project again, so what the change names is what it shows.
    /// The editor logs it, and keeps the open scene's file where the change put it.
    /// </remarks>
    public event Action<FileChange>? Changed;

    /// <summary>
    /// Raised once a model's clips renamed in its import settings are applied, with the model's path
    /// under the asset root and each clip's new name by its old: what the world loaded by an old name
    /// is to be known by the new one. The project's controllers are rewritten by then.
    /// </summary>
    public event Action<string, IReadOnlyDictionary<string, string>>? ClipsRenamed;

    /// <summary>What is having its name typed, in the place its name is shown; null for nothing.</summary>
    public ProjectItemViewModel? Renaming
    {
        get => _renaming;
        private set => Set(ref _renaming, value);
    }

    /// <summary>The name being typed, which <see cref="EndRename"/> gives it.</summary>
    public string RenameText
    {
        get => _renameText;
        set => Set(ref _renameText, value ?? string.Empty);
    }

    /// <summary>What is waiting for somebody to say yes to deleting it, in the order shown; empty for nothing.</summary>
    public IReadOnlyList<ProjectItemViewModel> Deleting
    {
        get => _deleting;
        private set
        {
            if (!value.SequenceEqual(_deleting))
            {
                _deleting = value;
                Notify(nameof(Deleting));
                Notify(nameof(DeleteQuestion));
                Notify(nameof(DeleteDetail));
            }
        }
    }

    /// <summary>What deleting asks, naming what is to go, or how many.</summary>
    public string DeleteQuestion => _deleting switch
    {
        [FolderViewModel folder] => $"Delete the folder {folder.Name}?",
        [var item] => $"Delete {item.Shown}?",
        [] => string.Empty,
        var several => $"Delete {PickedItemsViewModel.Counted(several)}?",
    };

    /// <summary>What goes with it, and where it goes to; with several, where each is, the first few of them.</summary>
    /// <remarks>
    /// <para>
    /// <b>Where it goes, said before it goes</b>: the platform warns before a delete that cannot go
    /// to the trash, so this can say where it goes; see <c>abyss_core::recycle</c>.
    /// </para>
    /// <para>
    /// <b>Several are listed by where they are</b>, three and then how many more.
    /// </para>
    /// </remarks>
    public string DeleteDetail => _deleting switch
    {
        [FolderViewModel folder] => $"{Inside(folder)} It goes to the {TrashName}, where it can be put back from.",
        [AssetEntryViewModel { AssetPath: not null }] => $"It goes to the {TrashName} with its sidecar, where both can be put back from.",
        [AssetEntryViewModel] => $"It goes to the {TrashName}, where it can be put back from.",
        [] => string.Empty,
        var several => Listed(several),
    };

    /// <summary>How many of several to be deleted are named before the rest are counted.</summary>
    public const int DeleteListed = 3;

    /// <summary>Several to be deleted, the first few by where they are, and where they go.</summary>
    private string Listed(IReadOnlyList<ProjectItemViewModel> several)
    {
        var said = new System.Text.StringBuilder();
        foreach (ProjectItemViewModel item in several.Take(DeleteListed))
        {
            said.Append(item.Path).Append('\n');
        }

        if (several.Count > DeleteListed)
        {
            said.Append($"and {several.Count - DeleteListed:N0} more\n");
        }

        bool sidecars = several.Any(item => item is AssetEntryViewModel { AssetPath: not null });
        bool folders = several.Any(item => item.IsFolder);
        string how = (sidecars, folders) switch
        {
            (true, true) => ", each file with its sidecar and each folder with what is in it,",
            (true, false) => " with their sidecars,",
            (false, true) => ", each folder with what is in it,",
            _ => ",",
        };

        said.Append($"They go to the {TrashName}{how} where they can be put back from.");
        return said.ToString();
    }

    /// <summary>
    /// Whether <paramref name="item"/> can be put in <paramref name="into"/>: it is not there
    /// already, a folder is not put inside itself, and neither leaves its top-level folder.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What lights a folder up as somewhere to let go of a dragged item. A file already in the
    /// folder is left out rather than moved to where it is.
    /// </para>
    /// <para>
    /// <b>Not from one top-level folder into another</b>, and a top-level folder is not moved at
    /// all: an image under <c>scripts</c> is one the engine cannot load, and keeping the game's C#
    /// apart from what the engine loads is what the two folders are for.
    /// </para>
    /// </remarks>
    public bool CanMove(ProjectItemViewModel item, FolderViewModel into)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(into);

        // The same top-level folder is also what keeps a top-level folder where it is: anywhere in
        // its own is inside it.
        return _home.Length > 0 && TopOf(item.Path).Equals(TopOf(into.Path), StringComparison.OrdinalIgnoreCase) && item switch
        {
            FolderViewModel folder => folder.Parent is { } parent && !ReferenceEquals(parent, into) && !folder.Holds(into),
            AssetEntryViewModel file => !file.Folder.Equals(into.Path, StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    /// <summary>
    /// Puts a file, with its sidecar, or a folder, with everything in it, in another folder, as
    /// letting go of one dragged onto a folder does; it stays picked, where it now is.
    /// </summary>
    /// <returns>What happened, or null when there was nothing to do; see <see cref="CanMove(ProjectItemViewModel, FolderViewModel)"/>.</returns>
    public FileChange? Move(ProjectItemViewModel item, FolderViewModel into)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(into);

        if (!CanMove(item, into))
        {
            return null;
        }

        string? why = AssetFiles.Move(_home, item.Path, into.Path, out string moved);
        string said = why is null
            ? $"moved {item.Name} into {Where(into.Path)}"
            : $"{item.Name} was not moved into {Where(into.Path)}: {why}";

        return Finish(new FileChange(FileChangeKind.Moved, item.Path, moved, said, why is null), moved);
    }

    /// <summary>
    /// Whether <paramref name="items"/>, dragged together, can be let go of on <paramref name="into"/>:
    /// no folder among them holds it, none leaves its top-level folder, and one at least is not there
    /// already.
    /// </summary>
    /// <remarks>
    /// No drop is taken on a folder inside one of the folders dragged, which is turned away here
    /// rather than left to fail part way through the move; and what is in the folder already is
    /// left out of the move.
    /// </remarks>
    public bool CanMove(IReadOnlyList<ProjectItemViewModel> items, FolderViewModel into)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(into);

        return _home.Length > 0
            && items.Count > 0
            && items.All(item => TopOf(item.Path).Equals(TopOf(into.Path), StringComparison.OrdinalIgnoreCase))
            && !items.Any(item => item is FolderViewModel folder && folder.Holds(into))
            && items.Any(item => CanMove(item, into));
    }

    /// <summary>
    /// Puts <paramref name="items"/>, dragged together, in another folder, each file with its sidecar
    /// and each folder with everything in it, as letting go of them on a folder does; what is there
    /// already stays, and what moved is picked, where it now is.
    /// </summary>
    /// <returns>What happened to each that went, or nothing when nothing could; see <see cref="CanMove(IReadOnlyList{ProjectItemViewModel}, FolderViewModel)"/>.</returns>
    public IReadOnlyList<FileChange> Move(IReadOnlyList<ProjectItemViewModel> items, FolderViewModel into)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(into);

        if (!CanMove(items, into))
        {
            return [];
        }

        List<FileChange> changes = [];
        foreach (ProjectItemViewModel item in Outermost(items).Where(item => CanMove(item, into)))
        {
            string? why = AssetFiles.Move(_home, item.Path, into.Path, out string moved);
            string said = why is null
                ? $"moved {item.Name} into {Where(into.Path)}"
                : $"{item.Name} was not moved into {Where(into.Path)}: {why}";

            changes.Add(new FileChange(FileChangeKind.Moved, item.Path, moved, said, why is null));
        }

        return Finish(changes, [.. changes.Where(change => change.Done).Select(change => change.To)]);
    }

    /// <summary>Why <paramref name="item"/>, the picked one if none is said, cannot be renamed, or null when it can.</summary>
    /// <remarks>
    /// One at a time; a top-level folder is the project's.
    /// </remarks>
    public string? WhyNotRenamed(ProjectItemViewModel? item = null) => item switch
    {
        _ when _home.Length == 0 => "There is no project folder",
        null when _picks.Count > 1 => "Several are picked, and one is renamed at a time",
        null when Picked is null => "Nothing is picked",
        null => WhyNotRenamed(Picked),
        SliceEntryViewModel => "A slice is renamed in the Sprite Editor",
        ModelPartViewModel => "A part of a model is named in the model's own file",
        FolderViewModel { Depth: < 2 } => $"{item.Name} is a top-level folder of the project, which is not renamed here",
        _ => null,
    };

    /// <summary>
    /// Starts typing a new name for <paramref name="item"/>, the picked one if none is said, in the
    /// place its name is shown: F2, or Enter on a Mac.
    /// </summary>
    /// <returns>Whether there was something to rename; see <see cref="WhyNotRenamed"/>.</returns>
    /// <remarks>
    /// The name starts as the browser shows it, a file's without its extension, which the file keeps;
    /// see <see cref="EndRename"/>.
    /// </remarks>
    public bool BeginRename(ProjectItemViewModel? item = null)
    {
        if (WhyNotRenamed(item) is not null)
        {
            return false;
        }

        item ??= Picked;
        if (item is null)
        {
            return false;
        }

        Deleting = [];
        RenameText = item.Shown;
        Renaming = item;
        return true;
    }

    /// <summary>Stops typing a name, giving it when <paramref name="keep"/> is true.</summary>
    /// <returns>What happened, or null when nothing was asked: let go of, or the same name.</returns>
    /// <remarks>
    /// The name is taken without the spaces around it, and a file keeps its extension, which is put
    /// back after what was typed unless it was typed too: <c>brick</c> or <c>brick.png</c> both
    /// rename a PNG to <c>brick.png</c>. A name that is no good, or taken, leaves the item as it
    /// was, and says why.
    /// </remarks>
    public FileChange? EndRename(bool keep)
    {
        ProjectItemViewModel? item = _renaming;
        Renaming = null;

        string name = _renameText.Trim();
        if (item is not null && name.Length > 0 && !name.EndsWith(item.Extension, StringComparison.OrdinalIgnoreCase))
        {
            name += item.Extension;
        }
        if (!keep || item is null || name == item.Name)
        {
            return null;
        }

        string? why = AssetFiles.Rename(_home, item.Path, name, out string renamed);
        string said = why is null
            ? $"renamed {item.Name} to {name}"
            : $"{item.Name} was not renamed to {name}: {why}";

        // Picked where it now is, unless the name was given because something else was clicked,
        // which stays picked, as in a platform's file manager.
        bool picked = ReferenceEquals(Picked, item);
        return Finish(new FileChange(FileChangeKind.Renamed, item.Path, renamed, said, why is null), picked ? renamed : null);
    }

    /// <summary>
    /// Makes a folder in the open folder, picks it, and starts typing its name, as the + button's
    /// Folder does.
    /// </summary>
    /// <returns>What happened, or null with no project to make one in.</returns>
    /// <remarks>
    /// Made with a name, <see cref="AssetFiles.NewFolderName"/>, and numbered as a copy is, so it
    /// is there to see while it is named; a search ends, so it is where it can be.
    /// </remarks>
    public FileChange? NewFolder()
    {
        if (_home.Length == 0)
        {
            return null;
        }

        Search = string.Empty;

        string? why = AssetFiles.MakeFolder(_home, _open.Path, out string made);
        string said = why is null
            ? $"made the folder {Where(made)}"
            : $"no folder was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a script in the open folder, picks it, and starts typing its name, as the + button's
    /// Component Script does: a C# file declaring a component, named as the file is.
    /// </summary>
    /// <returns>What happened, or null where no script can be made; see <see cref="WhyNoScript"/>.</returns>
    /// <remarks>
    /// Made with a name, <see cref="AssetFiles.NewScriptName"/>, as a folder is, so it is there to
    /// see while it is named. The name typed renames the file, and a file renamed renames the
    /// component it is named after, in the game's code and its scenes, which is the editor's to do.
    /// </remarks>
    public FileChange? NewScript()
    {
        if (WhyNoScript is not null || Scripts is not { } scripts)
        {
            return null;
        }

        Search = string.Empty;

        string space = NamespaceOf(_open.Path);
        string? why = AssetFiles.MakeScript(_home, _open.Path, ScriptsFolderOf(_open.Path), name => scripts.Text(space, name), out string made);
        string said = why is null
            ? $"made the script {Where(made)}"
            : $"no script was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a shader in the open folder, picks it, and starts typing its name, as the Create menu's
    /// Lit Shader, Unlit Shader and UI Shader do.
    /// </summary>
    /// <param name="template">
    /// Lit by the scene's lights as Bevy's own surfaces are, from <see cref="ShaderTemplates.Lit"/>; its
    /// color as it is, from <see cref="ShaderTemplates.Unlit"/>; or a UI element's, from
    /// <see cref="ShaderTemplates.Ui"/>.
    /// </param>
    /// <returns>What happened, or null where no shader can be made; see <see cref="WhyNoShader"/>.</returns>
    public FileChange? NewShader(ShaderTemplate template)
    {
        if (WhyNoShader is not null)
        {
            return null;
        }

        Search = string.Empty;

        string? why = AssetFiles.MakeFile(
            _home,
            _open.Path,
            template switch
            {
                ShaderTemplate.Lit => AssetFiles.NewLitShaderName,
                ShaderTemplate.Ui => AssetFiles.NewUiShaderName,
                _ => AssetFiles.NewUnlitShaderName,
            },
            ShaderFiles.Extension,
            template switch
            {
                ShaderTemplate.Lit => ShaderTemplates.Lit,
                ShaderTemplate.Ui => ShaderTemplates.Ui,
                _ => ShaderTemplates.Unlit,
            },
            out string made);
        string said = why is null
            ? $"made the shader {Where(made)}"
            : $"no shader was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a scene in the open folder, picks it, and starts typing its name, as the Create menu's
    /// Scene does: a Main Camera and a Directional Light; see <see cref="NewEntity.NewScene"/>.
    /// </summary>
    /// <returns>What happened, or null where no scene can be made; see <see cref="WhyNoScene"/>.</returns>
    /// <remarks>It is made, not opened: the scene that is open stays open, as a material made stays where it is.</remarks>
    public FileChange? NewScene()
    {
        if (WhyNoScene is not null)
        {
            return null;
        }

        Search = string.Empty;

        string? why = AssetFiles.MakeFile(
            _home,
            _open.Path,
            AssetFiles.NewSceneName,
            Abyss.Core.Scenes.SceneFile.SceneExtension,
            Abyss.Core.Scenes.SceneJson.ToJson(NewEntity.NewScene()),
            out string made);
        string said = why is null
            ? $"made the scene {Where(made)}"
            : $"no scene was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a material in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Material does: Bevy's own surface, white, until its shader and values are chosen in
    /// the inspector.
    /// </summary>
    /// <returns>What happened, or null where no material can be made; see <see cref="WhyNoMaterial"/>.</returns>
    public FileChange? NewMaterial()
    {
        if (WhyNoMaterial is not null)
        {
            return null;
        }

        Search = string.Empty;

        string? why = AssetFiles.MakeFile(
            _home,
            _open.Path,
            AssetFiles.NewMaterialName,
            Abyss.Core.MaterialFiles.Extension,
            Abyss.Core.MaterialFiles.New,
            out string made);
        string said = why is null
            ? $"made the material {Where(made)}"
            : $"no material was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a noise texture in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Noise Texture does: Perlin fBm, 256 texels square, imported as one channel, which its
    /// texels are; its Texture Shape makes it 3D.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoNoise"/>.</returns>
    public FileChange? NewNoise()
    {
        if (WhyNoNoise is not null)
        {
            return null;
        }

        Search = string.Empty;

        string? why = AssetFiles.MakeFile(
            _home,
            _open.Path,
            AssetFiles.NewNoiseName,
            NoiseFile.Extension,
            NoiseFile.New,
            out string made);
        string said = why is null
            ? $"made the noise texture {Where(made)}"
            : $"no noise texture was made in {Where(_open.Path)}: {why}";

        // One channel before the project reads it again, which imports it.
        if (why is null && AssetPathOf(made) is { } asset)
        {
            _database.Refresh();
            _database.Set(asset, _database.SettingsOf(asset) with { TextureType = ImportTextureType.SingleChannel });
        }

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes an animator controller in the open folder, picks it, and starts typing its name, as the
    /// Create menu's Animator Controller does: one layer, Base, with no states yet.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoController"/>.</returns>
    public FileChange? NewController()
    {
        if (WhyNoController is not null)
        {
            return null;
        }

        Search = string.Empty;

        string? why = AssetFiles.MakeFile(
            _home,
            _open.Path,
            AssetFiles.NewControllerName,
            ControllerFiles.Extension,
            ControllerFiles.New,
            out string made);
        string said = why is null
            ? $"made the animator controller {Where(made)}"
            : $"no animator controller was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a stylesheet in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Style Sheet does: a rule for each kind of thing a sheet says, to change.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoStyleSheet"/>.</returns>
    public FileChange? NewStyleSheet()
    {
        if (WhyNoStyleSheet is not null)
        {
            return null;
        }

        Search = string.Empty;
        string? why = AssetFiles.MakeFile(_home, _open.Path, AssetFiles.NewStyleSheetName, StyleSheetFiles.Extension, StyleSheetFiles.New(), out string made);
        string said = why is null
            ? $"made the stylesheet {Where(made)}"
            : $"no stylesheet was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a localized asset beside the image, the sound or the font <paramref name="entry"/> is,
    /// named as it is, with it as its default and no language's file yet, and picks it: what its menu's
    /// Create Localized Asset does.
    /// </summary>
    /// <returns>What happened, or null for a file that is no image, sound or font under the assets.</returns>
    public FileChange? NewLocalizedAsset(AssetEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_home.Length == 0 || entry.AssetPath is not { } source || PackageOf(entry.Path) is not null || LocalizedAsset.KindOf(source) is null || LocalizedAsset.Is(source))
        {
            return null;
        }

        Search = string.Empty;
        var asset = new LocalizedAsset(new LocalizedFile(source, _database.IdOf(source)));
        string? why = AssetFiles.MakeFile(_home, entry.Folder, System.IO.Path.GetFileNameWithoutExtension(entry.Path), LocalizedAsset.Extension, asset.ToJson(), out string made);
        string said = why is null
            ? $"made the localized asset {Where(made)}, showing {entry.Name} in every language until one is given its own"
            : $"no localized asset was made beside {entry.Name}: {why}";

        return Finish(new FileChange(FileChangeKind.Made, entry.Folder, made, said, why is null), made);
    }

    /// <summary>Reads again what the localized asset at <paramref name="path"/> under the assets is, as its file has been written.</summary>
    public void ReadLocalized(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (AssetEntryViewModel entry in _entries.Where(entry => entry.IsLocalized && string.Equals(entry.AssetPath, path, StringComparison.OrdinalIgnoreCase)))
        {
            entry.ReadLocalized(Path.Combine(_home, entry.Path), again: true);
        }
    }

    /// <summary>
    /// Makes a string table in the open folder, picks it, and starts typing its name, as the Create
    /// menu's String Table does: no entries yet, to add in the Localization window.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoStringTable"/>.</returns>
    public FileChange? NewStringTable()
    {
        if (WhyNoStringTable is not null)
        {
            return null;
        }

        Search = string.Empty;
        string? why = AssetFiles.MakeFile(_home, _open.Path, AssetFiles.NewStringTableName, StringTable.Extension, StringTable.New(), out string made);
        string said = why is null
            ? $"made the string table {Where(made)}"
            : $"no string table was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a UI document in the open folder, picks it, and starts typing its name, as the Create
    /// menu's UI Document does: a screen-filling column holding a title and a Play button, its class
    /// named for the file, and renamed with it as its name is typed; and a stylesheet of its name
    /// beside it holding its look, which goes with it as it is renamed.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoUiDocument"/>.</returns>
    public FileChange? NewUiDocument()
    {
        if (WhyNoUiDocument is not null)
        {
            return null;
        }

        Search = string.Empty;

        string? why = AssetFiles.MakeFile(
            _home,
            _open.Path,
            AssetFiles.NewUiDocumentName,
            UiDocumentFiles.Extension,
            UiDocumentFiles.New(AssetFiles.NewUiDocumentName + UiDocumentFiles.Extension),
            out string made);

        // Numbered where the folder has one of that name already, and its class with it; and its
        // look in a sheet of its name beside it, which it names.
        if (why is null)
        {
            Reclass(made, _ => UiDocumentFiles.ClassFor(made));
            Restyle(made);
        }

        string said = why is null
            ? $"made the UI document {Where(made)}"
            : $"no UI document was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a clip file in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Animation Clip does: nothing on it yet, twelve samples a second, looping.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoAnimationClip"/>.</returns>
    public FileChange? NewAnimationClip()
    {
        if (WhyNoAnimationClip is not null)
        {
            return null;
        }

        Search = string.Empty;

        string? why = AssetFiles.MakeFile(
            _home,
            _open.Path,
            AssetFiles.NewAnimationClipName,
            AnimationClipFiles.Extension,
            AnimationClipFiles.New,
            out string made);
        string said = why is null
            ? $"made the animation clip {Where(made)}"
            : $"no animation clip was made in {Where(_open.Path)}: {why}";

        FileChange change = Finish(new FileChange(FileChangeKind.Made, _open.Path, made, said, why is null), made);
        if (change.Done)
        {
            BeginRename(Picked);
        }

        return change;
    }

    /// <summary>
    /// Asks whether to delete <paramref name="item"/>, or everything picked if none is said, as the
    /// Delete key does; see <see cref="Deleting"/>.
    /// </summary>
    /// <returns>Whether there was something to ask about: a top-level folder is the project's, and is not deleted here.</returns>
    /// <remarks>
    /// <para>
    /// <b>Several are asked about once</b>, and what is in a folder among them goes with it. None is
    /// deleted when a top-level folder is among them.
    /// </para>
    /// </remarks>
    public bool AskDelete(ProjectItemViewModel? item = null)
    {
        IReadOnlyList<ProjectItemViewModel> items = Them(item);

        if (items.Count == 0 || _home.Length == 0 || items.Any(each => each is FolderViewModel { Depth: < 2 }))
        {
            return false;
        }

        Renaming = null;
        Deleting = items;
        return true;
    }

    /// <summary>Answers <see cref="AskDelete"/>: puts what was asked about in the platform's trash, or does nothing.</summary>
    /// <returns>What happened to each, or nothing when the answer was no or nothing was asked.</returns>
    public IReadOnlyList<FileChange> EndDelete(bool yes)
    {
        IReadOnlyList<ProjectItemViewModel> items = _deleting;
        Deleting = [];

        if (!yes || items.Count == 0)
        {
            return [];
        }

        List<FileChange> changes = [];
        foreach (ProjectItemViewModel item in items)
        {
            string? why = PutInTrash is { } trash
                ? AssetFiles.Delete(_home, item.Path, trash)
                : "there is no trash to put it in here";

            string said = why is null
                ? $"put {item.Name} in the {TrashName}"
                : $"{item.Name} was not deleted: {why}";

            changes.Add(new FileChange(FileChangeKind.Deleted, item.Path, string.Empty, said, why is null));
        }

        return Finish(changes, null);
    }

    /// <summary>
    /// What was copied or cut, each by its path from the project's folder, to be pasted, in the order
    /// the browser showed them; empty for nothing.
    /// </summary>
    /// <remarks>
    /// Held by where each is, as it is picked (see <see cref="PickedItems"/>): a move or a rename made
    /// here takes it along, and a delete lets go of it. The editor's own, as the hierarchy's is:
    /// nothing of it goes on the platform's clipboard.
    /// </remarks>
    public IReadOnlyList<string> Held => _held;

    /// <summary>Whether what is held was cut, and a paste moves it rather than copying it.</summary>
    public bool HeldIsCut => _held.Count > 0 && _heldCut;

    /// <summary>Whether <paramref name="item"/> is some of what was cut, which is drawn faintly until it is pasted.</summary>
    /// <remarks>
    /// What is cut is drawn at half its strength - that alone, and not what is in a folder cut.
    /// </remarks>
    public bool IsCut(ProjectItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return HeldIsCut && _held.Contains(item.Path, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Why <paramref name="item"/>, or what is picked if none is said, cannot be duplicated, or null when it can.</summary>
    public string? WhyNotDuplicated(ProjectItemViewModel? item = null) => WhyNotHeld(Them(item), "duplicated");

    /// <summary>Why <paramref name="item"/>, or what is picked if none is said, cannot be copied, or null when it can.</summary>
    public string? WhyNotCopied(ProjectItemViewModel? item = null) => WhyNotHeld(Them(item), "copied");

    /// <summary>Why <paramref name="item"/>, or what is picked if none is said, cannot be cut, or null when it can.</summary>
    public string? WhyNotCut(ProjectItemViewModel? item = null) => WhyNotHeld(Them(item), "cut");

    /// <summary>
    /// Copies everything picked into the folder each is in, as Ctrl+D does - Cmd+D on a Mac - and
    /// picks the copies.
    /// </summary>
    /// <returns>What happened to each, or nothing when there was nothing to duplicate; see <see cref="WhyNotDuplicated"/>.</returns>
    /// <remarks>
    /// <para>
    /// It copies what is picked, pastes each copy where it is, and picks them; a folder with
    /// everything in it. Each copy is named as it is made, and can be renamed after.
    /// </para>
    /// <para>
    /// <b>It lets go of what was copied or cut</b>: a duplicate is a copy and a paste, and what it
    /// copied is not held after. What a copy is called, and what a script's holds, is
    /// <see cref="AssetFiles.Copy"/>'s. What is in a folder picked is copied with it, and not again
    /// beside itself.
    /// </para>
    /// </remarks>
    public IReadOnlyList<FileChange> Duplicate() => DuplicateAll(Them(null));

    /// <summary>Copies <paramref name="item"/> into the folder it is in, and picks the copy; see <see cref="Duplicate()"/>.</summary>
    /// <returns>What happened, or null when it cannot be duplicated; see <see cref="WhyNotDuplicated"/>.</returns>
    public FileChange? Duplicate(ProjectItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return DuplicateAll([item]) is [var change] ? change : null;
    }

    private IReadOnlyList<FileChange> DuplicateAll(IReadOnlyList<ProjectItemViewModel> items)
    {
        if (WhyNotHeld(items, "duplicated") is not null)
        {
            return [];
        }

        Hold([], cut: false);

        List<FileChange> changes = [];
        foreach (ProjectItemViewModel item in items)
        {
            string folder = item is AssetEntryViewModel file ? file.Folder : ((FolderViewModel)item).Parent!.Path;
            string? why = AssetFiles.Copy(_home, item.Path, folder, Scripts, out string copied, out IReadOnlyList<string> notes);
            string said = why is null
                ? $"duplicated {item.Name} as {NameOf(copied)}"
                : $"{item.Name} was not duplicated: {why}";

            changes.Add(new FileChange(FileChangeKind.Copied, item.Path, copied, said, why is null) { Notes = notes });
        }

        return Finish(changes, [.. changes.Where(change => change.Done).Select(change => change.To)]);
    }

    /// <summary>
    /// Holds <paramref name="item"/>, or everything picked if none is said, for a paste to copy, as
    /// Ctrl+C does - Cmd+C on a Mac.
    /// </summary>
    /// <returns>Whether anything is held; see <see cref="WhyNotCopied"/>.</returns>
    /// <remarks>
    /// Ctrl+V pastes a copy of each. Nothing is copied until the paste, so what is pasted is each
    /// file as it is then.
    /// </remarks>
    public bool Copy(ProjectItemViewModel? item = null)
    {
        IReadOnlyList<ProjectItemViewModel> items = Them(item);
        return WhyNotHeld(items, "copied") is null && Hold([.. items.Select(each => each.Path)], cut: false);
    }

    /// <summary>
    /// Holds <paramref name="item"/>, or everything picked if none is said, for a paste to move, and
    /// draws it faintly until then, as Ctrl+X does - Cmd+X on a Mac.
    /// </summary>
    /// <returns>Whether anything is held; see <see cref="WhyNotCut"/>.</returns>
    /// <remarks>
    /// Nothing moves until the paste, and Escape lets go of it; see <see cref="IsCut"/>.
    /// </remarks>
    public bool Cut(ProjectItemViewModel? item = null)
    {
        IReadOnlyList<ProjectItemViewModel> items = Them(item);
        return WhyNotHeld(items, "cut") is null && Hold([.. items.Select(each => each.Path)], cut: true);
    }

    /// <summary>Lets go of what was copied or cut, as Escape does.</summary>
    /// <remarks>
    /// Escape lets go of either, whichever was held.
    /// </remarks>
    public void Forget() => Hold([], cut: false);

    /// <summary>
    /// Why nothing can be pasted into <paramref name="folder"/>, the open folder if none is said, or
    /// null when some of what is held can be.
    /// </summary>
    /// <remarks>
    /// Not into another top-level folder, as nothing is moved into one (see <see cref="CanMove(ProjectItemViewModel, FolderViewModel)"/>);
    /// nor what was cut into the folder it is in, where it is already; nor a folder into itself. With
    /// several held, what can be pasted is, and why the first cannot is said only when none can.
    /// </remarks>
    public string? WhyNotPasted(FolderViewModel? folder = null)
    {
        if (_home.Length == 0)
        {
            return "There is no project folder";
        }

        if (_held.Count == 0)
        {
            return "Nothing is copied or cut";
        }

        string into = (folder ?? _open).Path;
        string? first = null;

        foreach (string held in _held)
        {
            if (WhyNotPasted(held, into) is not { } why)
            {
                return null;
            }

            first ??= why;
        }

        return first;
    }

    /// <summary>Why <paramref name="held"/> cannot be pasted into <paramref name="into"/>, or null when it can.</summary>
    private string? WhyNotPasted(string held, string into)
    {
        string name = NameOf(held);

        if (!File.Exists(OnDisk(held)) && !Directory.Exists(OnDisk(held)))
        {
            return $"{name} is not there any more";
        }

        if (!TopOf(held).Equals(TopOf(into), StringComparison.OrdinalIgnoreCase))
        {
            return $"{name} is in {TopOf(held)}, and nothing is put from one top-level folder into another";
        }

        if (_heldCut && FolderOf(held).Equals(into, StringComparison.OrdinalIgnoreCase))
        {
            return $"{name} is in {Where(into)} already";
        }

        return into.Equals(held, StringComparison.OrdinalIgnoreCase) || into.StartsWith(held + "/", StringComparison.OrdinalIgnoreCase)
            ? _heldCut ? $"{name} would be inside itself" : $"{name} would be copied into itself, so its copy would never end"
            : null;
    }

    /// <summary>
    /// Puts what is held into the open folder, as Ctrl+V does - Cmd+V on a Mac - and picks it: a copy
    /// of each of what was copied, or what was cut itself, which is pasted once.
    /// </summary>
    /// <returns>What happened to each, or nothing when there was nothing to paste; see <see cref="WhyNotPasted(FolderViewModel)"/>.</returns>
    /// <remarks>
    /// <para>
    /// Into the folder whose contents are shown, and all of it picked there. A copy is named as a
    /// duplicate is (see <see cref="AssetFiles.Copy"/>), and can be pasted again; what was cut is
    /// moved, with a number if its name is taken there, and is let go of once any of it has gone.
    /// What cannot go there is left where it is.
    /// </para>
    /// <para>
    /// A search ends, so what is pasted is where it can be seen.
    /// </para>
    /// </remarks>
    public IReadOnlyList<FileChange> Paste()
    {
        if (WhyNotPasted() is not null)
        {
            return [];
        }

        string into = _open.Path;
        Search = string.Empty;

        List<FileChange> changes = [];
        foreach (string held in _held.Where(held => WhyNotPasted(held, into) is null).ToList())
        {
            string name = NameOf(held);

            if (_heldCut)
            {
                string? why = AssetFiles.Move(_home, held, into, out string moved, numbered: true);
                string said = why is null
                    ? $"moved {name} into {Where(into)}{As(moved, name)}"
                    : $"{name} was not moved into {Where(into)}: {why}";

                changes.Add(new FileChange(FileChangeKind.Moved, held, moved, said, why is null));
                continue;
            }

            string? whyNot = AssetFiles.Copy(_home, held, into, Scripts, out string copied, out IReadOnlyList<string> notes);
            string saidCopy = whyNot is null
                ? $"pasted a copy of {name} into {Where(into)}{As(copied, name)}"
                : $"{name} was not pasted into {Where(into)}: {whyNot}";

            changes.Add(new FileChange(FileChangeKind.Copied, held, copied, saidCopy, whyNot is null) { Notes = notes });
        }

        if (_heldCut && changes.Any(change => change.Done))
        {
            Hold([], cut: false);
        }

        return Finish(changes, [.. changes.Where(change => change.Done).Select(change => change.To)]);

        static string As(string path, string was) => NameOf(path) is var now && now != was ? $" as {now}" : string.Empty;
    }

    /// <summary>Holds <paramref name="paths"/> for a paste, or nothing; true when anything is held.</summary>
    private bool Hold(IReadOnlyList<string> paths, bool cut)
    {
        bool changed = !paths.SequenceEqual(_held, StringComparer.Ordinal) || (paths.Count > 0 && cut) != _heldCut;
        (_held, _heldCut) = (paths, paths.Count > 0 && cut);

        if (changed)
        {
            Notify(nameof(Held));
            Notify(nameof(HeldIsCut));
        }

        return paths.Count > 0;
    }

    /// <summary>Why <paramref name="items"/> cannot be held or duplicated, as <paramref name="done"/> says: nothing, or a top-level folder among them.</summary>
    /// <remarks>
    /// A top-level folder is the project's, as it is not renamed or deleted here, and is left out
    /// of what is copied or cut.
    /// </remarks>
    private string? WhyNotHeld(IReadOnlyList<ProjectItemViewModel> items, string done) =>
        _home.Length == 0 ? "There is no project folder"
        : items.Count == 0 ? "Nothing is picked"
        : items.FirstOrDefault(item => item is FolderViewModel { Depth: < 2 }) is { } top ? $"{top.Name} is a top-level folder of the project, which is not {done} here"
        : null;

    /// <summary>
    /// After the disk has changed: reads the project again, keeps the open folder and the tree's
    /// open folders where the change put them, picks <paramref name="pick"/>, and says so.
    /// </summary>
    private FileChange Finish(FileChange change, string? pick) => Finish([change], pick is { Length: > 0 } ? [pick] : null)[0];

    /// <summary>
    /// After the disk has changed, for each of <paramref name="changes"/> in turn: reads the project
    /// again, keeps the open folder and the tree's open folders where the changes put them, picks
    /// <paramref name="picks"/> when there are any, and says each.
    /// </summary>
    /// <remarks>What is held for a paste follows the changes too, and a delete lets go of it.</remarks>
    private IReadOnlyList<FileChange> Finish(IReadOnlyList<FileChange> changes, IReadOnlyList<string>? picks)
    {
        List<FileChange> done = [.. changes.Where(change => change.Done)];
        foreach (FileChange change in done)
        {
            FollowClass(change);
        }

        if (done.Count > 0)
        {
            if (_held.Count > 0)
            {
                List<string> held = [.. _held.Select(path => Follow(done, path)).OfType<string>()];
                Hold(held, _heldCut);
            }

            HashSet<string> expanded = [];
            Remember(_tree, expanded);
            string? open = Follow(done, _open.Path);

            Rescan();

            foreach (string path in expanded)
            {
                if (Follow(done, path) is { } now && FolderAt(now) is { } folder)
                {
                    folder.IsExpanded = true;
                }
            }

            if (open is not null && FolderAt(open) is { } followed && !ReferenceEquals(followed, _open))
            {
                for (FolderViewModel? above = followed.Parent; above is not null; above = above.Parent)
                {
                    above.IsExpanded = true;
                }

                Set(ref _open, followed, nameof(Open));
                Refill();
            }

            if (picks is { Count: > 0 })
            {
                Pick([.. picks.Select(At).OfType<ProjectItemViewModel>()], picks[^1]);
            }
        }

        foreach (FileChange change in changes)
        {
            Changed?.Invoke(change);
        }

        return changes;
    }

    /// <summary>Where <paramref name="path"/> is after each of <paramref name="changes"/> in turn, or null once one deleted it.</summary>
    private static string? Follow(IEnumerable<FileChange> changes, string path)
    {
        string? now = path;
        foreach (FileChange change in changes)
        {
            if (now is null)
            {
                break;
            }

            now = change.Follow(now);
        }

        return now;
    }

    /// <summary>The row of the same path as <paramref name="item"/> now, or null if it has gone.</summary>
    private ProjectItemViewModel? Same(ProjectItemViewModel? item) => item switch
    {
        FolderViewModel folder => FolderAt(folder.Path),
        AssetEntryViewModel file => _byPath.GetValueOrDefault(file.Path),
        _ => null,
    };

    /// <summary>How a path reads to somebody: as it is, from its top-level folder's name.</summary>
    private static string Where(string path) => path.Length > 0 ? path : "the project";

    /// <summary>The last name of a path.</summary>
    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>The folder a path is in; empty for a top-level one.</summary>
    private static string FolderOf(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    /// <summary>
    /// The folder a path's top-level folders are in, from the project's: empty for the project's own,
    /// <c>packages/acme.demo</c> for a package's.
    /// </summary>
    private static string BaseOf(string path)
    {
        const string Packages = GamePackages.FolderName + "/";
        if (!path.StartsWith(Packages, StringComparison.Ordinal))
        {
            return string.Empty;
        }

        int end = path.IndexOf('/', Packages.Length);
        return end > Packages.Length ? path[..end] : string.Empty;
    }

    /// <summary>The package a path is in, by id, from its <see cref="BaseOf"/>; null for the project's own.</summary>
    private static string? PackageOf(string path) => BaseOf(path) is { Length: > 0 } at ? at[(GamePackages.FolderName.Length + 1)..] : null;

    /// <summary>
    /// The folder at a path from the project's folder, the panel switched to the package it is in, or
    /// back to the project's, first; null where the tree has none there.
    /// </summary>
    private FolderViewModel? ShownFolderOf(string path)
    {
        Show(PackageOf(path));
        return FolderAt(path);
    }

    /// <summary>
    /// The namespace a script made at <paramref name="path"/> is written in: its package's, as the
    /// package's manifest says, for a path in a package, and the game's, as <see cref="Scripts"/>
    /// says, for any other.
    /// </summary>
    /// <param name="path">A path from the project's folder: <c>packages/acme.demo/scripts</c>.</param>
    public string NamespaceOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return PackageOf(path) is { } id && _packages.FirstOrDefault(package => package.Manifest.Id == id) is { } package
            ? package.Manifest.Namespace
            : Scripts?.Namespace() ?? string.Empty;
    }

    /// <summary>The scripts folder of the game or the package a path is in: <c>scripts</c>, or <c>packages/acme.demo/scripts</c>.</summary>
    private string ScriptsFolderOf(string path)
    {
        string folder = Scripts?.Folder ?? "scripts";
        return BaseOf(path) is { Length: > 0 } at ? $"{at}/{folder}" : folder;
    }

    /// <summary>The folder the panel shows the top-level folders of, from the project's: its own, or the package's it shows.</summary>
    private string ShownBase => _showing is null ? string.Empty : $"{GamePackages.FolderName}/{_showing}";

    /// <summary>
    /// The top-level folder a path is in, whole: its first name, <c>assets</c>, or a package's
    /// after its folder, <c>packages/acme.demo/assets</c>. Two paths in the same one are in the same
    /// project's or package's folder of that kind.
    /// </summary>
    private static string TopOf(string path)
    {
        string at = BaseOf(path);
        string inside = at.Length == 0 ? path : path[(at.Length + 1)..];
        int slash = inside.IndexOf('/');
        string top = slash < 0 ? inside : inside[..slash];
        return at.Length == 0 ? top : $"{at}/{top}";
    }

    /// <summary>The name of the top-level folder a path is in, the project's or its package's: <c>assets</c>, <c>shaders</c>, <c>scripts</c>.</summary>
    private static string KindOf(string path) => Path.GetFileName(TopOf(path));

    /// <summary>
    /// Where a path is under the asset root as the engine names it - under a package's <c>assets</c>
    /// after its id, <c>acme.demo://models/rock.glb</c> - or null for one in another top-level folder.
    /// </summary>
    /// <param name="path">Where it is from the project's folder, as a <see cref="FileChange"/> says: <c>assets/models/rock.glb</c>.</param>
    public string? AssetPathOf(string path)
    {
        string at = BaseOf(path);
        string top = at.Length == 0 ? _assets : $"{at}/{GameAssetsFolder}";
        if (top.Length == 0 || path.Length <= top.Length || path[top.Length] != '/' || !path.StartsWith(top, StringComparison.Ordinal))
        {
            return null;
        }

        return PackagePath.Join(PackageOf(path), path[(top.Length + 1)..]);
    }

    /// <summary>Where the file the engine names by <paramref name="assetPath"/> is from the project's folder: the other way from <see cref="AssetPathOf(string)"/>.</summary>
    private string ItemPathOf(string assetPath)
    {
        (string? package, string inside) = PackagePath.Split(assetPath);
        return package is null ? $"{_assets}/{inside}" : $"{GamePackages.FolderName}/{package}/{GameAssetsFolder}/{inside}";
    }

    /// <summary>What a package's assets folder is called, as a game's own is.</summary>
    private const string GameAssetsFolder = "assets";

    /// <summary>The game's own files first, then each package's, each by its path.</summary>
    private static readonly Comparer<string> GameFirst = Comparer<string>.Create((a, b) =>
        (PackagePath.Split(a).Package is not null).CompareTo(PackagePath.Split(b).Package is not null) is var packaged and not 0
            ? packaged
            : StringComparer.OrdinalIgnoreCase.Compare(a, b));

    /// <summary>Where a path from the project's folder is on the disk, whole.</summary>
    private string OnDisk(string path) => Path.Combine(_home, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>What a file of the project says, by its path in it; null for one that cannot be read.</summary>
    private string? ReadText(string path)
    {
        try
        {
            return File.ReadAllText(OnDisk(path));
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gives a UI document a change named anew the class its new name gives: a copy always, as two
    /// documents of one class are a build that fails, and one renamed where its class was its old
    /// name's rather than one somebody chose.
    /// </summary>
    private void FollowClass(FileChange change)
    {
        switch (change.Kind)
        {
            case FileChangeKind.Renamed when UiDocumentFiles.Is(change.To):
                Reclass(change.To, current => UiDocumentFiles.ClassOnRename(change.From, change.To, current));
                FollowSheet(change);
                break;
            case FileChangeKind.Copied when UiDocumentFiles.Is(change.To):
                Reclass(change.To, _ => UiDocumentFiles.ClassFor(change.To));
                break;
        }
    }

    /// <summary>
    /// Makes the sheet of a new UI document at <paramref name="path"/>, beside it and of its name,
    /// and has the document named by it in place of holding its own look; one that cannot be made
    /// leaves the document as it was made, its look its own.
    /// </summary>
    private void Restyle(string path)
    {
        string named = NameOf(path);
        string stem = named[..^UiDocumentFiles.Extension.Length];
        if (AssetFiles.MakeFile(_home, FolderOf(path), stem, StyleSheetFiles.Extension, StyleSheetFiles.Starter(), out string sheet) is not null
            || AssetPathOf(path) is not { } document
            || AssetPathOf(sheet) is not { } styled)
        {
            return;
        }

        try
        {
            string text = UiDocumentFiles.New(document, styled);
            File.WriteAllText(OnDisk(path), UiDocumentFiles.WithClass(text, UiDocumentFiles.ClassFor(path)) ?? text);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The document keeps its own look, and the sheet is there to name.
        }
    }

    /// <summary>
    /// The sheet beside a UI document renamed, of its old name, renamed with it where the document
    /// names it - the sheet it was made with - and named where it is now.
    /// </summary>
    private void FollowSheet(FileChange change)
    {
        string from = StyleSheetFiles.BesideDocument(change.From);
        string to = StyleSheetFiles.BesideDocument(change.To);
        if (AssetPathOf(from) is not { } was || AssetPathOf(to) is not { } now
            || !File.Exists(OnDisk(from)) || File.Exists(OnDisk(to)))
        {
            return;
        }

        try
        {
            string text = File.ReadAllText(OnDisk(change.To));
            IReadOnlyList<UiSheetReference> sheets = UiDocumentFiles.SheetsIn(text);
            if (!sheets.Any(sheet => sheet.Path == was) || AssetFiles.Rename(_home, from, NameOf(to), out _) is not null)
            {
                return;
            }

            List<UiSheetReference> renamed = [.. sheets.Select(sheet => sheet.Path == was ? sheet with { Path = now } : sheet)];
            if (UiDocumentFiles.WithSheets(text, renamed) is { } written)
            {
                File.WriteAllText(OnDisk(change.To), written);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The sheet keeps its name, and the document finds it there by its identity.
        }
    }

    /// <summary>Names the class of the UI document at <paramref name="path"/> as <paramref name="name"/> says from the one it names now.</summary>
    private void Reclass(string path, Func<string?, string> name)
    {
        string file = OnDisk(path);
        try
        {
            string text = File.ReadAllText(file);
            if (UiDocumentFiles.WithClass(text, name(UiDocumentFiles.ClassIn(text))) is { } named)
            {
                File.WriteAllText(file, named);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A document that cannot be read or written keeps its class, which the build says of
            // where it is another's.
        }
    }

    /// <summary>What a file under the asset root says now, by its path there; null where it cannot be read.</summary>
    private string? ReadAsset(string path)
    {
        try
        {
            return File.ReadAllText(OnDisk(ItemPathOf(path)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What is in a folder, however deep, in words: "It holds 3 files and 1 folder."</summary>
    private static string Inside(FolderViewModel folder)
    {
        (int files, int folders) = Count(folder);
        return (files, folders) switch
        {
            (0, 0) => "It is empty.",
            (_, 0) => $"It holds {Plural(files, "file")}.",
            (0, _) => $"It holds {Plural(folders, "folder")}.",
            _ => $"It holds {Plural(files, "file")} and {Plural(folders, "folder")}.",
        };

        static (int Files, int Folders) Count(FolderViewModel at)
        {
            (int files, int folders) = (at.Files.Count, at.Folders.Count);
            foreach (FolderViewModel inner in at.Folders)
            {
                (int innerFiles, int innerFolders) = Count(inner);
                files += innerFiles;
                folders += innerFolders;
            }

            return (files, folders);
        }

        static string Plural(int count, string what) => count == 1 ? $"1 {what}" : $"{count:N0} {what}s";
    }

    /// <summary>
    /// The top-level folders, in order, and the files and folders in them, from the project's
    /// folder and sorted: the asset root always, and each folder beside it that is there. One that
    /// cannot be read has nothing in it.
    /// </summary>
    private (List<string> Tops, List<string> Files, List<string> Folders) Read()
    {
        List<string> tops = [];
        List<string> found = [];
        List<string> folders = [];

        if (_home.Length == 0)
        {
            return (tops, found, folders);
        }

        tops.Add(_assets);
        foreach (string name in _beside)
        {
            if (!tops.Contains(name, StringComparer.OrdinalIgnoreCase) && Shown(name))
            {
                tops.Add(name);
            }
        }

        // And each package's, a game's only: its assets and what is beside them, as the project's,
        // each read whichever the panel shows, so what lists a project's files lists its packages'.
        // A folder that is not a package, said once, until it is one or is gone.
        List<string> refused = [];
        _packages = _beside.Count > 0 ? GamePackages.In(_home, refused.Add) : [];
        foreach (string why in refused.Where(why => !_refused.Contains(why)))
        {
            Log.Write(LogSeverity.Warning, "packages", why);
        }

        _refused = [.. refused];
        foreach (InstalledPackage package in _packages)
        {
            foreach (string name in (string[])[GameAssetsFolder, .. _beside, PackageFiles.Native])
            {
                string top = $"{GamePackages.FolderName}/{package.Manifest.Id}/{name}";
                if (Shown(top))
                {
                    tops.Add(top);
                }
            }
        }

        foreach (string top in tops)
        {
            string root = Path.Combine(_home, top);
            List<string> files = [];
            List<string> inner = [top];

            try
            {
                foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    // A sidecar is not an asset. It is what an asset is *called*, which is the asset
                    // database's business - listing them would double the length of every folder with
                    // rows nobody can do anything with.
                    if (Path.GetExtension(file).Equals(AssetDatabase.Sidecar, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    files.Add(From(top, root, file));
                }

                foreach (string folder in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories))
                {
                    inner.Add(From(top, root, folder));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                files.Clear();
                inner = [top];
            }

            found.AddRange(files);
            folders.AddRange(inner);
        }

        found.Sort(StringComparer.OrdinalIgnoreCase);
        folders.Sort(StringComparer.OrdinalIgnoreCase);
        return (tops, found, folders);

        static string From(string top, string root, string path) =>
            $"{top}/{Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')}";

        // A top-level folder on the disk; a rust folder only with a file in it, as most games have
        // no Rust, and the Create menu's Rust Crate makes one that has; a package's native folder so
        // too, which its build fills.
        bool Shown(string top)
        {
            string folder = OnDisk(top);
            if (!Directory.Exists(folder))
            {
                return false;
            }

            if (top.Split('/')[^1] is not (PackageFiles.Rust or PackageFiles.Native))
            {
                return true;
            }

            try
            {
                return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>Brings the rows up to date with what the engine has said, by where each asset is under the asset root. Interface thread.</summary>
    public void Apply(IReadOnlyDictionary<string, AssetStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);

        if (_assets.Length == 0)
        {
            return;
        }

        foreach ((string path, AssetStatus status) in statuses)
        {
            if (_byPath.TryGetValue(ItemPathOf(path), out AssetEntryViewModel? entry))
            {
                entry.Status = status;
            }
        }
    }

    /// <summary>
    /// Does with a file what activating its row does: asks for a prefab or a model to be opened on its
    /// own, or a scene, a UI document, a script, a shader, a style sheet or a crate's Rust, or an image or
    /// a sound in the system's program for it.
    /// </summary>
    /// <param name="entry">The row to act on, or null to do nothing.</param>
    public void RequestAction(AssetEntryViewModel? entry)
    {
        switch (entry)
        {
            case { IsUiDocument: true, AssetPath: { } document }:
                DocumentRequested?.Invoke(document);
                break;
            case { IsStringTable: true, AssetPath: { } table }:
                StringTableRequested?.Invoke(table);
                break;
            case { IsScript: true } or { IsShader: true } or { IsStyleSheet: true, AssetPath: not null } or { IsRust: true } or { IsWebScript: true } or { OpensOutside: true }:
                OpenRequested?.Invoke(OnDisk(entry.Path));
                break;
            case { Instanceable: true, AssetPath: { } prefab }:
                PrefabRequested?.Invoke(prefab, entry.Flavor == AssetFlavor.Model);
                break;
            case { IsScene: true, AssetPath: not null }:
                SceneRequested?.Invoke(OnDisk(entry.Path));
                break;
        }
    }

    /// <summary>
    /// Builds the tree from the folders on disk and the files in them, keeping what was open.
    /// </summary>
    /// <param name="tops">The top-level folders, in the order the tree shows them.</param>
    /// <param name="paths">Every folder, the top-level ones too.</param>
    private void Grow(List<string> tops, List<string> paths)
    {
        HashSet<string> expanded = [];
        Remember(_tree, expanded);
        HashSet<string> known = [.. _tree.Folders.Select(top => top.Path)];
        string open = _open.Path;

        // The project's top-level folders, or the package's shown: the tree is those alone, its
        // root the folder they are in.
        string shown = ShownBase;
        bool Shown(string path) => BaseOf(path) == shown;
        var tree = new FolderViewModel(shown, ShowingName, null) { IsExpanded = true };
        var byPath = new Dictionary<string, FolderViewModel>(StringComparer.Ordinal) { [shown] = tree };

        // The top-level folders first and in their own order, the assets before what is beside
        // them; open when they are new, and as they were left when they are not.
        foreach (string top in tops.Where(Shown))
        {
            Place(top, byPath).IsExpanded = !known.Contains(top) || expanded.Contains(top);
        }

        // A folder that holds a file is on the disk even if the enumeration of folders failed
        // part way, so both lists make folders.
        foreach (string path in paths.Concat(_entries.Select(entry => entry.Folder)).Where(Shown))
        {
            Place(path, byPath);
        }

        foreach (AssetEntryViewModel entry in _entries.Where(entry => Shown(entry.Path)))
        {
            byPath[entry.Folder].Add(entry);
        }

        foreach (FolderViewModel folder in byPath.Values)
        {
            if (folder.Parent is null)
            {
                continue;
            }

            folder.Sort();
            if (!folder.IsTop && expanded.Contains(folder.Path))
            {
                folder.IsExpanded = true;
            }
        }

        _tree = tree;
        Notify(nameof(Tops));

        // A folder that has gone is left for the nearest one above it that is still there, and
        // for the assets when that is none - those shown, for a folder of the project's or of a
        // package's not shown now.
        while (open.Length > 0 && !byPath.ContainsKey(open))
        {
            int slash = open.LastIndexOf('/');
            open = slash < 0 ? string.Empty : open[..slash];
        }

        if (open == shown || !byPath.ContainsKey(open))
        {
            open = tree.Folders.Count > 0 ? tree.Folders[0].Path : shown;
        }

        _open = byPath[open];
        Notify(nameof(Open));
        Refill();
    }

    /// <summary>The folder at a path, made along with every folder above it if it is not there yet.</summary>
    private static FolderViewModel Place(string path, Dictionary<string, FolderViewModel> byPath)
    {
        if (byPath.TryGetValue(path, out FolderViewModel? known))
        {
            return known;
        }

        int slash = path.LastIndexOf('/');
        FolderViewModel parent = Place(slash < 0 ? string.Empty : path[..slash], byPath);
        var folder = new FolderViewModel(path, path[(slash + 1)..], parent);
        parent.Add(folder);
        byPath[path] = folder;
        return folder;
    }

    /// <summary>The paths of the folders open in the tree under <paramref name="folder"/>.</summary>
    private static void Remember(FolderViewModel folder, HashSet<string> expanded)
    {
        if (folder.IsExpanded)
        {
            expanded.Add(folder.Path);
        }

        foreach (FolderViewModel inner in folder.Folders)
        {
            Remember(inner, expanded);
        }
    }

    /// <summary>The slice items shown so far, by their paths, kept so what is picked of them stays picked as the contents are worked out again.</summary>
    private readonly Dictionary<string, SliceEntryViewModel> _sliceItems = new(StringComparer.Ordinal);

    /// <summary>A file, and its slices after it where it is an image opened in the panel.</summary>
    private IEnumerable<ProjectItemViewModel> Unfolded(AssetEntryViewModel file)
    {
        yield return file;
        if (!IsUnfolded(file))
        {
            yield break;
        }

        foreach (Abyss.Core.SpriteSlice slice in SlicesOf(file))
        {
            string path = $"{file.Path}#{slice.IdText}";
            if (!_sliceItems.TryGetValue(path, out SliceEntryViewModel? item) || item.Slice != slice || !ReferenceEquals(item.Image, file))
            {
                item = new SliceEntryViewModel(file, slice);
                _sliceItems[path] = item;
            }

            yield return item;
        }

        foreach (ModelPartViewModel part in PartsOf(file))
        {
            yield return part;
        }
    }

    /// <summary>The model parts shown so far, by their paths, kept so what is picked of them stays picked as the contents are worked out again.</summary>
    private readonly Dictionary<string, ModelPartViewModel> _partItems = new(StringComparer.Ordinal);

    /// <summary>Each model's parts as its import last said them, by its path, with the import's version they were read at.</summary>
    private readonly Dictionary<string, (int Version, IReadOnlyList<ModelPartViewModel> Parts)> _parts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What a model's file holds, as its import says: each mesh, a primitive each, each material,
    /// each clip, and its skeleton where it has clips or a skin; none for anything but a model, or
    /// one not imported yet. Read again only when the model is imported again.
    /// </summary>
    /// <param name="file">The file.</param>
    public IReadOnlyList<ModelPartViewModel> PartsOf(AssetEntryViewModel file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file is not { Flavor: AssetFlavor.Model, AssetPath: { } path } || Models is not { } models)
        {
            return [];
        }

        int version = models.VersionOf(path);
        if (_parts.TryGetValue(path, out (int Version, IReadOnlyList<ModelPartViewModel> Parts) known) && known.Version == version && known.Parts.All(part => ReferenceEquals(part.Model, file)))
        {
            return known.Parts;
        }

        // Asked of every model's tile as it is drawn, so one not imported yet is not looked for again
        // until its import lands, which changes its version.
        if (models.DescriptionOf(path) is not { } described)
        {
            _parts[path] = (version, []);
            return [];
        }

        List<ModelPartViewModel> parts = [];
        foreach (Abyss.Core.Scenes.ModelMesh mesh in described.Meshes)
        {
            foreach (Abyss.Core.Scenes.ModelPrimitive primitive in mesh.Primitives)
            {
                // A mesh of several primitives names each by its material too, as the Mesh slot does.
                parts.Add(new ModelPartViewModel(file, ModelPartKind.Mesh, primitive.Label, mesh.Primitives.Count > 1 ? primitive.Name : mesh.Name ?? primitive.Name));
            }
        }

        parts.AddRange(described.Materials.Select(material => new ModelPartViewModel(file, ModelPartKind.Material, material.Label, material.Name ?? material.Label)));
        parts.AddRange(described.Clips.Select(clip => new ModelPartViewModel(file, ModelPartKind.Clip, clip.Name, clip.Name)));
        if (described.Animated)
        {
            parts.Add(new ModelPartViewModel(file, ModelPartKind.Skeleton, string.Empty, "Skeleton"));
        }

        foreach (ModelPartViewModel part in parts)
        {
            _partItems[part.Path] = part;
        }

        _parts[path] = (version, parts);
        return parts;
    }

    /// <summary>Whether a file opens in the Project panel to show what it holds beside it: an image cut into slices, or a model with parts.</summary>
    /// <param name="file">The file.</param>
    public bool CanUnfold(AssetEntryViewModel file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return SlicesOf(file).Count > 0 || PartsOf(file).Count > 0;
    }

    /// <summary>The model a part is of, as its Inspector shows it, the part picked in it: a clip on its timeline, or the part's own section.</summary>
    private InspectedFileViewModel? Inspect(ModelPartViewModel part)
    {
        InspectedFileViewModel? inspected = Inspect(part.Model);
        if (inspected is ImportViewModel import)
        {
            import.Focus(part.Kind, part.Key);
        }

        return inspected;
    }

    /// <summary>Works out what the right side shows, after the folder or the search changed.</summary>
    private void Refill()
    {
        _contents = Searching
            ? [.. _entries.Where(entry => _query.MatchesLabel(entry.Name) && _query.MatchesCarried(entry.Kinds))]
            : [.. _open.Folders, .. _open.Files.SelectMany(Unfolded)];

        Notify(nameof(Contents));
        Notify(nameof(Found));
        Notify(nameof(Empty));
    }

    private void NotifyPicked()
    {
        Notify(nameof(Picked));
        Notify(nameof(PickedItems));
        Notify(nameof(PickedCount));
        Notify(nameof(Selected));
        Notify(nameof(ActionName));
        Notify(nameof(CanAct));
        Notify(nameof(WhyNotActed));
    }

    /// <summary>
    /// What the inspector shows of what is picked: a file alone, as <see cref="Inspect(AssetEntryViewModel)"/>
    /// has it; several images and nothing else, their import settings edited together (see
    /// <see cref="ImportsViewModel"/>), and several models so (see <see cref="ModelImportsViewModel"/>); several of anything else, how many of each kind, to narrow
    /// them by (see <see cref="PickedItemsViewModel"/>); and nothing for a folder alone, or nothing
    /// picked.
    /// </summary>
    private InspectedFileViewModel? Inspect() => _picks switch
    {
        [AssetEntryViewModel file] => Inspect(file),
        [SliceEntryViewModel slice] => Inspect(slice.Image),
        [ModelPartViewModel part] => Inspect(part),
        [FolderViewModel folder] when _database.Root.Length > 0 && AssetPathOf(folder.Path) is { } asset => new FolderInspectionViewModel(_database, folder.Path, asset, _home),
        [] or [FolderViewModel] => null,
        _ when PickedFiles(AssetFlavor.Image) is { } images => new ImportsViewModel(images),
        _ when PickedFiles(AssetFlavor.Model) is { } models => new ModelImportsViewModel(models),
        _ => new PickedItemsViewModel([.. _picks], items => Pick(items, items[^1].Path)),
    };

    /// <summary>Each file picked, by a view model of its import settings, where every pick is an image, or every one a model, under the asset root, as <paramref name="flavor"/> says; otherwise null.</summary>
    private List<ImportViewModel>? PickedFiles(AssetFlavor flavor)
    {
        if (_database.Root.Length == 0 || _picks.Count < 2)
        {
            return null;
        }

        List<ImportViewModel> files = [];
        foreach (ProjectItemViewModel pick in _picks)
        {
            if (pick is not AssetEntryViewModel { AssetPath: { } asset } entry || entry.Flavor != flavor)
            {
                return null;
            }

            files.Add(new ImportViewModel(_database, asset, flavor, Textures, Models) { EventTypes = () => EventTypes, CurveFields = () => CurveFields, ModelFiles = () => ModelFiles, ClipsRenamed = (model, renamed) => ClipsRenamed?.Invoke(model, renamed) });
        }

        return files;
    }

    /// <summary>
    /// Told the settings a sound clip's inspector applied, by the clip's path under the asset root:
    /// for the editor to have the world play it with them.
    /// </summary>
    public Action<string, AudioSettings>? AudioApplied { get; set; }

    /// <summary>
    /// Told an edit a clip file's inspector made, its Samples or its Loop, for the editor to write and
    /// keep for an undo.
    /// </summary>
    public Action<Change>? ClipEdited { get; set; }

    /// <summary>Told a clip file double-clicked, by its path under the asset root: for the Animation window to open it.</summary>
    public event Action<string>? ClipOpened;

    /// <summary>The game's animation events, as the world last described them: what a clip's timeline offers.</summary>
    public IReadOnlyList<AnimationEventType> EventTypes { get; set; } = [];

    /// <summary>The fields a clip's curve can write, as the world last listed them: <c>Component.Field</c>.</summary>
    public IReadOnlyList<string> CurveFields { get; set; } = [];

    /// <summary>The game's turns, as the world last listed them: <c>Component.Field</c>, each keyed by the angles of <see cref="CurveFields"/>.</summary>
    public IReadOnlyList<string> CurveTurns { get; set; } = [];

    /// <summary>
    /// What the inspector shows of a file: a script, wherever it is, or what an asset says about how
    /// it should be read, if there is a project behind it.
    /// </summary>
    /// <remarks>
    /// A fresh view model per selection rather than one that is pushed at: half-made edits belong
    /// to the file they were made against, and carrying them to the next row somebody clicks would
    /// be a way to write settings into the wrong sidecar. Any other file outside the asset root has
    /// no sidecar, and nothing to say.
    /// </remarks>
    private InspectedFileViewModel? Inspect(AssetEntryViewModel entry)
    {
        // Its settings left not applied are kept while it is picked again by something of its own - a
        // slice, a part - or by itself, as it is the file they are of still.
        if (_inspected is ImportViewModel { Changed: true } shown && entry.AssetPath is { } again && string.Equals(shown.Path, again, StringComparison.Ordinal))
        {
            shown.Unfocus();
            return shown;
        }

        InspectedFileViewModel? inspected = entry switch
        {
            { IsScript: true } script => new ScriptViewModel(script.Path, OnDisk(script.Path), Reading, RequestOpen, package: PackageOf(script.Path) is null ? null : NamespaceOf(script.Path) + ".dll"),
            { IsShader: true } shader => new ShaderViewModel(shader.Path, InShaders(shader.Path), OnDisk(shader.Path), Variants, RequestOpen),
            { IsMaterial: true, AssetPath: { } material } => new MaterialFileViewModel(entry.Path, material, () => Shaders, ReadAsset, IdentityOf, PackageNameOf),
            { IsAudio: true, AssetPath: { } clip } when _database.Root.Length > 0 => new AudioClipViewModel(_database, entry.Path, clip, AudioApplied, Clips),
            { IsController: true, AssetPath: { } controller } => new ControllerFileViewModel(controller, OnDisk(entry.Path)),
            { IsAnimationClip: true, AssetPath: { } clip } => new AnimationClipFileViewModel(clip, OnDisk(entry.Path), change => ClipEdited?.Invoke(change)),
            { IsUiDocument: true, AssetPath: { } document } => new UiDocumentFileViewModel(entry.Path, document, OnDisk(entry.Path), _home, Scripts, RequestOpen, ScriptMade, ScriptsFolderOf(entry.Path), PackageOf(entry.Path) is null ? null : NamespaceOf(entry.Path))
            {
                SheetChoices = () => StyleSheets,
                IdOf = IdentityOf,
                Edited = change => DocumentEdited?.Invoke(change),
                IsOpen = () => OpenDocument == document,
            },
            { IsStyleSheet: true, AssetPath: not null } sheet => new ScriptViewModel(sheet.Path, OnDisk(sheet.Path), null, RequestOpen, "stylesheet"),
            { IsStringTable: true, AssetPath: { } table } => new ScriptViewModel(entry.Path, OnDisk(entry.Path), null, _ => StringTableRequested?.Invoke(table), "string table"),
            { IsLocalized: true, AssetPath: { } localized } when ReadText(entry.Path) is { } text => new LocalizedAssetViewModel(
                entry.Path,
                localized,
                text,
                LanguagesOf(),
                _database,
                change => LocalizedEdited?.Invoke(change)),
            { IsDataAsset: true, AssetPath: { } data } when ReadText(entry.Path) is { } text => new DataAssetFileViewModel(
                entry.Path,
                data,
                text,
                DataAssetTypeOf(text),
                IdentityOf,
                id => _database.PathOf(id),
                change => DataEdited?.Invoke(change)),
            { IsRust: true } rust => new ScriptViewModel(rust.Path, OnDisk(rust.Path), null, RequestOpen, "Rust"),
            { IsWebScript: true } web => new ScriptViewModel(web.Path, OnDisk(web.Path), null, RequestOpen, "JavaScript"),
            { IsText: true, AssetPath: { } text } when _database.Root.Length > 0 => new TextFileViewModel(_database, entry.Path, text, OnDisk(entry.Path), RequestOpen),
            { AssetPath: { } asset } when _database.Root.Length > 0 => new ImportViewModel(_database, asset, entry.Flavor, Textures, Models) { EventTypes = () => EventTypes, CurveFields = () => CurveFields, ModelFiles = () => ModelFiles, ClipsRenamed = (model, renamed) => ClipsRenamed?.Invoke(model, renamed) },
            _ => null,
        };

        // What a pack holds can be loaded by an address: an image, a model, a material, a prefab and
        // a scene, each with its row under the header; and a string table, whose group says whether
        // its strings ship or are downloaded, a language at a time.
        if (inspected is not null
            && _database.Root.Length > 0
            && entry is { AssetPath: { } held }
            && (entry.Flavor is AssetFlavor.Image or AssetFlavor.Model or AssetFlavor.Material or AssetFlavor.Prefab or AssetFlavor.Scene or AssetFlavor.Audio or AssetFlavor.Controller or AssetFlavor.AnimationClip or AssetFlavor.Localized || entry.IsStringTable))
        {
            inspected.Address = new AddressViewModel(_database, held, _home);
        }

        return inspected;
    }

    /// <summary>
    /// A shader's path in its <c>shaders</c> folder, as the engine knows it - a package's after its
    /// id, <c>acme.demo://noise.wesl</c> - from its path in the game's folder.
    /// </summary>
    /// <param name="path">The file, as the Project panel names it: from the game's folder.</param>
    public string InShaders(string path)
    {
        if (ShadersFolder is not { } shaders || !KindOf(path).Equals(shaders, StringComparison.OrdinalIgnoreCase))
        {
            return System.IO.Path.GetFileName(path);
        }

        string top = TopOf(path);
        return PackagePath.Join(PackageOf(path), path[(top.Length + 1)..]);
    }

    private void RequestOpen(string path) => OpenRequested?.Invoke(path);

    /// <summary>A script made from a UI document's Inspector: the project read again, and the making said.</summary>
    private void ScriptMade(string made) =>
        Finish(new FileChange(FileChangeKind.Made, Path.GetDirectoryName(made)?.Replace(Path.DirectorySeparatorChar, '/') ?? string.Empty, made, $"made the script {Where(made)}", true), null);
}
