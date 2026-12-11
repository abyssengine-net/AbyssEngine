using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>What kind of asset a path names, as far as a file name can say.</summary>
public enum AssetFlavor
{
    /// <summary>Nothing the engine has a loader for.</summary>
    Unknown,

    /// <summary>A texture.</summary>
    Image,

    /// <summary>Geometry: a glTF container, which holds more than one of most things.</summary>
    Model,

    /// <summary>A prefab, which is instanced into the scene that is open.</summary>
    Prefab,

    /// <summary>A C# script, which is built into the game rather than loaded by the engine.</summary>
    Script,

    /// <summary>A shader, WESL or WGSL, which a material runs; read from the game's <c>shaders</c> folder.</summary>
    Shader,

    /// <summary>A material file, which says what shader a material runs and its values; see <see cref="MaterialFiles"/>.</summary>
    Material,

    /// <summary>A scene, which opens in place of the one that is open; see <see cref="SceneFile"/>.</summary>
    Scene,

    /// <summary>A sound clip, which a game plays; see <see cref="AudioImport"/>.</summary>
    Audio,

    /// <summary>An animator controller, which an Animator names and the Animator panel edits; see <see cref="ControllerFiles"/>.</summary>
    Controller,

    /// <summary>A clip file, which a controller's state plays and whose frames a sprite shows; see <see cref="AnimationClipFiles"/>.</summary>
    AnimationClip,

    /// <summary>A UI document, which a UI Document shows as the game plays; see <see cref="UiDocumentFiles"/>.</summary>
    UiDocument,

    /// <summary>A stylesheet, which the UI documents that name it are styled by; see <see cref="StyleSheetFiles"/>.</summary>
    StyleSheet,

    /// <summary>A crate's Rust, its code or its manifest, which the build links into the game's library; in a game's or a package's <c>rust</c>.</summary>
    Rust,

    /// <summary>A native library built for one platform, which the game's build puts beside the game for its C# to call; in a package's <c>native</c>.</summary>
    NativeLibrary,

    /// <summary>A script of the game's page, <c>.js</c>, which its <c>[JSImport]</c> methods call in a web build; in a game's <c>web</c>.</summary>
    WebScript,

    /// <summary>A data asset, <c>name.asset</c>: a struct's values of a kind code declares.</summary>
    DataAsset,

    /// <summary>A font, which a stylesheet draws text in by naming it in an <c>@font-face</c> rule; see <see cref="FontFiles"/>.</summary>
    Font,

    /// <summary>A text file, <c>.txt</c> or <c>.md</c>: a note, or a license a build writes into the game's notices; see <see cref="TextImport"/>.</summary>
    Text,

    /// <summary>A string table, <c>.strings</c>: a game's strings in each of its languages, which the Localization window edits; see <see cref="StringTable"/>.</summary>
    StringTable,

    /// <summary>A localized asset, <c>.localized</c>: an image, a sound or a font that is a file for each of a game's languages; see <see cref="LocalizedAsset"/>.</summary>
    Localized,

    /// <summary>A render texture, <c>.rtex</c>: a picture a camera draws into, which a material, a sprite or a UI image shows; see <see cref="RenderTextureFile"/>.</summary>
    RenderTexture,

    /// <summary>A video, <c>.mp4</c>, which a Video Player plays into a render texture; see <see cref="VideoFiles"/>.</summary>
    Video,

    /// <summary>A file of a kind an importer of the game's or a package's reads, <c>.fnt</c>, which is what its import makes; see <see cref="ImportsAttribute"/>.</summary>
    Imported,
}

/// <summary>What the editor knows about one asset it has asked for.</summary>
/// <param name="Id">The engine's id for it.</param>
/// <param name="State">How far along the load is.</param>
/// <param name="Complaint">Why the engine refused to start the load, if it did.</param>
public readonly record struct AssetStatus(ulong Id, AssetState State, string? Complaint = null);

/// <summary>
/// Asks the engine for files and tracks what came back.
/// </summary>
/// <remarks>
/// Shaped like <see cref="WorldInspector"/>: <see cref="Pump"/> touches a <see cref="World"/> and
/// runs on the engine thread, and everything else is a queue in and a snapshot out. A load takes
/// frames, so the snapshot holds progress as well as values. A failure (a missing or corrupt file, a
/// path outside the asset root) is a state the panel can show, not an exception, so one bad file
/// never stops a folder from opening.
/// </remarks>
public sealed class AssetShelf
{
    private readonly ConcurrentQueue<string> _wanted = new();
    private readonly Dictionary<string, AssetStatus> _known = [];
    private IReadOnlyDictionary<string, AssetStatus> _latest =
        new Dictionary<string, AssetStatus>();

    /// <summary>What is known about every asset asked for. Safe to read from any thread.</summary>
    public IReadOnlyDictionary<string, AssetStatus> Latest => Volatile.Read(ref _latest);

    /// <summary>The extensions of an image the engine imports as a texture; see <see cref="TextureImporter.Extensions"/>.</summary>
    public static IReadOnlyList<string> ImageExtensions => TextureImporter.Extensions;

    /// <summary>Whether <paramref name="path"/> names an image the engine imports as a texture; see <see cref="TextureImporter.IsImage"/>.</summary>
    public static bool IsImage(string path) => TextureImporter.IsImage(path);

    /// <summary>
    /// The platform a native library in a package's <c>native</c> folder is built for, by what the
    /// platform calls one: Windows a <c>.dll</c>, Linux a <c>.so</c>, macOS a <c>.dylib</c>; null for
    /// any other file, and for one outside a <c>native</c> folder, which nothing puts beside a game.
    /// </summary>
    public static string? PlatformOfLibrary(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string[] parts = path.Replace('\\', '/').Split('/');
        if (!parts[..^1].Contains(PackagePath.Native, StringComparer.Ordinal))
        {
            return null;
        }

        string name = parts[^1];
        return name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? "Windows"
            : name.EndsWith(".dylib", StringComparison.OrdinalIgnoreCase) ? "macOS"
            : IsSharedObject(name) ? "Linux"
            : null;

        // libbox2d.so, or with its version after it, libbox2d.so.3.1: numbers alone after the .so.
        static bool IsSharedObject(string name)
        {
            int at = name.LastIndexOf(".so", StringComparison.Ordinal);
            string after = at > 0 ? name[(at + 3)..] : "-";
            return after.Length == 0 || (after[0] == '.' && after[1..].Split('.').All(number => number.Length > 0 && number.All(char.IsAsciiDigit)));
        }
    }

    /// <summary>What kind of asset a file name names.</summary>
    /// <remarks>
    /// By extension, which is all a browser has: reading the file to find out would mean loading
    /// it, which is the thing being decided. A file the engine has no loader for is listed and
    /// marked rather than hidden.
    /// </remarks>
    public static AssetFlavor FlavorOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (IsImage(path))
        {
            return AssetFlavor.Image;
        }

        // The same document inside, told apart by what it is for: a scene is opened, and a prefab
        // is instanced into the scene that is open.
        if (path.EndsWith(SceneFile.SceneExtension, StringComparison.OrdinalIgnoreCase))
        {
            return AssetFlavor.Scene;
        }

        if (path.EndsWith(SceneFile.PrefabExtension, StringComparison.OrdinalIgnoreCase))
        {
            return AssetFlavor.Prefab;
        }

        if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            return AssetFlavor.Script;
        }

        if (ShaderFiles.Is(path))
        {
            return AssetFlavor.Shader;
        }

        if (path.EndsWith(".rs", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).Equals("Cargo.toml", StringComparison.OrdinalIgnoreCase))
        {
            return AssetFlavor.Rust;
        }

        if (path.EndsWith(".js", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase))
        {
            return AssetFlavor.WebScript;
        }

        if (PlatformOfLibrary(path) is not null)
        {
            return AssetFlavor.NativeLibrary;
        }

        if (DataAssetFile.Is(path))
        {
            return AssetFlavor.DataAsset;
        }

        if (MaterialFiles.Is(path))
        {
            return AssetFlavor.Material;
        }

        if (RenderTextureFile.Is(path))
        {
            return AssetFlavor.RenderTexture;
        }

        if (AudioImport.IsAudio(path))
        {
            return AssetFlavor.Audio;
        }

        if (VideoFiles.Is(path))
        {
            return AssetFlavor.Video;
        }

        if (ControllerFiles.Is(path))
        {
            return AssetFlavor.Controller;
        }

        if (AnimationClipFiles.Is(path))
        {
            return AssetFlavor.AnimationClip;
        }

        if (UiDocumentFiles.Is(path))
        {
            return AssetFlavor.UiDocument;
        }

        if (StyleSheetFiles.Is(path))
        {
            return AssetFlavor.StyleSheet;
        }

        if (StringTable.Is(path))
        {
            return AssetFlavor.StringTable;
        }

        if (LocalizedAsset.Is(path))
        {
            return AssetFlavor.Localized;
        }

        if (FontFiles.Is(path))
        {
            return AssetFlavor.Font;
        }

        if (TextImport.IsText(path))
        {
            return AssetFlavor.Text;
        }

        if (ModelImporter.IsModel(path))
        {
            return AssetFlavor.Model;
        }

        return ImportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()) ? AssetFlavor.Imported : AssetFlavor.Unknown;
    }

    /// <summary>
    /// The extensions, lowercase with their dots, of the files the game's and packages' importers read
    /// (<see cref="ImportsAttribute"/>): set by the editor as it learns them, one project at a time.
    /// </summary>
    public static IReadOnlySet<string> ImportedExtensions
    {
        get => Volatile.Read(ref s_imported);
        set => Volatile.Write(ref s_imported, value ?? throw new ArgumentNullException(nameof(value)));
    }

    private static IReadOnlySet<string> s_imported = new HashSet<string>();

    /// <summary>The label this panel asks for when somebody loads a model.</summary>
    /// <remarks>
    /// <b>A glTF file does not contain a mesh; it contains meshes.</b> Loading one means naming a
    /// primitive, and knowing which primitives a file has means reading it - so a browser with no
    /// outline of the file has to pick, and this picks the first. That is right for the
    /// overwhelmingly common single-mesh model and visible when it is wrong, because the label it
    /// asked for is what the row reports.
    /// </remarks>
    public static string FirstPrimitive(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return $"{path}#Mesh0/Primitive0";
    }

    /// <summary>Asks for a file, from any thread.</summary>
    /// <remarks>
    /// Queued rather than loaded, because loading needs the world and the world is somewhere else.
    /// Asking twice is harmless: the engine answers with the same id both times.
    /// </remarks>
    public void Want(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _wanted.Enqueue(path);
    }

    /// <summary>Starts what has been asked for and re-reads what is in flight. Engine thread.</summary>
    /// <returns>The snapshot, which is also published as <see cref="Latest"/>.</returns>
    public IReadOnlyDictionary<string, AssetStatus> Pump(World world)
    {
        ArgumentNullException.ThrowIfNull(world);

        while (_wanted.TryDequeue(out string? path))
        {
            if (_known.ContainsKey(path))
            {
                continue;
            }

            try
            {
                _known[path] = FlavorOf(path) switch
                {
                    AssetFlavor.Image =>
                        new AssetStatus(world.LoadImage(path).Value, AssetState.Loading),
                    AssetFlavor.Model =>
                        new AssetStatus(
                            world.LoadMesh(FirstPrimitive(path)).Value,
                            AssetState.Loading),

                    // Read at once, so a file that says what cannot be is said at once too.
                    AssetFlavor.Material =>
                        new AssetStatus(world.LoadMaterial(path).Value, AssetState.Loaded),
                    AssetFlavor.Audio =>
                        new AssetStatus(world.LoadAudioClip(path).Value, AssetState.Loading),

                    // Made at once as its file says, empty until a camera draws into it.
                    AssetFlavor.RenderTexture =>
                        new AssetStatus(world.LoadImage(path).Value, AssetState.Loaded),
                    _ => new AssetStatus(
                        Assets.None,
                        AssetState.Failed,
                        "the engine has no loader for this kind of file"),
                };
            }
            catch (AbyssException error)
            {
                // A path outside the asset root, or assets not enabled. Recorded rather than
                // thrown: the panel showing it is the right place for this to end up.
                _known[path] = new AssetStatus(Assets.None, AssetState.Failed, error.Message);
            }
        }

        // Only what is still moving. A loaded or failed asset has nowhere left to go, and asking
        // the engine about every file in a project every tenth of a second would be the kind of
        // cost that only shows up on somebody else's machine.
        foreach (string path in _known.Keys.ToArray())
        {
            AssetStatus status = _known[path];
            if (status.State is AssetState.Loaded or AssetState.Failed || status.Id == Assets.None)
            {
                continue;
            }

            _known[path] = status with
            {
                State = FlavorOf(path) == AssetFlavor.Model
                    ? world.StateOf(new MeshId(status.Id))
                    : world.StateOf(new ImageId(status.Id)),
            };
        }

        var snapshot = new Dictionary<string, AssetStatus>(_known);
        Volatile.Write(ref _latest, snapshot);
        return snapshot;
    }
}
