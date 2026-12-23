using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The files a scene, a prefab or a material file names: its assets, the files its fields name, the
/// images its sprites and UI images draw, the materials and meshes its renderers draw with, the
/// stylesheets a UI document names, and the maps a Terrain's layers are; what a build packs and an
/// add-on carries.
/// </summary>
internal static partial class SceneReferences
{
    /// <summary>The files a scene or a prefab names: its assets, the file each field naming one names, and the image each sprite and UI image draws, by where each is now.</summary>
    internal static IEnumerable<string> Reached(SceneDocument document, AssetDatabase database)
    {
        foreach (SceneAsset asset in document.Assets)
        {
            if (database.Resolve(asset.Guid, asset.Path) is { } path)
            {
                yield return PackBuilder.Normal(AssetDatabase.Source(path));
            }
        }

        foreach (SceneReference reference in document.Entities.SelectMany(entity => References(entity.Components, entity.Overrides)))
        {
            if (database.Resolve(reference.Guid, reference.Path) is { } path)
            {
                yield return PackBuilder.Normal(AssetDatabase.Source(path));
            }
        }
    }

    /// <summary>The files of a package's own kind a scene's or a prefab's <see cref="FileRef"/> fields name, by where each is now.</summary>
    internal static IEnumerable<string> FilesNamed(SceneDocument document, AssetDatabase database) =>
        document.Entities
            .SelectMany(entity => References(entity.Components, entity.Overrides))
            .Where(reference => reference.Kind == FieldAsset.File)
            .Select(reference => database.Resolve(reference.Guid, reference.Path))
            .OfType<string>()
            .Select(path => PackBuilder.Normal(AssetDatabase.Source(path)));

    private static IEnumerable<SceneReference> References(List<SceneComponent> components, List<SceneOverride> overrides) =>
        components.SelectMany(component => component.Fields.SelectMany(field => field.Reference is { } reference ? [reference] : DrawnImage(component, field) is { } image ? [image] : DrawnMaterial(component, field) is { } material ? [material] : DrawnMesh(component, field) is { } mesh ? [mesh] : Sheets(component, field).Concat(TerrainMaps(component, field))))
            .Concat(overrides.SelectMany(over => References(over.Components, over.Overrides)));

    /// <summary>
    /// The images a Terrain's layers are made of, as the engine keeps them among its choices - a list,
    /// each layer's <c>color</c>, <c>normal</c> and <c>mask</c> written as a sprite's image is,
    /// <c>{"image":"ground/grass.png","guid":"..."}</c> or null - or none for any other field.
    /// </summary>
    private static IEnumerable<SceneReference> TerrainMaps(SceneComponent component, SceneField field)
    {
        if (component.Name != TerrainEditor.Component || field.Name != TerrainEditor.Layers || field.Choice is not string value)
        {
            return [];
        }

        try
        {
            using var read = System.Text.Json.JsonDocument.Parse(value);
            if (read.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return [];
            }

            List<SceneReference> named = [];
            foreach (System.Text.Json.JsonElement layer in read.RootElement.EnumerateArray())
            {
                foreach (string map in (string[])["color", "normal", "mask"])
                {
                    if (layer.ValueKind == System.Text.Json.JsonValueKind.Object
                        && layer.TryGetProperty(map, out System.Text.Json.JsonElement image)
                        && image.ValueKind == System.Text.Json.JsonValueKind.Object
                        && image.TryGetProperty("image", out System.Text.Json.JsonElement path)
                        && path.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        string? guid = image.TryGetProperty("guid", out System.Text.Json.JsonElement id) && id.ValueKind == System.Text.Json.JsonValueKind.String
                            ? id.GetString()
                            : null;
                        named.Add(new SceneReference(FieldAsset.None, path.GetString(), AssetGuid.Parse(guid)));
                    }
                }
            }

            return named;
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    /// <summary>The component a UI document's top element names its stylesheets in.</summary>
    private const string UiSheetsComponent = "UiStyleSheets";

    /// <summary>
    /// The stylesheets a UI document's top element names, as the engine keeps them among its choices -
    /// <c>[{"css":"ui/menu.css","guid":"..."}]</c> - or none for any other field.
    /// </summary>
    private static IEnumerable<SceneReference> Sheets(SceneComponent component, SceneField field)
    {
        if (component.Name != UiSheetsComponent || field.Name != "sheets" || field.Choice is not string value)
        {
            return [];
        }

        try
        {
            using var read = System.Text.Json.JsonDocument.Parse(value);
            if (read.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return [];
            }

            List<SceneReference> named = [];
            foreach (System.Text.Json.JsonElement sheet in read.RootElement.EnumerateArray())
            {
                if (sheet.ValueKind == System.Text.Json.JsonValueKind.Object
                    && sheet.TryGetProperty("css", out System.Text.Json.JsonElement path)
                    && path.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    string? guid = sheet.TryGetProperty("guid", out System.Text.Json.JsonElement id) && id.ValueKind == System.Text.Json.JsonValueKind.String
                        ? id.GetString()
                        : null;
                    named.Add(new SceneReference(FieldAsset.None, path.GetString(), AssetGuid.Parse(guid)));
                }
            }

            return named;
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// The sheets a stylesheet imports, as it writes them: <c>@import "base.css";</c> and
    /// <c>@import url(/ui/base.css);</c>; <see cref="StyleSheetFiles.Resolved"/> gives the file each names.
    /// </summary>
    internal static IEnumerable<string> Imported(string css)
    {
        foreach (System.Text.RegularExpressions.Match import in ImportRule().Matches(css))
        {
            string path = import.Groups["quoted"].Success ? import.Groups["quoted"].Value : import.Groups["url"].Value.Trim().Trim('"', '\'');
            if (path.Length > 0)
            {
                yield return path;
            }
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex("""@import\s+(?:["'](?<quoted>[^"']+)["']|url\(\s*(?<url>[^)]*)\))""")]
    private static partial System.Text.RegularExpressions.Regex ImportRule();

    /// <summary>Bevy's component a UI element draws an image with, which keeps it as a sprite does.</summary>
    private const string UiImageComponent = "ImageNode";

    /// <summary>The engine's grid of tiles, and the choice it keeps its tile set at as a sprite keeps its image.</summary>
    private const string TilemapComponent = "Tilemap";

    private const string TilemapTileset = "tileset";

    /// <summary>
    /// The material file a UI element, a sprite, a particle emitter, a Trail or a Line is drawn with, or an emitter's
    /// trails, as the engine keeps it among their choices - <c>{"material":"ui/fill.mat","guid":"..."}</c> - or null for any other
    /// field and for none.
    /// </summary>
    private static SceneReference? DrawnMaterial(SceneComponent component, SceneField field)
    {
        if (component.Name is not (UiMaterialEditor.Component or SpriteEditor.MaterialComponent or ParticleEmitterEditor.Component or TrailEditor.Component or LineEditor.Component) || field.Name is not ("material" or ParticleEmitterEditor.TrailMaterial) || field.Choice is not string value)
        {
            return null;
        }

        try
        {
            using var read = System.Text.Json.JsonDocument.Parse(value);
            System.Text.Json.JsonElement root = read.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object
                || !root.TryGetProperty("material", out System.Text.Json.JsonElement path)
                || path.ValueKind != System.Text.Json.JsonValueKind.String)
            {
                return null;
            }

            string? guid = root.TryGetProperty("guid", out System.Text.Json.JsonElement id) && id.ValueKind == System.Text.Json.JsonValueKind.String
                ? id.GetString()
                : null;
            return new SceneReference(FieldAsset.None, path.GetString(), AssetGuid.Parse(guid));
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The image file a sprite or a UI element's <c>ImageNode</c> draws, or a particle emitter's
    /// texture or its trails', a Trail's or a Line's, a Tilemap's tile set, a Skybox's cubemap, a Fog
    /// Volume's density texture, a Particle Force Field's Vector Field or a camera's clouds' textures, as the engine keeps it among their choices -
    /// <c>{"image":"sprites/hero.png","guid":"..."}</c> - or null for any other
    /// field, and for one drawing one of the engine's shapes, which every game has.
    /// </summary>
    private static SceneReference? DrawnImage(SceneComponent component, SceneField field)
    {
        bool drawn = component.Name is SpriteEditor.Component or UiImageComponent
            ? field.Name == SpriteImageRow.Path
            : component.Name == ParticleEmitterEditor.Component ? field.Name is ParticleEmitterEditor.Texture or ParticleEmitterEditor.TrailTexture
            : component.Name == TilemapComponent ? field.Name == TilemapTileset
            : component.Name == SkyboxEditor.Component ? field.Name == SkyboxEditor.Image
            : component.Name == FogVolumeEditor.Component ? field.Name == FogVolumeEditor.DensityTexture
            : component.Name == ForceFieldEditor.Component ? field.Name == ForceFieldEditor.VectorField
            : component.Name == CloudsEditor.Component ? field.Name is CloudsEditor.ShapeTexture or CloudsEditor.DetailTexture or CloudsEditor.WeatherTexture
            : component.Name is TrailEditor.Component or LineEditor.Component && field.Name == TrailEditor.Texture;
        if (!drawn || field.Choice is not string value)
        {
            return null;
        }

        try
        {
            using var read = System.Text.Json.JsonDocument.Parse(value);
            System.Text.Json.JsonElement root = read.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object
                || !root.TryGetProperty("image", out System.Text.Json.JsonElement path)
                || path.ValueKind != System.Text.Json.JsonValueKind.String)
            {
                return null;
            }

            string? guid = root.TryGetProperty("guid", out System.Text.Json.JsonElement id) && id.ValueKind == System.Text.Json.JsonValueKind.String
                ? id.GetString()
                : null;
            return new SceneReference(FieldAsset.None, path.GetString(), AssetGuid.Parse(guid));
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The model a particle emitter's mesh is one of, as the engine keeps it among its choices -
    /// <c>{"mesh":"models/rock.gltf#Mesh0/Primitive0","guid":"..."}</c> - or null for any other field,
    /// for none, and for one of the engine's built-in meshes, which every game has.
    /// </summary>
    private static SceneReference? DrawnMesh(SceneComponent component, SceneField field)
    {
        if (component.Name != ParticleEmitterEditor.Component || field.Name != ParticleEmitterEditor.Mesh || field.Choice is not string value)
        {
            return null;
        }

        try
        {
            using var read = System.Text.Json.JsonDocument.Parse(value);
            System.Text.Json.JsonElement root = read.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object
                || !root.TryGetProperty("mesh", out System.Text.Json.JsonElement path)
                || path.GetString() is not { } mesh)
            {
                return null;
            }

            string? guid = root.TryGetProperty("guid", out System.Text.Json.JsonElement id) && id.ValueKind == System.Text.Json.JsonValueKind.String
                ? id.GetString()
                : null;
            int label = mesh.IndexOf('#', StringComparison.Ordinal);
            return new SceneReference(FieldAsset.None, label < 0 ? mesh : mesh[..label], AssetGuid.Parse(guid));
        }
        catch (Exception unread) when (unread is System.Text.Json.JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>What a material file names: its images, by where each is now, and its shader in the game's shaders folder, or null for Bevy's own.</summary>
    internal static (IEnumerable<string> Images, string? Shader) Named(string json, AssetDatabase database)
    {
        using var read = System.Text.Json.JsonDocument.Parse(json);
        System.Text.Json.JsonElement root = read.RootElement;
        var ids = new Dictionary<string, AssetGuid>(StringComparer.Ordinal);
        if (root.TryGetProperty("ids", out System.Text.Json.JsonElement named) && named.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            foreach (System.Text.Json.JsonProperty id in named.EnumerateObject())
            {
                ids[id.Name] = AssetGuid.Parse(id.Value.GetString());
            }
        }

        List<string> images = [];
        if (root.TryGetProperty("textures", out System.Text.Json.JsonElement textures) && textures.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            foreach (System.Text.Json.JsonProperty texture in textures.EnumerateObject())
            {
                if (database.Resolve(ids.GetValueOrDefault(texture.Name), texture.Value.GetString()) is { } path)
                {
                    images.Add(PackBuilder.Normal(path));
                }
            }
        }

        // Its path in its shaders folder: the game's, or a package's after its id.
        string? shader = root.TryGetProperty("shader", out System.Text.Json.JsonElement program) ? program.GetString() : null;
        return (images, shader is null ? null : PackagePath.ShaderIn(shader));
    }
}
