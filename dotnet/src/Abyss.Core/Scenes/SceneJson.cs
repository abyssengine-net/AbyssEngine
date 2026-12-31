using System.Text;
using System.Text.Json;

namespace Abyss.Core.Scenes;

/// <summary>
/// Reads and writes a <see cref="SceneDocument"/> as JSON.
/// </summary>
/// <remarks>
/// Written by hand against <c>Utf8JsonWriter</c> and <c>JsonDocument</c>, not a serializer: reflection
/// does not survive NativeAOT, and a scene file outlives versions of the types in it, so the mapping
/// is code to read, not a consequence of property names.
/// </remarks>
public static class SceneJson
{
    private const string VersionProperty = "abyssScene";

    /// <summary>Writes the document to a stream as UTF-8 JSON.</summary>
    /// <param name="document">What to write.</param>
    /// <param name="into">Where to write it. Left open.</param>
    public static void Write(SceneDocument document, Stream into)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(into);

        using var writer = new Utf8JsonWriter(into, JsonFiles.Options);
        Write(document, writer);
        writer.Flush();
    }

    /// <summary>Writes the document to a string, which is what a test wants.</summary>
    /// <param name="document">What to write.</param>
    public static string ToJson(SceneDocument document)
    {
        using var buffer = new MemoryStream();
        Write(document, buffer);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Reads a document from a stream of UTF-8 JSON.</summary>
    /// <param name="from">Where to read it from.</param>
    /// <exception cref="SceneFormatException">The stream is not a scene this build reads.</exception>
    public static SceneDocument Read(Stream from)
    {
        ArgumentNullException.ThrowIfNull(from);

        JsonDocument json;
        try
        {
            json = JsonDocument.Parse(from);
        }
        catch (JsonException failure)
        {
            throw new SceneFormatException("This is not JSON.", failure);
        }

        using (json)
        {
            return Read(json.RootElement);
        }
    }

    /// <summary>Reads a document from a string of JSON.</summary>
    /// <param name="json">The document's text.</param>
    /// <exception cref="SceneFormatException">The text is not a scene this build reads.</exception>
    public static SceneDocument Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return Read(buffer);
    }

    private static void Write(SceneDocument document, Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteNumber(VersionProperty, SceneDocument.CurrentVersion);
        if (document.UiClass is { } named)
        {
            writer.WriteStartObject("ui");
            writer.WriteString("class", named);
            writer.WriteEndObject();
        }

        writer.WriteStartArray("assets");
        foreach (SceneAsset asset in document.Assets)
        {
            WriteAsset(writer, asset);
        }

        writer.WriteEndArray();

        writer.WriteStartArray("entities");
        foreach (SceneEntity entity in document.Entities)
        {
            WriteEntity(writer, entity);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteAsset(Utf8JsonWriter writer, SceneAsset asset)
    {
        writer.WriteStartObject();
        writer.WriteString("name", asset.Name);
        writer.WriteString("kind", Name(asset.Kind));

        if (asset.Path is not null)
        {
            writer.WriteString("path", asset.Path);
        }

        // After the path rather than before it, because the path is what a person reads to know
        // which asset this is and the identity is what the loader reads to find it.
        if (asset.Guid.Known)
        {
            writer.WriteString("guid", asset.Guid.ToString());
        }

        if (asset.Material is SceneMaterial material)
        {
            WriteMaterial(writer, material);
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// Writes a surface, leaving out what is already its default.
    /// </summary>
    /// <remarks>
    /// The color and the two scalars everybody tunes are always written; the rest only where it differs
    /// from <see cref="SceneMaterial"/>'s defaults, which are Bevy's, so a review sees what was chosen.
    /// </remarks>
    private static void WriteMaterial(Utf8JsonWriter writer, SceneMaterial material)
    {
        var plain = new SceneMaterial();

        writer.WritePropertyName("color");
        WriteNumbers(writer, [material.Red, material.Green, material.Blue, material.Alpha]);

        if (material.EmissiveRed != plain.EmissiveRed
            || material.EmissiveGreen != plain.EmissiveGreen
            || material.EmissiveBlue != plain.EmissiveBlue
            || material.EmissiveAlpha != plain.EmissiveAlpha)
        {
            writer.WritePropertyName("emissive");
            WriteNumbers(writer, [material.EmissiveRed, material.EmissiveGreen, material.EmissiveBlue, material.EmissiveAlpha]);
        }

        writer.WritePropertyName("metallic");
        WriteNumber(writer, material.Metallic);
        writer.WritePropertyName("roughness");
        WriteNumber(writer, material.Roughness);

        if (material.Reflectance != plain.Reflectance)
        {
            writer.WritePropertyName("reflectance");
            WriteNumber(writer, material.Reflectance);
        }

        if (material.Unlit)
        {
            writer.WriteBoolean("unlit", true);
        }

        if (material.DoubleSided)
        {
            writer.WriteBoolean("doubleSided", true);
        }

        if (material.Transparency != plain.Transparency)
        {
            writer.WriteString("alphaMode", Name(material.Transparency));
        }

        // Only alongside the one rule that reads it, because a threshold on an opaque surface is
        // a number nobody can act on and a reader would have to explain.
        if (material.Transparency == AlphaKind.Mask && material.AlphaCutoff != plain.AlphaCutoff)
        {
            writer.WritePropertyName("alphaCutoff");
            WriteNumber(writer, material.AlphaCutoff);
        }

        WriteKey(writer, "texture", material.Texture);
        WriteKey(writer, "emissiveTexture", material.EmissiveTexture);
        WriteKey(writer, "metallicRoughnessTexture", material.MetallicRoughnessTexture);
        WriteKey(writer, "normalMapTexture", material.NormalMapTexture);
        WriteKey(writer, "occlusionTexture", material.OcclusionTexture);

        // On one line, as every other list a material says; read from the model's file, where it says
        // which of its texture coordinates each texture is laid by.
        if (material.Uv1Textures != StandardTextures.None)
        {
            writer.WritePropertyName("uv1Textures");
            writer.WriteRawValue($"[{string.Join(", ", Uv1Words.Where(pair => (material.Uv1Textures & pair.Texture) != 0).Select(pair => $"\"{pair.Word}\""))}]");
        }

        // Beside the map it is about rather than with the other flags, because on a surface with
        // no normal map it means nothing.
        if (material.FlipNormalMapY)
        {
            writer.WriteBoolean("flipNormalMapY", true);
        }

        // After the maps, which they lay on the mesh.
        if (material.TilingX != plain.TilingX || material.TilingY != plain.TilingY)
        {
            writer.WritePropertyName("tiling");
            WriteNumbers(writer, [material.TilingX, material.TilingY]);
        }

        if (material.OffsetX != plain.OffsetX || material.OffsetY != plain.OffsetY)
        {
            writer.WritePropertyName("offset");
            WriteNumbers(writer, [material.OffsetX, material.OffsetY]);
        }
    }

    private static void WriteKey(Utf8JsonWriter writer, string property, string? key)
    {
        if (key is not null)
        {
            writer.WriteString(property, key);
        }
    }

    private static void WriteEntity(Utf8JsonWriter writer, SceneEntity entity)
    {
        writer.WriteStartObject();

        // First, because it is what everything else in the file may point at. A reviewer reading
        // a diff wants to see which entity an entry is before reading what changed about it.
        if (entity.Id is ulong id)
        {
            writer.WriteNumber("id", id);
        }

        if (entity.Name is not null)
        {
            writer.WriteString("name", entity.Name);
        }

        if (entity.Parent is int parent)
        {
            writer.WriteNumber("parent", parent);
        }

        if (entity.Mesh is not null)
        {
            writer.WriteString("mesh", entity.Mesh);
        }

        if (entity.Material is not null)
        {
            writer.WriteString("material", entity.Material);
        }

        // Last of the references, because it is the one that changes what the rest of the entry
        // means: everything above is what this entity is, and this is what it is an instance of.
        if (entity.Prefab is not null)
        {
            writer.WriteString("prefab", entity.Prefab);
        }

        WriteComponents(writer, entity.Components);

        // Only where they can mean anything. Overrides on an entity that is not an instance are
        // not an error worth refusing a file for, but writing them back would make the file claim
        // something the reader will ignore.
        if (entity.Prefab is not null)
        {
            WriteRemoved(writer, entity.Removed);
            WriteOverrides(writer, entity.Overrides);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes what an instance changed and added below its root, where it said anything.</summary>
    private static void WriteOverrides(Utf8JsonWriter writer, List<SceneOverride> overrides)
    {
        if (overrides.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("overrides");

        foreach (SceneOverride over in overrides)
        {
            WriteOverride(writer, over);
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes one change or addition inside an instance.</summary>
    private static void WriteOverride(Utf8JsonWriter writer, SceneOverride over)
    {
        writer.WriteStartObject();
        writer.WriteNumber("id", over.Id);

        // Its presence is what says this is an addition rather than a change, so it goes directly
        // under the id where it cannot be missed.
        if (over.Parent is ulong parent)
        {
            writer.WriteNumber("parent", parent);
        }

        if (over.Name is not null)
        {
            writer.WriteString("name", over.Name);
        }

        if (over.Mesh is not null)
        {
            writer.WriteString("mesh", over.Mesh);
        }

        if (over.Material is not null)
        {
            writer.WriteString("material", over.Material);
        }

        // An instance added inside this one, written as an instance in the scene is: what it is an
        // instance of, what it changed of the prefab's root, then what it changed below.
        if (over.Prefab is not null)
        {
            writer.WriteString("prefab", over.Prefab);
        }

        WriteComponents(writer, over.Components);
        WriteRemoved(writer, over.Removed);

        if (over.Prefab is not null)
        {
            WriteOverrides(writer, over.Overrides);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes the components of a prefab an instance or a part took off, where it took any.</summary>
    private static void WriteRemoved(Utf8JsonWriter writer, List<string> removed)
    {
        if (removed.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("removed");
        foreach (string name in removed)
        {
            writer.WriteStringValue(name);
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes a component list, which an entity and an override write identically.</summary>
    /// <remarks>
    /// The transform and the visibility are written as the entity's own, beside its mesh and material;
    /// in memory they are components like the rest, so only this knows. The rest go under
    /// <c>components</c>, left out when empty.
    /// </remarks>
    private static void WriteComponents(Utf8JsonWriter writer, List<SceneComponent> components)
    {
        SceneComponent? visibility = components.Find(Lifted.IsVisibility);
        SceneComponent? transform = components.Find(Lifted.IsTransform);

        if (visibility is not null)
        {
            writer.WritePropertyName(Lifted.VisibilityProperty);
            using JsonDocument value = JsonDocument.Parse(visibility.Fields[0].Choice!);
            value.RootElement.WriteTo(writer);
        }

        if (transform is not null)
        {
            writer.WriteStartObject(Lifted.TransformProperty);
            WriteFields(writer, transform);
            writer.WriteEndObject();
        }

        if (!components.Exists(component => component != visibility && component != transform))
        {
            return;
        }

        writer.WriteStartObject("components");

        foreach (SceneComponent component in components)
        {
            if (component == visibility || component == transform)
            {
                continue;
            }

            if (AsValue(component) is { } only)
            {
                writer.WritePropertyName(component.Name);
                WriteValue(writer, only);
                continue;
            }

            writer.WriteStartObject(component.Name);
            WriteFields(writer, component);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>What a field with no name is called: the first of a tuple struct's, as Bevy's reflection names it.</summary>
    internal const string Unnamed = "0";

    /// <summary>
    /// The one field a component is written as, <c>"Text": "Play"</c> in place of <c>"Text": {"0": "Play"}</c>: a
    /// component of a single field with no name, as Bevy's <c>Text(String)</c> and the engine's <c>UiClasses(String)</c>
    /// are; null for any other. One whose value is written as an object keeps its field - <c>"BackgroundColor": {"0":
    /// {"Srgba": ...}}</c> - as a reader tells a component's fields from its value by whether it is an object.
    /// </summary>
    internal static SceneField? AsValue(SceneComponent component) =>
        component.Fields is [{ Name: Unnamed } only]
        && only.Reference is null && only.Localized is null && !only.Entity
        && only.Choice?.TrimStart().StartsWith('{') != true
            ? only
            : null;

    /// <summary>Writes a component's fields into the object already started for it.</summary>
    private static void WriteFields(Utf8JsonWriter writer, SceneComponent component)
    {
        foreach (SceneField field in component.Fields)
        {
            writer.WritePropertyName(field.Name);
            WriteValue(writer, field);
        }
    }

    /// <summary>Writes one field's value, its name written already.</summary>
    private static void WriteValue(Utf8JsonWriter writer, SceneField field)
    {
        if (field.Reference is { } reference)
        {
            // The file it names, as a person reads it and as a load finds it, rather than the two
            // halves of its identity the field holds: its path first, then who it is.
            writer.WriteStartObject();
            writer.WritePropertyName(Name(reference.Kind));
            if (reference.Path is { } path)
            {
                writer.WriteStringValue(path);
            }
            else
            {
                writer.WriteNullValue();
            }

            if (reference.Guid.Known)
            {
                writer.WriteString("guid", reference.Guid.ToString());
            }

            writer.WriteEndObject();
            return;
        }

        // A string of the game's as its name, for whoever reads the file, then its table and its
        // entry, which a load goes by; none as a name of null.
        if (field.Localized is { } localized)
        {
            writer.WriteStartObject();
            if (!localized.Table.Known)
            {
                writer.WriteNull("string");
            }
            else
            {
                writer.WriteString("string", localized.Name ?? string.Empty);
                writer.WriteString("table", localized.Table.ToString());
                writer.WriteNumber("entry", localized.Entry);
            }

            writer.WriteEndObject();
            return;
        }

        // An entity as the id the document gives it, marked as one, so a load looks it up.
        if (field.Entity)
        {
            writer.WriteStartObject();
            if (field.Values is [var id] && id.ToUInt64() != 0)
            {
                writer.WriteNumber("entity", id.ToUInt64());
            }
            else
            {
                writer.WriteNull("entity");
            }

            writer.WriteEndObject();
            return;
        }

        // A text as the string it holds, not as its bytes or its handle: "Caption": "Exit".
        if (field.Text is { } text)
        {
            writer.WriteStringValue(text);
            return;
        }

        // An enum declared in C# as the name of its member, not its number: "Body": "Kinematic".
        if (field.EnumName is { } member)
        {
            writer.WriteStringValue(member);
            return;
        }

        if (field.Choice is string chosen)
        {
            // Written out through the reader rather than as raw text, so the value is laid out
            // like the rest of the file, and text that is not JSON is refused here rather than
            // written into a file nothing will open.
            using JsonDocument value = JsonDocument.Parse(chosen);
            WriteChosen(writer, value.RootElement);
            return;
        }

        if (field.Values.Length == 1)
        {
            WriteNumber(writer, field.Values[0]);
            return;
        }

        WriteNumbers(writer, field.Values);
    }

    /// <summary>
    /// Writes a value of Bevy's reflection as a file lays it out: a list of numbers on one line,
    /// <c>[16.0, 8.0]</c>, and the rest a value to a line.
    /// </summary>
    private static void WriteChosen(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty property in value.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    WriteChosen(writer, property.Value);
                }

                writer.WriteEndObject();
                return;

            case JsonValueKind.Array when value.GetArrayLength() > 0 && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.Number):
                writer.WriteRawValue($"[{string.Join(", ", value.EnumerateArray().Select(item => item.GetRawText()))}]");
                return;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in value.EnumerateArray())
                {
                    WriteChosen(writer, item);
                }

                writer.WriteEndArray();
                return;

            default:
                value.WriteTo(writer);
                return;
        }
    }

    /// <summary>Writes a list of numbers on one line, <c>[0, 1.5, 0]</c>, each as <see cref="WriteNumber"/> writes it.</summary>
    private static void WriteNumbers(Utf8JsonWriter writer, ReadOnlySpan<FieldValue> values)
    {
        var line = new StringBuilder("[");
        for (int at = 0; at < values.Length; at++)
        {
            FieldValue value = values[at];
            line.Append(at > 0 ? ", " : string.Empty).Append(JsonFiles.Text(alone => WriteNumber(alone, value)));
        }

        writer.WriteRawValue(line.Append(']').ToString());
    }

    /// <summary>Writes one number, as short as it can be without changing it.</summary>
    /// <remarks>
    /// A 32-bit field as a double prints long (<c>0.85f</c> is 0.85000002384185791); where the double is
    /// exactly a float, the float is written, which parses to the same bytes.
    /// <para>
    /// Infinity and NaN, which JSON lacks, are written as the names <c>System.Text.Json</c> uses, not null.
    /// </para>
    /// <para>
    /// <b>A whole number is written as its digits</b>, as a 64-bit field past 2^53 would otherwise read
    /// back as another number.
    /// </para>
    /// </remarks>
    internal static void WriteNumber(Utf8JsonWriter writer, FieldValue whole)
    {
        if (whole.IsWhole)
        {
            writer.WriteRawValue(whole.ToString());
            return;
        }

        double value = whole.Number;
        if (!double.IsFinite(value))
        {
            writer.WriteStringValue(
                double.IsPositiveInfinity(value) ? "Infinity"
                : double.IsNegativeInfinity(value) ? "-Infinity"
                : "NaN");
            return;
        }

        var single = (float)value;
        if (single == value)
        {
            writer.WriteNumberValue(single);
        }
        else
        {
            writer.WriteNumberValue(value);
        }
    }

    private static SceneDocument Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new SceneFormatException("A scene is a JSON object.");
        }

        if (!root.TryGetProperty(VersionProperty, out JsonElement version)
            || version.ValueKind != JsonValueKind.Number)
        {
            throw new SceneFormatException(
                $"This has no '{VersionProperty}' number in it, so it is not a scene file.");
        }

        int number = version.GetInt32();
        if (!SceneDocument.Reads(number))
        {
            throw new SceneFormatException(
                $"This scene is version {number} and this build reads version {SceneDocument.CurrentVersion} " +
                "alone. Opening it anyway would mean guessing at what changed, and a scene quietly missing " +
                "entities is worse than one that will not open.");
        }

        var document = new SceneDocument { Version = number };

        if (root.TryGetProperty("ui", out JsonElement ui))
        {
            Expect(ui, JsonValueKind.Object, "ui");
            document.UiClass = OptionalString(ui, "class");
        }

        if (root.TryGetProperty("assets", out JsonElement assets))
        {
            Expect(assets, JsonValueKind.Array, "assets");
            foreach (JsonElement asset in assets.EnumerateArray())
            {
                document.Assets.Add(ReadAsset(asset));
            }
        }

        if (root.TryGetProperty("entities", out JsonElement entities))
        {
            Expect(entities, JsonValueKind.Array, "entities");
            foreach (JsonElement entity in entities.EnumerateArray())
            {
                document.Entities.Add(ReadEntity(entity));
            }
        }

        CheckHierarchy(document);
        return document;
    }

    /// <summary>Refuses a hierarchy that is not one.</summary>
    /// <remarks>
    /// <b>A cycle is a hang, not a bad value:</b> Bevy's transform propagation walks down from a root, and
    /// a looping parent chain has none. An index past the end is the same mistake.
    /// </remarks>
    private static void CheckHierarchy(SceneDocument document)
    {
        int count = document.Entities.Count;

        // 0 unvisited, 1 on the path being walked, 2 known good. The standard three-color walk,
        // iterative because a deep scene should not be a stack overflow either.
        var state = new byte[count];
        var path = new List<int>();

        for (int start = 0; start < count; start++)
        {
            if (state[start] != 0)
            {
                continue;
            }

            path.Clear();
            int at = start;

            while (true)
            {
                if (document.Entities[at].Parent is not int parent)
                {
                    break;
                }

                if (parent < 0 || parent >= count)
                {
                    throw new SceneFormatException(
                        $"Entity {at} names entity {parent} as its parent, and this scene has " +
                        $"{count} entities.");
                }

                if (state[parent] == 1)
                {
                    throw new SceneFormatException(
                        $"Entity {at} is its own ancestor through entity {parent}. A parent " +
                        "chain that loops has no root, so nothing would ever propagate it.");
                }

                state[at] = 1;
                path.Add(at);

                if (state[parent] == 2)
                {
                    break;
                }

                at = parent;
            }

            state[at] = 2;
            foreach (int seen in path)
            {
                state[seen] = 2;
            }
        }
    }

    private static SceneAsset ReadAsset(JsonElement element)
    {
        Expect(element, JsonValueKind.Object, "an asset");

        string name = RequiredString(element, "name", "an asset");
        string kind = RequiredString(element, "kind", $"the asset '{name}'");

        SceneAssetKind parsed = kind switch
        {
            "image" => SceneAssetKind.Image,
            "material" => SceneAssetKind.Material,
            "mesh" => SceneAssetKind.Mesh,
            "prefab" => SceneAssetKind.Prefab,
            _ => throw new SceneFormatException(
                $"The asset '{name}' is a '{kind}', which is not image, material, mesh or prefab."),
        };

        string? path = OptionalString(element, "path");
        AssetGuid guid = AssetGuid.Parse(OptionalString(element, "guid"));

        if (parsed == SceneAssetKind.Image && path is null)
        {
            throw new SceneFormatException($"The image '{name}' has no path, so nothing can load it.");
        }

        // A prefab needs one of the two and not both. An identity alone is what a reference looks
        // like once somebody has moved the file and resaved the scene; a path alone is what a scene
        // written by hand may say. Neither is a reference to nothing.
        if (parsed == SceneAssetKind.Prefab && path is null && !guid.Known)
        {
            throw new SceneFormatException(
                $"The prefab '{name}' has neither a path nor an identity, so nothing can find it.");
        }

        return new SceneAsset
        {
            Name = name,
            Kind = parsed,
            Path = path,

            // Unreadable text is the same as absent: a reference with no identity falls back to
            // its path.
            Guid = guid,

            // A material with a path was read out of a model, so the file it names is the
            // description and there is nothing else to carry. One without a path is the
            // description, and every property of it is optional.
            Material = parsed == SceneAssetKind.Material && path is null
                ? ReadMaterial(element, name)
                : null,
        };
    }

    private static SceneMaterial ReadMaterial(JsonElement element, string name)
    {
        var plain = new SceneMaterial();
        float[] color = ReadColor(element, "color", name, [plain.Red, plain.Green, plain.Blue, plain.Alpha]);
        float[] emissive = ReadColor(
            element,
            "emissive",
            name,
            [plain.EmissiveRed, plain.EmissiveGreen, plain.EmissiveBlue, plain.EmissiveAlpha]);
        float[] tiling = ReadPair(element, "tiling", name, [plain.TilingX, plain.TilingY]);
        float[] offset = ReadPair(element, "offset", name, [plain.OffsetX, plain.OffsetY]);

        return new SceneMaterial
        {
            Red = color[0],
            Green = color[1],
            Blue = color[2],
            Alpha = color[3],
            EmissiveRed = emissive[0],
            EmissiveGreen = emissive[1],
            EmissiveBlue = emissive[2],
            EmissiveAlpha = emissive[3],
            Metallic = (float)OptionalNumber(element, "metallic", plain.Metallic),
            Roughness = (float)OptionalNumber(element, "roughness", plain.Roughness),
            Reflectance = (float)OptionalNumber(element, "reflectance", plain.Reflectance),
            AlphaCutoff = (float)OptionalNumber(element, "alphaCutoff", plain.AlphaCutoff),
            TilingX = tiling[0],
            TilingY = tiling[1],
            OffsetX = offset[0],
            OffsetY = offset[1],
            Unlit = OptionalBoolean(element, "unlit"),
            DoubleSided = OptionalBoolean(element, "doubleSided"),
            FlipNormalMapY = OptionalBoolean(element, "flipNormalMapY"),
            Transparency = ReadTransparency(element, name),
            Texture = OptionalString(element, "texture"),
            EmissiveTexture = OptionalString(element, "emissiveTexture"),
            MetallicRoughnessTexture = OptionalString(element, "metallicRoughnessTexture"),
            NormalMapTexture = OptionalString(element, "normalMapTexture"),
            OcclusionTexture = OptionalString(element, "occlusionTexture"),
            Uv1Textures = ReadUv1Textures(element, name),
        };
    }

    /// <summary>The textures a material lays by the second UV set, named in the order the file writes them.</summary>
    private static readonly (StandardTextures Texture, string Word)[] Uv1Words =
    [
        (StandardTextures.Color, "color"),
        (StandardTextures.Emissive, "emissive"),
        (StandardTextures.MetallicRoughness, "metallicRoughness"),
        (StandardTextures.Normal, "normal"),
        (StandardTextures.Occlusion, "occlusion"),
    ];

    private static StandardTextures ReadUv1Textures(JsonElement element, string name)
    {
        if (!element.TryGetProperty("uv1Textures", out JsonElement listed))
        {
            return StandardTextures.None;
        }

        Expect(listed, JsonValueKind.Array, $"the uv1Textures of '{name}'");
        StandardTextures textures = StandardTextures.None;
        foreach (JsonElement each in listed.EnumerateArray())
        {
            string? word = each.ValueKind == JsonValueKind.String ? each.GetString() : null;
            textures |= Array.Find(Uv1Words, pair => pair.Word == word) is { Word: not null } found
                ? found.Texture
                : throw new SceneFormatException(
                    $"The material '{name}' lays {each.GetRawText()} by the second UV set, which is not one of " +
                    $"{string.Join(", ", Uv1Words.Select(pair => pair.Word))}.");
        }

        return textures;
    }

    /// <summary>Four channels, or the fallback for a property the file leaves out.</summary>
    private static float[] ReadColor(
        JsonElement element,
        string property,
        string name,
        float[] fallback)
    {
        if (!element.TryGetProperty(property, out JsonElement found))
        {
            return fallback;
        }

        Expect(found, JsonValueKind.Array, $"the {property} of '{name}'");
        double[] channels = [.. found.EnumerateArray().Select(channel => ReadNumber(channel).Number)];

        if (channels.Length != 4)
        {
            throw new SceneFormatException(
                $"The {property} of '{name}' has {channels.Length} channels rather than four.");
        }

        return [.. channels.Select(static channel => (float)channel)];
    }

    /// <summary>Two numbers, along U and V, or the fallback for a property the file leaves out.</summary>
    private static float[] ReadPair(JsonElement element, string property, string name, float[] fallback)
    {
        if (!element.TryGetProperty(property, out JsonElement found))
        {
            return fallback;
        }

        Expect(found, JsonValueKind.Array, $"the {property} of '{name}'");
        double[] numbers = [.. found.EnumerateArray().Select(number => ReadNumber(number).Number)];
        if (numbers.Length != 2)
        {
            throw new SceneFormatException($"The {property} of '{name}' has {numbers.Length} numbers rather than two, along U and V.");
        }

        return [.. numbers.Select(static number => (float)number)];
    }

    /// <summary>
    /// Which transparency rule the file names, refused by name, never defaulted: an additive surface
    /// drawn opaque looks wrong with nothing saying why.
    /// </summary>
    private static AlphaKind ReadTransparency(JsonElement element, string name)
    {
        if (OptionalString(element, "alphaMode") is not string mode)
        {
            return AlphaKind.Opaque;
        }

        return mode switch
        {
            "opaque" => AlphaKind.Opaque,
            "mask" => AlphaKind.Mask,
            "blend" => AlphaKind.Blend,
            "premultiplied" => AlphaKind.Premultiplied,
            "alphaToCoverage" => AlphaKind.AlphaToCoverage,
            "add" => AlphaKind.Add,
            "multiply" => AlphaKind.Multiply,
            _ => throw new SceneFormatException(
                $"The material '{name}' is drawn '{mode}', which is not a transparency rule this " +
                "build knows."),
        };
    }

    private static SceneEntity ReadEntity(JsonElement element)
    {
        Expect(element, JsonValueKind.Object, "an entity");

        List<SceneComponent> components = ReadComponents(element, "an entity");

        int? parent = null;
        if (element.TryGetProperty("parent", out JsonElement found))
        {
            Expect(found, JsonValueKind.Number, "a parent");
            parent = found.GetInt32();
        }

        return new SceneEntity
        {
            Id = OptionalId(element, "an entity"),
            Name = OptionalString(element, "name"),
            Parent = parent,
            Mesh = OptionalString(element, "mesh"),
            Material = OptionalString(element, "material"),
            Prefab = OptionalString(element, "prefab"),
            Overrides = ReadOverrides(element),
            Components = components,
            Removed = ReadRemoved(element),
        };
    }

    /// <summary>Reads the components of a prefab an instance or a part took off, or none.</summary>
    private static List<string> ReadRemoved(JsonElement element)
    {
        var removed = new List<string>();
        if (element.TryGetProperty("removed", out JsonElement listed))
        {
            Expect(listed, JsonValueKind.Array, "what was taken off");
            foreach (JsonElement name in listed.EnumerateArray())
            {
                Expect(name, JsonValueKind.String, "the name of a component taken off");
                removed.Add(name.GetString()!);
            }
        }

        return removed;
    }

    /// <summary>Reads what an instance changed and added below its root, or nothing.</summary>
    private static List<SceneOverride> ReadOverrides(JsonElement element)
    {
        var overrides = new List<SceneOverride>();

        if (element.TryGetProperty("overrides", out JsonElement listed))
        {
            Expect(listed, JsonValueKind.Array, "the overrides of an instance");

            foreach (JsonElement over in listed.EnumerateArray())
            {
                overrides.Add(ReadOverride(over));
            }
        }

        return overrides;
    }

    /// <summary>Reads one change or addition inside an instance.</summary>
    private static SceneOverride ReadOverride(JsonElement element)
    {
        Expect(element, JsonValueKind.Object, "an override");

        ulong? id = OptionalId(element, "an override");

        if (id is not ulong named)
        {
            throw new SceneFormatException(
                "An override has no 'id', so there is no way to tell which entity of the " +
                "instance it is about.");
        }

        ulong? parent = null;
        if (element.TryGetProperty("parent", out JsonElement found))
        {
            Expect(found, JsonValueKind.Number, "the parent of an override");
            parent = found.GetUInt64();
        }

        string? prefab = OptionalString(element, "prefab");

        if (prefab is not null && parent is null)
        {
            throw new SceneFormatException(
                $"Entity {named} of an instance names the prefab '{prefab}' and nothing it hangs " +
                "from, and only an entity added inside an instance can be an instance of its own.");
        }

        return new SceneOverride
        {
            Id = named,
            Parent = parent,
            Name = OptionalString(element, "name"),
            Mesh = OptionalString(element, "mesh"),
            Material = OptionalString(element, "material"),
            Prefab = prefab,
            Overrides = prefab is null ? [] : ReadOverrides(element),
            Components = ReadComponents(element, "an override"),
            Removed = ReadRemoved(element),
        };
    }

    /// <summary>Reads a component list, which an entity and an override write identically.</summary>
    /// <remarks>The transform and visibility, written as the entity's own, come back among the rest; see <see cref="WriteComponents"/>.</remarks>
    private static List<SceneComponent> ReadComponents(JsonElement element, string what)
    {
        var components = new List<SceneComponent>();

        if (element.TryGetProperty("components", out JsonElement listed))
        {
            Expect(listed, JsonValueKind.Object, $"the components of {what}");

            foreach (JsonProperty component in listed.EnumerateObject())
            {
                if (component.Name is Lifted.Transform or Lifted.Visibility)
                {
                    throw new SceneFormatException(
                        $"{what} lists {component.Name} among its components, where it is written as its own " +
                        $"'{(component.Name == Lifted.Transform ? Lifted.TransformProperty : Lifted.VisibilityProperty)}'.");
                }

                // Anything but an object is the value of the component's one field with no name; see AsValue.
                if (component.Value.ValueKind != JsonValueKind.Object)
                {
                    components.Add(new SceneComponent { Name = component.Name, Fields = [ReadField(Unnamed, component.Value)] });
                    continue;
                }

                var fields = new List<SceneField>();
                foreach (JsonProperty field in component.Value.EnumerateObject())
                {
                    fields.Add(ReadField(field.Name, field.Value));
                }

                components.Add(new SceneComponent { Name = component.Name, Fields = fields });
            }
        }

        if (element.TryGetProperty(Lifted.TransformProperty, out JsonElement transform))
        {
            Expect(transform, JsonValueKind.Object, $"the transform of {what}");
            Place(components, new SceneComponent { Name = Lifted.Transform, Fields = [.. transform.EnumerateObject().Select(field => ReadField(field.Name, field.Value))] });
        }

        if (element.TryGetProperty(Lifted.VisibilityProperty, out JsonElement visibility))
        {
            Expect(visibility, JsonValueKind.String, $"the visibility of {what}");
            Place(components, new SceneComponent { Name = Lifted.Visibility, Fields = [new SceneField("", [], visibility.GetRawText())] });
        }

        return components;
    }

    /// <summary>Puts a component written as the entity's own among the rest, in name order.</summary>
    private static void Place(List<SceneComponent> components, SceneComponent lifted)
    {
        int at = components.FindIndex(component => string.CompareOrdinal(component.Name, lifted.Name) > 0);
        components.Insert(at < 0 ? components.Count : at, lifted);
    }

    /// <summary>The two components written as an entity's own rather than among its components.</summary>
    private static class Lifted
    {
        public const string Transform = "Transform";
        public const string Visibility = "Visibility";
        public const string TransformProperty = "transform";
        public const string VisibilityProperty = "visibility";

        public static bool IsTransform(SceneComponent component) =>
            string.Equals(component.Name, Transform, StringComparison.Ordinal);

        /// <summary>A visibility that is its value and nothing else, as the engine writes one.</summary>
        public static bool IsVisibility(SceneComponent component) =>
            string.Equals(component.Name, Visibility, StringComparison.Ordinal)
            && component.Fields is [{ Name: "", Choice: not null }];
    }

    /// <summary>Reads an entity or override id, refusing one that is not a whole number.</summary>
    /// <remarks>
    /// Read as an integer, never a rounded double: an id is a name, and rounding <c>1.5</c> would point an
    /// override at another entity instead of none.
    /// </remarks>
    private static ulong? OptionalId(JsonElement element, string what)
    {
        if (!element.TryGetProperty("id", out JsonElement found))
        {
            return null;
        }

        Expect(found, JsonValueKind.Number, $"the id of {what}");

        if (!found.TryGetUInt64(out ulong id))
        {
            throw new SceneFormatException(
                $"The id of {what} is not a whole number, and an id is a name rather than a " +
                "measurement.");
        }

        return id;
    }

    /// <summary>Reads one field: numbers, text, or an enum's value.</summary>
    /// <remarks>
    /// <para>
    /// An enum's value is a string or an object (<c>"Hidden"</c>, <c>{"Srgba":{"red":1.0,...}}</c>), as Bevy's
    /// reflection writes it; numbers are a number, a list of numbers, or a boolean. The value is kept as
    /// text for the engine to read against the enum's type; see <see cref="ComponentChoice"/>. Text is a
    /// string too (<c>"Caption": "Mind the gap"</c>), and so is the member of an enum declared in C#
    /// (<c>"Body": "Kinematic"</c>), which cannot be told apart before the components are known, so each is
    /// kept like an enum value and given to a text field as its text, or to a C# enum as its member's number,
    /// on load (see <see cref="SceneFile.Worded"/>). The overlap is <c>"NaN"</c>, <c>"Infinity"</c> and
    /// <c>"-Infinity"</c>, which stay numbers, so an enum variant with those names could not be stored, and a
    /// C# enum's member of those names is written as its number.
    /// </para>
    /// <para>
    /// A list of objects is kept whole, like a document's stylesheets
    /// (<c>[{"css": "ui/menu.css", "guid": "..."}]</c>), and so is a list of lists, like a Line's points
    /// (<c>[[0.0, 0.0, 0.0], [1.0, 0.0, 0.0]]</c>). <c>null</c> is an enum value too, since Bevy's reflection
    /// writes an empty <c>Option</c> that way (a camera's <c>sub_camera_view</c>); a number is never null.
    /// </para>
    /// </remarks>
    private static SceneField ReadField(string name, JsonElement value) => ReadField(new Named(name, value));

    /// <summary>A field read by its name and value, whether written among a component's fields or as the component.</summary>
    private readonly record struct Named(string Name, JsonElement Value);

    private static SceneField ReadField(Named field) => field.Value.ValueKind switch
    {
        JsonValueKind.Object when field.Value.TryGetProperty("prefab", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.Prefab, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("audio", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.Audio, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("controller", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.Controller, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("ui", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.Ui, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("asset", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.Data, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("file", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.File, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("scene", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.Scene, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("renderTexture", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.RenderTexture, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("video", out JsonElement path) =>
            ReadReference(field.Name, FieldAsset.Video, field.Value, path),
        JsonValueKind.Object when field.Value.TryGetProperty("entity", out JsonElement entity) =>
            ReadEntity(field.Name, entity),
        JsonValueKind.Object when field.Value.TryGetProperty("string", out JsonElement said) =>
            ReadLocalized(field.Name, field.Value, said),
        JsonValueKind.Object or JsonValueKind.Null => new SceneField(field.Name, [], field.Value.GetRawText()),
        JsonValueKind.Array when field.Value.GetArrayLength() > 0 && field.Value[0].ValueKind is JsonValueKind.Object or JsonValueKind.Array =>
            new SceneField(field.Name, [], field.Value.GetRawText()),
        JsonValueKind.String when field.Value.GetString() is not ("NaN" or "Infinity" or "-Infinity") =>
            new SceneField(field.Name, [], field.Value.GetRawText()),
        _ => new SceneField(field.Name, ReadValues(field.Value, field.Name)),
    };

    /// <summary>
    /// A field that names a prefab - <c>{"prefab": "prefabs/enemy.prefab", "guid": "..."}</c> - a
    /// sound clip - <c>{"audio": "audio/step.wav", "guid": "..."}</c> - an animator controller -
    /// <c>{"controller": "animators/hero.controller", "guid": "..."}</c> - or a scene -
    /// <c>{"scene": "scenes/hall.scene", "guid": "..."}</c>, among others - held as its identity's two
    /// halves, with the path kept for a build to fall back on; see <see cref="SceneField.Reference"/>.
    /// No enum is written so, as no variant of one is named in lower case.
    /// </summary>
    private static SceneField ReadReference(string name, FieldAsset kind, JsonElement element, JsonElement path)
    {
        if (path.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
        {
            throw new SceneFormatException(
                $"The field '{name}' names {Described(kind)} by {path.GetRawText()}, which is not a path.");
        }

        AssetGuid id = AssetGuid.Parse(OptionalString(element, "guid"));
        return SceneField.Referring(name, kind, id, path.GetString());
    }

    /// <summary>
    /// A field that names a string of the game's - <c>{"string": "Menu.Play", "table": "...", "entry": 3}</c> -
    /// by its table's identity and its entry's, its name kept for the file written again, or none -
    /// <c>{"string": null}</c>; see <see cref="SceneField.Localized"/>.
    /// </summary>
    private static SceneField ReadLocalized(string name, JsonElement element, JsonElement said)
    {
        if (said.ValueKind == JsonValueKind.Null)
        {
            return SceneField.Localizing(name, AssetGuid.None, 0, null);
        }

        AssetGuid table = AssetGuid.Parse(OptionalString(element, "table"));
        if (said.ValueKind != JsonValueKind.String || !table.Known
            || !element.TryGetProperty("entry", out JsonElement entry) || entry.ValueKind != JsonValueKind.Number || !entry.TryGetUInt32(out uint id))
        {
            throw new SceneFormatException(
                $"The field '{name}' names a string by {element.GetRawText()}, which is no table and entry.");
        }

        return SceneField.Localizing(name, table, id, said.GetString());
    }

    /// <summary>
    /// A field that names an entity - <c>{"entity": 4128}</c> - by the id its document gives it, or
    /// none - <c>{"entity": null}</c>; see <see cref="SceneField.Entity"/>. Refused where it is not
    /// a whole number, as an entity's own id is, since a rounded one names another entity or none.
    /// </summary>
    private static SceneField ReadEntity(string name, JsonElement entity)
    {
        if (entity.ValueKind == JsonValueKind.Null)
        {
            return SceneField.Naming(name, 0);
        }

        if (entity.ValueKind != JsonValueKind.Number || !entity.TryGetUInt64(out ulong id))
        {
            throw new SceneFormatException(
                $"The field '{name}' names an entity by {entity.GetRawText()}, which is not an id.");
        }

        return SceneField.Naming(name, id);
    }

    internal static FieldValue[] ReadValues(JsonElement element, string field) =>
        element.ValueKind == JsonValueKind.Array
            ? [.. element.EnumerateArray().Select(ReadNumber)]
            : [ReadNumber(element, field)];

    private static FieldValue ReadNumber(JsonElement element) => ReadNumber(element, "a value");

    /// <summary>One number: a whole one written as digits exactly, every bit of a 64-bit one, and any other as a double.</summary>
    private static FieldValue ReadNumber(JsonElement element, string what) => element.ValueKind switch
    {
        JsonValueKind.Number when element.TryGetInt64(out long signed) => FieldValue.Whole(signed),
        JsonValueKind.Number when element.TryGetUInt64(out ulong unsigned) => FieldValue.Whole(unsigned),
        JsonValueKind.Number => element.GetDouble(),
        JsonValueKind.True => 1d,
        JsonValueKind.False => 0d,
        JsonValueKind.String => element.GetString() switch
        {
            "NaN" => double.NaN,
            "Infinity" => double.PositiveInfinity,
            "-Infinity" => double.NegativeInfinity,
            var other => throw new SceneFormatException(
                $"'{other}' is not a number, and {what} has to be one."),
        },
        _ => throw new SceneFormatException($"{what} has to be a number."),
    };

    private static string Name(SceneAssetKind kind) => kind switch
    {
        SceneAssetKind.Image => "image",
        SceneAssetKind.Material => "material",
        SceneAssetKind.Mesh => "mesh",
        SceneAssetKind.Prefab => "prefab",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown asset kind."),
    };

    private static string Name(FieldAsset kind) => kind switch
    {
        FieldAsset.Audio => "audio",
        FieldAsset.Prefab => "prefab",
        FieldAsset.Controller => "controller",
        FieldAsset.Ui => "ui",
        FieldAsset.Data => "asset",
        FieldAsset.File => "file",
        FieldAsset.Scene => "scene",
        FieldAsset.RenderTexture => "renderTexture",
        FieldAsset.Video => "video",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a kind of asset a field names."),
    };

    private static string Described(FieldAsset kind) => kind switch
    {
        FieldAsset.Audio => "a sound clip",
        FieldAsset.Controller => "an animator controller",
        FieldAsset.Ui => "a UI document",
        FieldAsset.Data => "a data asset",
        FieldAsset.File => "a file",
        FieldAsset.Scene => "a scene",
        FieldAsset.RenderTexture => "a render texture",
        FieldAsset.Video => "a video",
        _ => "a prefab",
    };

    private static string Name(AlphaKind kind) => kind switch
    {
        AlphaKind.Opaque => "opaque",
        AlphaKind.Mask => "mask",
        AlphaKind.Blend => "blend",
        AlphaKind.Premultiplied => "premultiplied",
        AlphaKind.AlphaToCoverage => "alphaToCoverage",
        AlphaKind.Add => "add",
        AlphaKind.Multiply => "multiply",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown transparency rule."),
    };

    private static void Expect(JsonElement element, JsonValueKind kind, string what)
    {
        if (element.ValueKind != kind)
        {
            throw new SceneFormatException(
                $"{what} should be {kind.ToString().ToLowerInvariant()} and is " +
                $"{element.ValueKind.ToString().ToLowerInvariant()}.");
        }
    }

    private static string RequiredString(JsonElement element, string property, string what)
    {
        if (!element.TryGetProperty(property, out JsonElement value)
            || value.ValueKind != JsonValueKind.String)
        {
            throw new SceneFormatException($"{what} has no '{property}'.");
        }

        return value.GetString()!;
    }

    private static string? OptionalString(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value)
            && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double OptionalNumber(JsonElement element, string property, double fallback) =>
        element.TryGetProperty(property, out JsonElement value) ? ReadNumber(value, property).Number : fallback;

    private static bool OptionalBoolean(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value)
        && value.ValueKind == JsonValueKind.True;
}
