namespace Abyss.Core;

/// <summary>
/// What an import labels a model's parts by, as the engine's <c>model::labels</c> makes them:
/// <c>Meshes/Frame</c>, or <c>Meshes/Body/Skin</c> for a part of a mesh drawn with several
/// materials; <c>Materials/Stone</c>; <c>Textures/Bark</c>. A label is made of the file's names,
/// never of places in it, so a part keeps it whatever else the file gains or loses.
/// </summary>
/// <remarks>The source generator also compiles this, for .NET Standard 2.0, so nothing here may need more than that.</remarks>
internal static class ModelLabels
{
    /// <summary>What a mesh part's label starts with.</summary>
    internal const string Meshes = "Meshes/";

    /// <summary>What a material's label starts with.</summary>
    internal const string Materials = "Materials/";

    /// <summary>What a texture's label starts with.</summary>
    internal const string Textures = "Textures/";

    /// <summary>
    /// What a label names after its kind: <c>Frame</c> of <c>Meshes/Frame</c>, <c>Body/Skin</c> of
    /// <c>Meshes/Body/Skin</c>; a label of no kind, as a package's importer makes one, is its own.
    /// </summary>
    internal static string Named(string label)
    {
        foreach (string kind in new[] { Meshes, Materials, Textures })
        {
            if (label.Length > kind.Length && label.StartsWith(kind, System.StringComparison.Ordinal))
            {
                return label.Substring(kind.Length);
            }
        }

        return label;
    }

    /// <summary>
    /// What a model's material is known by to what is given in its place: its name in the file, or,
    /// for one the file names nothing, its label's, <c>Material0</c>.
    /// </summary>
    internal static string MaterialName(string? name, string label) => name is { Length: > 0 } ? name : Named(label);
}
