using System.Text.Json;
using System.Text.Json.Nodes;

namespace Abyss.Core;

/// <summary>
/// What a build profile builds of Player otherwise (<see cref="BuildProfile.Player"/>): only the fields it sets, each by
/// its place in <c>settings/player.json</c> - <c>product</c>, <c>android.package</c>, <c>window.width</c> - and valued as
/// that file writes it. Every other field is Player's.
/// </summary>
/// <remarks>
/// A field is one of the file's values, or an image - an object with a <c>path</c> - which goes over Player's whole; the
/// objects around them are sections, gone into. Null for a field is none: no icon, a Description that follows the
/// product's name again. In <c>settings/build.json</c> they are written nested as <c>player.json</c> nests them.
/// </remarks>
public sealed class PlayerOverrides
{
    /// <summary>What an image is told from a section by: the image's file, under the assets.</summary>
    private const string ImagePath = "path";

    private readonly SortedDictionary<string, JsonNode?> _fields = new(StringComparer.Ordinal);

    /// <summary>How many fields it sets.</summary>
    public int Count => _fields.Count;

    /// <summary>The fields it sets, by their places, in order.</summary>
    public IEnumerable<string> Fields => _fields.Keys;

    /// <summary>Whether it sets <paramref name="field"/>, or any field in the section it names: <c>windows</c> for a Windows icon's.</summary>
    public bool Has(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return _fields.ContainsKey(field) || _fields.Keys.Any(each => Inside(each, field));
    }

    /// <summary>The value it gives a field, as <c>player.json</c> writes it, null for none; false where it sets none.</summary>
    public bool TryGet(string field, out JsonNode? value)
    {
        ArgumentNullException.ThrowIfNull(field);
        bool set = _fields.TryGetValue(field, out JsonNode? kept);
        value = kept?.DeepClone();
        return set;
    }

    /// <summary>Sets a field to a value as <c>player.json</c> writes it, null for none: <c>("product", "Sky Hop Demo")</c>.</summary>
    /// <exception cref="ArgumentException"><paramref name="field"/> is no place: empty, or a part between dots empty.</exception>
    public void Set(string field, JsonNode? value)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (field.Split('.').Any(part => part.Length == 0))
        {
            throw new ArgumentException($"'{field}' is not a field's place in {PlayerSettings.PathName}", nameof(field));
        }

        // A field set in place of a section, or in one where a field was, is the only one there.
        Remove(field);
        foreach (string above in Above(field).Where(_fields.ContainsKey).ToList())
        {
            _fields.Remove(above);
        }

        _fields[field] = value?.DeepClone();
    }

    /// <summary>Takes out a field, or every field in the section it names, leaving them Player's.</summary>
    /// <returns>How many it took out.</returns>
    public int Remove(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        List<string> gone = [.. _fields.Keys.Where(each => each == field || Inside(each, field))];
        foreach (string each in gone)
        {
            _fields.Remove(each);
        }

        return gone.Count;
    }

    /// <summary>
    /// Sets every field <paramref name="after"/> has otherwise than <paramref name="before"/>: what a change made to a
    /// profile's Player is kept as.
    /// </summary>
    /// <returns>The fields it set.</returns>
    public IReadOnlyList<string> Take(PlayerSettings before, PlayerSettings after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        IReadOnlyDictionary<string, JsonNode?> was = before.Fields();
        List<string> changed = [];
        foreach ((string field, JsonNode? value) in after.Fields())
        {
            if (!JsonNode.DeepEquals(was.GetValueOrDefault(field), value))
            {
                Set(field, value);
                changed.Add(field);
            }
        }

        return changed;
    }

    /// <summary>A copy, to change without changing this.</summary>
    public PlayerOverrides Copy()
    {
        var copy = new PlayerOverrides();
        foreach ((string field, JsonNode? value) in _fields)
        {
            copy._fields[field] = value?.DeepClone();
        }

        return copy;
    }

    /// <summary>Overrides from a profile's <c>player</c>, nested as <c>player.json</c> nests them.</summary>
    /// <exception cref="FormatException">It is not an object.</exception>
    internal static PlayerOverrides Parse(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("its player is not an object of Player's fields");
        }

        var overrides = new PlayerOverrides();
        Flatten(JsonNode.Parse(element.GetRawText()), string.Empty, overrides._fields);
        return overrides;
    }

    /// <summary>Writes them as a profile's <c>player</c>: nested as <c>player.json</c> nests them.</summary>
    internal void Write(Utf8JsonWriter writer, string name)
    {
        writer.WritePropertyName(name);
        var nested = new JsonObject();
        Over(nested);
        nested.WriteTo(writer);
    }

    /// <summary>Lays them over a tree of <c>player.json</c>, each field put in place of the tree's, its sections made where the tree has none.</summary>
    internal void Over(JsonObject player)
    {
        foreach ((string field, JsonNode? value) in _fields)
        {
            string[] parts = field.Split('.');
            JsonObject section = player;
            foreach (string part in parts.AsSpan(0, parts.Length - 1))
            {
                if (section[part] is not JsonObject inner)
                {
                    inner = [];
                    section[part] = inner;
                }

                section = inner;
            }

            section[parts[^1]] = value?.DeepClone();
        }
    }

    /// <summary>
    /// Each field of a tree of <c>player.json</c> into <paramref name="into"/> by its place: a value, or an image whole,
    /// sections gone into.
    /// </summary>
    internal static void Flatten(JsonNode? node, string place, IDictionary<string, JsonNode?> into)
    {
        if (node is JsonObject section && !section.ContainsKey(ImagePath))
        {
            foreach ((string name, JsonNode? value) in section)
            {
                Flatten(value, place.Length == 0 ? name : $"{place}.{name}", into);
            }

            return;
        }

        if (place.Length > 0)
        {
            into[place] = node?.DeepClone();
        }
    }

    /// <summary>Whether <paramref name="field"/> is in the section <paramref name="section"/> names.</summary>
    private static bool Inside(string field, string section) =>
        field.Length > section.Length && field[section.Length] == '.' && field.StartsWith(section, StringComparison.Ordinal);

    /// <summary>The sections a field is in, the outermost first: <c>android</c> and <c>android.icon</c> for <c>android.icon.foreground</c>.</summary>
    private static IEnumerable<string> Above(string field)
    {
        for (int dot = field.IndexOf('.', StringComparison.Ordinal); dot > 0; dot = field.IndexOf('.', dot + 1))
        {
            yield return field[..dot];
        }
    }
}
