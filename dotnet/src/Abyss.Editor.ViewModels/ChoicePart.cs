using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A part of an enum a component holds, by the way down to it from the enum's whole value: the enum
/// itself for none, a field of a struct the enum's value is - a module's X - or an item of a list by
/// its place, <c>0</c> the first - a Terrain's first layer - which a row reads and writes alone, the
/// rest of the value as it was.
/// </summary>
/// <param name="choice">The enum, written whole.</param>
/// <param name="path">The way down, a field's name or an item's place at each step.</param>
public sealed class ChoicePart(ChoiceViewModel choice, IReadOnlyList<string> path)
{
    private string? _parsedFrom;
    private JsonNode? _parsed;

    /// <summary>The enum.</summary>
    public ChoiceViewModel Choice { get; } = choice;

    /// <summary>The field <paramref name="field"/> of this part, which is a struct's value, or its item at <paramref name="field"/>, a place, where it is a list.</summary>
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

        if (Parse(on.Value) is not { } root)
        {
            return false;
        }

        JsonNode? at = root;
        for (int step = 0; step < path.Count - 1; step++)
        {
            at = Step(at, path[step]);
        }

        switch (at)
        {
            case JsonObject fields:
                fields[path[^1]] = value?.DeepClone();
                break;
            case JsonArray items when Place(path[^1], items) is int place:
                items[place] = value?.DeepClone();
                break;
            default:
                return false;
        }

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
            at = Step(at, step);
        }

        return at;
    }

    /// <summary>What <paramref name="at"/> holds at <paramref name="step"/>: a struct's field, or a list's item at a place; null for neither.</summary>
    private static JsonNode? Step(JsonNode? at, string step) => at switch
    {
        JsonObject fields => fields[step],
        JsonArray items when Place(step, items) is int place => items[place],
        _ => null,
    };

    /// <summary>The place <paramref name="step"/> says in <paramref name="items"/>, or null where it says none there.</summary>
    private static int? Place(string step, JsonArray items) =>
        int.TryParse(step, NumberStyles.None, CultureInfo.InvariantCulture, out int place) && place < items.Count ? place : null;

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
