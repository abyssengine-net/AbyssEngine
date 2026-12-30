using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Abyss.Core;

public static partial class ProjectSettingsFile
{
    /// <summary>
    /// The values of settings that are a class, made of their file:
    /// <c>{"abyssSettings": 1, "fields": {"Products": [{"Name": "Gems100"}]}}</c>, each member by its
    /// name, its lists and classes nested as JSON. Every member is there, in the order the class
    /// declares them: what the file says of it where that is a value it can hold, and otherwise what
    /// it starts as, the reason said. A member the class does not have is passed over, one renamed
    /// found by its old name; an item of a list that is no value it can hold is a new one.
    /// </summary>
    /// <param name="type">The settings, described; a class's, with its <see cref="SettingsType.Shape"/>.</param>
    /// <param name="json">The file's text, or null for none, which is what they start as.</param>
    /// <exception cref="ArgumentException"><paramref name="type"/> is a struct's.</exception>
    public static (JsonObject Values, IReadOnlyList<string> Problems) ReadValues(SettingsType type, string? json)
    {
        ArgumentNullException.ThrowIfNull(type);
        SettingsShape shape = type.Shape ?? throw new ArgumentException($"{type.Name} are a struct, read as bytes by Read.", nameof(type));
        JsonObject start = StartOf(shape);
        if (json is null)
        {
            return (start, []);
        }

        List<string> problems = [];
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssSettings", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                return (start, [$"{type.PathName} does not say which version of settings it is (\"abyssSettings\"), so {type.Title} are what they start as"]);
            }

            if (number != CurrentVersion)
            {
                return (start, [$"{type.PathName} is version {number}, and this build reads version {CurrentVersion} alone, so {type.Title} are what they start as"]);
            }

            if (!root.TryGetProperty("fields", out JsonElement fields) || fields.ValueKind != JsonValueKind.Object)
            {
                return (start, []);
            }

            return (Object(shape, start, fields, type.PathName + ":", problems), problems);
        }
        catch (JsonException refused)
        {
            return (StartOf(shape), [$"{type.PathName} is not JSON, so {type.Title} are what they start as: {refused.Message}"]);
        }
    }

    /// <summary>What cannot be read of a file of settings, a struct's or a class's; empty where all of it can.</summary>
    /// <param name="type">The settings, described.</param>
    /// <param name="json">The file's text, or null for none.</param>
    public static IReadOnlyList<string> ProblemsOf(SettingsType type, string? json)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.Shape is null ? Read(type, json).Problems : ReadValues(type, json).Problems;
    }

    /// <summary>The file of settings that are a class whose values are <paramref name="values"/>, as <see cref="ReadValues"/> gives them.</summary>
    /// <param name="type">The settings, described; a class's.</param>
    /// <param name="values">Their values, every member by its name.</param>
    /// <exception cref="ArgumentException"><paramref name="type"/> is a struct's.</exception>
    public static string WriteValues(SettingsType type, JsonObject values)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(values);
        if (type.Shape is null)
        {
            throw new ArgumentException($"{type.Name} are a struct, written from bytes by Write.", nameof(type));
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssSettings", CurrentVersion);
            writer.WritePropertyName("fields");
            values.WriteTo(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>What a new one of <paramref name="shape"/> is, its members as its file keeps them.</summary>
    public static JsonObject StartOf(SettingsShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return JsonNode.Parse(shape.Start) as JsonObject ?? [];
    }

    /// <summary>What a new value of <paramref name="member"/> is, outside a list: an item a list is given.</summary>
    public static JsonNode? NewValueOf(SettingsMember member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return member.Kind switch
        {
            SettingsValueKind.Bool => JsonValue.Create(false),
            SettingsValueKind.Text => member.Nullable ? null : JsonValue.Create(string.Empty),
            SettingsValueKind.Key => member.Nullable ? null : JsonValue.Create(string.Empty),
            SettingsValueKind.Vector2 => new JsonArray(0, 0),
            SettingsValueKind.Vector3 => new JsonArray(0, 0, 0),
            SettingsValueKind.Vector4 => new JsonArray(0, 0, 0, 0),
            SettingsValueKind.Quaternion => new JsonArray(0, 0, 0, 1),
            SettingsValueKind.Enum => member.Choices.Count > 0 ? JsonValue.Create(member.Choices[0]) : null,
            SettingsValueKind.Object => member.Object is { } shape ? StartOf(shape) : new JsonObject(),
            _ => JsonValue.Create(0),
        };
    }

    /// <summary>A class's values: each member what <paramref name="given"/> says where it can hold that, else what it starts as.</summary>
    private static JsonObject Object(SettingsShape shape, JsonObject start, JsonElement given, string at, List<string> problems)
    {
        var values = new JsonObject();
        foreach (SettingsMember member in shape.Members)
        {
            JsonNode? started = start[member.Name]?.DeepClone();
            string where = at + " " + member.Name;
            values[member.Name] = Find(given, member) is { } found && Member(member, found, where, problems) is (true, var read)
                ? read
                : started;
        }

        return values;
    }

    /// <summary>The member's element in <paramref name="given"/>, by its name or a former one; null where neither is there.</summary>
    private static JsonElement? Find(JsonElement given, SettingsMember member)
    {
        if (given.TryGetProperty(member.Name, out JsonElement found))
        {
            return found;
        }

        foreach (string old in member.FormerNames)
        {
            if (given.TryGetProperty(old, out found))
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>A member's value from <paramref name="element"/>, a list's items each read; false, said, where it holds none of that.</summary>
    private static (bool Read, JsonNode? Value) Member(SettingsMember member, JsonElement element, string where, List<string> problems)
    {
        if (element.ValueKind == JsonValueKind.Null)
        {
            if (member.Nullable)
            {
                return (true, null);
            }

            problems.Add($"{where} is null, which it cannot be, so it is what it starts as");
            return (false, null);
        }

        if (!member.IsList)
        {
            return Value(member, element, where, problems);
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            problems.Add($"{where} is no list, so it is what it starts as");
            return (false, null);
        }

        var items = new JsonArray();
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            string itemAt = $"{where}[{index.ToString(CultureInfo.InvariantCulture)}]";
            (bool read, JsonNode? value) = Value(member, item, itemAt, problems);
            items.Add(read ? value : NewValueOf(member));
            index++;
        }

        return (true, items);
    }

    /// <summary>One value of the member's kind from <paramref name="element"/>; false, said, where it is none.</summary>
    private static (bool Read, JsonNode? Value) Value(SettingsMember member, JsonElement element, string where, List<string> problems)
    {
        JsonNode? value = member.Kind switch
        {
            SettingsValueKind.Bool => element.ValueKind is JsonValueKind.True or JsonValueKind.False ? JsonValue.Create(element.GetBoolean()) : null,
            SettingsValueKind.SByte => Whole(element, sbyte.MinValue, sbyte.MaxValue),
            SettingsValueKind.Byte => Whole(element, byte.MinValue, byte.MaxValue),
            SettingsValueKind.Short => Whole(element, short.MinValue, short.MaxValue),
            SettingsValueKind.UShort => Whole(element, ushort.MinValue, ushort.MaxValue),
            SettingsValueKind.Int => Whole(element, int.MinValue, int.MaxValue),
            SettingsValueKind.UInt => Whole(element, uint.MinValue, uint.MaxValue),
            SettingsValueKind.Long => Whole(element, long.MinValue, long.MaxValue),
            SettingsValueKind.ULong => element.ValueKind == JsonValueKind.Number && element.TryGetUInt64(out ulong large) ? JsonValue.Create(large) : null,
            SettingsValueKind.Float or SettingsValueKind.Double => element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out double number) ? JsonValue.Create(number) : null,
            SettingsValueKind.Text or SettingsValueKind.Key => element.ValueKind == JsonValueKind.String ? JsonValue.Create(element.GetString()) : null,
            SettingsValueKind.Vector2 => Numbers(element, 2),
            SettingsValueKind.Vector3 => Numbers(element, 3),
            SettingsValueKind.Vector4 or SettingsValueKind.Quaternion => Numbers(element, 4),
            SettingsValueKind.Enum => EnumValue(member, element),
            SettingsValueKind.Object => element.ValueKind == JsonValueKind.Object && member.Object is { } shape ? Object(shape, StartOf(shape), element, where, problems) : null,
            _ => null,
        };

        if (value is null)
        {
            problems.Add(member.Kind == SettingsValueKind.Enum
                ? $"{where} is {element.GetRawText()}, which is none of {string.Join(", ", member.Choices)}, so it is what it starts as"
                : $"{where} is {element.GetRawText()}, which is no {Words(member.Kind)}, so it is what it starts as");
            return (false, null);
        }

        return (true, value);
    }

    /// <summary>
    /// An enum's value as a file holds it, as the game reads it (<see cref="PreferencesFields.TryReadEnum{T}"/>):
    /// one of <see cref="SettingsMember.Choices"/>, or a name a member had, kept as its name now; for a flags enum
    /// several between commas; or a number, which a value no name covers is written as. Null for anything else.
    /// </summary>
    private static JsonValue? EnumValue(SettingsMember member, JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Number)
        {
            return element.TryGetInt64(out long number) ? JsonValue.Create(number)
                : element.TryGetUInt64(out ulong large) ? JsonValue.Create(large)
                : null;
        }

        if (element.ValueKind != JsonValueKind.String || element.GetString() is not { Length: > 0 } said)
        {
            return null;
        }

        var names = new List<string>();
        foreach (string part in member.Flags ? said.Split(',') : [said])
        {
            string name = part.Trim();
            string? now = member.Choices.Contains(name) ? name
                : member.FormerChoices.TryGetValue(name, out string? renamed) && member.Choices.Contains(renamed) ? renamed
                : null;
            if (now is null)
            {
                return null;
            }

            names.Add(now);
        }

        return JsonValue.Create(string.Join(", ", names));
    }

    private static JsonValue? Whole(JsonElement element, long least, long most) =>
        element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out long whole) && whole >= least && whole <= most
            ? JsonValue.Create(whole)
            : null;

    private static JsonArray? Numbers(JsonElement element, int count)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != count)
        {
            return null;
        }

        var numbers = new JsonArray();
        foreach (JsonElement item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetDouble(out double number))
            {
                return null;
            }

            // As a node: the generic Add of a value is refused by trimming.
            numbers.Add((JsonNode)JsonValue.Create(number));
        }

        return numbers;
    }

    private static string Words(SettingsValueKind kind) => kind switch
    {
        SettingsValueKind.Bool => "true or false",
        SettingsValueKind.Text => "text",
        SettingsValueKind.Key => "key's name",
        SettingsValueKind.Vector2 => "two numbers",
        SettingsValueKind.Vector3 => "three numbers",
        SettingsValueKind.Vector4 or SettingsValueKind.Quaternion => "four numbers",
        SettingsValueKind.Object => "object",
        SettingsValueKind.Float or SettingsValueKind.Double => "number",
        _ => "whole number in range",
    };
}
