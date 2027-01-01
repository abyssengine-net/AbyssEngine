using Abyss.Core;
using Abyss.Core.Scenes;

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

/// <summary>What kind of asset a file in the project is, by its name.</summary>
public static class AssetShelf
{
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
}
