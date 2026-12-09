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

    /// <summary>Whether it is a render texture, which a camera draws into and whose size the inspector edits.</summary>
    public bool IsRenderTexture => Flavor == AssetFlavor.RenderTexture;

    /// <summary>Whether it is a video, which a Video Player plays.</summary>
    public bool IsVideo => Flavor == AssetFlavor.Video;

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
    /// A file carries no components, so the hierarchy's <c>t:</c> is asked about what the file is
    /// instead, in the words this engine uses: <c>t:image</c> and <c>t:texture</c> find the images,
    /// a glTF file is a model and holds meshes. A file the engine cannot read is no kind at all, and
    /// any <c>t:</c> leaves it out.
    /// </remarks>
    public IReadOnlyList<string> Kinds => Flavor switch
    {
        AssetFlavor.Image => ["Image", "Texture"],
        AssetFlavor.Model => ["Model", "Mesh"],
        AssetFlavor.Scene => ["Scene"],
        AssetFlavor.Prefab => ["Prefab"],
        AssetFlavor.Script => ["Script"],
        AssetFlavor.Shader => ["Shader"],
        AssetFlavor.Material => ["Material"],
        AssetFlavor.Audio => ["Audio"],
        AssetFlavor.Controller => ["Controller", "AnimatorController"],
        AssetFlavor.AnimationClip => ["AnimationClip", "Animation"],
        AssetFlavor.UiDocument => ["UiDocument"],
        AssetFlavor.StyleSheet => ["StyleSheet", "Css"],
        AssetFlavor.Rust => ["Rust", "Crate"],
        AssetFlavor.NativeLibrary => ["NativeLibrary", "Plugin"],
        AssetFlavor.WebScript => ["WebScript", "JavaScript"],
        AssetFlavor.DataAsset => ["DataAsset"],
        AssetFlavor.Font => ["Font"],
        AssetFlavor.Text => ["Text"],
        AssetFlavor.StringTable => ["StringTable", "Strings"],
        AssetFlavor.Localized => ["Localized", "LocalizedAsset"],
        AssetFlavor.Video => ["Video", "VideoClip"],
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
    public bool Usable => Loadable || IsScript || IsShader || (IsController && AssetPath is not null) || (IsAnimationClip && AssetPath is not null) || (IsUiDocument && AssetPath is not null) || (IsStyleSheet && AssetPath is not null) || IsRust || IsWebScript || (IsDataAsset && AssetPath is not null) || (IsFont && AssetPath is not null) || (IsText && AssetPath is not null) || (IsStringTable && AssetPath is not null) || (IsLocalized && AssetPath is not null) || (IsVideo && AssetPath is not null);

    /// <summary>
    /// Whether there is anything to do with it from its row: open a prefab or a model on its own, a
    /// scene, a script, a shader, a controller, a clip, a UI document, a style sheet, a crate's Rust, a
    /// script of the game's page, or an image, a sound or a text file in the system's program for it.
    /// A material and a data asset are edited in the inspector, so none.
    /// </summary>
    public bool HasAction => Instanceable || (IsScene && Loadable) || IsScript || IsShader || (IsController && AssetPath is not null) || (IsAnimationClip && AssetPath is not null) || (IsUiDocument && AssetPath is not null) || (IsStyleSheet && AssetPath is not null) || (IsStringTable && AssetPath is not null) || IsRust || IsWebScript || OpensOutside;

    /// <summary>
    /// Whether it opens in the system's program for its kind, as a double-click in the file manager opens
    /// it: an image, a sound, a video or a text file of the project's, to paint, edit, watch or write it there.
    /// </summary>
    public bool OpensOutside => AssetPath is not null && Flavor is AssetFlavor.Image or AssetFlavor.Audio or AssetFlavor.Video or AssetFlavor.Text;

    /// <summary>
    /// Whether this file is a prefab that can be built inside the scene that is open - a prefab, or a
    /// model, whose prefab its import makes - by Instance in Scene or by dragging it there; its row's
    /// action opens it on its own.
    /// </summary>
    public bool Instanceable => Loadable && Flavor is AssetFlavor.Prefab or AssetFlavor.Model;

    /// <summary>What the engine has said about it, if it has been asked.</summary>
    public AssetStatus? Status
    {
        get => _status;
        internal set => _status = value;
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
