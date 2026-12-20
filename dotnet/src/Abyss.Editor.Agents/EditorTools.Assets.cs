using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Abyss.Editor.Agents;

/// <remarks>
/// The tools for the game's assets, as the Inspector has them for a file or folder picked in the Project panel: a
/// texture's, a model's and a sound clip's import settings, which are written as its Apply writes them, the file
/// then imported again in the background; whether a file or folder is addressable, its address, labels and group,
/// written at once; and a material's shader, values and textures and a data asset's fields, each written to its file
/// as one step of the editor's undo. Import settings and addresses are not undone by Undo, as the Inspector's are
/// not. A file the Inspector shows with changes not applied is not changed under them.
/// </remarks>
public sealed partial class EditorTools
{
    /// <summary>The <c>inspect_asset</c> tool.</summary>
    [McpServerTool(Name = "inspect_asset", Title = "Inspect an asset", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("What the Inspector shows of a file or folder of the game's assets: its kind and identity; a texture's, a model's or a sound clip's import settings, each named by its Inspector label in camelCase (Filter Mode is filterMode) with what it may be set to, and a texture's own Max Size, Compression and Format for each platform; whether it is importing and why its last import failed; a material's shader, values and textures, with what its shader takes and the shaders it may run; a data asset's kind and fields, with what each field is; and whether it is addressable, its address, the key the game's code loads it by, its labels and group. A setting the Inspector hides or grays, as the others are set, is left out.")]
    public Task<string> InspectAsset(
        [Description("The file or folder, from the game's folder: assets/art/rock.png.")] string path,
        CancellationToken cancellationToken = default) =>
        Call(nameof(InspectAsset), token => _engine.Ask(world => Asset(world, Inspection(path)).ToJsonString(Written), token), cancellationToken);

    /// <summary>The <c>set_asset</c> tool.</summary>
    [McpServerTool(Name = "set_asset", Title = "Change an asset", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Changes a file or folder of the game's assets as its Inspector does: import settings, as inspect_asset names them, are written as Apply writes them, and the file is imported again in the background, every instance following; whether it is addressable, its address, labels and group are written at once; a material's shader, values and textures, and a data asset's fields, are written to its file, everything using it following. Settings are set in the Inspector's order, a texture's type first, as choosing one sets the mipmaps and wrap it starts with. Nothing is written if anything given is refused. A material's or a data asset's change is one step of the editor's undo; import settings and the address are not undone by Undo, as the Inspector's are not. Refused while the Inspector shows the file with changes not applied. Answers as inspect_asset does.")]
    public Task<string> SetAsset(
        [Description("The file or folder, from the game's folder: assets/art/rock.png.")] string path,
        [Description("Import settings by name, as inspect_asset gives them: {\"textureType\": \"sprite\", \"filterMode\": \"point\"}.")] JsonElement? settings = null,
        [Description("A texture's own settings for a platform, desktop, web, android or ios, in place of the Default's: {\"android\": {\"override\": true, \"maxSize\": 1024, \"compression\": \"lowQuality\", \"format\": \"astc6x6\"}}; override false gives it the Default's again.")] JsonElement? platforms = null,
        [Description("{\"addressable\": true, \"address\": \"rock\", \"labels\": [\"props\"], \"group\": \"Default\"}, each optional: labels replace its labels, a new one joining the project's; group is one of the project's groups. A file addressable through its folder is changed through the folder.")] JsonElement? address = null,
        [Description("A material's {\"shader\": \"shaders/glow.wesl\", \"values\": {\"metallic\": 1, \"base_color\": [1, 0.5, 0, 1]}, \"textures\": {\"base_color\": \"assets/art/rock.png\"}}, each optional, as inspect_asset names them: the shader first, the values and textures then those it takes; a color is linear; a texture null for none. Values another shader took stay in the file, for choosing it again.")] JsonElement? material = null,
        [Description("A data asset's fields by name, as inspect_asset gives them: {\"Speed\": 4, \"Name\": \"Ruby\", \"Model\": \"assets/props/gem.prefab\", \"Kind\": \"Rare\"}; a file it names by its path, or null for none; an enum's value by its name, a flags enum's as a list of them.")] JsonElement? fields = null,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(SetAsset),
            async token =>
            {
                await _engine.Ask(
                    world =>
                    {
                        Unasked();
                        Change(world, Inspection(path), settings, platforms, address, material, fields);
                        return true;
                    },
                    token).ConfigureAwait(false);

                // Asked again, after what the change posted to the world: a material read again from its file.
                return await _engine.Ask(world => Asset(world, Inspection(path)).ToJsonString(Written), token).ConfigureAwait(false);
            },
            cancellationToken);

    /// <summary>A file or folder of the game's assets, as the Project panel names it and as the engine does, and what the Inspector edits it through.</summary>
    private readonly record struct Inspected(string Path, string Asset, InspectedFileViewModel File);

    /// <summary>The file or folder <paramref name="path"/> names, with the view model the Inspector edits it through.</summary>
    private Inspected Inspection(string path)
    {
        string asset = UnderAssets(path);
        string item = _editor.Project.ItemPathOf(asset);
        return _editor.Project.InspectionOf(item) is { } file
            ? new Inspected(item, asset, file)
            : throw new McpException($"there is no file or folder at {path}");
    }

    /// <summary>What <c>inspect_asset</c> answers with.</summary>
    private JsonObject Asset(World world, Inspected asset)
    {
        AssetGuid id = _editor.Project.Database.IdOf(asset.Asset);
        var answer = new JsonObject
        {
            ["path"] = asset.Path,
            ["kind"] = KindOf(asset),
            ["id"] = id.Known ? id.ToString() : null,
        };

        switch (asset.File)
        {
            case ImportViewModel { IsImage: true } image:
                Described(answer, AssetSettings.Texture, image);
                if (AssetSettings.Sized(image))
                {
                    answer["platforms"] = AssetSettings.PlatformsOf(image);
                    answer["options"]!["platforms"] = AssetSettings.PlatformOptions;
                }

                Importing(answer, image.Importing, image.Problem);
                break;
            case ImportViewModel { IsModel: true } model:
                Described(answer, AssetSettings.Model, model);
                Importing(answer, model.Importing, model.Problem);
                break;
            case ImportViewModel other:
                answer["note"] = $"{other.WhyNot}.";
                break;
            case AudioClipViewModel clip:
                Described(answer, AssetSettings.Audio, clip);
                Importing(answer, clip.Importing, clip.Problem);
                break;
            case MaterialFileViewModel:
                MaterialOf(answer, world, asset);
                break;
            case DataAssetFileViewModel data:
                DataOf(answer, data);
                break;
        }

        if (asset.File.Address is { } held)
        {
            answer["address"] = Addressing(held);
        }

        return answer;
    }

    /// <summary>What a kind of asset is called: a texture, a model, an audio clip, a folder.</summary>
    private static string KindOf(Inspected asset) => asset.File switch
    {
        FolderInspectionViewModel => "folder",
        _ => AssetShelf.FlavorOf(asset.Path) switch
        {
            AssetFlavor.Image => "texture",
            AssetFlavor.Audio => "audio clip",
            AssetFlavor.Unknown => "file",
            AssetFlavor.UiDocument => "UI document",
            AssetFlavor.Controller => "animator controller",
            AssetFlavor.Imported => "imported file",
            var flavor => string.Concat(flavor.ToString().Select((letter, at) => char.IsUpper(letter) && at > 0 ? $" {char.ToLowerInvariant(letter)}" : char.ToLowerInvariant(letter).ToString())),
        },
    };

    /// <summary>Each setting of <paramref name="table"/> that means something now, by name, with what it may be set to.</summary>
    private static void Described<T>(JsonObject answer, IReadOnlyList<AssetSetting<T>> table, T file)
    {
        var settings = new JsonObject();
        var options = new JsonObject();
        foreach (AssetSetting<T> setting in table.Where(setting => setting.Means(file)))
        {
            settings[setting.Name] = setting.Read(file);
            if (setting.Options(file) is { } choices)
            {
                options[setting.Name] = choices;
            }
        }

        answer["settings"] = settings;
        answer["options"] = options;
    }

    private static void Importing(JsonObject answer, bool importing, string? problem)
    {
        answer["importing"] = importing;
        answer["problem"] = problem;
    }

    /// <summary>The address row: whether it is addressable, through what, its address and key, labels and group, and the project's groups and labels.</summary>
    private JsonObject Addressing(AddressViewModel address)
    {
        bool addressable = address.Addressable;
        var answer = new JsonObject
        {
            ["addressable"] = addressable,
            ["through"] = address.Through is { } folder ? _editor.Project.ItemPathOf(folder) : null,
            ["address"] = addressable ? address.Address : null,
            ["key"] = address.Key,
            ["labels"] = new JsonArray([.. address.Labels.Select(label => (JsonNode?)label)]),
            ["group"] = addressable ? address.Group : null,
            ["groups"] = new JsonArray([.. address.Groups.Select(group => (JsonNode?)group)]),
            ["projectLabels"] = new JsonArray([.. address.AllLabels.Select(label => (JsonNode?)label)]),
        };

        // A load of an address two files share finds the first by path.
        if (address.SharedWith is { Count: > 0 } shared)
        {
            answer["sameAddress"] = new JsonArray([.. shared.Select(path => (JsonNode?)_editor.Project.ItemPathOf(path))]);
        }

        if (address.Problem is { } problem)
        {
            answer["problem"] = problem;
        }

        return answer;
    }

    /// <summary>
    /// Sets what is given of an asset: its import settings and platforms' on the Inspector's view model of it,
    /// put back if anything given is refused, then written as Apply writes them; then a material's or a data
    /// asset's file, as one step of the editor's undo; then its address row. Everything given is checked before
    /// anything is written.
    /// </summary>
    private void Change(World world, Inspected asset, JsonElement? settings, JsonElement? platforms, JsonElement? address, JsonElement? material, JsonElement? fields)
    {
        if (settings is null && platforms is null && address is null && material is null && fields is null)
        {
            throw new McpException("give settings, platforms, address, material or fields to change");
        }

        IImportSettings? import = settings is not null || platforms is not null ? Importer(asset) : null;
        if (import is { Changed: true })
        {
            throw new McpException($"the Inspector shows changes to {asset.Path} not applied: the developer applies or reverts them first");
        }

        Action? readdress;
        Change? content;
        try
        {
            if (settings is { } named)
            {
                switch (import)
                {
                    case ImportViewModel { IsImage: true } image:
                        Set(AssetSettings.Texture, image, named, asset.Path);
                        break;
                    case ImportViewModel model:
                        Set(AssetSettings.Model, model, named, asset.Path);
                        break;
                    case AudioClipViewModel clip:
                        Set(AssetSettings.Audio, clip, named, asset.Path);
                        break;
                }
            }

            if (platforms is { } tabs)
            {
                AssetSettings.SetPlatforms(
                    import is ImportViewModel { IsImage: true } image && AssetSettings.Sized(image)
                        ? image
                        : throw new McpException($"{asset.Path} has no platforms' settings: only a texture's Max Size and Compression are its own on each platform, and not a 3D texture's or a cubemap's"),
                    tabs);
            }

            content = material is { } surface ? Rematerialed(world, asset, surface)
                : fields is { } given ? Refielded(asset, given)
                : null;
            readdress = address is { } row ? Readdressing(asset, row) : null;
        }
        catch (McpException)
        {
            import?.Revert.Execute();
            throw;
        }

        if (import is { Changed: true } && !Saved(import))
        {
            string note = import.Note;
            import.Revert.Execute();
            throw new McpException($"{asset.Path}'s settings were not written: {note}");
        }

        if (content is not null)
        {
            _editor.DoAssetForAgent(content);
        }

        readdress?.Invoke();
    }

    /// <summary>The Inspector's view model of an asset's import settings; refused for one that has none an agent sets.</summary>
    private static IImportSettings Importer(Inspected asset) => asset.File switch
    {
        ImportViewModel { Importable: true } import => import,
        AudioClipViewModel clip => clip,
        ImportViewModel { Flavor: AssetFlavor.Prefab or AssetFlavor.Scene or AssetFlavor.Font } other => throw new McpException($"{asset.Path} is {other.WhyNot}"),
        ImportViewModel other => throw new McpException($"{asset.Path} has no import settings: {other.WhyNot}"),
        _ => throw new McpException($"{asset.Path} has no import settings an agent sets: only a texture's, a model's and a sound clip's are"),
    };

    private static bool Saved(IImportSettings import) => import switch
    {
        ImportViewModel file => file.Save(),
        AudioClipViewModel clip => clip.Save(),
        _ => false,
    };

    /// <summary>Sets the settings <paramref name="given"/> by name, in the order of <paramref name="table"/>, each where it means something then.</summary>
    private static void Set<T>(IReadOnlyList<AssetSetting<T>> table, T file, JsonElement given, string path)
    {
        if (given.ValueKind != JsonValueKind.Object)
        {
            throw new McpException($"settings is an object of names and values, such as {{\"{table[0].Name}\": ...}}, not {given.GetRawText()}");
        }

        Dictionary<string, JsonElement> asked = new(StringComparer.Ordinal);
        foreach (JsonProperty each in given.EnumerateObject())
        {
            asked[table.FirstOrDefault(setting => AssetSettings.Same(setting.Name, each.Name))?.Name
                ?? throw new McpException($"{path} has no setting {each.Name}: its settings are {string.Join(", ", table.Select(setting => setting.Name))}")] = each.Value;
        }

        foreach (AssetSetting<T> setting in table)
        {
            if (!asked.TryGetValue(setting.Name, out JsonElement value))
            {
                continue;
            }

            if (!setting.Means(file))
            {
                throw new McpException($"{path}'s {setting.Name} means nothing as its other settings are: it is {setting.When}");
            }

            setting.Write(file, value);
        }
    }

    /// <summary>
    /// What an address row given asks for, every part of it checked before anything is written; how to write it.
    /// </summary>
    private Action Readdressing(Inspected asset, JsonElement given)
    {
        if (asset.File.Address is not { } row)
        {
            throw new McpException($"{asset.Path} is never addressable: a game loads no file of its kind by an address");
        }

        if (given.ValueKind != JsonValueKind.Object)
        {
            throw new McpException($"address is an object such as {{\"addressable\": true, \"address\": \"rock\"}}, not {given.GetRawText()}");
        }

        if (row.Through is { } folder)
        {
            throw new McpException($"{asset.Path} is addressable through its folder {_editor.Project.ItemPathOf(folder)}, which its address, labels and group are changed through");
        }

        bool? addressable = null;
        string? named = null;
        List<string>? labels = null;
        string? group = null;
        foreach (JsonProperty each in given.EnumerateObject())
        {
            switch (each.Name)
            {
                case "addressable":
                    addressable = each.Value.ValueKind is JsonValueKind.True or JsonValueKind.False
                        ? each.Value.GetBoolean()
                        : throw new McpException($"addressable is true or false, not {each.Value.GetRawText()}");
                    break;
                case "address":
                    named = each.Value.ValueKind == JsonValueKind.String ? each.Value.GetString()!.Trim() : throw new McpException($"address is a string, not {each.Value.GetRawText()}");
                    if (named.Length > 0 && AssetAddress.Problem(named) is { } why)
                    {
                        throw new McpException($"'{named}' cannot be an address: {why}");
                    }

                    break;
                case "labels":
                    labels = each.Value.ValueKind == JsonValueKind.Array && each.Value.EnumerateArray().All(label => label.ValueKind == JsonValueKind.String && label.GetString()!.Trim().Length > 0)
                        ? [.. each.Value.EnumerateArray().Select(label => label.GetString()!.Trim()).Distinct(StringComparer.Ordinal)]
                        : throw new McpException($"labels is a list of words, not {each.Value.GetRawText()}");
                    break;
                case "group":
                    IReadOnlyList<string> groups = row.Groups;
                    group = each.Value.ValueKind == JsonValueKind.String && groups.Contains(each.Value.GetString()!, StringComparer.Ordinal)
                        ? each.Value.GetString()!
                        : throw new McpException($"group is one of the project's groups, {string.Join(", ", groups)}, not {each.Value.GetRawText()}: the Addressables window makes another");
                    break;
                default:
                    throw new McpException($"address has no {each.Name}: it has addressable, address, labels and group");
            }
        }

        if (!(addressable ?? row.Addressable) && (named is not null || labels is not null || group is not null))
        {
            throw new McpException($"{asset.Path} has no address, labels or group while it is not addressable: give \"addressable\": true with them");
        }

        return () =>
        {
            if (addressable is { } ticked)
            {
                row.Addressable = ticked;
            }

            if (named is not null)
            {
                row.Rename(named);
            }

            if (labels is not null)
            {
                foreach (string label in row.Labels.Where(label => !labels.Contains(label, StringComparer.Ordinal)).ToList())
                {
                    row.Toggle(label);
                }

                foreach (string label in labels)
                {
                    row.AddLabel(label);
                }
            }

            if (group is not null)
            {
                row.Group = group;
            }

            if (row.Problem is { } problem)
            {
                throw new McpException(problem);
            }
        };
    }
}
