using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using ModelContextProtocol;

namespace Abyss.Editor.Agents;

/// <remarks>
/// What an asset's own file holds, as the Inspector edits it in place: a material's shader, values and textures, and a
/// data asset's fields. A change to either is written to its file and is one step of the editor's undo, named for the
/// agent, as the Inspector's own edits of them are.
/// </remarks>
public sealed partial class EditorTools
{
    /// <summary>What a material file's <c>alpha_mode</c> may say: each mode by the name the engine reads it by (material_file.rs, <c>alpha_named</c>).</summary>
    private static readonly string[] AlphaModes = [.. Enum.GetValues<AlphaMode>().Select(mode => JsonNamingPolicy.SnakeCaseLower.ConvertName(mode.ToString()))];

    /// <summary>Bevy's own surface's five textures, by the names a material file gives their slots.</summary>
    private static readonly string[] StandardSlots = [.. MaterialFiles.StandardSlots.Select(slot => slot.Slot)];

    /// <summary>
    /// What Bevy's own surface takes, by the names a material file gives them (rust/crates/abyss-core/src/asset/material_file.rs,
    /// <c>MaterialFile::standard</c> and <c>STANDARD_TEXTURES</c>): the spec's numbers, its switches, its alpha mode, the textures
    /// it lays by the second UV set and its five textures.
    /// </summary>
    private static readonly MaterialTakes StandardTakes = new(
        [
            .. MaterialSpec.Fields.Select(field => new MaterialValue(field.Name, field.Kind, field.Count, field.Range, Color: field.Name is "base_color" or "emissive", Hdr: field.Name == "emissive")),
            new MaterialValue("unlit", FieldKind.Bool, 1),
            new MaterialValue("double_sided", FieldKind.Bool, 1),
            new MaterialValue("flip_normal_map_y", FieldKind.Bool, 1),
            new MaterialValue("vertex_colors", FieldKind.Bool, 1),
            new MaterialValue("alpha_mode", FieldKind.U32, 1, Words: AlphaModes),
            new MaterialValue("uv1_textures", FieldKind.U32, 1, Words: StandardSlots, List: true),
        ],
        StandardSlots);

    /// <summary>
    /// One value a material takes: what kind of number it is and how many, the ends it goes between, whether it is a color;
    /// or the words it may be, and whether it is a list of any of them.
    /// </summary>
    private sealed record MaterialValue(string Name, FieldKind Kind, int Count, FieldRange? Range = null, bool Color = false, bool Hdr = false, IReadOnlyList<string>? Words = null, bool List = false);

    /// <summary>What a material running a shader takes: its values, and its textures by their slots' names.</summary>
    private sealed record MaterialTakes(IReadOnlyList<MaterialValue> Values, IReadOnlyList<string> Textures);

    /// <summary>
    /// What a material running <paramref name="shader"/> takes, the shader as a material file names it: Bevy's own
    /// surface's, or a game's shader's values and textures with the alpha mode and the sides every one of them is drawn by
    /// (material_file.rs, <c>shader_alpha</c> and <c>shader_double_sided</c>).
    /// </summary>
    private static MaterialTakes TakesOf(World world, string shader)
    {
        if (shader == MaterialFiles.Standard)
        {
            return StandardTakes;
        }

        ShaderLayout layout = world.LayoutOf(world.LoadShader(PackagePath.ShaderIn(shader) ?? throw new McpException($"{shader} is no file of a shaders folder")));
        return new MaterialTakes(
            [
                .. layout.Values.Select(value => new MaterialValue(value.Name, value.Kind, value.Count, value.Range, value.IsColor, value.IsHdr)),
                new MaterialValue("alpha_mode", FieldKind.U32, 1, Words: AlphaModes),
                new MaterialValue("double_sided", FieldKind.Bool, 1),
            ],
            [.. layout.Textures.OfType<string>()]);
    }

    /// <summary>The shaders a material may run, as its file names them: Bevy's own surface, then the game's and each package's.</summary>
    private List<string> MaterialShaders() => [MaterialFiles.Standard, .. _editor.Project.Shaders.Select(PackagePath.ShaderNamed)];

    /// <summary>The shader a material file's document runs, as it names it.</summary>
    private static string ShaderOf(JsonObject file) =>
        file["shader"] is JsonValue named && named.TryGetValue(out string? shader) ? shader : MaterialFiles.Standard;

    /// <summary>A material file's shader, values and textures as its material holds them now, what its shader takes, and the shaders it may run.</summary>
    private void MaterialOf(JsonObject answer, World world, Inspected asset)
    {
        answer["shaders"] = new JsonArray([.. MaterialShaders().Select(shader => (JsonNode?)shader)]);
        JsonObject file;
        MaterialTakes takes;
        try
        {
            file = Parsed(world.MaterialFileText(world.LoadMaterial(asset.Asset)), asset.Path);
            takes = TakesOf(world, ShaderOf(file));
        }
        catch (AbyssException refused)
        {
            answer["problem"] = refused.Detail;
            return;
        }

        JsonObject values = file["values"] as JsonObject ?? [];
        JsonObject textures = file["textures"] as JsonObject ?? [];
        answer["material"] = new JsonObject
        {
            ["shader"] = ShaderOf(file),
            ["values"] = new JsonObject(takes.Values
                .Where(value => values[value.Name] is not null)
                .Select(value => KeyValuePair.Create(value.Name, values[value.Name]?.DeepClone()))),
            ["textures"] = new JsonObject(takes.Textures.Select(slot => KeyValuePair.Create(
                slot,
                textures[slot] is JsonValue held && held.TryGetValue(out string? image) && image.Length > 0 ? (JsonNode?)_editor.Project.ItemPathOf(image) : null))),
        };
        answer["takes"] = new JsonObject
        {
            ["values"] = new JsonObject(takes.Values.Select(value => KeyValuePair.Create(value.Name, (JsonNode?)Described(value)))),
            ["textures"] = new JsonArray([.. takes.Textures.Select(slot => (JsonNode?)slot)]),
        };
    }

    /// <summary>What a value a material takes is: its kind, how many numbers, the ends it goes between, whether it is a color, the words it may be.</summary>
    private static JsonObject Described(MaterialValue value)
    {
        var described = new JsonObject { ["kind"] = value.Words is null ? KindName(value.Kind) : value.List ? "words" : "word" };
        if (value.Count > 1)
        {
            described["count"] = value.Count;
        }

        if (value.Range is { } range)
        {
            described["min"] = range.Min;
            described["max"] = range.Max;
        }

        if (value.Color)
        {
            described["color"] = true;
            described["hdr"] = value.Hdr;
        }

        if (value.Words is { } words)
        {
            described["options"] = new JsonArray([.. words.Select(word => (JsonNode?)word)]);
        }

        return described;
    }

    /// <summary>
    /// The change a material file is to have to say what <paramref name="given"/> asks for - its shader, values and
    /// textures - every part checked against what the shader it is to run takes; null where it says that already.
    /// </summary>
    private MaterialFileChange? Rematerialed(World world, Inspected asset, JsonElement given)
    {
        if (asset.File is not MaterialFileViewModel)
        {
            throw new McpException($"{asset.Path} has no shader, values or textures: only a material file's .mat has");
        }

        if (given.ValueKind != JsonValueKind.Object)
        {
            throw new McpException($"material is an object such as {{\"shader\": \"standard\", \"values\": {{\"metallic\": 1}}}}, not {given.GetRawText()}");
        }

        string before = _editor.Saver.Read(asset.Asset) ?? throw new McpException($"{asset.Path} cannot be read");
        JsonObject file = Parsed(before, asset.Path);
        string shader = ShaderOf(file);
        JsonElement? values = null;
        JsonElement? textures = null;
        foreach (JsonProperty each in given.EnumerateObject())
        {
            switch (each.Name)
            {
                case "shader":
                    shader = Shader(each.Value);
                    MaterialFileViewModel.Run(file, shader == MaterialFiles.Standard ? MaterialFileViewModel.StandardName : PackagePath.ShaderIn(shader)!, _editor.Project.IdentityOf);
                    break;
                case "values":
                    values = each.Value;
                    break;
                case "textures":
                    textures = each.Value;
                    break;
                default:
                    throw new McpException($"material has no {each.Name}: it has shader, values and textures");
            }
        }

        MaterialTakes takes;
        try
        {
            takes = TakesOf(world, shader);
        }
        catch (AbyssException refused)
        {
            throw new McpException($"{shader} cannot be read: {refused.Detail}");
        }

        string runs = shader == MaterialFiles.Standard ? "Bevy's own surface" : shader;
        if (values is { } named)
        {
            if (named.ValueKind != JsonValueKind.Object)
            {
                throw new McpException($"values is an object of names and values, such as {{\"{takes.Values[0].Name}\": ...}}, not {named.GetRawText()}");
            }

            if (file["values"] is not JsonObject held)
            {
                held = [];
                file["values"] = held;
            }

            foreach (JsonProperty each in named.EnumerateObject())
            {
                MaterialValue value = takes.Values.FirstOrDefault(value => value.Name == each.Name)
                    ?? throw new McpException($"{runs} takes no value {each.Name}: it takes {string.Join(", ", takes.Values.Select(value => value.Name))}");
                // An empty list is said by saying nothing, as the engine writes the file.
                JsonNode said = Checked(value, each.Value);
                if (said is JsonArray { Count: 0 })
                {
                    held.Remove(value.Name);
                }
                else
                {
                    held[value.Name] = said;
                }
            }
        }

        if (textures is { } slots)
        {
            if (slots.ValueKind != JsonValueKind.Object)
            {
                throw new McpException($"textures is an object of slots and images, such as {{\"base_color\": \"assets/art/rock.png\"}}, not {slots.GetRawText()}");
            }

            foreach (JsonProperty each in slots.EnumerateObject())
            {
                string slot = takes.Textures.FirstOrDefault(slot => slot == each.Name)
                    ?? throw new McpException(takes.Textures.Count == 0
                        ? $"{runs} takes no texture"
                        : $"{runs} has no texture {each.Name}: its textures are {string.Join(", ", takes.Textures)}");
                string? image = each.Value.ValueKind switch
                {
                    JsonValueKind.Null => null,
                    JsonValueKind.String => Image(each.Value.GetString()!),
                    _ => throw new McpException($"a texture is an image's path, such as assets/art/rock.png, or null for none, not {each.Value.GetRawText()}"),
                };
                MaterialFileViewModel.Fill(file, slot, image, _editor.Project.IdentityOf);
            }
        }

        string after = MaterialFileViewModel.Text(file);
        return after == before ? null : new MaterialFileChange(asset.Asset, before, after, $"set {Path.GetFileName(asset.Asset)}");
    }

    /// <summary>A shader a material may run, as its file names it, from its name as given: <c>standard</c>, <c>shaders/glow.wesl</c> or <c>glow.wesl</c>.</summary>
    private string Shader(JsonElement given)
    {
        List<string> shaders = MaterialShaders();
        string named = given.ValueKind == JsonValueKind.String ? given.GetString()!.Trim().Replace('\\', '/') : string.Empty;
        return shaders.FirstOrDefault(shader => string.Equals(shader, named, StringComparison.OrdinalIgnoreCase))
            ?? shaders.FirstOrDefault(shader => PackagePath.ShaderIn(shader) is { } inside && string.Equals(inside, named, StringComparison.OrdinalIgnoreCase))
            ?? throw new McpException($"shader is one of {string.Join(", ", shaders)}, not {given.GetRawText()}");
    }

    /// <summary>An image a material's texture slot takes, by its path under the asset root, from its path as given.</summary>
    private string Image(string given)
    {
        string image = UnderAssets(given);
        return _editor.Project.MaterialImages.FirstOrDefault(each => string.Equals(each, image, StringComparison.OrdinalIgnoreCase))
            ?? throw new McpException($"{given} is no image a material's texture takes: those are the game's images but a Cubemap or a 3D texture, its localized images and its render textures");
    }

    /// <summary>A value a material takes as its file is to say it, refused for one of another shape, or past its ends.</summary>
    private static JsonNode Checked(MaterialValue value, JsonElement given)
    {
        if (value is { Words: { } listed, List: true })
        {
            if (given.ValueKind != JsonValueKind.Array)
            {
                throw new McpException($"{value.Name} is a list of any of {string.Join(", ", listed)}, not {given.GetRawText()}");
            }

            // Each once and in the order the words are, as the engine writes them.
            List<string> named = [];
            foreach (JsonElement each in given.EnumerateArray())
            {
                named.Add(each.ValueKind == JsonValueKind.String && listed.FirstOrDefault(word => AssetSettings.Same(word, each.GetString()!)) is { } word
                    ? word
                    : throw new McpException($"{value.Name} lists any of {string.Join(", ", listed)}, not {each.GetRawText()}"));
            }

            return new JsonArray([.. listed.Where(named.Contains).Select(word => (JsonNode?)word)]);
        }

        if (value.Words is { } words)
        {
            return given.ValueKind == JsonValueKind.String && words.FirstOrDefault(word => AssetSettings.Same(word, given.GetString()!)) is { } word
                ? JsonValue.Create(word)
                : throw new McpException($"{value.Name} is one of {string.Join(", ", words)}, not {given.GetRawText()}");
        }

        if (value.Kind == FieldKind.Bool)
        {
            return given.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? JsonValue.Create(given.GetBoolean())
                : throw new McpException($"{value.Name} is true or false, not {given.GetRawText()}");
        }

        string shape = value.Count == 1 ? NumberOf(value.Kind)
            : value.Color ? string.Create(CultureInfo.InvariantCulture, $"a list of {value.Count} numbers, a color's red, green, blue in sRGB{(value.Count == 4 ? " and alpha" : string.Empty)}")
            : string.Create(CultureInfo.InvariantCulture, $"a list of {value.Count} numbers");
        JsonElement[] lanes = value.Count == 1 && given.ValueKind == JsonValueKind.Number ? [given]
            : value.Count > 1 && given.ValueKind == JsonValueKind.Array && given.GetArrayLength() == value.Count ? [.. given.EnumerateArray()]
            : throw new McpException($"{value.Name} is {shape}, not {given.GetRawText()}");
        JsonNode[] numbers = [.. lanes.Select(lane => Number(value.Name, value.Kind, value.Count == 1 ? value.Range : null, lane))];
        return value.Count == 1 ? numbers[0] : new JsonArray(numbers);
    }

    /// <summary>
    /// One number of a field or a value, of <paramref name="kind"/>, as a file is to say it: refused where it is not one,
    /// is not whole for a whole number's kind or past what the kind holds, or is past <paramref name="range"/>.
    /// </summary>
    private static JsonValue Number(string name, FieldKind kind, FieldRange? range, JsonElement lane)
    {
        bool floating = kind is FieldKind.F32 or FieldKind.F64;
        FieldValue? number = lane.ValueKind != JsonValueKind.Number ? null
            : lane.TryGetInt64(out long signed) ? FieldValue.Whole(signed)
            : lane.TryGetUInt64(out ulong unsigned) ? FieldValue.Whole(unsigned)
            : floating ? lane.GetDouble()
            : null;
        if (number is not { } read || !double.IsFinite(read.Number) || (!floating && kind.Roundtrip(read).Number != read.Number))
        {
            throw new McpException($"{name} is {NumberOf(kind)}, not {lane.GetRawText()}");
        }

        if (range?.For(kind) is { } ends && (read.Number < ends.Min || read.Number > ends.Max))
        {
            throw new McpException(string.Create(CultureInfo.InvariantCulture, $"{name} is between {ends.Min} and {ends.Max}, not {lane.GetRawText()}"));
        }

        return JsonValue.Create(lane.Clone())!;
    }

    /// <summary>What a number of <paramref name="kind"/> is, for what is said of one given wrong.</summary>
    private static string NumberOf(FieldKind kind) => kind switch
    {
        FieldKind.F32 or FieldKind.F64 => "a number",
        FieldKind.I8 => "a whole number from -128 to 127",
        FieldKind.I16 => "a whole number from -32768 to 32767",
        FieldKind.I32 => "a whole number from -2147483648 to 2147483647",
        FieldKind.I64 => "a whole number",
        FieldKind.U8 => "a whole number from 0 to 255",
        FieldKind.U16 => "a whole number from 0 to 65535",
        FieldKind.U32 => "a whole number from 0 to 4294967295",
        FieldKind.Bool => "0 or 1",
        _ => "a whole number from 0",
    };

    /// <summary>How a field's or a value's kind is named: <c>f32</c>, <c>i32</c>, <c>bool</c>.</summary>
    private static string KindName(FieldKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>A data asset's kind and fields as its file says them now, with what each field is.</summary>
    private void DataOf(JsonObject answer, DataAssetFileViewModel data)
    {
        answer["type"] = data.Named;
        if (data.Type is not { } type)
        {
            answer["problem"] = data.Problem;
            return;
        }

        answer["title"] = type.Title;
        (byte[] bytes, _) = DataAssetFile.Read(type, data.Text, data.Asset, _editor.Project.IdentityOf);
        JsonObject written = Parsed(DataAssetFile.Write(type, bytes, _editor.Project.Database.PathOf), data.Path)["fields"] as JsonObject ?? [];
        var fields = new JsonObject();
        var about = new JsonObject();
        foreach (ComponentField field in type.Fields.Where(field => !Hidden(type, field.Name)))
        {
            FieldHint? hint = HintOf(type, field.Name);
            fields[field.Name] = Shown(field, hint, written[field.Name]);
            about[field.Name] = About(field, hint);
        }

        answer["fields"] = fields;
        answer["about"] = about;
        answer["problem"] = data.Problem;
        if (data.ReadOnly)
        {
            answer["note"] = "an importer made it, and makes it again on its next import, so its fields are not set.";
        }
    }

    /// <summary>The hint about a data asset's field itself, as its file is read and written by (StructFields.HintOf).</summary>
    private static FieldHint? HintOf(DataAssetType type, string field) => type.Hints.FirstOrDefault(hint => hint.Field == field);

    /// <summary>Whether the Inspector hides a field, as it or what it is part of says <c>[HideInInspector]</c>.</summary>
    private static bool Hidden(DataAssetType type, string field) => type.Hints.Any(hint => hint.Hidden && hint.Covers(field));

    /// <summary>A field's value as an agent reads it: a file it names by its path, an enum's value by its name, a switch as true or false.</summary>
    private JsonNode? Shown(ComponentField field, FieldHint? hint, JsonNode? written)
    {
        if (hint is { Asset: not FieldAsset.None } && field is { Kind: FieldKind.U64, Count: 2 })
        {
            return written is JsonObject held && held["path"] is JsonValue path && path.TryGetValue(out string? named) ? _editor.Project.ItemPathOf(named) : written?.DeepClone();
        }

        // A file writes a flags enum's members as one string, "Bold, Italic", which an agent is given as their list.
        if (field.Count == 1 && hint is { Flags: true, Choices.Count: > 0 } && written is JsonValue word && word.TryGetValue(out string? names))
        {
            return new JsonArray([.. names.Split(',').Select(name => (JsonNode?)name.Trim())]);
        }

        if (field.Count == 1 && written is JsonValue one && one.TryGetValue(out double number))
        {
            if (field.Kind == FieldKind.Bool)
            {
                return number != 0;
            }

            if (hint is { Choices.Count: > 0 } choices)
            {
                return ChoiceOf(choices, (long)number) ?? written.DeepClone();
            }
        }

        return written?.DeepClone();
    }

    /// <summary>An enum's value by its name, or a flags enum's by the names of its bits; null where the names do not say it.</summary>
    private static JsonNode? ChoiceOf(FieldHint hint, long value)
    {
        if (!hint.Flags)
        {
            return hint.Choices.FirstOrDefault(choice => choice.Value == value) is { Name: { } name } ? JsonValue.Create(name) : null;
        }

        List<FieldChoice> bits = [.. hint.Choices.Where(choice => choice.Value != 0 && (value & choice.Value) == choice.Value)];
        long said = bits.Aggregate(0L, (all, choice) => all | choice.Value);
        return said == value ? new JsonArray([.. bits.Select(choice => (JsonNode?)choice.Name)]) : null;
    }

    /// <summary>What a data asset's field is: its kind and how many, its ends, its names, what it names, its tooltip.</summary>
    private static JsonObject About(ComponentField field, FieldHint? hint)
    {
        var about = new JsonObject();
        if (hint is { Text: true } && field.Kind == FieldKind.U8)
        {
            about["kind"] = "text";
            about["bytes"] = field.Count;
        }
        else if (hint is { Localized: true } && field is { Kind: FieldKind.U64, Count: 3 })
        {
            about["kind"] = "localized string";
        }
        else if (hint is { Asset: not FieldAsset.None } && field is { Kind: FieldKind.U64, Count: 2 })
        {
            about["kind"] = "asset";
            about["takes"] = TakenBy(hint);
        }
        else
        {
            about["kind"] = KindName(field.Kind);
            if (field.Count > 1)
            {
                about["count"] = field.Count;
            }

            if (hint?.Range?.For(field.Kind) is { } range)
            {
                about["min"] = range.Min;
                about["max"] = range.Max;
            }

            if (hint is { Choices.Count: > 0 })
            {
                about["options"] = new JsonArray([.. hint.Choices.Select(choice => (JsonNode?)choice.Name)]);
                about["flags"] = hint.Flags;
            }
        }

        if (hint?.Tooltip is { } tooltip)
        {
            about["tooltip"] = tooltip;
        }

        return about;
    }

    /// <summary>What a field naming an asset takes: a prefab or a model, a sound clip.</summary>
    private static string TakenBy(FieldHint hint) => hint.Asset switch
    {
        FieldAsset.Data => $"a data asset of {hint.DataType}",
        FieldAsset.File => hint.FileKind is { } ending ? $"a {ending} file" : "a file",
        FieldAsset.Audio => "a sound clip",
        FieldAsset.Controller => "an animator controller",
        FieldAsset.Ui => "a UI document",
        FieldAsset.Scene => "a scene",
        FieldAsset.RenderTexture => "a render texture",
        FieldAsset.Video => "a video",
        _ => "a prefab or a model",
    };

    /// <summary>
    /// The change a data asset's file is to have to give its fields what <paramref name="given"/> asks for, every field
    /// checked as the file is read; null where it says that already.
    /// </summary>
    private DataAssetFileChange? Refielded(Inspected asset, JsonElement given)
    {
        if (asset.File is not DataAssetFileViewModel data)
        {
            throw new McpException($"{asset.Path} has no fields: only a data asset's .asset file has");
        }

        if (data.Type is not { } type)
        {
            throw new McpException($"{asset.Path}'s fields cannot be set: {data.Problem}");
        }

        if (data.Problem is { } problem)
        {
            throw new McpException($"{asset.Path} cannot be read, so its fields are not set: {problem}");
        }

        if (data.ReadOnly)
        {
            throw new McpException($"{asset.Path} is made by an importer, which makes it again on its next import: change what it is imported from");
        }

        if (given.ValueKind != JsonValueKind.Object)
        {
            throw new McpException($"fields is an object of names and values, such as {{\"{type.Fields.FirstOrDefault().Name}\": ...}}, not {given.GetRawText()}");
        }

        JsonObject file = Parsed(data.Text, asset.Path);
        if (file["fields"] is not JsonObject fields)
        {
            fields = [];
            file["fields"] = fields;
        }

        Dictionary<string, ComponentField> byName = type.Fields.Where(field => !Hidden(type, field.Name)).ToDictionary(field => field.Name, StringComparer.Ordinal);
        foreach (JsonProperty each in given.EnumerateObject())
        {
            ComponentField field = byName.TryGetValue(each.Name, out ComponentField found)
                ? found
                : throw new McpException($"a {type.Title} has no field {each.Name}: its fields are {string.Join(", ", byName.Keys)}");
            fields[field.Name] = Given(field, HintOf(type, field.Name), each.Value);
        }

        (byte[] bytes, IReadOnlyList<string> problems) = DataAssetFile.Read(type, file.ToJsonString(), asset.Path, _editor.Project.IdentityOf);
        if (problems.Count > 0)
        {
            throw new McpException(string.Join("; ", problems));
        }

        string after = DataAssetFile.Write(type, bytes, _editor.Project.Database.PathOf);
        return after == data.Text ? null : new DataAssetFileChange(asset.Asset, data.Text, after, $"set {Path.GetFileName(asset.Asset)}");
    }

    /// <summary>A field's value as a data asset's file is to say it, from what an agent gave: refused where the field holds no such thing.</summary>
    private JsonNode? Given(ComponentField field, FieldHint? hint, JsonElement given)
    {
        string name = field.Name;
        if (!field.Kind.Writable())
        {
            throw new McpException($"{name} is the engine's to set");
        }

        if (hint is { Text: true } && field.Kind == FieldKind.U8)
        {
            string text = given.ValueKind == JsonValueKind.String ? given.GetString()! : throw new McpException($"{name} is text, not {given.GetRawText()}");
            int needed = Encoding.UTF8.GetByteCount(text);
            return text.Contains('\0', StringComparison.Ordinal) ? throw new McpException($"{name} cannot hold a null character, which is where it ends")
                : needed > field.Count ? throw new McpException(string.Create(CultureInfo.InvariantCulture, $"{name} holds {field.Count} bytes of UTF-8, and {given.GetRawText()} takes {needed}"))
                : JsonValue.Create(text);
        }

        if (hint is { Localized: true } && field is { Kind: FieldKind.U64, Count: 3 })
        {
            return given.ValueKind == JsonValueKind.Null ? null
                : given.ValueKind == JsonValueKind.Object
                    && given.TryGetProperty("table", out JsonElement table) && table.ValueKind == JsonValueKind.String && AssetGuid.Parse(table.GetString()).Known
                    && given.TryGetProperty("entry", out JsonElement entry) && entry.TryGetUInt32(out uint id)
                    ? new JsonObject { ["table"] = table.GetString(), ["entry"] = id }
                    : throw new McpException($"{name} is a string of the game's, {{\"table\": its table's id, \"entry\": its entry's number}}, or null for none, not {given.GetRawText()}");
        }

        if (hint is { Asset: not FieldAsset.None } && field is { Kind: FieldKind.U64, Count: 2 })
        {
            return given.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => Referred(name, hint, given.GetString()!),

                // What inspect_asset gave of a file it names that is not there any more, given back as it was.
                JsonValueKind.Object when given.TryGetProperty("guid", out JsonElement guid) && guid.ValueKind == JsonValueKind.String => new JsonObject { ["guid"] = guid.GetString() },
                _ => throw new McpException($"{name} is a file's path, such as assets/props/crate.prefab, or null for none, not {given.GetRawText()}"),
            };
        }

        if (hint is { Choices.Count: > 0 } choices && field.Count == 1)
        {
            return JsonValue.Create(Chosen(name, choices, given));
        }

        if (field.Kind == FieldKind.Bool && field.Count == 1 && given.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return JsonValue.Create(given.GetBoolean());
        }

        JsonElement[] lanes = field.Count == 1 && given.ValueKind == JsonValueKind.Number ? [given]
            : field.Count > 1 && given.ValueKind == JsonValueKind.Array && given.GetArrayLength() == field.Count ? [.. given.EnumerateArray()]
            : throw new McpException(field.Count == 1
                ? $"{name} is {(field.Kind == FieldKind.Bool ? "true or false" : NumberOf(field.Kind))}, not {given.GetRawText()}"
                : string.Create(CultureInfo.InvariantCulture, $"{name} is a list of {field.Count} numbers, not {given.GetRawText()}"));
        JsonNode[] numbers = [.. lanes.Select(lane => Number(name, field.Kind, hint?.Range, lane))];
        return field.Count == 1 ? numbers[0] : new JsonArray(numbers);
    }

    /// <summary>A file a field naming an asset takes, as a data asset's file names one, from its path as given.</summary>
    private JsonObject Referred(string name, FieldHint hint, string given)
    {
        string path = UnderAssets(given);
        string found = _editor.Project.Referable(hint.Asset, hint.DataType, hint.FileKind).FirstOrDefault(each => string.Equals(each, path, StringComparison.OrdinalIgnoreCase))
            ?? throw new McpException($"{given} is not what {name} takes: it takes {TakenBy(hint)}");
        return new JsonObject { ["guid"] = _editor.Project.Database.IdOf(found).ToString(), ["path"] = found };
    }

    /// <summary>An enum's number from its name, a flags enum's from the names of its bits, or the number itself where it is one of them.</summary>
    private static long Chosen(string name, FieldHint hint, JsonElement given)
    {
        string names = string.Join(", ", hint.Choices.Select(choice => choice.Name));
        long Bit(JsonElement one) => one.ValueKind == JsonValueKind.String && hint.Choices.FirstOrDefault(choice => string.Equals(choice.Name, one.GetString(), StringComparison.OrdinalIgnoreCase)) is { Name: not null } choice
            ? choice.Value
            : throw new McpException($"{name} is {(hint.Flags ? "a list of" : "one of")} {names}, not {given.GetRawText()}");

        if (given.ValueKind == JsonValueKind.Number && given.TryGetInt64(out long number) && (hint.Flags || hint.Choices.Any(choice => choice.Value == number)))
        {
            return number;
        }

        return hint.Flags && given.ValueKind == JsonValueKind.Array
            ? given.EnumerateArray().Aggregate(0L, (all, one) => all | Bit(one))
            : Bit(given);
    }

    /// <summary>A file's text as the object it is, refused where it is not one.</summary>
    private static JsonObject Parsed(string text, string path)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject ?? throw new McpException($"{path} is not a JSON object");
        }
        catch (JsonException refused)
        {
            throw new McpException($"{path} is not JSON: {refused.Message}");
        }
    }
}
