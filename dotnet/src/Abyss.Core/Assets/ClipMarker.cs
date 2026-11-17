using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// One sync marker on a clip: a moment named for what happens there — <c>LeftDown</c>, where the
/// left foot lands. A clip faded into starts at the moment of the clip it fades from that their
/// markers say is the same, so a walk fading into a run keeps its feet in step.
/// </summary>
/// <remarks>
/// Between the marker the clip faded from passed last and its next, the clip faded into starts the
/// same fraction of the way between its markers of those names; a cut, a fade of no time, starts at
/// the beginning.
/// </remarks>
/// <param name="Time">When, in seconds from the clip's start.</param>
/// <param name="Name">What it is called; markers of one name on two clips are the same moment.</param>
public readonly record struct ClipMarker(float Time, string Name)
{
    /// <summary>Writes it as <c>{"time": .., "name": ..}</c>.</summary>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteNumber("time", Time);
        writer.WriteString("name", Name);
        writer.WriteEndObject();
    }

    /// <summary>One out of what <see cref="Write"/> wrote, or null for what is not a time of zero or more and a name.</summary>
    internal static ClipMarker? Read(JsonElement written)
    {
        if (written.ValueKind != JsonValueKind.Object
            || !written.TryGetProperty("time", out JsonElement time) || time.ValueKind != JsonValueKind.Number
            || !written.TryGetProperty("name", out JsonElement name) || name.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        float at = time.GetSingle();
        string named = name.GetString() ?? "";
        return float.IsFinite(at) && at >= 0f && !string.IsNullOrWhiteSpace(named) ? new ClipMarker(at, named) : null;
    }
}
