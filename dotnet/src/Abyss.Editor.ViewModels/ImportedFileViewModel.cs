using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Inspector of a file a package's or the game's importer reads (<see cref="ImportsAttribute"/>): the
/// importer, its settings for the file with Apply and Revert, Reimport, and what the import made, said
/// or failed with.
/// </summary>
/// <remarks>
/// The settings are drawn by the importer, through the world (<see cref="World.DrawImportSettings"/>),
/// over <see cref="Settings"/>, their bytes as edited and not yet applied; Apply writes them into the
/// file's sidecar, and the file is imported again as they say.
/// </remarks>
public sealed class ImportedFileViewModel : InspectedFileViewModel, IImportSettings
{
    private readonly AssetDatabase _database;
    private readonly FileImports _imports;
    private readonly Dictionary<string, (DateTime Written, DataAssetFileViewModel Shown)> _data = new(StringComparer.Ordinal);
    private (string Label, int Version, ImportedImagePreview Preview)? _image;
    private string? _saved;
    private byte[] _settings = [];
    private SettingsType? _type;

    /// <param name="database">The project's files, whose sidecars keep the settings.</param>
    /// <param name="path">The file, as the panel that picked it names it.</param>
    /// <param name="asset">The file, by its path under the asset root.</param>
    /// <param name="imports">The imports, which Apply and Reimport ask of.</param>
    public ImportedFileViewModel(AssetDatabase database, string path, string asset, FileImports imports)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(imports);
        _database = database;
        _imports = imports;
        Path = path;
        Asset = asset;
        Apply = new RelayCommand(() => Save(), () => Changed && Present);
        Revert = new RelayCommand(Restore, () => Changed);
        Reimport = new RelayCommand(() => _imports.Reimport(Asset), () => Importer is not null && Present);
        Restore();
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <summary>What it made that is picked out, by its label, as picking it or a slice of it in the Project panel does; null for none.</summary>
    public string? Focused { get; set; }

    /// <summary>
    /// What its Inspector's preview shows, by its label and kind: what is picked out, or with nothing
    /// picked out what it made first, which the file's own path stands for - where that is an image,
    /// a sound, a mesh or a material, as a file of each of those kinds has a preview. Null for anything
    /// else, or nothing made.
    /// </summary>
    public (string Label, ImportedKind Kind)? Previewed
    {
        get
        {
            IReadOnlyList<(string Label, ImportedKind Kind)> made = Made;
            string? shown = Focused ?? (made.Count > 0 ? made[0].Label : null);
            foreach ((string label, ImportedKind kind) in made)
            {
                if (label == shown)
                {
                    return kind is ImportedKind.Image or ImportedKind.Sound or ImportedKind.Mesh or ImportedKind.Material ? (label, kind) : null;
                }
            }

            return null;
        }
    }

    /// <summary>What it made called <paramref name="label"/>, as the world loads it: <c>art/hero.ase#Walk</c>.</summary>
    public string PathOf(string label) => $"{Asset}#{label}";

    /// <summary>Which import of it is kept: a number that changes each time it is imported again.</summary>
    public int Version => _imports.VersionOf(Asset);

    /// <summary>
    /// The picture of an image the import made, at the Inspector's foot (<see cref="ImportedImagePreview"/>):
    /// made again as the file is imported again, the mipmap and channel shown kept. Null for none of
    /// that label, or one not kept.
    /// </summary>
    public ImportedImagePreview? ImagePreviewOf(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        int version = Version;
        if (_image is { } kept && kept.Label == label && kept.Version == version)
        {
            return kept.Preview;
        }

        if (_database.IdOf(Asset) is not { Known: true } id || ImageOf(label) is not { } image)
        {
            return null;
        }

        var preview = new ImportedImagePreview(_imports.Cache.ArtifactOf(id, label, ImportedKind.Image), image, _image?.Label == label ? _image.Value.Preview : null);
        _image = (label, version, preview);
        return preview;
    }

    /// <summary>The file a sound the import made is played from, in the cache, its whole path; null where the file has no identity yet.</summary>
    public string? SoundFileOf(string label) =>
        _database.IdOf(Asset) is { Known: true } id ? _imports.Cache.ArtifactOf(id, label, ImportedKind.Sound) : null;

    /// <summary>An image the import made, its size, settings and slices as kept beside it; null for none of that label, or one not kept.</summary>
    public ImportedImageInfo? ImageOf(string label) =>
        _database.IdOf(Asset) is { Known: true } id ? _imports.Cache.ImageOf(id, label, $"{Asset}#{label}") : null;

    /// <summary>A mesh the import made, its corners and triangles as kept beside it; null for none of that label, or one not kept.</summary>
    public ImportedMeshInfo? MeshOf(string label) =>
        _database.IdOf(Asset) is { Known: true } id ? _imports.Cache.MeshOf(id, label) : null;

    /// <summary>A clip the import made, as it is kept; null for none of that label, or one not kept.</summary>
    public AnimationClipDocument? ClipOf(string label) =>
        _database.IdOf(Asset) is { Known: true } id ? _imports.Cache.ClipOf(id, label) : null;

    /// <summary>How many entities a prefab the import made has, as it was built; null for none of that label, or one not built.</summary>
    public int? EntitiesOf(string label) =>
        _database.IdOf(Asset) is { Known: true } id ? _imports.Cache.EntitiesOf(id, label) : null;

    /// <summary>The shader a material the import made runs, by its path in its shaders folder, <c>voxel.wesl</c>; null for the standard material, or one not kept.</summary>
    public string? ShaderOf(string label)
    {
        if (_imports.ModelPartsOf(Asset).FirstOrDefault(part => part.Kind == ImportedKind.Material && part.Label == label) is not { } material)
        {
            return null;
        }

        try
        {
            return File.Exists(material.Artifact) && MaterialFiles.ShaderOf(File.ReadAllText(material.Artifact)).Path is { } shader
                ? PackagePath.ShaderIn(shader) ?? shader
                : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A sound the import made, its length, rate, channels and settings as kept beside it; null for none of that label, or one not kept.</summary>
    public ImportedSoundInfo? SoundOf(string label) =>
        _database.IdOf(Asset) is { Known: true } id ? _imports.Cache.SoundOf(id, label) : null;

    /// <summary>The kinds of data asset the game's code declares, which a data asset the import made is shown as; none until it is said.</summary>
    public Func<IReadOnlyList<DataAssetType>> DataAssetTypes { get; set; } = static () => [];

    /// <summary>
    /// A data asset the import made, its fields as the Inspector's rows show a component's, shown and
    /// never changed; read again as its import is. Null for none of that label, or one not kept.
    /// </summary>
    /// <param name="label">What the import calls it.</param>
    public DataAssetFileViewModel? DataOf(string label)
    {
        if (_imports.DataOf(Asset).FirstOrDefault(made => made.Label == label) is not { } data)
        {
            return null;
        }

        DateTime written = File.GetLastWriteTimeUtc(data.Artifact);
        if (_data.TryGetValue(label, out (DateTime Written, DataAssetFileViewModel Shown) kept) && kept.Written == written)
        {
            return kept.Shown;
        }

        string text;
        try
        {
            text = File.ReadAllText(data.Artifact);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var shown = new DataAssetFileViewModel($"{Path}#{label}", $"{Asset}#{label}", text, DataAssetTypes().FirstOrDefault(type => type.Name == data.Type), _database.IdOf, _database.PathOf, static _ => { })
        {
            ReadOnly = true,
        };
        _data[label] = (written, shown);
        return shown;
    }

    /// <summary>The file, by its path under the asset root.</summary>
    public string Asset { get; }

    /// <inheritdoc/>
    public override string Kind => Importer?.Title ?? "Imported File";

    /// <summary>The importer of the file, or null where none is registered now: its package gone, or its code not built.</summary>
    public ImporterInfo? Importer => _imports.ImporterOf(Asset);

    /// <summary>
    /// The settings' bytes as edited, which the importer's settings drawing changes in place; empty for
    /// an importer with none. Read again from the sidecar where the importer's settings are another
    /// struct now, its package rebuilt.
    /// </summary>
    public byte[] Settings
    {
        get
        {
            if (!ReferenceEquals(Importer?.Settings, _type))
            {
                Restore();
            }

            return _settings;
        }
    }

    /// <summary>Whether the importer has settings to show.</summary>
    public bool HasSettings => Importer?.Settings is not null;

    /// <inheritdoc/>
    public bool Present => _database.Located(Asset) is (var root, var inside) && File.Exists(System.IO.Path.Combine(root, inside));

    /// <inheritdoc/>
    public bool Changed => _type is { } type && !string.Equals(ImportSettingsFile.Write(type, _settings), _saved, StringComparison.Ordinal);

    /// <inheritdoc/>
    public RelayCommand Apply { get; }

    /// <inheritdoc/>
    public RelayCommand Revert { get; }

    /// <summary>Imports the file again, whatever its import holds.</summary>
    public RelayCommand Reimport { get; }

    /// <inheritdoc/>
    public string Note { get; private set; } = string.Empty;

    /// <summary>Whether it is importing now.</summary>
    public bool Importing => _imports.IsImporting(Asset);

    /// <summary>Why its last import made nothing, or null where it worked.</summary>
    public string? Problem => _imports.ProblemOf(Asset);

    /// <summary>What its last import made, each by its label - <c>Font</c> - and kind, in order.</summary>
    public IReadOnlyList<(string Label, ImportedKind Kind)> Made => _imports.Imported(Asset)?.Outputs ?? [];

    /// <summary>What its last import said of it, going on.</summary>
    public IReadOnlyList<string> Warnings => _imports.Imported(Asset)?.Warnings ?? [];

    /// <summary>Writes the settings as edited into the sidecar, and imports the file as they say; false where the sidecar could not be written, which the note says.</summary>
    public bool Save()
    {
        if (_type is not { } type)
        {
            return true;
        }

        string? wanted = ImportSettingsFile.Write(type, _settings);
        if (!_database.SetImporterSettings(Asset, wanted))
        {
            Note = _database.Notes.LastOrDefault() ?? "could not be written";
            return false;
        }

        _saved = wanted;
        _imports.Applied(Asset);
        Note = string.Empty;
        return true;
    }

    /// <summary>Puts the settings back to what the sidecar says.</summary>
    private void Restore()
    {
        _type = Importer?.Settings;
        _saved = _database.ImporterSettingsOf(Asset);
        _settings = _type is { } type ? ImportSettingsFile.Read(type, _saved, Asset).Bytes : [];

        // As written now: what it keeps of fields the struct no longer has is what Apply writes over.
        if (_type is { } described && _saved is not null)
        {
            _saved = ImportSettingsFile.Write(described, ImportSettingsFile.Read(described, _saved, Asset).Bytes);
        }

        Note = string.Empty;
    }
}
