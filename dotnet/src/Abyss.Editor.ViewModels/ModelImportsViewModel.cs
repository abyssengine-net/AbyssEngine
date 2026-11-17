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
public sealed class ModelImportsViewModel : InspectedFileViewModel, IModelImportSettings
{
    private readonly IReadOnlyList<ImportViewModel> _files;
    private string _note = string.Empty;

    /// <summary>The models picked, each by its own view model, the first read.</summary>
    /// <exception cref="ArgumentException">Fewer than two, or one that is not a model.</exception>
    public ModelImportsViewModel(IReadOnlyList<ImportViewModel> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count < 2 || files.Any(file => !file.IsModel))
        {
            throw new ArgumentException("Several models' settings are edited together: two or more, each a model.", nameof(files));
        }

        _files = files;
        Apply = new RelayCommand(() => Save(), () => Changed);
        Revert = new RelayCommand(Restore, () => Changed);
        Extract = new RelayCommand(() => ExtractAll(), () => _files.Any(file => file.Extract.CanExecute(null)));
    }

    /// <summary>Each model's own view model, the first read.</summary>
    public IReadOnlyList<ImportViewModel> Files => _files;

    /// <summary>The first model's, as the settings read it.</summary>
    public override string Path => _files[0].Path;

    /// <inheritdoc/>
    public override string Kind => $"{_files.Count} model importers";

    /// <summary>How many models are edited.</summary>
    public int Count => _files.Count;

    /// <summary>The models' names, as the Project panel shows them, the first <paramref name="most"/> and how many more.</summary>
    public string NamesShown(int most = 6)
    {
        IEnumerable<string> names = _files.Take(most).Select(file => file.ShownName);
        int more = _files.Count - most;
        return more > 0 ? $"{string.Join(", ", names)} and {more} more" : string.Join(", ", names);
    }

    /// <inheritdoc/>
    public float ScaleFactor
    {
        get => _files[0].ScaleFactor;
        set => Each(file => file.ScaleFactor = value);
    }

    /// <inheritdoc/>
    public bool ConvertAxes
    {
        get => _files[0].ConvertAxes;
        set => Each(file => file.ConvertAxes = value);
    }

    /// <inheritdoc/>
    public bool PreserveHierarchy
    {
        get => _files[0].PreserveHierarchy;
        set => Each(file => file.PreserveHierarchy = value);
    }

    /// <inheritdoc/>
    public bool ImportBlendShapes
    {
        get => _files[0].ImportBlendShapes;
        set => Each(file => file.ImportBlendShapes = value);
    }

    /// <inheritdoc/>
    public bool CastShadows
    {
        get => _files[0].CastShadows;
        set => Each(file => file.CastShadows = value);
    }

    /// <inheritdoc/>
    public bool ReceiveShadows
    {
        get => _files[0].ReceiveShadows;
        set => Each(file => file.ReceiveShadows = value);
    }

    /// <inheritdoc/>
    public bool ImportCameras
    {
        get => _files[0].ImportCameras;
        set => Each(file => file.ImportCameras = value);
    }

    /// <inheritdoc/>
    public ImportShapeNormals BlendShapeNormals
    {
        get => _files[0].BlendShapeNormals;
        set => Each(file => file.BlendShapeNormals = value);
    }

    /// <inheritdoc/>
    public bool BlendShapeNormalsApply => _files.Any(file => file.BlendShapeNormalsApply);

    /// <inheritdoc/>
    public ImportIndexFormat IndexFormat
    {
        get => _files[0].IndexFormat;
        set => Each(file => file.IndexFormat = value);
    }

    /// <inheritdoc/>
    public ImportNormals Normals
    {
        get => _files[0].Normals;
        set => Each(file => file.Normals = value);
    }

    /// <inheritdoc/>
    public int SmoothingAngle
    {
        get => _files[0].SmoothingAngle;
        set => Each(file => file.SmoothingAngle = value);
    }

    /// <inheritdoc/>
    /// <remarks>Where any of them calculates its normals.</remarks>
    public bool SmoothingApplies => _files.Any(file => file.SmoothingApplies);

    /// <inheritdoc/>
    public ImportTangents Tangents
    {
        get => _files[0].Tangents;
        set => Each(file => file.Tangents = value);
    }

    /// <inheritdoc/>
    /// <remarks>Where any of them has normals.</remarks>
    public bool TangentsApply => _files.Any(file => file.TangentsApply);

    /// <inheritdoc/>
    public IReadOnlyList<BakerInfo> Bakers => _files[0].Bakers;

    /// <inheritdoc/>
    public bool IsBaked(string baker) => _files[0].IsBaked(baker);

    /// <inheritdoc/>
    public void SetBaked(string baker, bool baked) => Each(file => file.SetBaked(baker, baked));

    /// <inheritdoc/>
    public bool BakedDiffers(string baker) => Differ(file => file.IsBaked(baker));

    /// <summary>Whether any of them is being baked.</summary>
    public bool Baking => _files.Any(file => file.Baking);

    /// <inheritdoc/>
    public bool ImportAnimation
    {
        get => _files[0].ImportAnimation;
        set => Each(file => file.ImportAnimation = value);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The first's; a model named as its own Skeleton by the others is read as theirs, so a model
    /// picked with the files of its clips shows their Skeleton rather than a dash.
    /// </remarks>
    public string? Skeleton => SkeletonOf(_files[0]);

    /// <inheritdoc/>
    /// <remarks>Every model of the project, those picked among them.</remarks>
    public IReadOnlyList<string> SkeletonChoices =>
        [.. _files[0].ModelFiles().Order(StringComparer.Ordinal)];

    /// <inheritdoc/>
    public void SetSkeleton(string? model) => Each(file => file.SetSkeleton(model));

    /// <summary>
    /// Whether every clip of each loops: Loop, for all of them. False where none has a clip yet, or
    /// any is played once.
    /// </summary>
    /// <remarks>Ticked, every clip of each loops; unticked, every one is played once.</remarks>
    public bool ClipsLoop
    {
        get => _files.SelectMany(file => file.Clips.Select(clip => file.Loops(clip.Name))).DefaultIfEmpty(false).All(loops => loops);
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
        _files.SelectMany(file => file.Clips.Select(clip => file.Loops(clip.Name))).Distinct().Count() > 1;

    /// <summary>Whether any of them has a clip its import made, which Loop is for.</summary>
    public bool HasClips => _files.Any(file => file.Clips.Count > 0);

    /// <summary>How many clips they have between them.</summary>
    public int ClipCount => _files.Sum(file => file.Clips.Count);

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

    /// <inheritdoc/>
    public bool Present => _files.All(file => file.Present);

    /// <inheritdoc/>
    public bool Changed => _files.Any(file => file.Changed);

    /// <inheritdoc/>
    public RelayCommand Apply { get; }

    /// <inheritdoc/>
    public RelayCommand Revert { get; }

    /// <summary>Extracts each one's materials; see <see cref="ExtractAll"/>.</summary>
    public RelayCommand Extract { get; }

    /// <inheritdoc/>
    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    /// <summary>Whether any of them is importing now.</summary>
    public bool Importing => _files.Any(file => file.Importing);

    /// <summary>Has each model's view model look at its import, as the inspector does a frame at a time.</summary>
    public void Poll()
    {
        foreach (ImportViewModel file in _files)
        {
            file.Poll();
        }

        Extract.Revalidate();
    }

    /// <summary>Writes down every model's settings that changed. The same thing Apply does.</summary>
    /// <returns>How many were written.</returns>
    public int Save()
    {
        List<ImportViewModel> changed = [.. _files.Where(file => file.Changed)];
        List<ImportViewModel> written = [.. changed.Where(file => file.Save())];

        // Why one was not written, where one was not; applied, Apply and Revert gray say it.
        Note = changed.Except(written).FirstOrDefault() is { } failed
            ? $"{written.Count} of {changed.Count} written; {failed.Note}"
            : string.Empty;

        Refresh();
        return written.Count;
    }

    /// <summary>Puts every model's controls back to what its file says. The same thing Revert does.</summary>
    public void Restore()
    {
        foreach (ImportViewModel file in _files)
        {
            file.Restore();
        }

        Note = string.Empty;
        Refresh();
    }

    /// <summary>
    /// Writes each one's materials as material files of the project, each model's in a folder of its
    /// own beside it, and gives each to its material at once, as one model's Extract Materials does;
    /// those not imported yet, or with no material, are passed over. The same thing Extract Materials does.
    /// </summary>
    /// <returns>How many models had theirs written.</returns>
    public int ExtractAll()
    {
        int written = _files.Where(file => file.Extract.CanExecute(null)).Count(file => file.ExtractMaterials());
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
        file.Skeleton ?? (_files.Any(other => other.Skeleton == file.Path) ? file.Path : null);

    private bool Differ<T>(Func<ImportViewModel, T> read)
    {
        T first = read(_files[0]);
        return _files.Skip(1).Any(file => !EqualityComparer<T>.Default.Equals(read(file), first));
    }

    private void Each(Action<ImportViewModel> edit)
    {
        foreach (ImportViewModel file in _files)
        {
            edit(file);
        }

        Note = string.Empty;
        Refresh();
    }

    private void Refresh()
    {
        Apply.Revalidate();
        Revert.Revalidate();
        Extract.Revalidate();
        Notify(string.Empty);
    }
}
