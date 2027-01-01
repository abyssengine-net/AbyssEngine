using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A file's import settings, the controls that change them and, for a texture, what its import into
/// the project's cache made and a preview of it.
/// </summary>
/// <remarks>
/// <para>
/// A file on disk is a source, and what the engine makes of it is set by the settings beside it, not
/// by the code that loads it. This is what the Inspector shows for a selected asset.
/// </para>
/// <para>
/// A texture's settings are in sections: Texture, Mipmaps, Sampling, Size and Compression. Applying a
/// change to its pixels reimports it in the background, and the world swaps it in place when that
/// lands; a filtering change only gives it a new sampler (<see cref="TextureImports"/>). A model's
/// are in Scene and Geometry; applying reimports it in the background and the world reloads its
/// meshes in place, and a row per mesh shows what the import made (<see cref="ModelImports"/>).
/// </para>
/// <para>
/// Apply is a button, not a binding: trying a Max Size or mipmap filter costs nothing until it is
/// applied, a large texture takes seconds to import, and Revert drops what was tried.
/// </para>
/// </remarks>
public sealed class ImportViewModel : InspectedFileViewModel, ITextureImportSettings, IModelImportSettings
{
    /// <summary>How many pixels across, at most, a preview is.</summary>
    public const uint PreviewSize = 256;

    /// <summary>How far round its up axis a 3D texture's cube is first seen from, in degrees.</summary>
    public const float DefaultYaw = 35f;

    /// <summary>How far above a 3D texture's cube it is first seen from, in degrees.</summary>
    public const float DefaultPitch = 25f;

    private readonly AssetDatabase _database;
    private readonly TextureImports? _textures;
    private ImportSettings _saved;
    private ImportAxes _axes;
    private ImportColor _color;
    private ImportFilter _filter;
    private ImportWrap _wrap;
    private ImportWrap _wrapV;
    private ImportMipmaps _mipmaps;
    private ImportMipFilter _mipFilter;
    private uint _maxSize;
    private uint _aniso;
    private ImportTextureType _type;
    private ImportCompression _compression;
    private uint _scale;
    private ImportIndexFormat _indexFormat;
    private ImportNormals _normals;
    private uint _smoothing;
    private ImportTangents _tangents;
    private uint _hierarchy;
    private uint _blendShapes;
    private ImportShapeNormals _blendShapeNormals;
    private uint _castShadows;
    private uint _receiveShadows;
    private uint _importCameras;
    private ImportShape _shape;
    private uint _columns;
    private uint _rows;
    private readonly ModelImports? _models;
    private IReadOnlyList<ImportedMesh> _meshes = [];
    private ClipSettings _savedClips;

    /// <summary>Each clip as imported renamed since the last Apply: its name now, by the name it was imported by.</summary>
    private readonly Dictionary<string, string> _renamed = new(StringComparer.Ordinal);

    /// <summary>The clip the timeline had picked when its rename was applied, by its new name: picked again once its import lands.</summary>
    private string? _repick;

    /// <summary>The clip row clicked, by its name now; see <see cref="PickedRow"/>.</summary>
    private string? _pickedRow;
    private ClipSettings _clips;
    private MaterialRemap _savedMaterials;
    private MaterialRemap _materials;
    private IReadOnlyList<string> _savedBakes;
    private IReadOnlyList<string> _bakes;
    private SpriteMode _savedSpriteMode;
    private SpriteMode _spriteMode;
    private TexturePlatforms _savedPlatforms;
    private TexturePlatforms _platforms;
    private TexturePlatform? _shownOn;
    private float _savedPixelsPerUnit;
    private float _pixelsPerUnit;
    private Abyss.Core.Scenes.ModelDescription? _described;
    private string _note = string.Empty;
    private int _seen = -1;
    private uint _level;
    private uint _slice;
    private bool _sliced;
    private float _yaw = DefaultYaw;
    private float _pitch = DefaultPitch;
    private PreviewChannel _channel;
    private TexturePreview? _preview;
    private int _previewVersion;

    /// <summary>Reads what a file says about itself.</summary>
    /// <param name="database">The project's files and what each is called.</param>
    /// <param name="path">The file, relative to the asset root.</param>
    /// <param name="flavor">What kind of file it is, as far as its name says.</param>
    /// <param name="textures">The project's texture imports, for a texture's; null for none.</param>
    /// <param name="models">The project's model imports, for a model's; null for none.</param>
    public ImportViewModel(AssetDatabase database, string path, AssetFlavor flavor, TextureImports? textures = null, ModelImports? models = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(path);

        _database = database;
        _textures = textures;
        _models = models;
        Path = path;
        Flavor = flavor;

        _saved = database.SettingsOf(path);
        Take(_saved);
        _savedClips = database.ClipsOf(path);
        _clips = _savedClips;
        _savedMaterials = database.MaterialsOf(path);
        _materials = _savedMaterials;
        _savedBakes = database.BakesOf(path);
        _bakes = _savedBakes;
        _savedSpriteMode = database.SpritesOf(path).Mode;
        _spriteMode = _savedSpriteMode;
        _savedPixelsPerUnit = database.SpritesOf(path).PixelsPerUnit;
        _pixelsPerUnit = _savedPixelsPerUnit;
        _savedPlatforms = database.PlatformsOf(path);
        _platforms = _savedPlatforms;
        if (path.EndsWith(NoiseFile.Extension, StringComparison.OrdinalIgnoreCase) && database.Located(path) is (var root, var inside))
        {
            Noise = new NoiseViewModel(System.IO.Path.Combine(root, inside));
        }

        if (PackedTextureFile.IsPacked(path) && database.Located(path) is (var packedRoot, var packedInside))
        {
            Packed = new PackedTextureViewModel(System.IO.Path.Combine(packedRoot, packedInside), path, database);
        }

        Lanes = new ClipLanes(Timeline, () => _clips, EditClips, () => EventTypes(), () => CurveFields(), () => ShapesOf(_described)) { SettingsName = SettingsName };

        Apply = new RelayCommand(() => Save(), () => Changed);
        Revert = new RelayCommand(Restore, () => Changed);
        Extract = new RelayCommand(() => ExtractMaterials(), () => IsModel && _described is { Materials.Count: > 0 } && !Importing);
    }

    /// <summary>Every filter a list offers: what nothing said is, Bilinear, is among them.</summary>
    public static IReadOnlyList<ImportFilter> FilterOptions { get; } = [ImportFilter.Point, ImportFilter.Bilinear, ImportFilter.Trilinear];

    /// <summary>Every wrap a list offers.</summary>
    public static IReadOnlyList<ImportWrap> WrapOptions { get; } = [ImportWrap.Repeat, ImportWrap.Clamp, ImportWrap.Mirror];

    /// <summary>Every Wrap Mode a list offers: each wrap, and Per Axis.</summary>
    public static IReadOnlyList<TextureWrapMode> WrapModeOptions { get; } = Enum.GetValues<TextureWrapMode>();

    /// <summary>Every mipmap filter a list offers.</summary>
    public static IReadOnlyList<ImportMipFilter> MipFilterOptions { get; } = [ImportMipFilter.Box, ImportMipFilter.Kaiser];

    /// <summary>Every channel a preview shows.</summary>
    public static IReadOnlyList<PreviewChannel> ChannelOptions { get; } = Enum.GetValues<PreviewChannel>();

    /// <summary>Every Sprite Mode a list offers: Single, Multiple.</summary>
    public static IReadOnlyList<SpriteMode> SpriteModeOptions { get; } = Enum.GetValues<SpriteMode>();

    /// <summary>Every texture type a list offers.</summary>
    public static IReadOnlyList<ImportTextureType> TypeOptions { get; } = Enum.GetValues<ImportTextureType>();

    /// <summary>Every texture shape a list offers: 2D, 3D.</summary>
    public static IReadOnlyList<ImportShape> ShapeOptions { get; } = Enum.GetValues<ImportShape>();

    /// <summary>Every compression a list offers, from none up: what nothing said is, Normal Quality, is among them.</summary>
    public static IReadOnlyList<ImportCompression> CompressionOptions { get; } =
        [ImportCompression.Uncompressed, ImportCompression.LowQuality, ImportCompression.NormalQuality, ImportCompression.HighQuality];

    /// <summary>Every block a phone's Format offers: Automatic, the one its Compression picks, then ASTC's from the most of the picture kept to the least.</summary>
    public static IReadOnlyList<ImportFormat> FormatOptions { get; } = Enum.GetValues<ImportFormat>();

    /// <summary>Every index format a list offers: Auto, 16 bits, 32 bits.</summary>
    public static IReadOnlyList<ImportIndexFormat> IndexFormatOptions { get; } =
        [ImportIndexFormat.Auto, ImportIndexFormat.UInt16, ImportIndexFormat.UInt32];

    /// <summary>Every answer to where a mesh's normals come from: Import, Calculate, None.</summary>
    public static IReadOnlyList<ImportNormals> NormalsOptions { get; } =
        [ImportNormals.Import, ImportNormals.Calculate, ImportNormals.None];

    /// <summary>Every answer to where a mesh's tangents come from: Import, Calculate Mikktspace, None.</summary>
    public static IReadOnlyList<ImportTangents> TangentsOptions { get; } =
        [ImportTangents.Import, ImportTangents.Calculate, ImportTangents.None];

    /// <summary>The Blend Shape Normals a model offers, in the order its list shows them.</summary>
    public static IReadOnlyList<ImportShapeNormals> BlendShapeNormalsOptions { get; } =
        [ImportShapeNormals.Import, ImportShapeNormals.Calculate, ImportShapeNormals.None];

    /// <summary>The file, relative to the asset root.</summary>
    public override string Path { get; }

    /// <summary>What kind of file it is.</summary>
    public AssetFlavor Flavor { get; }

    /// <summary>What the inspector's header reads while this is what is selected.</summary>
    /// <remarks>Says "importer", not the file's name; see <see cref="InspectedFileViewModel.Kind"/>.</remarks>
    public override string Kind => Flavor switch
    {
        AssetFlavor.Image => "texture importer",
        AssetFlavor.Model => "model importer",
        AssetFlavor.Prefab => "prefab",
        AssetFlavor.Scene => "scene",
        AssetFlavor.Font => "font",
        _ => "no importer for this kind of file",
    };

    /// <summary>What to say when there is nothing to set, which is not always the same thing.</summary>
    /// <remarks>
    /// A prefab and a scene have no import settings and are not files the engine cannot use -
    /// they are the kinds of asset you do something with rather than to, so saying "nothing
    /// imports this" would be both discouraging and wrong.
    /// </remarks>
    public string WhyNot => Flavor switch
    {
        AssetFlavor.Prefab => "a prefab, which has no import settings",
        AssetFlavor.Scene => "a scene, which has no import settings",
        AssetFlavor.Font => "a font, read as it is. A stylesheet draws text in it by naming it in an @font-face rule, and a build packs it with that sheet",
        _ => "the engine has nothing to import this with",
    };

    /// <summary>Writes the settings down, and for a texture imports it again or draws it anew.</summary>
    public RelayCommand Apply { get; }

    /// <summary>Puts the controls back to what the file already says.</summary>
    public RelayCommand Revert { get; }

    /// <summary>The identity the file carries, or empty if it has none.</summary>
    /// <remarks>
    /// Shown because it is the one thing about a file that is neither its name nor its contents,
    /// and because a person who has just seen a scene keep working after a move deserves to be
    /// able to see the reason.
    /// </remarks>
    public string Identity => _database.IdOf(Path) is { Known: true } id ? id.ToString() : string.Empty;

    /// <summary>Whether the axis setting means anything for this file.</summary>
    public bool IsModel => Flavor == AssetFlavor.Model;

    /// <summary>Whether a texture's settings mean anything for this file.</summary>
    public bool IsImage => Flavor == AssetFlavor.Image;

    /// <summary>Whether the engine has anything at all to say about this kind of file.</summary>
    public bool Importable => IsModel || IsImage;

    /// <summary>What the controls currently say, whether or not it has been written down.</summary>
    public ImportSettings Wanted => new(_axes, _color, _filter, _wrap, _mipmaps, _mipFilter, _maxSize, _aniso, _type, _compression, _scale, _indexFormat, _normals, _smoothing, _tangents, _hierarchy, _blendShapes, _blendShapeNormals, _castShadows, _receiveShadows, _importCameras, _shape, _columns, _rows, _wrapV);

    /// <inheritdoc/>
    public bool Present => _database.Located(Path) is (var root, var inside) && File.Exists(System.IO.Path.Combine(root, inside));

    /// <summary>Whether the controls differ from what the file says.</summary>
    public bool Changed => Wanted != _saved || Noise?.Changed == true || Packed?.Changed == true ||!_clips.Equals(_savedClips) || !_materials.Equals(_savedMaterials) || _spriteMode != _savedSpriteMode || _pixelsPerUnit != _savedPixelsPerUnit
        || !_bakes.SequenceEqual(_savedBakes, StringComparer.Ordinal) || _platforms != _savedPlatforms;

    /// <summary>What its platforms' tabs say, whether or not it has been written down.</summary>
    public TexturePlatforms Platforms => _platforms;

    /// <inheritdoc/>
    public bool Overridden(TexturePlatform platform) => _platforms.For(platform) is not null;

    /// <inheritdoc/>
    public void SetOverridden(TexturePlatform platform, bool on)
    {
        if (on != Overridden(platform))
        {
            EditPlatforms(_platforms.With(platform, on ? TextureOverride.Of(Wanted) : null));
        }
    }

    /// <inheritdoc/>
    public uint MaxSizeOn(TexturePlatform platform) => _platforms.For(platform) is { } said
        ? said.MaxSize == 0 ? ImportSettings.DefaultMaxSize : said.MaxSize
        : MaxSize;

    /// <inheritdoc/>
    public void SetMaxSizeOn(TexturePlatform platform, uint size)
    {
        if (!ImportSettings.MaxSizes.Contains(size))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "A Max Size is a power of two from 32 to 8192.");
        }

        if (_platforms.For(platform) is { } said)
        {
            EditPlatforms(_platforms.With(platform, said with { MaxSize = size == ImportSettings.DefaultMaxSize ? 0 : size }));
        }
    }

    /// <inheritdoc/>
    public ImportCompression CompressionOn(TexturePlatform platform) => _platforms.For(platform) is { } said
        ? said.Compression == ImportCompression.Default ? ImportCompression.NormalQuality : said.Compression
        : Compression;

    /// <inheritdoc/>
    public void SetCompressionOn(TexturePlatform platform, ImportCompression compression)
    {
        if (_platforms.For(platform) is { } said)
        {
            EditPlatforms(_platforms.With(platform, said with { Compression = compression == ImportCompression.NormalQuality ? ImportCompression.Default : compression }));
        }
    }

    /// <inheritdoc/>
    public ImportFormat FormatOn(TexturePlatform platform) => _platforms.For(platform)?.Format ?? ImportFormat.Automatic;

    /// <inheritdoc/>
    public void SetFormatOn(TexturePlatform platform, ImportFormat format)
    {
        if (TexturePlatforms.IsPhone(platform) && _platforms.For(platform) is { } said)
        {
            EditPlatforms(_platforms.With(platform, said with { Format = format }));
        }
    }

    /// <inheritdoc/>
    public bool DiffersOn(TexturePlatform platform, TextureSetting setting) => false;

    /// <summary>
    /// What <paramref name="platform"/> takes of it, in one line as <see cref="Format"/> says it:
    /// <c>ASTC 6x6 sRGB · 1026 × 1026 · 2.4 MB</c>, as its settings are written down; or that it is
    /// importing, could not be, or is not imported for it yet.
    /// </summary>
    public string FormatShownOn(TexturePlatform platform)
    {
        if (_textures is null || !IsImage)
        {
            return string.Empty;
        }

        if (_textures.ImportedOn(Path, platform) is { Made: var made })
        {
            return $"{made.FormatName} · {made.Width} × {made.Height} · {Bytes(made.Bytes)}";
        }

        return _textures.IsImportingOn(Path, platform) || Importing ? "importing"
            : _textures.ProblemOn(Path, platform) is { } why ? $"could not be imported: {why}"
            : "not imported yet";
    }

    /// <summary>
    /// Which platform's import its preview shows: its Default's - the editor's own, which is as its
    /// Desktop tab says - for none, or that platform's, imported in the background where it is not
    /// current, so a tab shows what the platform takes before a game is built for it.
    /// </summary>
    public TexturePlatform? ShownOn
    {
        get => _shownOn;
        set
        {
            if (value is { } platform && IsImage)
            {
                _textures?.WantOn(Path, platform);
            }

            if (Assignment.Changed(ref _shownOn, value))
            {
                ShowPreview();
            }
        }
    }

    /// <summary>What the preview shows: the import of the platform it shows, or the editor's own.</summary>
    private CachedTexture? Shown => _shownOn is { } platform ? _textures?.ImportedOn(Path, platform) : Imported;

    private void EditPlatforms(TexturePlatforms changed)
    {
        if (changed == _platforms)
        {
            return;
        }

        _platforms = changed;
        Note = string.Empty;
    }

    /// <summary>
    /// The bakers the game's and its packages' plugins registered, a tick each for what this model's
    /// meshes are baked by as it is imported - Physics 3D's, the shapes a Mesh Collider 3D is made of;
    /// none for a file that is no model.
    /// </summary>
    public IReadOnlyList<BakerInfo> Bakers => IsModel ? _models?.Bakers ?? [] : [];

    /// <summary>Whether the controls tick this model for <paramref name="baker"/>.</summary>
    public bool IsBaked(string baker) => _bakes.Contains(baker, StringComparer.Ordinal);

    /// <summary>Ticks this model for <paramref name="baker"/>, or not; written with the rest by Apply.</summary>
    public void SetBaked(string baker, bool baked)
    {
        ArgumentException.ThrowIfNullOrEmpty(baker);
        if (baked == IsBaked(baker))
        {
            return;
        }

        _bakes = baked ? [.. _bakes, baker] : [.. _bakes.Where(name => name != baker)];
    }

    /// <summary>Whether this model is being baked.</summary>
    public bool Baking => IsModel && _models?.IsBaking(Path) == true;

    /// <summary>Whether Sprite Mode means anything for this file: an image of the Sprite type.</summary>
    public bool ShowsSpriteMode => IsImage && _type == ImportTextureType.Sprite;

    /// <summary>
    /// How the image is drawn as sprites: whole, or cut into slices in the Sprite Editor. Written
    /// with the rest by Apply.
    /// </summary>
    public SpriteMode SpriteMode
    {
        get => _spriteMode;
        set => Edit(ref _spriteMode, value);
    }

    /// <summary>
    /// How many of the image's pixels make one world unit as a sprite draws it: at 100, a 64-pixel
    /// sprite is 0.64 units across. Written with the rest by Apply; one at or below zero is not taken.
    /// </summary>
    public float PixelsPerUnit
    {
        get => _pixelsPerUnit;
        set
        {
            if (float.IsFinite(value) && value > 0f)
            {
                Edit(ref _pixelsPerUnit, value);
            }
        }
    }

    /// <summary>How many slices the image is cut into, as its sidecar says.</summary>
    public int SliceCount => _database.SpritesOf(Path).Slices.Count;

    /// <inheritdoc/>
    /// <remarks>One file differs from nothing.</remarks>
    public bool Differs(TextureSetting setting) => false;

    /// <inheritdoc/>
    /// <remarks>One file differs from nothing.</remarks>
    public bool Differs(ModelSetting setting) => false;

    /// <inheritdoc/>
    /// <remarks>One file differs from nothing.</remarks>
    public bool BakedDiffers(string baker) => false;

    /// <summary>What there is to say beside Apply and Revert: why an Apply failed, or what Extract Materials wrote; empty otherwise.</summary>
    public string Note
    {
        get => _note;
        private set => _note = value;
    }

    /// <summary>What to do about the axes this model was authored in.</summary>
    public ImportAxes Axes
    {
        get => _axes;
        set => Edit(ref _axes, value);
    }

    /// <summary>The same setting as a tick box, which is what two states deserve: Bake Axis Conversion.</summary>
    public bool ConvertAxes
    {
        get => _axes == ImportAxes.Convert;
        set => Axes = value ? ImportAxes.Convert : ImportAxes.AsFile;
    }

    /// <summary>What this model's positions are multiplied by: its Scale Factor, greater than zero.</summary>
    /// <remarks>A number that is not one greater than zero is not taken: the field shows what it was.</remarks>
    public float ScaleFactor
    {
        get => _scale == 0 ? 1f : BitConverter.UInt32BitsToSingle(_scale);
        set
        {
            if (float.IsFinite(value) && value > 0f)
            {
                Edit(ref _scale, ImportSettings.ScaleOf(value));
            }
        }
    }

    /// <summary>How big each number of this model's index buffers is.</summary>
    public ImportIndexFormat IndexFormat
    {
        get => _indexFormat;
        set => Edit(ref _indexFormat, value);
    }

    /// <summary>Where this model's normals come from, what nothing said is shown as what it is: Import.</summary>
    public ImportNormals Normals
    {
        get => _normals == ImportNormals.Default ? ImportNormals.Import : _normals;
        set => Edit(ref _normals, value == ImportNormals.Import ? ImportNormals.Default : value);
    }

    /// <summary>The angle, in whole degrees from 0 to 180, up to which faces are smoothed together where normals are calculated.</summary>
    public int SmoothingAngle
    {
        get => (int)(_smoothing == 0 ? ImportSettings.DefaultSmoothingDegrees : _smoothing - 1);
        set => Edit(ref _smoothing, ImportSettings.SmoothingOf((uint)Math.Clamp(value, 0, 180)));
    }

    /// <summary>Whether the smoothing angle is what normals are made with: only where they are calculated, and grayed otherwise.</summary>
    public bool SmoothingApplies => Normals == ImportNormals.Calculate;

    /// <summary>Where this model's tangents come from, what nothing said is shown as what it is: Import.</summary>
    public ImportTangents Tangents
    {
        get => _tangents == ImportTangents.Default ? ImportTangents.Import : _tangents;
        set => Edit(ref _tangents, value == ImportTangents.Import ? ImportTangents.Default : value);
    }

    /// <summary>Whether tangents can be had at all: not without normals, so Tangents is grayed with Normals None.</summary>
    public bool TangentsApply => Normals != ImportNormals.None;

    /// <summary>
    /// Whether this model's prefab keeps a root of its own, named after the file, above the one
    /// node at the top of it: Preserve Hierarchy. Off, that node is the root.
    /// </summary>
    public bool PreserveHierarchy
    {
        get => _hierarchy != 0;
        set => Edit(ref _hierarchy, value ? 1u : 0u);
    }

    /// <summary>Whether this model's meshes' blend shapes are imported: Import Blend Shapes. Off, they are left out, and the memory they take with them.</summary>
    public bool ImportBlendShapes
    {
        get => _blendShapes != ImportSettings.LeaveOutBlendShapes;
        set => Edit(ref _blendShapes, value ? 0u : ImportSettings.LeaveOutBlendShapes);
    }

    /// <summary>
    /// Where this model's blend shapes' turns of its normals come from, what nothing said is shown as
    /// what it is: Import, the file's, calculated for a shape it gives none.
    /// </summary>
    public ImportShapeNormals BlendShapeNormals
    {
        get => _blendShapeNormals == ImportShapeNormals.Default ? ImportShapeNormals.Import : _blendShapeNormals;
        set => Edit(ref _blendShapeNormals, value == ImportShapeNormals.Import ? ImportShapeNormals.Default : value);
    }

    /// <summary>Whether this model's meshes cast shadows: Cast Shadows. Off, its prefab's meshes carry Bevy's <c>NotShadowCaster</c>.</summary>
    public bool CastShadows
    {
        get => _castShadows != ImportSettings.Off;
        set => Edit(ref _castShadows, value ? 0u : ImportSettings.Off);
    }

    /// <summary>Whether shadows fall on this model's meshes: Receive Shadows. Off, its prefab's meshes carry Bevy's <c>NotShadowReceiver</c>.</summary>
    public bool ReceiveShadows
    {
        get => _receiveShadows != ImportSettings.Off;
        set => Edit(ref _receiveShadows, value ? 0u : ImportSettings.Off);
    }

    /// <summary>Whether this model's cameras are imported: Import Cameras. Off, a node with a camera is an empty entity.</summary>
    public bool ImportCameras
    {
        get => _importCameras != ImportSettings.Off;
        set => Edit(ref _importCameras, value ? 0u : ImportSettings.Off);
    }

    /// <summary>Whether Blend Shape Normals means anything: not with the blend shapes left out, nor with no normals to turn.</summary>
    public bool BlendShapeNormalsApply => ImportBlendShapes && Normals != ImportNormals.None;

    /// <summary>What this model's import made, or null before there is one.</summary>
    public CachedModel? ModelImported => IsModel ? _models?.Imported(Path) : null;

    /// <summary>Each mesh its import made, as its file's tables say, in the file's order; none before there is one.</summary>
    public IReadOnlyList<ImportedMesh> Meshes => _meshes;

    /// <summary>What the game's code loads <paramref name="mesh"/> by, <c>Addresses.Models.Door.Meshes.Frame</c>; null while the model is not addressable.</summary>
    public string? KeyOf(ImportedMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        return _database.KeyOf(Path, mesh.Label);
    }

    /// <summary>
    /// What the game's code loads the materials of <paramref name="slot"/> by,
    /// <c>Addresses.Models.Door.Materials.Stone</c>: one key for each material of the model the slot
    /// is, as two of one name share a slot; none while the model is not addressable.
    /// </summary>
    public IReadOnlyList<string> KeysOf(ModelMaterialSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return [.. _database.MaterialSlotsOf(Path)
            .Where(material => ModelLabels.MaterialName(material.Name, material.Label) == slot.Name)
            .Select(material => _database.KeyOf(Path, material.Label))
            .OfType<string>()];
    }

    /// <summary>
    /// Whether this model's clips are imported: Import Animation. Off, its skin still is, so its
    /// meshes bend as clips from another file move its joints.
    /// </summary>
    public bool ImportAnimation
    {
        get => _clips.Import;
        set => EditClips(_clips with { Import = value });
    }

    /// <summary>Each clip its import made, in the file's order; none before there is one, or with its clips left out.</summary>
    public IReadOnlyList<Abyss.Core.Scenes.ModelClip> Clips => _described?.Clips ?? [];

    /// <summary>
    /// Each of the model's materials, once for each name, in the file's order, with the material file
    /// it is drawn as - not yet written, as the Materials section shows it; none before its import.
    /// </summary>
    public IReadOnlyList<ModelMaterialSlot> MaterialSlots =>
        _described is null
            ? []
            : [.. _described.Materials
                .Select(Abyss.Core.Scenes.ModelPrefab.NameOf)
                .Distinct(StringComparer.Ordinal)
                .Select(name => new ModelMaterialSlot(name, _materials.Of(name) is { } file ? _database.Resolve(file.Guid, file.Path) ?? file.Path : null))];

    /// <summary>
    /// Gives the model's material of this name a material file, by its path under the asset root,
    /// to be written with Apply; null or empty gives it back its own.
    /// </summary>
    /// <param name="name">The material, by its name in the file or its label.</param>
    /// <param name="file">The <c>.mat</c>, or null.</param>
    public void SetMaterial(string name, string? file)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        if (string.IsNullOrEmpty(file))
        {
            EditMaterials(_materials.With(name, null));
            return;
        }

        if (!MaterialFiles.Is(file) || _database.IdOf(file) is not { Known: true } id)
        {
            Note = $"{file} is not a material file of the project, so {name} was left as it was";
            return;
        }

        EditMaterials(_materials.With(name, new RemappedMaterial(id, file)));
    }

    /// <summary>Writes each of the model's materials as a material file of its own and gives it to it; see <see cref="MaterialExtraction"/>.</summary>
    public RelayCommand Extract { get; }

    /// <summary>
    /// Writes each of the model's materials as a material file of the project - beside the model, in
    /// a folder of its own, with the images the model carries written out beside them - and gives
    /// each to its material at once, as Apply would; what the controls say of anything else is left
    /// as it is, not written. The same thing Extract Materials does.
    /// </summary>
    /// <returns>Whether any was written.</returns>
    public bool ExtractMaterials()
    {
        if (!IsModel || _described is not { Materials.Count: > 0 } described || _models is null)
        {
            return false;
        }

        var notes = new List<string>();
        MaterialRemap extracted = MaterialExtraction.Extract(_database, Path, described, notes);
        foreach (string note in notes)
        {
            Log.Write(LogSeverity.Warning, "materials", $"{Path}: {note}");
        }

        if (extracted.SaysNothing)
        {
            Note = notes.Count > 0 ? notes[^1] : "no material could be written";
            return false;
        }

        if (!_database.Set(Path, _saved, _savedClips, extracted))
        {
            Note = _database.Notes.Count > 0 ? _database.Notes[^1] : $"{Path} could not be written";
            return false;
        }

        _savedMaterials = extracted;
        _materials = extracted;
        _models.Applied(Path, _saved);
        Note = $"{extracted.Materials.Count} material file{(extracted.Materials.Count == 1 ? string.Empty : "s")} written in {MaterialExtraction.FolderOf(Path)}";
        return true;
    }

    /// <summary>The picked clip's timeline, which the model's preview shows; see <see cref="ClipTimeline"/>.</summary>
    public ClipTimeline Timeline { get; } = new();

    /// <summary>The game's animation events, as the world described them: what the timeline offers to place.</summary>
    public Func<IReadOnlyList<AnimationEventType>> EventTypes { get; init; } = static () => [];

    /// <summary>The fields a clip's curve can write, as the world listed them: <c>Component.Field</c>.</summary>
    public Func<IReadOnlyList<string>> CurveFields { get; init; } = static () => [];

    /// <summary>The picked clip's events, sync markers and curves as its lanes edit them; see <see cref="ClipLanes"/>.</summary>
    public ClipLanes Lanes { get; }

    /// <summary>
    /// The blend shapes of a model's meshes, each by the path down to the node drawing it, as its
    /// clips name its nodes, and its name; each node's shapes in its mesh's order.
    /// </summary>
    public static IReadOnlyList<CurveShape> ShapesOf(Abyss.Core.Scenes.ModelDescription? described)
    {
        if (described is null)
        {
            return [];
        }

        var shapes = new List<CurveShape>();
        for (int at = 0; at < described.Nodes.Count; at++)
        {
            if (described.Nodes[at].Mesh is not int mesh || mesh < 0 || mesh >= described.Meshes.Count || at >= described.Paths.Count)
            {
                continue;
            }

            string path = string.Join('/', described.Paths[at]);
            shapes.AddRange(described.Meshes[mesh].Shapes.Select(shape => new CurveShape(path, shape.Name)));
        }

        return shapes;
    }

    /// <summary>Whether a clip loops, as the settings shown say: its Loop, which a clip starts without.</summary>
    /// <param name="clip">The clip, by its name.</param>
    public bool Loops(string clip) => _clips.Loops(clip);

    /// <summary>Ticks or unticks a clip's Loop, to be written with Apply.</summary>
    /// <param name="clip">The clip, by its name.</param>
    /// <param name="loops">Whether it loops.</param>
    public void SetLoop(string clip, bool loops) => EditClips(_clips.WithLoop(clip, loops));

    /// <summary>
    /// Called with the model's path and its clips renamed - each new name by its old - once Apply has
    /// written them: what the world loaded by an old name is known by the new one.
    /// </summary>
    public Action<string, IReadOnlyDictionary<string, string>>? ClipsRenamed { get; init; }

    /// <summary>
    /// The model's clips as Apply would import them: each take the file holds whole, by its own name,
    /// or cut into the clips the settings name it in, in the file's order; each with the clip as it
    /// is imported now, where it is one - renamed or cut otherwise since, or not.
    /// </summary>
    public IReadOnlyList<ClipRow> ClipRows
    {
        get
        {
            if (_described is not { } described)
            {
                return [];
            }

            IReadOnlyList<Abyss.Core.Scenes.ModelClip> imported = described.Clips;
            if (described.Takes.Count == 0)
            {
                return [.. imported.Select(clip => new ClipRow(SettingsName(clip.Name), clip.Take, clip.From, clip.To, 30f, clip.Duration, clip))];
            }

            var rows = new List<ClipRow>();
            foreach (Abyss.Core.Scenes.ModelTake take in described.Takes)
            {
                List<ClipCut> cuts = [.. _clips.Cuts.Where(cut => cut.Take == take.Name)];
                if (cuts.Count == 0)
                {
                    cuts.Add(new ClipCut(take.Name, take.Name, null, null));
                }

                foreach (ClipCut cut in cuts)
                {
                    float from = Math.Clamp(cut.From ?? 0f, 0f, take.Duration);
                    float to = Math.Clamp(cut.To ?? take.Duration, from, take.Duration);
                    Abyss.Core.Scenes.ModelClip? now = imported.FirstOrDefault(clip => clip.Take == take.Name && SettingsName(clip.Name) == cut.Name);
                    rows.Add(new ClipRow(cut.Name, take.Name, from, to, take.Rate, take.Duration, now));
                }
            }

            return rows;
        }
    }

    /// <summary>
    /// The clip row picked: the one clicked, or the one whose clip the timeline shows; null for none.
    /// </summary>
    public ClipRow? PickedRow
    {
        get
        {
            IReadOnlyList<ClipRow> rows = ClipRows;
            return (_pickedRow is { } name ? rows.FirstOrDefault(row => row.Name == name) : null)
                ?? (Timeline.Clip is { } shown ? rows.FirstOrDefault(row => row.Imported?.Name == shown.Name) : null);
        }
    }

    /// <summary>
    /// Picks a clip's row, its timeline shown where it is imported; the row picked already, picked
    /// again, picks none.
    /// </summary>
    /// <param name="clip">The clip, by its name now.</param>
    public void PickRow(string clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (ClipRows.FirstOrDefault(row => row.Name == clip) is not { } row)
        {
            return;
        }

        if (PickedRow?.Name == clip)
        {
            _pickedRow = null;
            Timeline.Pick(null);
            return;
        }

        _pickedRow = clip;
        if (row.Imported is null)
        {
            Timeline.Pick(null);
        }
        else if (Timeline.Clip?.Name != row.Imported.Name)
        {
            Timeline.Pick(row.Imported);
        }
    }

    /// <summary>
    /// What a clip's row says: its length, and under it its keys and curves where it is imported, its
    /// take and frames where it is cut from one, the path a game loads it by, and how far its root
    /// bone travels and turns.
    /// </summary>
    public (string Length, string Details) DescribeRow(ClipRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var said = new List<string>();
        if (row.Imported is { } clip)
        {
            said.Add($"{clip.Keys} {(clip.Keys == 1 ? "key" : "keys")} · {clip.Channels} {(clip.Channels == 1 ? "curve" : "curves")}");
        }

        if (row.Name != row.Take || row.FirstFrame > 0 || row.LastFrame < row.TakeFrames)
        {
            said.Add($"{row.Take} · frames {row.FirstFrame}–{row.LastFrame}");
        }

        said.Add($"{Path}#{row.Name}");
        if (row.Imported is { } imported && RootTravel(imported) is { Length: > 0 } travel)
        {
            said.Add(travel);
        }

        return ($"{row.Length.ToString("0.00", culture)} s", string.Join(" · ", said));
    }

    /// <summary>The model's takes - the animations its file holds - which its clips are cut from.</summary>
    public IReadOnlyList<Abyss.Core.Scenes.ModelTake> Takes => _described?.Takes ?? [];

    /// <summary>
    /// What a clip as imported is called in the settings now: the name a rename not yet applied gave
    /// it, or its own.
    /// </summary>
    /// <param name="imported">The clip, by the name it was imported by.</param>
    public string SettingsName(string imported) => _renamed.GetValueOrDefault(imported, imported);

    /// <summary>Why a clip cannot be called <paramref name="name"/>, or null where it can: none, a <c>#</c>, or another clip's name.</summary>
    /// <param name="name">What it would be called.</param>
    /// <param name="clip">The clip, by its name now; null for a new one.</param>
    public string? ClipNameProblem(string name, string? clip)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Trim().Length == 0)
        {
            return "A clip needs a name";
        }

        if (name.Contains('#', StringComparison.Ordinal))
        {
            return "A clip's name cannot have # in it: a path to a model's clip is the model's, #, and the clip's";
        }

        return ClipRows.Any(row => row.Name == name && row.Name != clip) ? $"Another clip is called {name}" : null;
    }

    /// <summary>
    /// Calls a clip <paramref name="name"/>, to be written with Apply, its loop, events, curves,
    /// sync markers and root motion moving with it; whether it was, the name being one it can have.
    /// On Apply, the controllers that play it by its old name play it by this one.
    /// </summary>
    /// <param name="clip">The clip, by its name now.</param>
    /// <param name="name">What it is to be called.</param>
    public bool RenameClip(string clip, string name)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(name);
        if (clip == name)
        {
            return true;
        }

        if (ClipNameProblem(name, clip) is not null || ClipRows.FirstOrDefault(row => row.Name == clip) is not { } row)
        {
            return false;
        }

        if (row.Imported is { } imported)
        {
            if (imported.Name == name)
            {
                _renamed.Remove(imported.Name);
            }
            else
            {
                _renamed[imported.Name] = name;
            }
        }

        if (_pickedRow == clip)
        {
            _pickedRow = name;
        }

        EditClips(_clips.WithName(clip, name));
        return true;
    }

    /// <summary>
    /// Cuts a clip from <paramref name="from"/> to <paramref name="to"/> of its take, in seconds, each
    /// kept within the take and the end a frame after the start at least, to be written with Apply.
    /// </summary>
    /// <param name="clip">The clip, by its name now.</param>
    /// <param name="from">Where in its take it starts.</param>
    /// <param name="to">Where in its take it ends.</param>
    public void SetClipRange(string clip, float from, float to)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (ClipRows.FirstOrDefault(row => row.Name == clip) is not { } row || !float.IsFinite(from) || !float.IsFinite(to))
        {
            return;
        }

        // Within half a frame of either end of its take is that end, which the settings leave unsaid.
        float frame = 1f / Math.Max(row.Rate, 1f);
        from = Math.Clamp(from, 0f, Math.Max(0f, row.TakeLength - frame));
        to = Math.Clamp(to, Math.Min(from + frame, row.TakeLength), row.TakeLength);
        var cut = new ClipCut(clip, row.Take, from <= frame / 2f ? null : from, to >= row.TakeLength - (frame / 2f) ? null : to);
        EditClips(_clips.WithCut(clip, cut));
    }

    /// <summary>
    /// Adds a clip cut from <paramref name="take"/>, all of it, named after it and numbered, to be
    /// written with Apply; its name, or null for a take the file does not hold.
    /// </summary>
    /// <param name="take">The take, by the name the file gives it.</param>
    public string? AddClip(string take)
    {
        ArgumentNullException.ThrowIfNull(take);
        if (Takes.All(each => each.Name != take))
        {
            return null;
        }

        IReadOnlyList<ClipRow> rows = ClipRows;
        string name = Enumerable.Range(2, rows.Count + 1).Select(number => $"{take} {number}").First(each => rows.All(row => row.Name != each));
        EditClips(_clips.WithCut(null, new ClipCut(name, take, null, null)));
        return name;
    }

    /// <summary>Why a clip cannot be taken away, or null where it can: a take's only clip stays, all of its take where it is not cut.</summary>
    /// <param name="clip">The clip, by its name now.</param>
    public string? WhyNotRemoved(string clip)
    {
        IReadOnlyList<ClipRow> rows = ClipRows;
        return rows.FirstOrDefault(row => row.Name == clip) is { } row && rows.Count(each => each.Take == row.Take) > 1
            ? null
            : "A take's only clip: turn Import Animation off to import none of its clips";
    }

    /// <summary>Takes a clip cut from a take away, with its loop, events, curves, sync markers and root motion, to be written with Apply.</summary>
    /// <param name="clip">The clip, by its name now.</param>
    public void RemoveClip(string clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (WhyNotRemoved(clip) is not null)
        {
            return;
        }

        foreach (string imported in _renamed.Where(pair => pair.Value == clip).Select(pair => pair.Key).ToList())
        {
            _renamed.Remove(imported);
        }

        EditClips(_clips.WithoutClip(clip));
    }

    /// <summary>What a clip's root motion takes out of its root bone and gives its animator's entity, by its name: nothing for a clip that keeps it.</summary>
    /// <param name="clip">The clip, by its name.</param>
    public RootMotionParts RootMotionOf(string clip) => _clips.RootMotionOf(clip);

    /// <summary>Sets what a clip's root motion takes out of its root bone, to be written with Apply.</summary>
    /// <param name="clip">The clip, by its name.</param>
    /// <param name="parts">What it takes.</param>
    public void SetRootMotion(string clip, RootMotionParts parts) => EditClips(_clips.WithRootMotion(clip, parts));

    /// <summary>
    /// The bone the clips' root motion is taken from, by its path of names below the model's root:
    /// the one its settings name, or else the skeleton's top bone its import found, which is of no
    /// path where it is the node the file's top was made the model's root of; null for none.
    /// </summary>
    public IReadOnlyList<string>? RootBone => _clips.RootBone.Count > 0 ? _clips.RootBone : _described?.RootBone;

    /// <summary>
    /// The root bone's own name: the last of its path, or the name of the node at the file's top
    /// for one of no path, as a file of clips alone with its hips at its top has it; null for none.
    /// </summary>
    public string? RootBoneName => RootBone switch
    {
        null => null,
        { Count: > 0 } bone => bone[^1],
        _ => _described is { } described && described.Roots.Count > 0 ? described.Nodes[described.Roots[0]].Name : null,
    };

    /// <summary>Whether its settings name the root bone, rather than leaving it to the skeleton's top bone.</summary>
    public bool RootBoneNamed => _clips.RootBone.Count > 0;

    /// <summary>The bones the root bone can be, each by its path of names joined by <c>/</c>: every node below the model's root.</summary>
    public IReadOnlyList<string> RootBoneChoices =>
        [.. (_described?.Paths ?? []).Where(path => path.Count > 0).Select(path => string.Join('/', path))];

    /// <summary>
    /// Names the root bone by one of <see cref="RootBoneChoices"/>, or leaves it to the skeleton's top
    /// bone for none, to be written with Apply.
    /// </summary>
    /// <param name="choice">The bone, as its choice names it; null or empty for the skeleton's top bone.</param>
    public void SetRootBone(string? choice)
    {
        IReadOnlyList<string> bone = string.IsNullOrEmpty(choice)
            ? []
            : (_described?.Paths ?? []).FirstOrDefault(path => path.Count > 0 && string.Join('/', path) == choice) ?? _clips.RootBone;
        if (!bone.SequenceEqual(_clips.RootBone, StringComparer.Ordinal))
        {
            EditClips(_clips with { RootBone = bone });
        }
    }

    /// <summary>
    /// The part of the model it was picked by in the Project panel - a mesh, a material or its
    /// skeleton, by its key - which its Inspector shows first; null for the model itself. A clip picked
    /// so is on its timeline instead, and its picture holds it.
    /// </summary>
    public (ModelPartKind Kind, string Key)? Focused { get; private set; }

    /// <summary>Shows the model itself first again, no part of it; see <see cref="Focused"/>.</summary>
    public void Unfocus() => Focused = null;

    /// <summary>Shows a part of the model first, as the Project panel picked it; see <see cref="Focused"/>.</summary>
    public void Focus(ModelPartKind kind, string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        // Asked as the model is picked, before its Inspector has read what its import found.
        Poll();
        if (kind != ModelPartKind.Clip)
        {
            Focused = (kind, key);
            return;
        }

        Focused = null;
        if (Clips.FirstOrDefault(clip => clip.Name == key) is { } picked && Timeline.Clip?.Name != key)
        {
            Timeline.Pick(picked);
        }
    }

    /// <summary>The mesh of <paramref name="label"/>, <c>Meshes/Frame</c>, as its import made it; null for none.</summary>
    public ImportedMesh? MeshOf(string label) => Meshes.FirstOrDefault(mesh => mesh.Label == label);

    /// <summary>The material of <paramref name="label"/>, <c>Materials/Stone</c>, as the model's file has it; null for none.</summary>
    public Abyss.Core.Scenes.ModelMaterial? MaterialOf(string label) => _described?.Materials.FirstOrDefault(material => material.Label == label);

    /// <summary>
    /// What the material of <paramref name="label"/> is, as the model's file has it, to be read in its
    /// Inspector: its name, its color as a screen shows it, its numbers and switches, and each image it
    /// names by its slot, the project's path where the image is one of its files; null for none.
    /// </summary>
    public ModelMaterialFacts? FactsOf(string label)
    {
        if (_described is not { } described || MaterialOf(label) is not { } material)
        {
            return null;
        }

        Abyss.Core.Scenes.SceneMaterial surface = material.Surface;
        List<(string Slot, string Image)> images = [];
        foreach ((string slot, int? index, StandardTextures bit) in new[]
        {
            ("Color", material.BaseColorTexture, StandardTextures.Color),
            ("Metallic Roughness", material.MetallicRoughnessTexture, StandardTextures.MetallicRoughness),
            ("Normal Map", material.NormalTexture, StandardTextures.Normal),
            ("Occlusion", material.OcclusionTexture, StandardTextures.Occlusion),
            ("Emissive", material.EmissiveTexture, StandardTextures.Emissive),
        })
        {
            if (index is int at && at >= 0 && at < described.Textures.Count)
            {
                Abyss.Core.Scenes.ModelTexture texture = described.Textures[at];
                string image = texture.File ?? (texture.PackedFrom.Count > 0
                    ? $"{texture.Label}, packed from {string.Join(" and ", texture.PackedFrom.Where(from => from >= 0 && from < described.Textures.Count).Select(from => described.Textures[from].File ?? described.Textures[from].Label))}"
                    : $"{texture.Label}, carried in the model");
                images.Add((slot, (surface.Uv1Textures & bit) != 0 ? $"{image}, by UV1" : image));
            }
        }

        static float Shown(float part) => Math.Clamp(part, 0f, 1f);
        Abyss.Core.Color color = surface.BaseColor;
        return new ModelMaterialFacts(
            Abyss.Core.Scenes.ModelPrefab.NameOf(material),
            new System.Numerics.Vector4(Shown(color.R), Shown(color.G), Shown(color.B), color.A),
            surface.Metallic,
            surface.Roughness,
            surface.AlphaMode,
            surface.DoubleSided,
            surface.Unlit,
            surface.VertexColors,
            images);
    }

    /// <summary>
    /// Every node of the model, as its skeleton's tree shows it: each with how deep it is under the
    /// model's top and whether it draws a mesh rather than being a bone, each followed by those under
    /// it, in the file's order; none before it is imported.
    /// </summary>
    public IReadOnlyList<(string Name, int Depth, bool Draws)> Tree
    {
        get
        {
            if (_described is null)
            {
                return [];
            }

            List<(string, int, bool)> tree = [];
            var waiting = new Stack<(int Node, int Depth)>(_described.Roots.Reverse().Select(root => (root, 0)));
            var seen = new HashSet<int>();
            while (waiting.Count > 0)
            {
                (int node, int depth) = waiting.Pop();
                if (node < 0 || node >= _described.Nodes.Count || !seen.Add(node))
                {
                    continue;
                }

                Abyss.Core.Scenes.ModelNode each = _described.Nodes[node];
                tree.Add((each.Name, depth, each.Mesh is not null));
                foreach (int child in each.Children.Reverse())
                {
                    waiting.Push((child, depth + 1));
                }
            }

            return tree;
        }
    }

    /// <summary>
    /// The model whose skeleton its clips are for, by its path under the assets, as the settings
    /// shown say; null for its own. What its picture plays its clips on, and whose bones each clip's
    /// are listed against (<see cref="BonesOf"/>); the import never reads it.
    /// </summary>
    public string? Skeleton => _clips.Skeleton.Known ? _database.PathOf(_clips.Skeleton) : null;

    /// <summary>The models whose skeleton its clips could be for: every other model of the project, by its path, in order.</summary>
    public IReadOnlyList<string> SkeletonChoices =>
        [.. ModelFiles().Where(model => !string.Equals(model, Path, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    /// <summary>Every model under the assets, by its path there, as the Project panel lists them: what <see cref="SkeletonChoices"/> offers.</summary>
    public Func<IReadOnlyList<string>> ModelFiles { get; init; } = static () => [];

    /// <summary>
    /// Names the model whose skeleton its clips are for, by its path, or none for its own - itself,
    /// or anything not a model, is none - to be written with Apply, with no import made again.
    /// </summary>
    public void SetSkeleton(string? model)
    {
        bool own = model is null || !ModelImporter.IsModel(model) || string.Equals(model, Path, StringComparison.Ordinal);
        EditClips(_clips with { Skeleton = own ? AssetGuid.None : _database.IdOf(model!) });
    }

    /// <summary>
    /// The bones clip <paramref name="clip"/> moves, each by its path in this model, with the bone of
    /// <see cref="Skeleton"/> - or of this model where none is named - it lands on as an animator
    /// over that skeleton plays it, found as the engine finds it (<see cref="Abyss.Core.Scenes.ClipBones"/>); none where
    /// the clip moves nothing, or the imports have not said what yet.
    /// </summary>
    public IReadOnlyList<ClipBone> BonesOf(string clip)
    {
        if (_described?.Clips.FirstOrDefault(each => each.Name == clip) is not { Targets.Count: > 0 } found)
        {
            return [];
        }

        Abyss.Core.Scenes.ModelDescription? onto = Skeleton is { } other ? _models?.DescriptionOf(other) : _described;
        if (onto is null || onto.Paths.Count == 0)
        {
            return [];
        }

        // The root's bone by the name of the top node its file folded into it, as the engine finds it.
        int folded = -1;
        for (int at = 0; at < _described.Paths.Count && folded < 0; at++)
        {
            folded = _described.Paths[at].Count == 0 ? at : -1;
        }

        string? top = folded >= 0 && Skeleton is not null ? _described.Nodes[folded].Name : null;
        IReadOnlyList<IReadOnlyList<string>> named = [.. found.Targets.Select(target => target.Count == 0 && top is not null ? (IReadOnlyList<string>)[top] : target)];
        int[] landed = Abyss.Core.Scenes.ClipBones.Fit(named, onto.Paths);
        return [.. found.Targets.Select((target, at) => new ClipBone(
            target.Count == 0 ? (top ?? "the model's root") : string.Join('/', target),
            landed[at] == Abyss.Core.Scenes.ClipBones.Nowhere ? null : onto.Paths[landed[at]].Count == 0 ? "the model's root" : string.Join('/', onto.Paths[landed[at]])))];
    }

    /// <summary>What its import says of its skin: <c>1 skin · 24 joints</c>, or that it has none.</summary>
    public string Rig => _described is not { Skins: { Count: > 0 } skins }
        ? "No skin"
        : $"{skins.Count} {(skins.Count == 1 ? "skin" : "skins")} · {skins.Sum(skin => skin.Joints)} joints";

    /// <summary>What its import left out of its animations, in words; empty for nothing.</summary>
    public string AnimationNote => _described is { MorphChannels: > 0 and var morph }
        ? $"{morph} {(morph == 1 ? "channel moves" : "channels move")} blend shapes' weights, which Import Blend Shapes leaves out"
        : string.Empty;

    /// <summary>
    /// What a clip's row says: its length, and under it its keys, its curves and the path a game
    /// loads it by, and how far its root bone travels and turns, where it does: what its root motion
    /// would give the entity.
    /// </summary>
    public (string Length, string Details) Describe(Abyss.Core.Scenes.ModelClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        string details = $"{clip.Keys} {(clip.Keys == 1 ? "key" : "keys")} · {clip.Channels} {(clip.Channels == 1 ? "curve" : "curves")} · {Path}#{clip.Name}";
        if (RootTravel(clip) is { Length: > 0 } travel)
        {
            details += $" · {travel}";
        }

        return ($"{clip.Duration.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} s", details);
    }

    /// <summary>
    /// How far a clip's root bone travels along the ground and turns, in words - <c>travels 1.4 m,
    /// turns 90 degrees left</c> - or empty where it does neither noticeably.
    /// </summary>
    public static string RootTravel(Abyss.Core.Scenes.ModelClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (clip.Root is not { } root)
        {
            return string.Empty;
        }

        var culture = System.Globalization.CultureInfo.InvariantCulture;
        float along = MathF.Sqrt((root.Travel.X * root.Travel.X) + (root.Travel.Z * root.Travel.Z));
        float degrees = root.Turn * 180f / MathF.PI;
        var said = new List<string>();
        if (along >= 0.01f)
        {
            said.Add($"travels {along.ToString(along < 10f ? "0.##" : "0.#", culture)} m");
        }

        if (MathF.Abs(degrees) >= 1f)
        {
            said.Add($"turns {MathF.Abs(degrees).ToString("0", culture)}° {(degrees > 0f ? "left" : "right")}");
        }

        return string.Join(", ", said);
    }

    /// <summary>
    /// What a mesh's row says on its right - <c>18 vertices · 6 triangles</c>, and its blend
    /// shapes where it has some - and under it: what each vertex holds, its index size, the bytes it
    /// takes and its size.
    /// </summary>
    public static (string Counts, string Details) Describe(ImportedMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        string counts = mesh.Topology is "triangles" or "triangle strip"
            ? $"{mesh.Vertices:N0} vertices · {mesh.Triangles:N0} triangles"
            : $"{mesh.Vertices:N0} vertices · {mesh.Topology}";
        if (mesh.Shapes.Count > 0)
        {
            counts += $" · {mesh.Shapes.Count} {(mesh.Shapes.Count == 1 ? "blend shape" : "blend shapes")}";
        }

        string indices = mesh.IndexBytes == 0 ? "no indices" : $"{mesh.IndexBytes * 8}-bit indices";
        System.Numerics.Vector3 size = mesh.Size;
        return (counts, $"{string.Join(", ", mesh.Streams)} · {indices} · {Bytes(mesh.Bytes)} · {Number(size.X)} × {Number(size.Y)} × {Number(size.Z)}");
    }

    private static string Number(float value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>What the numbers in this image mean.</summary>
    public ImportColor Color
    {
        get => _color;
        set => Edit(ref _color, value);
    }

    /// <summary>Whether this image is color, sRGB-encoded - sRGB (Color Texture) - rather than numbers.</summary>
    /// <remarks>Always off for a normal map and a single channel, which are numbers whatever it says.</remarks>
    public bool Srgb
    {
        get => _color != ImportColor.Linear && ShowsSrgb;
        set => Color = value ? ImportColor.AsFormat : ImportColor.Linear;
    }

    /// <summary>Whether sRGB means anything for this texture's type: a picture's, a sprite's or a cubemap's, whose 8-bit file is color.</summary>
    public bool ShowsSrgb => _type is ImportTextureType.Default or ImportTextureType.Sprite or ImportTextureType.Cubemap;

    /// <summary>Whether this texture is imported as a cubemap, a sky's six faces, whose compression, wrap and mip filter are never used.</summary>
    public bool IsCubemap => _type == ImportTextureType.Cubemap;

    /// <summary>
    /// How a cubemap's faces lie in its source, as the import reads them from its shape: <c>Panorama</c>,
    /// <c>Cross</c> or <c>Strip</c>, then the source's size; or why the source is no cubemap's shape.
    /// Null for a texture of another type, or with no import yet.
    /// </summary>
    public string? CubemapLayout => IsCubemap && Imported is { Made: var made }
        ? LayoutOf(made.SourceWidth, made.SourceHeight)
        : null;

    /// <summary>
    /// The layout an image <paramref name="width"/> by <paramref name="height"/> is read as for a cubemap,
    /// as the engine reads it (<c>abyss_core::texture::cube::CubeLayout::of</c>), with its size.
    /// </summary>
    internal static string LayoutOf(uint width, uint height)
    {
        (ulong w, ulong h) = (width, height);
        string shape = w == 2 * h && h > 0 ? "Panorama"
            : (w * 3 == h * 4 && w % 4 == 0) || (w * 4 == h * 3 && w % 3 == 0) ? "Cross"
            : (w == 6 * h && h > 0) || (h == 6 * w && w > 0) ? "Strip"
            : "Not a cubemap's shape";
        return $"{shape}, {width} × {height}";
    }

    /// <summary>
    /// What this texture is for. Changed, the settings that type starts with are taken as well:
    /// a sprite is drawn at its size, so it has no mipmaps and is clamped at its edges; anything
    /// else has its mipmaps and tiles.
    /// </summary>
    public ImportTextureType TextureType
    {
        get => _type;
        set
        {
            if (value == _type)
            {
                return;
            }

            // A cubemap has its mipmaps, which a sky's reflections are drawn from.
            bool sprite = value == ImportTextureType.Sprite;
            _mipmaps = sprite ? ImportMipmaps.Off : ImportMipmaps.Default;
            _wrap = sprite ? ImportWrap.Clamp : ImportWrap.Default;
            _wrapV = ImportWrap.Default;

            // A 3D texture's texels are its color or its one channel as the image holds them: any
            // other type's are made from them, which only a flat texture is.
            if (value is not (ImportTextureType.Default or ImportTextureType.SingleChannel))
            {
                (_shape, _columns, _rows) = (ImportShape.Flat, 0, 0);
            }

            Edit(ref _type, value);
        }
    }

    /// <inheritdoc/>
    public bool ShowsShape => _type is ImportTextureType.Default or ImportTextureType.SingleChannel;

    /// <summary>A noise texture's own settings, which its file holds; null for any other image.</summary>
    public NoiseViewModel? Noise { get; }

    /// <summary>
    /// Makes its noise of <paramref name="kind"/>, where it is a noise texture: Curl noise's ways are
    /// its red, green and blue, which a texture kept as one channel would lose, so one is kept as
    /// color from then on.
    /// </summary>
    public void SetNoiseKind(NoiseTextureKind kind)
    {
        if (Noise is null)
        {
            return;
        }

        Noise.Kind = kind;
        if (kind == NoiseTextureKind.Curl && TextureType == ImportTextureType.SingleChannel)
        {
            TextureType = ImportTextureType.Default;
        }
    }

    /// <summary>A packed texture's channels, which its file holds; null for any other image.</summary>
    public PackedTextureViewModel? Packed { get; }

    /// <summary>Whether this image is imported as a 3D texture, whose mipmaps, Max Size and compression are never used.</summary>
    public bool IsVolume => _shape == ImportShape.Volume;

    /// <summary>
    /// Whether this image is a flat texture or a 3D texture. Changed to 3D with no grid said, its grid is read from
    /// the image's size where one makes a cube of square slices - 2048 x 1024 is 16 by 8 slices of 128, 128 deep -
    /// as most volumes are laid out.
    /// </summary>
    public ImportShape Shape
    {
        get => _shape;
        set
        {
            if (value == _shape)
            {
                return;
            }

            // A noise texture is made as deep as it says rather than cut from a grid, no larger
            // than a 3D texture of it may be.
            if (Noise is not null)
            {
                if (value == ImportShape.Volume)
                {
                    Noise.FitVolume();
                }
            }
            else if (value == ImportShape.Volume && _columns == 0 && _rows == 0
                && Imported is { Made: var made } && CubeGrid(made.SourceWidth, made.SourceHeight) is var (columns, rows))
            {
                (_columns, _rows) = (columns, rows);
            }

            Edit(ref _shape, value);
        }
    }

    /// <inheritdoc/>
    public uint Columns
    {
        get => Math.Max(_columns, 1);
        set => Edit(ref _columns, Slices(value));
    }

    /// <inheritdoc/>
    public uint Rows
    {
        get => Math.Max(_rows, 1);
        set => Edit(ref _rows, Slices(value));
    }

    /// <summary>A number of columns or rows as the settings hold it: within its range, and one as nothing said.</summary>
    private static uint Slices(uint count) => Math.Clamp(count, 1, ImportSettings.MostSlicesAcross) is var held && held == 1 ? 0 : held;

    /// <summary>
    /// The grid an image <paramref name="width"/> by <paramref name="height"/> holds as a cube's slices: square slices,
    /// as many as each is wide, the largest such; null where its size makes no cube.
    /// </summary>
    internal static (uint Columns, uint Rows)? CubeGrid(uint width, uint height)
    {
        for (uint side = Math.Min(width, height); side >= 2; side--)
        {
            if (width % side == 0 && height % side == 0
                && (ulong)(width / side) * (height / side) == side
                && width / side <= ImportSettings.MostSlicesAcross && height / side <= ImportSettings.MostSlicesAcross)
            {
                return (width / side, height / side);
            }
        }

        return null;
    }

    /// <summary>How this image is sampled.</summary>
    public ImportFilter Filter
    {
        get => _filter;
        set => Edit(ref _filter, value);
    }

    /// <summary>How this image is sampled, what nothing said is shown as what it is: Bilinear.</summary>
    public ImportFilter FilterShown => _filter == ImportFilter.Default ? ImportFilter.Bilinear : _filter;

    /// <summary>What this image does past its left and right edges, and past its top and bottom ones too unless Wrap Mode is Per Axis.</summary>
    public ImportWrap Wrap
    {
        get => _wrap;
        set => Edit(ref _wrap, value);
    }

    /// <summary>What this image does past its left and right edges, what nothing said is shown as what it is: Repeat.</summary>
    public ImportWrap WrapShown => _wrap == ImportWrap.Default ? ImportWrap.Repeat : _wrap;

    /// <summary>What this image does past its top and bottom edges, as written: nothing said is what <see cref="Wrap"/> says.</summary>
    public ImportWrap WrapV
    {
        get => _wrapV;
        set => Edit(ref _wrapV, value);
    }

    /// <summary>What this image does past its top and bottom edges, what nothing said is shown as what it is.</summary>
    public ImportWrap WrapVShown => _wrapV == ImportWrap.Default ? WrapShown : _wrapV;

    /// <summary>
    /// Wrap Mode: one wrap both ways, written as <see cref="Wrap"/> with nothing said of down; or Per
    /// Axis, down said apart from across, each starting as the one wrap was.
    /// </summary>
    public TextureWrapMode WrapMode
    {
        get => _wrapV != ImportWrap.Default ? TextureWrapMode.PerAxis : WrapShown switch
        {
            ImportWrap.Clamp => TextureWrapMode.Clamp,
            ImportWrap.Mirror => TextureWrapMode.Mirror,
            _ => TextureWrapMode.Repeat,
        };
        set
        {
            if (value == TextureWrapMode.PerAxis)
            {
                if (_wrapV == ImportWrap.Default)
                {
                    Edit(ref _wrapV, WrapShown);
                }

                return;
            }

            Edit(ref _wrapV, ImportWrap.Default);
            Edit(ref _wrap, value switch
            {
                TextureWrapMode.Clamp => ImportWrap.Clamp,
                TextureWrapMode.Mirror => ImportWrap.Mirror,
                _ => ImportWrap.Repeat,
            });
        }
    }

    /// <summary>Whether this image is imported with its mipmaps.</summary>
    public bool GenerateMipmaps
    {
        get => _mipmaps != ImportMipmaps.Off;
        set => Edit(ref _mipmaps, value ? ImportMipmaps.Default : ImportMipmaps.Off);
    }

    /// <summary>How each mipmap is made, what nothing said is shown as what it is: Box.</summary>
    public ImportMipFilter MipFilter
    {
        get => _mipFilter == ImportMipFilter.Default ? ImportMipFilter.Box : _mipFilter;
        set => Edit(ref _mipFilter, value == ImportMipFilter.Box ? ImportMipFilter.Default : value);
    }

    /// <summary>The longest side it is imported at, one of <see cref="ImportSettings.MaxSizes"/>.</summary>
    public uint MaxSize
    {
        get => _maxSize == 0 ? ImportSettings.DefaultMaxSize : _maxSize;
        set
        {
            if (!ImportSettings.MaxSizes.Contains(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A Max Size is a power of two from 32 to 8192.");
            }

            Edit(ref _maxSize, value == ImportSettings.DefaultMaxSize ? 0 : value);
        }
    }

    /// <summary>How many samples a slanted surface may take of it, 1 to 16.</summary>
    public int Aniso
    {
        get => _aniso == 0 ? 1 : (int)_aniso;
        set
        {
            uint level = (uint)Math.Clamp(value, 1, 16);
            Edit(ref _aniso, level == 1 ? 0 : level);
        }
    }

    /// <summary>Whether it is block-compressed and how well, what nothing said is shown as what it is: Normal Quality.</summary>
    public ImportCompression Compression
    {
        get => _compression == ImportCompression.Default ? ImportCompression.NormalQuality : _compression;
        set => Edit(ref _compression, value == ImportCompression.NormalQuality ? ImportCompression.Default : value);
    }

    /// <summary>Whether this texture or model is importing now, its source drawn meanwhile.</summary>
    public bool Importing => IsModel ? _models?.IsImporting(Path) == true : _textures?.IsImporting(Path) == true;

    /// <summary>What its import made, or null before there is one.</summary>
    public CachedTexture? Imported => IsImage ? _textures?.Imported(Path) : null;

    /// <summary>Why its last import failed, or null.</summary>
    public string? Problem => IsModel ? _models?.ProblemOf(Path) : _textures?.ProblemOf(Path);

    /// <summary>
    /// What the GPU is given, in one line: <c>RGBA8 sRGB · 1024 × 1024 · 5.3 MB</c>; or that
    /// there is no import yet.
    /// </summary>
    public string Format => Imported is { Made: var made }
        ? made.Format == ImportedFormat.Rgb9e5
            ? $"{made.FormatName} · six faces of {made.Width} × {made.Height} · {Bytes(made.Bytes)}"
            : made.Depth > 1
                ? $"{made.FormatName} · {made.Width} × {made.Height} × {made.Depth} · {Bytes(made.Bytes)}"
                : $"{made.FormatName} · {made.Width} × {made.Height} · {Bytes(made.Bytes)}"
        : Importing ? "importing" : "not imported yet";

    /// <summary>The preview's mipmap, from zero, the texture's own size.</summary>
    public uint PreviewLevel
    {
        get => _level;
        set
        {
            uint last = Shown is { Made.Levels: > 0 and var levels } ? levels - 1 : 0;
            if (Assignment.Changed(ref _level, Math.Min(value, last)))
            {
                ShowPreview();
            }
        }
    }

    /// <summary>The preview's slice of a 3D texture, from zero, the nearest.</summary>
    public uint PreviewSlice
    {
        get => _slice;
        set
        {
            if (Assignment.Changed(ref _slice, Math.Min(value, PreviewDepth - 1)))
            {
                ShowPreview();
            }
        }
    }

    /// <summary>How many slices deep what the preview shows is: one for a flat texture or none yet.</summary>
    public uint PreviewDepth => Shown is { Made.Depth: > 1 and var depth } ? depth : 1;

    /// <summary>Whether a 3D texture's preview shows one slice of it rather than the whole of it, a cube of smoke.</summary>
    public bool PreviewsSlices
    {
        get => _sliced;
        set
        {
            if (Assignment.Changed(ref _sliced, value))
            {
                ShowPreview();
            }
        }
    }

    /// <summary>How far round its up axis a 3D texture's cube is seen from, in degrees, from 0 to 360.</summary>
    public float PreviewYaw => _yaw;

    /// <summary>How far above a 3D texture's cube it is seen from, in degrees, from -89 to 89.</summary>
    public float PreviewPitch => _pitch;

    /// <summary>Turns a 3D texture's cube <paramref name="yaw"/> degrees further round and <paramref name="pitch"/> further over, as a drag across its preview does.</summary>
    public void TurnPreview(float yaw, float pitch)
    {
        float round = ((_yaw + yaw) % 360f + 360f) % 360f;
        float over = Math.Clamp(_pitch + pitch, -89f, 89f);
        if (round == _yaw && over == _pitch)
        {
            return;
        }

        (_yaw, _pitch) = (round, over);
        ShowPreview();
    }

    /// <summary>Which of its channels the preview shows.</summary>
    public PreviewChannel PreviewChannel
    {
        get => _channel;
        set
        {
            if (Assignment.Changed(ref _channel, value))
            {
                ShowPreview();
            }
        }
    }

    /// <summary>The preview's pixels, or null with no import to show.</summary>
    public TexturePreview? Preview => _preview;

    /// <summary>A number that changes whenever <see cref="Preview"/> does, so a panel uploads it once.</summary>
    public int PreviewVersion => _previewVersion;

    /// <summary>
    /// What the preview shows, in words: its size from its source's, its format, its mipmaps and
    /// what they take, and which mipmap is shown.
    /// </summary>
    public string PreviewInfo
    {
        get
        {
            if (Shown is not { Made: var made })
            {
                return string.Empty;
            }

            if (made.Depth > 1)
            {
                string view = _sliced ? $"showing slice {_slice}" : "showing all of it";
                return $"{made.Width} × {made.Height} × {made.Depth} from {made.SourceWidth} × {made.SourceHeight} · {made.FormatName} · {Bytes(made.Bytes)} · {view}";
            }

            string mips = made.Levels == 1 ? "no mipmaps" : $"{made.Levels} mipmaps";
            string shown = made.Levels > 1 ? $" · showing mip {_level}: {Math.Max(1, made.Width >> (int)_level)} × {Math.Max(1, made.Height >> (int)_level)}" : string.Empty;
            return $"{made.Width} × {made.Height} from {made.SourceWidth} × {made.SourceHeight} · {made.FormatName} · {mips} · {Bytes(made.Bytes)}{shown}";
        }
    }

    /// <summary>
    /// Looks whether its import has changed since it was last shown, and shows it as it is now.
    /// Interface thread, every frame it is drawn.
    /// </summary>
    public void Poll()
    {
        if (IsModel && _models is not null)
        {
            PollModel(_models);
            return;
        }

        if (!IsImage || _textures is null)
        {
            return;
        }

        int version = _textures.VersionOf(Path);
        if (version == _seen)
        {
            return;
        }

        _seen = version;
        if (Shown is { Made.Levels: var levels } && _level >= levels)
        {
            _level = levels - 1;
        }

        _slice = Math.Min(_slice, PreviewDepth - 1);
        ShowPreview();
    }

    /// <summary>A model's import, as it is now: its meshes read from its tables when it has changed.</summary>
    private void PollModel(ModelImports models)
    {
        int version = models.VersionOf(Path);
        if (version == _seen)
        {
            return;
        }

        _seen = version;
        _meshes = [];
        _described = null;
        if (models.ArtifactOf(Path) is { } artifact && !models.IsImporting(Path))
        {
            try
            {
                _meshes = ModelImporter.Contents(artifact);
                _described = Abyss.Core.Scenes.ModelImages.WithImagesFound(Abyss.Core.Scenes.ModelDescription.Read(ModelImporter.DescriptionOf(artifact)), Path, _database);
            }
            catch (Exception unread) when (unread is AbyssException or IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                // Being written, or gone with the cache: listed again when its import lands.
            }
        }

        Timeline.Refresh(Clips);
        if (_repick is { } renamed && Clips.FirstOrDefault(clip => clip.Name == renamed) is { } again)
        {
            Timeline.Pick(again);
            _repick = null;
        }
    }

    /// <summary>Writes the settings down. The same thing the Apply button does.</summary>
    /// <returns>Whether the file was written.</returns>
    public bool Save()
    {
        if (!Changed)
        {
            return false;
        }

        // A noise texture's own settings first, and a packed texture's channels, which its import is
        // made from.
        if (Noise is { Changed: true } && !Noise.Save())
        {
            Note = Noise.Problem ?? $"{Path} could not be written";
            return false;
        }

        if (Packed is { Changed: true } && !Packed.Save())
        {
            Note = Packed.Problem ?? $"{Path} could not be written";
            return false;
        }

        ImportSettings wanted = Wanted;
        bool baked = !_bakes.SequenceEqual(_savedBakes, StringComparer.Ordinal);

        if ((baked && !_database.SetBakes(Path, _bakes))
            || (_platforms != _savedPlatforms && !_database.SetPlatforms(Path, _platforms))
            || !_database.Set(Path, wanted, _clips, _materials, _database.AudioOf(Path), _database.SpritesOf(Path) with { Mode = _spriteMode, PixelsPerUnit = _pixelsPerUnit }))
        {
            Note = _database.Notes.Count > 0
                ? _database.Notes[^1]
                : $"{Path} could not be written";
            return false;
        }

        // What the editor draws it as is its Desktop tab's.
        ImportSettings drawn = _platforms.Apply(wanted, TexturePlatform.Desktop);
        bool pixels = drawn.PixelSettings() != _savedPlatforms.Apply(_saved, TexturePlatform.Desktop).PixelSettings();
        // Its clips name what they move from the root its prefab has, so they are made again with it.
        bool meshes = wanted.MeshSettings() != _saved.MeshSettings() || _clips.ToJson() != _savedClips.ToJson()
            || (IsModel && _described is { Animated: true } && wanted.KeepsHierarchy != _saved.KeepsHierarchy);

        // Clips renamed: the controllers that play them by their old names play them by the new, and
        // the world knows what it loaded by them so; the timeline's clip picked again once imported.
        if (_renamed.Count > 0)
        {
            var renamed = new Dictionary<string, string>(_renamed, StringComparer.Ordinal);
            ClipRenames.InControllers(_database, Path, renamed);
            ClipsRenamed?.Invoke(Path, renamed);
            _repick = Timeline.Clip is { } picked ? renamed.GetValueOrDefault(picked.Name) : null;
            _renamed.Clear();
        }
        _saved = wanted;
        _savedClips = _clips;
        _savedMaterials = _materials;
        _savedBakes = _bakes;
        _savedSpriteMode = _spriteMode;
        _savedPixelsPerUnit = _pixelsPerUnit;
        _savedPlatforms = _platforms;

        if (IsImage && _textures is not null)
        {
            _textures.Applied(Path, drawn);
            if (_shownOn is { } platform)
            {
                _textures.WantOn(Path, platform);
            }

            // Applied, Apply and Revert gray; importing, its tile says so.
            Note = string.Empty;
            _seen = -1;
            Poll();
        }
        else if (IsModel && _models is not null)
        {
            _models.Applied(Path, wanted);
            Note = string.Empty;
            _seen = -1;
            Poll();
        }
        else
        {
            Note = wanted.SaysNothing
                ? "back to the defaults; takes effect next time the project is opened"
                : "written; takes effect next time the project is opened";
        }

        return true;
    }

    /// <summary>Puts the controls back to what the file says. The same thing Revert does.</summary>
    public void Restore()
    {
        Take(_saved);
        _clips = _savedClips;
        _renamed.Clear();
        _materials = _savedMaterials;
        _bakes = _savedBakes;
        _spriteMode = _savedSpriteMode;
        _pixelsPerUnit = _savedPixelsPerUnit;
        _platforms = _savedPlatforms;
        Noise?.Restore();
        Packed?.Restore();
        Note = string.Empty;
    }

    internal static string Bytes(ulong bytes) => bytes switch
    {
        >= 1024 * 1024 => $"{bytes / (1024.0 * 1024.0):0.#} MB",
        >= 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes} bytes",
    };

    private void Take(ImportSettings settings) =>
        (_axes, _color, _filter, _wrap, _mipmaps, _mipFilter, _maxSize, _aniso, _type, _compression, _scale, _indexFormat, _normals, _smoothing, _tangents, _hierarchy, _blendShapes, _blendShapeNormals, _castShadows, _receiveShadows, _importCameras, _shape, _columns, _rows, _wrapV) = settings;

    private void ShowPreview()
    {
        TexturePreview? preview = null;

        if ((_shownOn is { } platform ? _textures?.ArtifactOn(Path, platform) : _textures?.ArtifactOf(Path)) is { } artifact)
        {
            try
            {
                preview = PreviewDepth > 1 && !_sliced
                    ? TextureImporter.PreviewVolume(artifact, _channel, _yaw, _pitch, PreviewSize)
                    : TextureImporter.Preview(artifact, _level, _slice, _channel, PreviewSize);
            }
            catch (AbyssException)
            {
                // Being written, or gone with the cache: shown again when its import lands.
            }
        }

        _preview = preview;
        _previewVersion++;
    }

    private void Edit<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
    {
        if (Assignment.Changed(ref field, value))
        {
            Note = string.Empty;
        }
    }

    /// <summary>Shows what the model's materials are drawn as edited, to be written with Apply.</summary>
    private void EditMaterials(MaterialRemap materials)
    {
        if (materials.Equals(_materials))
        {
            return;
        }

        _materials = materials;
        Note = string.Empty;
    }

    /// <summary>Shows clip settings edited, to be written with Apply.</summary>
    private void EditClips(ClipSettings clips)
    {
        if (clips.Equals(_clips))
        {
            return;
        }

        _clips = clips;
        Note = string.Empty;
    }
}

/// <summary>A bone a clip moves, and the bone of a skeleton it lands on; see <see cref="ImportViewModel.BonesOf"/>.</summary>
/// <param name="Bone">The bone, by its path in the clip's model: <c>Dino_Center/Spine1</c>.</param>
/// <param name="LandsOn">The skeleton's bone it moves, by its path there, or null where it lands on none.</param>
public sealed record ClipBone(string Bone, string? LandsOn);

/// <summary>What a model's material is, as its file has it; see <see cref="ImportViewModel.FactsOf"/>.</summary>
/// <param name="Name">What the file calls it, or its label where it calls it nothing: the name a material file is given to it by.</param>
/// <param name="Color">Its color as a screen shows it, red, green, blue and alpha, 0 to 1.</param>
/// <param name="Metallic">0 for a dielectric, 1 for a metal.</param>
/// <param name="Roughness">0 for a mirror, 1 for chalk.</param>
/// <param name="AlphaMode">How it is drawn over what is behind it.</param>
/// <param name="DoubleSided">Whether both faces of each triangle are drawn.</param>
/// <param name="Unlit">Whether it ignores lighting.</param>
/// <param name="VertexColors">Whether its color is multiplied by its meshes' vertex colors, which the import says where they have them.</param>
/// <param name="Images">Each image it names, by its slot, and the image by its path in the project or as the model carries it.</param>
public sealed record ModelMaterialFacts(
    string Name,
    System.Numerics.Vector4 Color,
    float Metallic,
    float Roughness,
    AlphaMode AlphaMode,
    bool DoubleSided,
    bool Unlit,
    bool VertexColors,
    IReadOnlyList<(string Slot, string Image)> Images);
