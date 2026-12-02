using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The project's textures as a game built for one platform ships them, where that differs from what
/// the editor draws: every one for Android, whose GPUs sample ASTC and no BC format, a model's too;
/// and on a desktop or the web each whose platform's tab overrides its Default's Max Size or
/// Compression. Imported as the game is built, those not current yet, into the platform's own cache
/// folder beside the editor's - <c>cache/android</c> - where they stay for the next build.
/// </summary>
/// <remarks>
/// Any thread, as many imports at once as the build runs: each texture is a function of its own
/// files, and only the record of what was made is shared, written one at a time.
/// </remarks>
public sealed class PlatformTextures
{
    private readonly TextureCache _cache = new();
    private readonly Lock _gate = new();

    /// <param name="platform">The platform the textures are imported for.</param>
    public PlatformTextures(TexturePlatform platform)
    {
        Platform = platform;
    }

    /// <summary>The platform the textures are imported for.</summary>
    public TexturePlatform Platform { get; }

    /// <summary>Its cache folder, its whole path; empty before <see cref="Open"/>, or where it could not be made.</summary>
    public string Root => _cache.Root;

    /// <summary>What went wrong opening or writing its record, which is never fatal: what is not recorded is imported again.</summary>
    public string? Problem
    {
        get
        {
            lock (_gate)
            {
                return _cache.Problem;
            }
        }
    }

    /// <summary>The folder a platform's imports are kept in, inside the project's cache: <c>android</c>, <c>ios</c>.</summary>
    public static string FolderOf(TexturePlatform platform) => TexturePlatforms.NameOf(platform);

    /// <summary>
    /// Whether a texture is imported for <paramref name="platform"/> on its own, rather than shipped
    /// as the editor imported it, which is as its Desktop tab says: on Android and iOS always, their
    /// formats being a phone's; on the web where its tab makes other pixels than the Desktop's; on a
    /// desktop never.
    /// </summary>
    /// <param name="platform">The platform it is built for.</param>
    /// <param name="settings">Its Default's settings.</param>
    /// <param name="platforms">Its platforms' overrides.</param>
    public static bool Needs(TexturePlatform platform, ImportSettings settings, TexturePlatforms platforms)
    {
        ArgumentNullException.ThrowIfNull(platforms);
        return TexturePlatforms.IsPhone(platform)
            || platforms.Apply(settings, platform).PixelSettings() != platforms.Apply(settings, TexturePlatform.Desktop).PixelSettings();
    }

    /// <summary>Opens the platform's cache folder in a project's folder, making it where it is not there, and reads what it holds.</summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>.</param>
    /// <returns>Whether there is a cache to use.</returns>
    public bool Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        lock (_gate)
        {
            return _cache.Open(home, FolderOf(Platform));
        }
    }

    /// <summary>Where a texture's import for the platform is, its whole path, whether or not it is there yet.</summary>
    public string ArtifactOf(AssetGuid id) => _cache.ArtifactOf(id);

    /// <summary>What the platform's cache holds of a texture, current or not; null for nothing.</summary>
    public CachedTexture? Of(AssetGuid id)
    {
        lock (_gate)
        {
            return _cache.Of(id);
        }
    }

    /// <summary>What the platform's cache holds of a texture if it is current, as <see cref="TextureCache.Current"/> says; null where not.</summary>
    /// <param name="id">The texture's identity.</param>
    /// <param name="source">Its source, its whole path.</param>
    /// <param name="settings">How it is imported for the platform.</param>
    /// <param name="target">What it is imported for.</param>
    /// <param name="packed">A packed texture's channels as they resolve now; null for any other texture.</param>
    public CachedTexture? Current(AssetGuid id, string source, ImportSettings settings, ImportTarget target, IReadOnlyList<PackedChannel>? packed = null)
    {
        lock (_gate)
        {
            return _cache.Current(id, source, settings, target, packed);
        }
    }

    /// <summary>
    /// A texture's import for the platform, made current: kept where it was made from the source as
    /// it is, with these settings, for this target; imported again where not.
    /// </summary>
    /// <param name="id">The texture's identity.</param>
    /// <param name="path">The texture, by its path under the asset root.</param>
    /// <param name="source">Its source, its whole path.</param>
    /// <param name="settings">How it is imported for the platform: its Default's, its platform's overrides applied.</param>
    /// <param name="target">What it is imported for: a phone's GPUs on Android, with its tab's Format.</param>
    /// <param name="packed">A packed texture's channels as they resolve now, which it is made from; null for any other texture.</param>
    /// <returns>What the cache holds of it now.</returns>
    /// <exception cref="Abyss.Native.AbyssException">The source cannot be read or decoded, or the import written.</exception>
    /// <exception cref="IOException">The source cannot be read, or is a packed texture's whose channels are not known.</exception>
    public CachedTexture Import(AssetGuid id, string path, string source, ImportSettings settings, ImportTarget target, IReadOnlyList<PackedChannel>? packed = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentException.ThrowIfNullOrEmpty(source);

        lock (_gate)
        {
            if (_cache.Current(id, source, settings, target, packed) is { } current)
            {
                return current;
            }
        }

        var file = new FileInfo(source);
        IReadOnlyList<CachedInput>? inputs = TextureCache.InputsNow(packed);
        string hash = TextureCache.HashOf(source, packed);
        CachedTexture? held;
        lock (_gate)
        {
            held = _cache.Holds(id, hash, settings, target) ? _cache.Of(id) : null;
        }

        ImportedTexture made = held?.Made ?? TextureImports.ImportFrom(path, source, packed, settings, target, ArtifactOf(id));
        var entry = new CachedTexture(path, file.Length, file.LastWriteTimeUtc, hash, settings.PixelSettings(target), TextureImporter.Version, made, target, inputs);
        lock (_gate)
        {
            _cache.Record(id, entry);
        }

        return entry;
    }

    /// <summary>
    /// Where the textures a model carries are kept for the platform: beside this, where a mesh of its
    /// would be, as <see cref="ModelImporter.TextureOf"/> names them - none is, a model's meshes being
    /// the same for every GPU.
    /// </summary>
    public string ModelArtifactOf(AssetGuid id)
    {
        string hex = id.ToString();
        return Path.Combine(Root, "models", hex[..2], hex + ".abymesh");
    }

    /// <summary>
    /// The textures a model carries, imported for a phone's GPUs, made current: kept where they were
    /// made from the model as it is, by these importers; imported again where not. Where its own import
    /// left one out, as one that cannot be decoded, it is left out again.
    /// </summary>
    /// <param name="id">The model's identity.</param>
    /// <param name="source">The model file, its whole path.</param>
    /// <param name="root">The asset root, its whole path, where an image whose maps are packed is found by its name (<see cref="ModelImporter.Import"/>); null to look nowhere else.</param>
    /// <param name="packed">The images the editor's import packed maps from, by their paths under <paramref name="root"/>: made again when one changes.</param>
    /// <returns>Where a mesh of its would be: its textures are where <see cref="ModelImporter.TextureOf"/> puts them beside it.</returns>
    /// <exception cref="Abyss.Native.AbyssException">The model cannot be read.</exception>
    /// <exception cref="IOException">The model cannot be read, or its record written.</exception>
    public string ImportModelTextures(AssetGuid id, string source, string? root = null, IReadOnlyList<CachedBeside>? packed = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);

        string artifact = ModelArtifactOf(id);
        // What they were made from - the model's length and when it was written, the two importers'
        // versions, then each image its maps were packed from, its length and when it was written -
        // beside them, a line of numbers.
        string stamp = Path.ChangeExtension(artifact, ".textures");
        var file = new FileInfo(source);
        IEnumerable<string> images = root is null
            ? []
            : (packed ?? []).Select(image => new FileInfo(ModelCache.OnDisk(root, image.Path))).SelectMany(image => image.Exists
                ? [image.Length.ToString(CultureInfo.InvariantCulture), image.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)]
                : (string[])["-"]);
        string wanted = string.Join(' ', [file.Length.ToString(CultureInfo.InvariantCulture), file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture), ModelImporter.Version.ToString(CultureInfo.InvariantCulture), TextureImporter.Version.ToString(CultureInfo.InvariantCulture), .. images]);
        if (File.Exists(stamp) && File.ReadAllText(stamp) == wanted)
        {
            return artifact;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(artifact)!);
        ModelImporter.ImportTextures(source, new ImportTarget(ImportGpu.Mobile, ImportFormat.Automatic), artifact, root);
        File.WriteAllText(stamp, wanted);
        return artifact;
    }
}

