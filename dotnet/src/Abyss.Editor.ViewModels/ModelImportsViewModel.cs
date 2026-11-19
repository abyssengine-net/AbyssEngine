using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Several models' import settings, edited at once: what the inspector shows with more than one
/// model picked in the Project panel and nothing else — an FBX, a glTF, a GLB or an OBJ, in any mix.
/// </summary>
/// <remarks>
/// <para>
/// <b>A file's view model each</b> (<see cref="ImportViewModel"/>), as several images are edited
/// (<see cref="ImportsViewModel"/>): a setting shows the first file's value, and a dash where any
/// other differs (<see cref="Differs"/>); changed, it is changed in every file. Apply writes down
/// every file whose settings changed, each imported again as one alone would be — or not, where only
/// its Skeleton changed — and Revert puts every one back.
/// </para>
/// <para>
/// Besides one model's Scene, Geometry and Baking: Import Animation, the Skeleton, which a model
/// named for itself takes as its own, so a model and the files of its clips are given it together,
/// and Loop for every clip of each (<see cref="ClipsLoop"/>). What one model alone has — its picture,
/// its meshes, its clips' rows and timeline, its materials' slots — is not shown for several; Extract
/// Materials extracts each one's (<see cref="ExtractAll"/>).
/// </para>
/// </remarks>
public sealed class ModelImportsViewModel : SeveralImports, IModelImportSettings
{
    /// <summary>The models picked, each by its own view model, the first read.</summary>
    /// <exception cref="ArgumentException">Fewer than two, or one that is not a model.</exception>
    public ModelImportsViewModel(IReadOnlyList<ImportViewModel> files)
        : base(files, file => file.IsModel, "Several models' settings are edited together: two or more, each a model.")
    {
        Extract = new RelayCommand(() => ExtractAll(), () => Files.Any(file => file.Extract.CanExecute(null)));
    }

    /// <inheritdoc/>
    public override string Kind => $"{Files.Count} model importers";

    /// <inheritdoc/>
    public float ScaleFactor
    {
        get => Files[0].ScaleFactor;
        set => Each(file => file.ScaleFactor = value);
    }

    /// <inheritdoc/>
    public bool ConvertAxes
    {
        get => Files[0].ConvertAxes;
        set => Each(file => file.ConvertAxes = value);
    }

    /// <inheritdoc/>
    public bool PreserveHierarchy
    {
        get => Files[0].PreserveHierarchy;
        set => Each(file => file.PreserveHierarchy = value);
    }

    /// <inheritdoc/>
    public bool ImportBlendShapes
    {
        get => Files[0].ImportBlendShapes;
        set => Each(file => file.ImportBlendShapes = value);
    }

    /// <inheritdoc/>
    public bool CastShadows
    {
        get => Files[0].CastShadows;
        set => Each(file => file.CastShadows = value);
    }

    /// <inheritdoc/>
    public bool ReceiveShadows
    {
        get => Files[0].ReceiveShadows;
        set => Each(file => file.ReceiveShadows = value);
    }

    /// <inheritdoc/>
    public bool ImportCameras
    {
        get => Files[0].ImportCameras;
        set => Each(file => file.ImportCameras = value);
    }

    /// <inheritdoc/>
    public ImportShapeNormals BlendShapeNormals
    {
        get => Files[0].BlendShapeNormals;
        set => Each(file => file.BlendShapeNormals = value);
    }

    /// <inheritdoc/>
    public bool BlendShapeNormalsApply => Files.Any(file => file.BlendShapeNormalsApply);

    /// <inheritdoc/>
    public ImportIndexFormat IndexFormat
    {
        get => Files[0].IndexFormat;
        set => Each(file => file.IndexFormat = value);
    }

    /// <inheritdoc/>
    public ImportNormals Normals
    {
        get => Files[0].Normals;
        set => Each(file => file.Normals = value);
    }

    /// <inheritdoc/>
    public int SmoothingAngle
    {
        get => Files[0].SmoothingAngle;
        set => Each(file => file.SmoothingAngle = value);
    }

    /// <inheritdoc/>
    /// <remarks>Where any of them calculates its normals.</remarks>
    public bool SmoothingApplies => Files.Any(file => file.SmoothingApplies);

    /// <inheritdoc/>
    public ImportTangents Tangents
    {
        get => Files[0].Tangents;
        set => Each(file => file.Tangents = value);
    }

    /// <inheritdoc/>
    /// <remarks>Where any of them has normals.</remarks>
    public bool TangentsApply => Files.Any(file => file.TangentsApply);

    /// <inheritdoc/>
    public IReadOnlyList<BakerInfo> Bakers => Files[0].Bakers;

    /// <inheritdoc/>
    public bool IsBaked(string baker) => Files[0].IsBaked(baker);

    /// <inheritdoc/>
    public void SetBaked(string baker, bool baked) => Each(file => file.SetBaked(baker, baked));

    /// <inheritdoc/>
    public bool BakedDiffers(string baker) => Differ(file => file.IsBaked(baker));

    /// <summary>Whether any of them is being baked.</summary>
    public bool Baking => Files.Any(file => file.Baking);

    /// <inheritdoc/>
    public bool ImportAnimation
    {
        get => Files[0].ImportAnimation;
        set => Each(file => file.ImportAnimation = value);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The first's; a model named as its own Skeleton by the others is read as theirs, so a model
    /// picked with the files of its clips shows their Skeleton rather than a dash.
    /// </remarks>
    public string? Skeleton => SkeletonOf(Files[0]);

    /// <inheritdoc/>
    /// <remarks>Every model of the project, those picked among them.</remarks>
    public IReadOnlyList<string> SkeletonChoices =>
        [.. Files[0].ModelFiles().Order(StringComparer.Ordinal)];

    /// <inheritdoc/>
    public void SetSkeleton(string? model) => Each(file => file.SetSkeleton(model));

    /// <summary>
    /// Whether every clip of each loops: Loop, for all of them. False where none has a clip yet, or
    /// any is played once.
    /// </summary>
    /// <remarks>Ticked, every clip of each loops; unticked, every one is played once.</remarks>
    public bool ClipsLoop
    {
        get => Files.SelectMany(file => file.Clips.Select(clip => file.Loops(clip.Name))).DefaultIfEmpty(false).All(loops => loops);
        set => Each(file =>
        {
            foreach (Abyss.Core.Scenes.ModelClip clip in file.Clips)
            {
                file.SetLoop(clip.Name, value);
            }
        });
    }

    /// <summary>Whether some of their clips loop and others are played once.</summary>
    public bool ClipsLoopDiffer =>
        Files.SelectMany(file => file.Clips.Select(clip => file.Loops(clip.Name))).Distinct().Count() > 1;

    /// <summary>Whether any of them has a clip its import made, which Loop is for.</summary>
    public bool HasClips => Files.Any(file => file.Clips.Count > 0);

    /// <summary>How many clips they have between them.</summary>
    public int ClipCount => Files.Sum(file => file.Clips.Count);

    /// <inheritdoc/>
    public bool Differs(ModelSetting setting) => setting switch
    {
        ModelSetting.ScaleFactor => Differ(file => file.ScaleFactor),
        ModelSetting.ConvertAxes => Differ(file => file.ConvertAxes),
        ModelSetting.PreserveHierarchy => Differ(file => file.PreserveHierarchy),
        ModelSetting.ImportBlendShapes => Differ(file => file.ImportBlendShapes),
        ModelSetting.BlendShapeNormals => Differ(file => file.BlendShapeNormals),
        ModelSetting.CastShadows => Differ(file => file.CastShadows),
        ModelSetting.ReceiveShadows => Differ(file => file.ReceiveShadows),
        ModelSetting.ImportCameras => Differ(file => file.ImportCameras),
        ModelSetting.IndexFormat => Differ(file => file.IndexFormat),
        ModelSetting.Normals => Differ(file => file.Normals),
        ModelSetting.SmoothingAngle => Differ(file => file.SmoothingAngle),
        ModelSetting.Tangents => Differ(file => file.Tangents),
        ModelSetting.ImportAnimation => Differ(file => file.ImportAnimation),
        ModelSetting.Skeleton => Differ(SkeletonOf),
        _ => false,
    };

    /// <summary>Extracts each one's materials; see <see cref="ExtractAll"/>.</summary>
    public RelayCommand Extract { get; }

    /// <summary>
    /// Writes each one's materials as material files of the project, each model's in a folder of its
    /// own beside it, and gives each to its material at once, as one model's Extract Materials does;
    /// those not imported yet, or with no material, are passed over. The same thing Extract Materials does.
    /// </summary>
    /// <returns>How many models had theirs written.</returns>
    public int ExtractAll()
    {
        int written = Files.Where(file => file.Extract.CanExecute(null)).Count(file => file.ExtractMaterials());
        Note = written switch
        {
            0 => "no material could be written",
            1 => "the materials of 1 model written beside it",
            _ => $"the materials of {written} models written, each beside its model",
        };
        Refresh();
        return written;
    }

    /// <summary>The Skeleton a file's clips are for, read as the others' where they name the file itself.</summary>
    private string? SkeletonOf(ImportViewModel file) =>
        file.Skeleton ?? (Files.Any(other => other.Skeleton == file.Path) ? file.Path : null);
}
