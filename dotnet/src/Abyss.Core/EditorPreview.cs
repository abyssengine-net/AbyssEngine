namespace Abyss.Core;

/// <summary>
/// Which of the editor's previews a model is shown in: each has a camera, a light and a render layer
/// of its own, so both show their models at once and neither sees the other's.
/// </summary>
public enum EditorPreview : uint
{
    /// <summary>The Inspector's, of a model or a material picked in the project.</summary>
    Inspector = 0,

    /// <summary>The Package Manager's, of a model a store package shows.</summary>
    PackageManager = 1,
}
