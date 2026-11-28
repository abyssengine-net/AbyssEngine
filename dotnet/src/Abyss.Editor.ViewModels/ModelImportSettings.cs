using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One of a model's import settings, as the inspector asks whether files picked together differ in it.</summary>
public enum ModelSetting
{
    /// <summary>Scale Factor.</summary>
    ScaleFactor,

    /// <summary>Bake Axis Conversion.</summary>
    ConvertAxes,

    /// <summary>Preserve Hierarchy.</summary>
    PreserveHierarchy,

    /// <summary>Cast Shadows.</summary>
    CastShadows,

    /// <summary>Receive Shadows.</summary>
    ReceiveShadows,

    /// <summary>Import Cameras.</summary>
    ImportCameras,

    /// <summary>Import Blend Shapes.</summary>
    ImportBlendShapes,

    /// <summary>Blend Shape Normals.</summary>
    BlendShapeNormals,

    /// <summary>Index Format.</summary>
    IndexFormat,

    /// <summary>Normals.</summary>
    Normals,

    /// <summary>Smoothing Angle.</summary>
    SmoothingAngle,

    /// <summary>Tangents.</summary>
    Tangents,

    /// <summary>Import Animation.</summary>
    ImportAnimation,

    /// <summary>Skeleton.</summary>
    Skeleton,
}

/// <summary>
/// A model's import settings as the inspector edits them: one file's (<see cref="ImportViewModel"/>),
/// or several files' at once (<see cref="ModelImportsViewModel"/>), which may differ in any of them.
/// </summary>
/// <remarks>
/// Read, a setting is the first file's; written, it is every file's. Apply writes down every file
/// whose settings changed, and Revert puts every one back.
/// </remarks>
public interface IModelImportSettings : IImportSettings
{
    /// <summary>How many times larger the model is than its file says; a number not greater than zero is not taken.</summary>
    float ScaleFactor { get; set; }

    /// <summary>Whether the model is turned from its file's +Z forward to the engine's -Z forward: Bake Axis Conversion.</summary>
    bool ConvertAxes { get; set; }

    /// <summary>Whether the prefab keeps a root of its own above the one node at the file's top.</summary>
    bool PreserveHierarchy { get; set; }

    /// <summary>Whether the prefab's meshes cast shadows.</summary>
    bool CastShadows { get; set; }

    /// <summary>Whether shadows fall on the prefab's meshes.</summary>
    bool ReceiveShadows { get; set; }

    /// <summary>Whether the model's cameras are imported.</summary>
    bool ImportCameras { get; set; }

    /// <summary>Whether the meshes' blend shapes are imported.</summary>
    bool ImportBlendShapes { get; set; }

    /// <summary>Where the blend shapes' turns of the normals come from.</summary>
    ImportShapeNormals BlendShapeNormals { get; set; }

    /// <summary>Whether Blend Shape Normals means anything: not with the blend shapes left out, nor with no normals.</summary>
    bool BlendShapeNormalsApply { get; }

    /// <summary>How big each number of the index buffers is.</summary>
    ImportIndexFormat IndexFormat { get; set; }

    /// <summary>Where the normals come from.</summary>
    ImportNormals Normals { get; set; }

    /// <summary>The angle, in whole degrees, up to which faces are smoothed together where normals are calculated.</summary>
    int SmoothingAngle { get; set; }

    /// <summary>Whether the smoothing angle is what normals are made with.</summary>
    bool SmoothingApplies { get; }

    /// <summary>Where the tangents come from.</summary>
    ImportTangents Tangents { get; set; }

    /// <summary>Whether tangents can be had at all: not without normals.</summary>
    bool TangentsApply { get; }

    /// <summary>The bakers the game's and its packages' plugins registered, a tick each.</summary>
    IReadOnlyList<BakerInfo> Bakers { get; }

    /// <summary>Whether the controls tick the model for <paramref name="baker"/>; the first file's.</summary>
    bool IsBaked(string baker);

    /// <summary>Ticks the model for <paramref name="baker"/>, or not; every file.</summary>
    void SetBaked(string baker, bool baked);

    /// <summary>Whether the files edited together differ in whether <paramref name="baker"/> bakes them; never for one file.</summary>
    bool BakedDiffers(string baker);

    /// <summary>Whether the model, or any of them, is being baked now.</summary>
    bool Baking { get; }

    /// <summary>Whether the model's clips are imported: Import Animation.</summary>
    bool ImportAnimation { get; set; }

    /// <summary>The model whose skeleton the clips are for, by its path; null for its own.</summary>
    string? Skeleton { get; }

    /// <summary>The models whose skeleton the clips could be for, by their paths, in order.</summary>
    IReadOnlyList<string> SkeletonChoices { get; }

    /// <summary>Names the model whose skeleton the clips are for, or none; a file named for itself takes its own.</summary>
    void SetSkeleton(string? model);

    /// <summary>Whether the files edited together differ in <paramref name="setting"/>; never for one file.</summary>
    bool Differs(ModelSetting setting);
}
