using System.Numerics;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>One key of a clip's root motion: a time on the clip, how far the root has travelled by then, and how far it has turned.</summary>
/// <param name="Time">Seconds from the clip's start.</param>
/// <param name="Move">How far the root has travelled since the clip's start, in the animator's space as it stood then.</param>
/// <param name="Turn">How far it has turned about the up axis since then, in radians, going on past a whole turn.</param>
public readonly record struct RootMotionKey(float Time, Vector3 Move, float Turn);

/// <summary>
/// The root motion a model's clip copied into a clip file brings with it: what its import took out of
/// the root bone. An animator applying root motion moves its entity by it, as by the model's clip.
/// </summary>
/// <param name="Keys">Its keys, in the order of their times, the first at the clip's start and the last at its end; straight from one to the next.</param>
public sealed record ClipRootMotion(IReadOnlyList<RootMotionKey> Keys)
{
    /// <summary>
    /// Whether it was taken from the node a file of clips alone folded into its model's root, as such a
    /// file folds its hips: it moves an entity only where that node lands on a bone of the model played.
    /// </summary>
    public bool FromTop { get; init; }

    /// <summary>Whether two say the same: the same keys, taken from the same node.</summary>
    public bool Equals(ClipRootMotion? other) => other is not null && FromTop == other.FromTop && Keys.SequenceEqual(other.Keys);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(FromTop, Keys.Count);

    /// <summary>
    /// Writes it as <c>{"fromTop": true, "keys": [{"time": .., "move": [x, y, z], "turn": ..}, ..]}</c>,
    /// <c>fromTop</c> only where it is; each key, where the writer indents, on a line of its own.
    /// </summary>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        if (FromTop)
        {
            writer.WriteBoolean("fromTop", true);
        }

        bool spaced = writer.Options.Indented;
        string comma = spaced ? ", " : ",";
        KeyWriter.WriteList(writer, Keys.Select(key =>
        {
            string moved = string.Join(comma, new[] { key.Move.X, key.Move.Y, key.Move.Z }.Select(ClipCurve.Number));
            return new KeyWriter(spaced).Number("time", key.Time).Raw("move", $"[{moved}]").Number("turn", key.Turn).ToString();
        }));
        writer.WriteEndObject();
    }

    /// <summary>
    /// One out of what <see cref="Write"/> wrote, or null for what is not keys of a time of zero or more,
    /// a travel of three finite numbers and a finite turn, their times in order.
    /// </summary>
    internal static ClipRootMotion? Read(JsonElement written)
    {
        if (written.ValueKind != JsonValueKind.Object
            || written.EnumerateObject().Any(said => said.Name is not ("fromTop" or "keys"))
            || !written.TryGetProperty("keys", out JsonElement keys) || keys.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        bool fromTop = false;
        if (written.TryGetProperty("fromTop", out JsonElement top))
        {
            if (top.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return null;
            }

            fromTop = top.ValueKind == JsonValueKind.True;
        }

        var read = new List<RootMotionKey>();
        foreach (JsonElement key in keys.EnumerateArray())
        {
            if (key.ValueKind != JsonValueKind.Object
                || key.EnumerateObject().Any(said => said.Name is not ("time" or "move" or "turn"))
                || Finite(key, "time") is not (>= 0f and var time)
                || Finite(key, "turn") is not { } turn
                || !key.TryGetProperty("move", out JsonElement move) || move.ValueKind != JsonValueKind.Array || move.GetArrayLength() != 3)
            {
                return null;
            }

            float[] parts = [.. move.EnumerateArray().Select(part => part.ValueKind == JsonValueKind.Number ? part.GetSingle() : float.NaN)];
            if (!parts.All(float.IsFinite) || (read.Count > 0 && time < read[^1].Time))
            {
                return null;
            }

            read.Add(new RootMotionKey(time, new Vector3(parts[0], parts[1], parts[2]), turn));
        }

        return read.Count == 0 ? null : new ClipRootMotion(read) { FromTop = fromTop };
    }

    /// <summary>The finite number <paramref name="key"/> holds under <paramref name="name"/>; null for none.</summary>
    private static float? Finite(JsonElement key, string name) =>
        key.TryGetProperty(name, out JsonElement said) && said.ValueKind == JsonValueKind.Number && said.GetSingle() is var value && float.IsFinite(value)
            ? value
            : null;
}
