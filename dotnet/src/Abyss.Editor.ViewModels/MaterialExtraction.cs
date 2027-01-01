using System.Globalization;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>One of a model's materials in its inspector's Materials section.</summary>
/// <param name="Name">What it is known by: its name in the file, or its label's, <c>Material0</c>, for one the file names nothing.</param>
/// <param name="File">The material file it is drawn as, by its path under the asset root now; null for the model's own.</param>
public sealed record ModelMaterialSlot(string Name, string? File);

/// <summary>
/// Extract Materials: each of a model's materials written as a material file of the project, with
/// the images the model carries written out beside them, so it can be edited as any material is -
/// and given to the material it was made of.
/// </summary>
/// <remarks>
/// <para>
/// <b>In a folder of their own beside the model</b>, <see cref="Folder"/>: a <c>.mat</c> for each
/// material, named as the material is, of Bevy's own surface with the numbers the model's prefab
/// draws it with; and each image the model carries, <c>battler_Skin.png</c>, imported as the
/// model's import read it - a normal map as a normal map. An image beside the model is named where
/// it is. Nothing already there is written over: a name taken is numbered.
/// </para>
/// </remarks>
public static class MaterialExtraction
{
    /// <summary>The folder beside a model its materials are written into.</summary>
    public const string Folder = "materials";

    /// <summary>The folder a model's materials are written into, by its path under the asset root.</summary>
    /// <param name="model">The model, by its path under the asset root.</param>
    public static string FolderOf(string model)
    {
        ArgumentNullException.ThrowIfNull(model);
        string parent = Path.GetDirectoryName(model.Replace('\\', '/'))?.Replace('\\', '/') ?? string.Empty;
        return parent.Length == 0 ? Folder : $"{parent}/{Folder}";
    }

    /// <summary>
    /// Writes each of a model's materials, once for each name, as a material file in
    /// <see cref="FolderOf"/>, the images it carries beside them, and gives each file an identity.
    /// </summary>
    /// <param name="database">The project's files: the asset root, and where each new file's identity is written.</param>
    /// <param name="model">The model, by its path under the asset root.</param>
    /// <param name="described">What its import says of it.</param>
    /// <param name="notes">What could not be written, in words.</param>
    /// <returns>What each material written is drawn as now: the file written for it.</returns>
    public static MaterialRemap Extract(AssetDatabase database, string model, ModelDescription described, List<string> notes)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(model);
        ArgumentNullException.ThrowIfNull(described);
        ArgumentNullException.ThrowIfNull(notes);

        string folder = FolderOf(model);
        try
        {
            Directory.CreateDirectory(database.OnDisk(folder));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            notes.Add($"{folder} could not be made: {error.Message}");
            return MaterialRemap.None;
        }

        Dictionary<int, string> images = Images(database, model, described, folder, notes);
        string? ImageOf(int? index)
        {
            if (index is not int at || at < 0 || at >= described.Textures.Count)
            {
                return null;
            }

            return images.TryGetValue(at, out string? written)
                ? written
                : described.Textures[at].File is { } file ? ModelPrefab.BesideOf(model, file) : null;
        }

        MaterialRemap made = MaterialRemap.None;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModelMaterial material in described.Materials)
        {
            string name = ModelPrefab.NameOf(material);
            if (!seen.Add(name))
            {
                continue;
            }

            string path = Unique(database, folder, Safe(name), MaterialFiles.Extension);
            JsonObject file = Describe(database, material, ImageOf);
            try
            {
                File.WriteAllText(database.OnDisk(path), MaterialFileViewModel.Text(file));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                notes.Add($"{path} could not be written: {error.Message}");
                continue;
            }

            if (!database.Set(path, ImportSettings.NothingSaid) || database.IdOf(path) is not { Known: true } id)
            {
                notes.Add($"{path} was written but could not be given an identity");
                continue;
            }

            made = made.With(name, new RemappedMaterial(id, path));
        }

        return made;
    }

    /// <summary>
    /// Each image the model carries written out beside its materials, by its texture's place in
    /// the description, with the settings its import read it with; none where it carries none.
    /// </summary>
    private static Dictionary<int, string> Images(AssetDatabase database, string model, ModelDescription described, string folder, List<string> notes)
    {
        var written = new Dictionary<int, string>();
        if (!described.Textures.Any(texture => texture.File is null && texture.Problem is null))
        {
            return written;
        }

        string scratch = Path.Combine(Path.GetTempPath(), $"abyss-extract-{Guid.NewGuid():N}");
        try
        {
            ModelImporter.ExtractImages(database.OnDisk(model), scratch, database.Located(model).Root);
            string stem = Path.GetFileNameWithoutExtension(model);
            for (int at = 0; at < described.Textures.Count; at++)
            {
                ModelTexture texture = described.Textures[at];
                if (texture.File is not null || texture.Problem is not null)
                {
                    continue;
                }

                // Written out by its place, as the import keeps it, and named by its label.
                string placed = "Texture" + at.ToString(CultureInfo.InvariantCulture);
                if (Directory.EnumerateFiles(scratch, placed + ".*").FirstOrDefault() is not { } image)
                {
                    notes.Add($"its {texture.Label} could not be written out, so its materials are written without it");
                    continue;
                }

                string path = Unique(database, folder, Safe($"{stem}_{ModelLabels.Named(texture.Label)}"), Path.GetExtension(image));
                File.Move(image, database.OnDisk(path));
                database.Set(path, texture.Settings);
                written[at] = path;
            }
        }
        catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException)
        {
            notes.Add($"the images it carries could not be written out, so its materials are written without them: {error.Message}");
        }
        finally
        {
            try
            {
                if (Directory.Exists(scratch))
                {
                    Directory.Delete(scratch, recursive: true);
                }
            }
            catch (IOException)
            {
                // Left in the temporary folder, which is what it is for.
            }
        }

        return written;
    }

    /// <summary>A material file of Bevy's own surface saying what the model's prefab draws a material with.</summary>
    private static JsonObject Describe(AssetDatabase database, ModelMaterial material, Func<int?, string?> imageOf)
    {
        SceneMaterial surface = material.Surface;
        var values = new JsonObject
        {
            ["base_color"] = new JsonArray(surface.BaseColor.R, surface.BaseColor.G, surface.BaseColor.B, surface.BaseColor.A),
            ["metallic"] = surface.Metallic,
            ["perceptual_roughness"] = surface.Roughness,
        };

        if (surface.Emissive.R != 0 || surface.Emissive.G != 0 || surface.Emissive.B != 0)
        {
            values["emissive"] = new JsonArray(surface.Emissive.R, surface.Emissive.G, surface.Emissive.B, surface.Emissive.A);
        }

        if (surface.AlphaMode != AlphaMode.Opaque)
        {
            values["alpha_mode"] = AlphaName(surface.AlphaMode);
        }

        if (surface.AlphaMode == AlphaMode.Mask)
        {
            values["alpha_cutoff"] = surface.AlphaCutoff;
        }

        if (surface.DoubleSided)
        {
            values["double_sided"] = true;
        }

        if (surface.Unlit)
        {
            values["unlit"] = true;
        }

        if (surface.VertexColors)
        {
            values["vertex_colors"] = true;
        }

        // Where the model's file moves its textures, KHR_texture_transform or an FBX texture's UV transform.
        var plain = new SceneMaterial();
        if (surface.TilingX != plain.TilingX || surface.TilingY != plain.TilingY)
        {
            values["tiling"] = new JsonArray(surface.TilingX, surface.TilingY);
        }

        if (surface.OffsetX != plain.OffsetX || surface.OffsetY != plain.OffsetY)
        {
            values["offset"] = new JsonArray(surface.OffsetX, surface.OffsetY);
        }

        // Where the model's file lays a texture by its second set of texture coordinates.
        if (surface.Uv1Textures != StandardTextures.None)
        {
            values["uv1_textures"] = new JsonArray([.. MaterialFiles.StandardSlots
                .Where(slot => (surface.Uv1Textures & slot.Texture) != 0)
                .Select(slot => (JsonNode?)slot.Slot)]);
        }

        var textures = new JsonObject();
        var ids = new JsonObject();
        foreach ((string slot, int? index) in new (string, int?)[]
        {
            ("base_color", material.BaseColorTexture),
            ("emissive", material.EmissiveTexture),
            ("metallic_roughness", material.MetallicRoughnessTexture),
            ("normal_map", material.NormalTexture),
            ("occlusion", material.OcclusionTexture),
        })
        {
            if (imageOf(index) is not { } image)
            {
                continue;
            }

            textures[slot] = image;
            if (database.IdOf(image) is { Known: true } id)
            {
                ids[slot] = id.ToString();
            }
        }

        var file = new JsonObject
        {
            ["abyssMaterial"] = MaterialFiles.Version,
            ["shader"] = MaterialFiles.Standard,
            ["values"] = values,
        };

        if (textures.Count > 0)
        {
            file["textures"] = textures;
        }

        if (ids.Count > 0)
        {
            file["ids"] = ids;
        }

        return file;
    }

    /// <summary>How a material file names an alpha mode.</summary>
    private static string AlphaName(AlphaMode kind) => kind switch
    {
        AlphaMode.Mask => "mask",
        AlphaMode.Blend => "blend",
        AlphaMode.Premultiplied => "premultiplied",
        AlphaMode.AlphaToCoverage => "alpha_to_coverage",
        AlphaMode.Add => "add",
        AlphaMode.Multiply => "multiply",
        _ => "opaque",
    };

    /// <summary>A name with what a file name cannot hold made underscores.</summary>
    private static string Safe(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string safe = new([.. name.Select(character => invalid.Contains(character) || character is '/' or '\\' ? '_' : character)]);
        return safe.Trim().TrimEnd('.').Length == 0 ? "Material" : safe.Trim().TrimEnd('.');
    }

    /// <summary><c>folder/name.ext</c>, or <c>folder/name 2.ext</c> and on where it is taken, by its path under the asset root.</summary>
    private static string Unique(AssetDatabase database, string folder, string name, string extension)
    {
        string path = $"{folder}/{name}{extension}";
        for (int suffix = 2; AssetCopy.Taken(database.OnDisk(path)); suffix++)
        {
            path = string.Create(CultureInfo.InvariantCulture, $"{folder}/{name} {suffix}{extension}");
        }

        return path;
    }
}
