using System.Text.Json;
using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>
/// A struct's fields as a file of settings or a data asset keeps them: an object of each field by its
/// dotted name - a number, a list of numbers for one of several, the text a fixed text holds, the name
/// of an enum's member (<see cref="EnumNames"/>), and <c>{"guid": ..., "path": ...}</c> for a reference
/// to an asset - read over what the struct starts as and written whole.
/// </summary>
internal static class StructFields
{
    /// <summary>
    /// Writes each field of <paramref name="bytes"/> as the object's members, in the order the struct
    /// has them; a reference with its path where <paramref name="pathOf"/> knows it.
    /// </summary>
    internal static void Write(
        Utf8JsonWriter writer,
        IReadOnlyList<ComponentField> fields,
        IReadOnlyList<FieldHint> hints,
        ReadOnlySpan<byte> bytes,
        Func<AssetGuid, string?>? pathOf = null)
    {
        foreach (ComponentField field in fields)
        {
            int width = field.Kind.SizeOf();
            writer.WritePropertyName(field.Name);
            FieldHint? hint = HintOf(hints, field.Name);

            if (hint is { Text: true } && field.Kind == FieldKind.U8)
            {
                writer.WriteStringValue(FixedText.Get(bytes.Slice(field.Offset, field.Count)));
                continue;
            }

            if (hint is { Localized: true } && field is { Kind: FieldKind.U64, Count: 3 })
            {
                var said = new LocalizedString(
                    field.Kind.Decode(bytes.Slice(field.Offset, width)).ToUInt64(),
                    field.Kind.Decode(bytes.Slice(field.Offset + width, width)).ToUInt64(),
                    field.Kind.Decode(bytes.Slice(field.Offset + (2 * width), width)).ToUInt64());
                if (said.IsNone)
                {
                    writer.WriteNullValue();
                    continue;
                }

                writer.WriteStartObject();
                writer.WriteString("table", said.Table.ToString());
                writer.WriteNumber("entry", said.Entry);
                writer.WriteEndObject();
                continue;
            }

            if (hint is { Asset: not FieldAsset.None } && field is { Kind: FieldKind.U64, Count: 2 })
            {
                var held = new PrefabRef(
                    field.Kind.Decode(bytes.Slice(field.Offset, width)).ToUInt64(),
                    field.Kind.Decode(bytes.Slice(field.Offset + width, width)).ToUInt64());
                if (held.IsNone)
                {
                    writer.WriteNullValue();
                    continue;
                }

                writer.WriteStartObject();
                writer.WriteString("guid", held.Id.ToString());
                if (pathOf?.Invoke(held.Id) is { } path)
                {
                    writer.WriteString("path", path);
                }

                writer.WriteEndObject();
                continue;
            }

            if (field.Count == 1)
            {
                // An enum declared in C# as the name of its member, which a renumbering leaves as it is.
                FieldValue value = field.Kind.Decode(bytes.Slice(field.Offset, width));
                if (EnumNames.EnumOf(hints, field.Name) is { } members && EnumNames.Of(members, field.Kind, value) is string member)
                {
                    writer.WriteStringValue(member);
                    continue;
                }

                SceneJson.WriteNumber(writer, value);
                continue;
            }

            writer.WriteStartArray();
            for (int i = 0; i < field.Count; i++)
            {
                SceneJson.WriteNumber(writer, field.Kind.Decode(bytes.Slice(field.Offset + (i * width), width)));
            }

            writer.WriteEndArray();
        }
    }

    /// <summary>
    /// Writes over <paramref name="bytes"/> each field <paramref name="written"/> names: one renamed
    /// found by its old name, one the struct does not have passed over, and what cannot be read said
    /// in <paramref name="problems"/> and left as it was. A reference whose identity is not known is
    /// found by its path where <paramref name="idOf"/> knows that; <paramref name="where"/> is what the
    /// file is called, for what is said: <c>settings/physics-2d.json</c>.
    /// </summary>
    internal static void Read(
        JsonElement written,
        IReadOnlyList<ComponentField> fields,
        IReadOnlyList<FieldHint> hints,
        Span<byte> bytes,
        string where,
        List<string> problems,
        Func<string, AssetGuid>? idOf = null)
    {
        var byName = fields.ToDictionary(field => field.Name, StringComparer.Ordinal);
        foreach (JsonProperty said in written.EnumerateObject())
        {
            if (!byName.TryGetValue(said.Name, out ComponentField field)
                && !(FieldHint.Renamed(hints, said.Name) is { } now && byName.TryGetValue(now, out field)))
            {
                continue;
            }

            int width = field.Kind.SizeOf();
            FieldHint? hint = HintOf(hints, field.Name);

            if (hint is { Text: true } && field.Kind == FieldKind.U8)
            {
                if (said.Value.ValueKind != JsonValueKind.String)
                {
                    problems.Add($"{where}: {said.Name} is not text, so it is what it starts as");
                    continue;
                }

                byte[] kept = bytes.Slice(field.Offset, field.Count).ToArray();
                try
                {
                    FixedText.Put(bytes.Slice(field.Offset, field.Count), said.Value.GetString());
                }
                catch (ArgumentException refused)
                {
                    kept.CopyTo(bytes.Slice(field.Offset, field.Count));
                    problems.Add($"{where}: {said.Name} cannot hold what it says, so it is what it starts as: {refused.Message}");
                }

                continue;
            }

            if (hint is { Localized: true } && field is { Kind: FieldKind.U64, Count: 3 })
            {
                LocalizedString localized = LocalizedString.None;
                if (said.Value.ValueKind == JsonValueKind.Object
                    && said.Value.TryGetProperty("table", out JsonElement table) && table.ValueKind == JsonValueKind.String
                    && AssetGuid.Parse(table.GetString()) is { Known: true } named
                    && said.Value.TryGetProperty("entry", out JsonElement entry) && entry.TryGetUInt32(out uint id))
                {
                    localized = new LocalizedString(named, id);
                }
                else if (said.Value.ValueKind != JsonValueKind.Null)
                {
                    problems.Add($"{where}: {said.Name} names no string, so it is what it starts as");
                    continue;
                }

                field.Kind.Encode(FieldValue.Whole(localized.Low), bytes.Slice(field.Offset, width));
                field.Kind.Encode(FieldValue.Whole(localized.High), bytes.Slice(field.Offset + width, width));
                field.Kind.Encode(FieldValue.Whole(localized.IsNone ? 0u : localized.Entry), bytes.Slice(field.Offset + (2 * width), width));
                continue;
            }

            if (hint is { Asset: not FieldAsset.None } && field is { Kind: FieldKind.U64, Count: 2 })
            {
                AssetGuid id = AssetGuid.None;
                if (said.Value.ValueKind == JsonValueKind.Object)
                {
                    if (said.Value.TryGetProperty("guid", out JsonElement guid) && guid.ValueKind == JsonValueKind.String)
                    {
                        id = AssetGuid.Parse(guid.GetString());
                    }

                    if (!id.Known && idOf is not null && said.Value.TryGetProperty("path", out JsonElement path) && path.GetString() is { } named)
                    {
                        id = idOf(named);
                    }
                }
                else if (said.Value.ValueKind != JsonValueKind.Null)
                {
                    problems.Add($"{where}: {said.Name} names no asset, so it is what it starts as");
                    continue;
                }

                var held = new PrefabRef(id);
                field.Kind.Encode(FieldValue.Whole(held.Low), bytes.Slice(field.Offset, width));
                field.Kind.Encode(FieldValue.Whole(held.High), bytes.Slice(field.Offset + width, width));
                continue;
            }

            // An enum's member by its name now or one it had, and a number as the number it is.
            if (field.Count == 1
                && said.Value.ValueKind == JsonValueKind.String
                && said.Value.GetString() is string word and not ("NaN" or "Infinity" or "-Infinity")
                && EnumNames.EnumOf(hints, field.Name) is { } members)
            {
                if (!EnumNames.TryValue(members, field.Kind, word, out FieldValue member))
                {
                    problems.Add($"{where}: {said.Name} has no member called '{word}', so it is what it starts as");
                    continue;
                }

                field.Kind.Encode(member, bytes.Slice(field.Offset, width));
                continue;
            }

            FieldValue[] values;
            try
            {
                values = SceneJson.ReadValues(said.Value, said.Name);
            }
            catch (SceneFormatException)
            {
                problems.Add($"{where}: {said.Name} is not a number, so it is what it starts as");
                continue;
            }

            for (int i = 0; i < Math.Min(values.Length, field.Count); i++)
            {
                field.Kind.Encode(values[i], bytes.Slice(field.Offset + (i * width), width));
            }
        }
    }

    /// <summary>The hint about the field <paramref name="name"/> itself, or null.</summary>
    private static FieldHint? HintOf(IReadOnlyList<FieldHint> hints, string name)
    {
        foreach (FieldHint hint in hints)
        {
            if (hint.Field == name)
            {
                return hint;
            }
        }

        return null;
    }
}
