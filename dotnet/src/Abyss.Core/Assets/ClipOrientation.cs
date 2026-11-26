using System.Numerics;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>One key of a clip's orientations: a time on the clip, in seconds, the whole rotation there, and how it goes on to the next.</summary>
/// <param name="Time">Seconds from the clip's start.</param>
/// <param name="Rotation">The rotation, of unit length.</param>
public readonly record struct OrientationKey(float Time, Quaternion Rotation)
{
    /// <summary>How it goes on from it to the next key; as its track says where it says nothing.</summary>
    public KeyEase Ease { get; init; }
}

/// <summary>
/// A track of orientations on a clip: what under the animator it turns, by its <see cref="Path"/>, and
/// keys that are each a whole rotation, gone between the shortest way — a pose a free turn made, which
/// angles would wobble between. A turn keyed as angles is three of a clip's curves instead,
/// <c>Transform.rotation.x</c>, <c>.y</c> and <c>.z</c> in degrees, the inspector's; where a clip has
/// both for one object, the engine turns it by its orientations. Either way the engine plays a turn as
/// a rotation, and mixes clips' turns the shortest way. A game's turn, a component's Quaternion field
/// (<see cref="FieldHint.Turn"/>), is keyed so too, the track naming it by its <see cref="Field"/>.
/// </summary>
/// <param name="Smooth">Whether it is smooth between its keys rather than the shortest way at an even pace, where a key says nothing itself.</param>
/// <param name="Keys">Its keys, in the order of their times.</param>
public sealed record ClipOrientation(bool Smooth, IReadOnlyList<OrientationKey> Keys)
{
    /// <summary>What it turns: the names from the animator down to it with a <c>/</c> between them; empty for the animator itself.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>The turn it keys there: a game's, <c>Acme.Game.Gait.Aim</c>; null for a transform's rotation.</summary>
    public string? Field { get; init; }

    /// <summary>How it goes on from a key: as the key says, or, where it says nothing, as the track does.</summary>
    public KeyEase EaseOf(OrientationKey key) => key.Ease switch
    {
        KeyEase.Curve => Smooth ? KeyEase.Smooth : KeyEase.Linear,
        _ => key.Ease,
    };

    /// <summary>
    /// The rotation at <paramref name="time"/>, as the engine works it out: its first key's before it
    /// and its last's after it, and between two keys as the first of them goes on (<see cref="EaseOf"/>):
    /// its rotation held exactly, the shortest way at an even pace, or smooth, a cubic through the keys
    /// either side as a curve's is, made of unit length.
    /// </summary>
    /// <param name="time">Seconds from the clip's start.</param>
    public Quaternion Sample(float time)
    {
        if (Keys.Count == 0)
        {
            return Quaternion.Identity;
        }

        if (time <= Keys[0].Time)
        {
            return Keys[0].Rotation;
        }

        if (time >= Keys[^1].Time)
        {
            return Keys[^1].Rotation;
        }

        int at = 0;
        while (at + 1 < Keys.Count && Keys[at + 1].Time <= time)
        {
            at++;
        }

        (OrientationKey from, OrientationKey to) = (Keys[at], Keys[at + 1]);
        float span = to.Time - from.Time;
        if (span <= 0f)
        {
            return to.Rotation;
        }

        float s = (time - from.Time) / span;
        switch (EaseOf(from))
        {
            case KeyEase.Constant:
                return from.Rotation;
            case KeyEase.Linear:
                return Quaternion.Normalize(Quaternion.Slerp(from.Rotation, to.Rotation, s));
        }

        // As rotation.rs's sample: each key taken on the side of the one before it, so the cubic goes the shortest way.
        static Vector4 Near(Quaternion rotation, Vector4 to)
        {
            var near = new Vector4(rotation.X, rotation.Y, rotation.Z, rotation.W);
            return Vector4.Dot(near, to) < 0f ? -near : near;
        }

        static Vector4 Slope(Vector4 a, float ta, Vector4 b, float tb) => tb > ta ? (b - a) / (tb - ta) : Vector4.Zero;

        var v0 = new Vector4(from.Rotation.X, from.Rotation.Y, from.Rotation.Z, from.Rotation.W);
        Vector4 v1 = Near(to.Rotation, v0);
        OrientationKey before = Keys[Math.Max(at - 1, 0)];
        OrientationKey after = Keys[Math.Min(at + 2, Keys.Count - 1)];
        Vector4 vb = Near(before.Rotation, v0);
        Vector4 va = Near(after.Rotation, v1);
        Vector4 m0 = at == 0 ? Slope(v0, from.Time, v1, to.Time) : Slope(vb, before.Time, v1, to.Time);
        Vector4 m1 = at + 2 >= Keys.Count ? Slope(v0, from.Time, v1, to.Time) : Slope(v0, from.Time, va, after.Time);
        float s2 = s * s;
        float s3 = s2 * s;
        Vector4 cubic = (((2f * s3) - (3f * s2) + 1f) * v0)
            + ((s3 - (2f * s2) + s) * span * m0)
            + (((-2f * s3) + (3f * s2)) * v1)
            + ((s3 - s2) * span * m1);
        return Quaternion.Normalize(new Quaternion(cubic.X, cubic.Y, cubic.Z, cubic.W));
    }

    /// <summary>Whether two say the same: the same path, field and smoothness, and the same keys.</summary>
    public bool Equals(ClipOrientation? other) =>
        other is not null && Path == other.Path && Field == other.Field && Smooth == other.Smooth && Keys.SequenceEqual(other.Keys);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Path, Field, Smooth, Keys.Count);

    /// <summary>
    /// Writes it as <c>{"path": .., "field": .., "smooth": .., "keys": [{"time": .., "rotation": [x, y, z, w]}, ..]}</c>:
    /// the path only where it names something, the field only for a game's turn, smooth only when it
    /// is; each key, where the writer indents, on a line of its own (<see cref="KeyText"/>).
    /// </summary>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        if (Path.Length > 0)
        {
            writer.WriteString("path", Path);
        }

        if (Field is { } field)
        {
            writer.WriteString("field", field);
        }

        if (Smooth)
        {
            writer.WriteBoolean("smooth", true);
        }

        KeyWriter.WriteList(writer, Keys.Select(key => KeyText(key, writer.Options.Indented)));
        writer.WriteEndObject();
    }

    /// <summary>
    /// A key as a file holds it, on one line: <c>{ "time": 0.5, "rotation": [0, 0.7071068, 0, 0.7071068], "ease": "constant" }</c>,
    /// its ease only where it says one; with no spaces where the file has none.
    /// </summary>
    internal static string KeyText(OrientationKey key, bool spaced)
    {
        Quaternion turn = key.Rotation;
        string comma = spaced ? ", " : ",";
        string parts = string.Join(comma, new[] { turn.X, turn.Y, turn.Z, turn.W }.Select(ClipCurve.Number));
        var text = new KeyWriter(spaced).Number("time", key.Time).Raw("rotation", $"[{parts}]");
        if (KeyEases.NameOf(key.Ease) is { } ease)
        {
            text.Text("ease", ease);
        }

        return text.ToString();
    }

    /// <summary>
    /// One out of what <see cref="Write"/> wrote, its keys in the order of their times and each rotation
    /// made of unit length, or null for what is not one: a path with a name missing, or a rotation of
    /// nothing, among it.
    /// </summary>
    internal static ClipOrientation? Read(JsonElement written)
    {
        if (written.ValueKind != JsonValueKind.Object
            || !written.TryGetProperty("keys", out JsonElement keys) || keys.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string path = string.Empty;
        if (written.TryGetProperty("path", out JsonElement under))
        {
            if (under.ValueKind != JsonValueKind.String
                || under.GetString() is not { } names
                || (names.Length > 0 && names.Split('/').Any(name => name.Length == 0)))
            {
                return null;
            }

            path = names;
        }

        string? field = null;
        if (written.TryGetProperty("field", out JsonElement turned))
        {
            if (turned.ValueKind != JsonValueKind.String || turned.GetString() is not { Length: > 0 } named)
            {
                return null;
            }

            field = named;
        }

        bool smooth = false;
        if (written.TryGetProperty("smooth", out JsonElement said))
        {
            if (said.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return null;
            }

            smooth = said.ValueKind == JsonValueKind.True;
        }

        var read = new List<OrientationKey>();
        foreach (JsonElement key in keys.EnumerateArray())
        {
            if (ReadKey(key) is not { } one)
            {
                return null;
            }

            read.Add(one);
        }

        return read.Count == 0 ? null : new ClipOrientation(smooth, [.. read.OrderBy(key => key.Time)]) { Path = path, Field = field };
    }

    /// <summary>
    /// One key as <see cref="KeyText"/> wrote it: a time of zero or more, a rotation of four finite
    /// numbers not all nothing, made of unit length, and where it says one, an ease a <see cref="KeyEase"/>
    /// names; null for anything else.
    /// </summary>
    private static OrientationKey? ReadKey(JsonElement key)
    {
        if (key.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        float? time = null;
        Quaternion? rotation = null;
        KeyEase ease = KeyEase.Curve;
        foreach (JsonProperty said in key.EnumerateObject())
        {
            switch (said.Name)
            {
                case "time" when said.Value.ValueKind == JsonValueKind.Number && said.Value.GetSingle() is var at && float.IsFinite(at):
                    time = at;
                    break;
                case "rotation" when said.Value.ValueKind == JsonValueKind.Array && said.Value.GetArrayLength() == 4
                    && said.Value.EnumerateArray().All(part => part.ValueKind == JsonValueKind.Number):
                    JsonElement parts = said.Value;
                    rotation = new Quaternion(parts[0].GetSingle(), parts[1].GetSingle(), parts[2].GetSingle(), parts[3].GetSingle());
                    break;
                case "ease" when said.Value.ValueKind == JsonValueKind.String && KeyEases.Named(said.Value.GetString()!) is { } named:
                    ease = named;
                    break;
                default:
                    return null;
            }
        }

        if (time is not >= 0f || rotation is not { } turn || turn.Length() is var length && (!float.IsFinite(length) || length <= 1e-6f))
        {
            return null;
        }

        // Made of unit length only where it is not already, so a file reads back exactly as it was written.
        return new OrientationKey(time.Value, MathF.Abs(length - 1f) > 1e-5f ? turn * (1f / length) : turn) { Ease = ease };
    }
}
