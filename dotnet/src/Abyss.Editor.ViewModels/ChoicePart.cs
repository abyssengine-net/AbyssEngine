using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A part of an enum a component holds, by the way down to it from the enum's whole value: the enum
/// itself for none, or a field of a struct the enum's value is - a module's X - which a row reads
/// and writes alone, the rest of the value as it was.
/// </summary>
/// <param name="choice">The enum, written whole.</param>
/// <param name="path">The way down, field by field.</param>
public sealed class ChoicePart(ChoiceViewModel choice, IReadOnlyList<string> path)
{
    private string? _parsedFrom;
    private JsonNode? _parsed;

    /// <summary>The enum.</summary>
    public ChoiceViewModel Choice { get; } = choice;

    /// <summary>The field <paramref name="field"/> of this part, which is a struct's value.</summary>
    public ChoicePart Within(string field) => new(Choice, [.. path, field]);

    /// <summary>
    /// What the part holds, as JSON; null where the enum's value holds none of it: a module not
    /// there, or a value not as this expects.
    /// </summary>
    public JsonNode? Read() => Down(Whole());

    /// <summary>
    /// Gives the part <paramref name="value"/> on <paramref name="on"/>, the rest of its enum's value
    /// as it was, as a change called <paramref name="what"/>.
    /// </summary>
    /// <returns>Whether anything was asked of the world.</returns>
    internal bool WriteOn(ChoiceViewModel on, JsonNode? value, string what)
    {
        if (path.Count == 0)
        {
            return on.Write(value?.ToJsonString() ?? "null", what);
        }

        if (Parse(on.Value) is not JsonObject root)
        {
            return false;
        }

        JsonObject at = root;
        for (int step = 0; step < path.Count - 1; step++)
        {
            if (at[path[step]] is not JsonObject inner)
            {
                return false;
            }

            at = inner;
        }

        at[path[^1]] = value?.DeepClone();
        return on.Write(root.ToJsonString(), what);
    }

    /// <summary>Does <paramref name="act"/> to the enum on this entity and on each other picked, as one change.</summary>
    internal void Across(Action<ChoiceViewModel> act) => Choice.Picked(act);

    /// <summary>The enum's value, parsed again only when it changed.</summary>
    private JsonNode? Whole()
    {
        string value = Choice.Value;
        if (!ReferenceEquals(value, _parsedFrom))
        {
            _parsedFrom = value;
            _parsed = Parse(value);
        }

        return _parsed;
    }

    private JsonNode? Down(JsonNode? root)
    {
        JsonNode? at = root;
        foreach (string step in path)
        {
            at = at is JsonObject inside ? inside[step] : null;
        }

        return at;
    }

    private static JsonNode? Parse(string value)
    {
        if (value.Length == 0)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(value);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
