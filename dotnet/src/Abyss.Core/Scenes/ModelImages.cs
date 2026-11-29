namespace Abyss.Core.Scenes;

/// <summary>
/// Where in the project the external images a model names are: where the model says, or, when it
/// names a folder the project lacks, the image of that name in the folder nearest the model.
/// </summary>
/// <remarks>
/// A model names its images as they were where it was made: an FBX by the folders of the authoring
/// machine (<c>..\Face\Dino_Face01.png</c>), while a project may keep them in a <c>textures</c> folder
/// beside the model. So an image not where the model says is searched for by name in every project
/// folder, and the one nearest the model wins: fewest folders up from the model's, then fewest down,
/// then the first by name. An image with the same name and another image extension (a <c>.png</c> for
/// a named <c>.tga</c>) is used when none has the named extension. Paths are spelled with each folder's
/// case as on disk, so they work on case-sensitive disks as well as others.
/// </remarks>
public static class ModelImages
{
    /// <summary>
    /// What <paramref name="described"/> says, each image in a file of its own named where it is in
    /// the project now, relative to the model; one found nowhere left where the model names it and
    /// said to be missing.
    /// </summary>
    /// <param name="described">What a model's import says of it.</param>
    /// <param name="model">The model, by its path under the asset root.</param>
    /// <param name="database">The project's files.</param>
    public static ModelDescription WithImagesFound(this ModelDescription described, string model, AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(described);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(database);

        if (!described.Textures.Any(texture => texture.File is not null))
        {
            return described;
        }

        string folder = FolderOf(model);
        var textures = new List<ModelTexture>(described.Textures.Count);
        foreach (ModelTexture texture in described.Textures)
        {
            if (texture.File is not { } file)
            {
                textures.Add(texture);
            }
            else if (Find(database, model, file) is { } found)
            {
                textures.Add(texture with { File = Relative(folder, found), Problem = null });
            }
            else
            {
                textures.Add(texture with { Problem = $"its image {NameOf(file)} is not in the project" });
            }
        }

        return described with { Textures = textures };
    }

    /// <summary>
    /// The image a model names, by its path under the asset root as the project spells it: where the
    /// model says it is, or the one of its name nearest the model; null where the project has none.
    /// </summary>
    /// <param name="database">The project's files.</param>
    /// <param name="model">The model, by its path under the asset root.</param>
    /// <param name="file">The image, as the model's import names it, relative to the model.</param>
    public static string? Find(AssetDatabase database, string model, string file)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(file);

        if (ModelPrefab.BesideOf(model, file) is { } beside && database.IdOf(beside) is { Known: true } id && database.PathOf(id) is { } spelled)
        {
            return spelled;
        }

        string name = NameOf(file);
        if (name.Length == 0)
        {
            return null;
        }

        string stem = Path.GetFileNameWithoutExtension(name);
        string[] from = Parts(FolderOf(model));
        string? best = null;
        (int Ending, int Up, int Down) nearest = (int.MaxValue, int.MaxValue, int.MaxValue);
        foreach ((string path, _) in database.Files)
        {
            string found = path[(path.LastIndexOf('/') + 1)..];
            int ending = found.Equals(name, StringComparison.OrdinalIgnoreCase) ? 0
                : TextureImporter.IsImage(found) && Path.GetFileNameWithoutExtension(found).Equals(stem, StringComparison.OrdinalIgnoreCase) ? 1
                : -1;
            if (ending < 0)
            {
                continue;
            }

            string[] to = Parts(FolderOf(path));
            int shared = Shared(from, to);
            (int, int, int) rank = (ending, from.Length - shared, to.Length - shared);
            if (rank.CompareTo(nearest) < 0 || (rank.CompareTo(nearest) == 0 && string.CompareOrdinal(path, best) < 0))
            {
                (best, nearest) = (path, rank);
            }
        }

        return best;
    }

    /// <summary>The last part of a path written on any machine, by either separator.</summary>
    private static string NameOf(string file) => file.Replace('\\', '/').Split('/')[^1];

    private static string FolderOf(string path)
    {
        int slash = path.Replace('\\', '/').LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash].Replace('\\', '/');
    }

    private static string[] Parts(string folder) => folder.Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static int Shared(string[] from, string[] to)
    {
        int shared = 0;
        while (shared < from.Length && shared < to.Length && from[shared].Equals(to[shared], StringComparison.OrdinalIgnoreCase))
        {
            shared++;
        }

        return shared;
    }

    /// <summary><paramref name="path"/> relative to <paramref name="folder"/>, both under the asset root, going up with <c>..</c> where it must.</summary>
    private static string Relative(string folder, string path)
    {
        string[] from = Parts(folder);
        string[] to = Parts(FolderOf(path));
        int shared = Shared(from, to);
        return string.Join('/', Enumerable.Repeat("..", from.Length - shared).Concat(to.Skip(shared)).Append(NameOf(path)));
    }
}
