using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// One key of a clip's curve: a time on the clip, in seconds, the field's value there, how the curve
/// goes on to the next, and the slopes it comes in and goes out at where they are set.
/// </summary>
/// <param name="Time">Seconds from the clip's start.</param>
/// <param name="Value">The value.</param>
public readonly record struct CurveKey(float Time, float Value)
{
    /// <summary>How the curve goes on from it to the next key; as the curve says where it says nothing.</summary>
    public KeyEase Ease { get; init; }

    /// <summary>
    /// The slope the curve comes into it at, in the value's units a second; null for the curve's own,
    /// the slope between the keys either side (<see cref="ClipCurve.AutoSlope"/>).
    /// </summary>
    public float? In { get; init; }

    /// <summary>The slope the curve leaves it at, as <see cref="In"/>.</summary>
    public float? Out { get; init; }

    /// <summary>Whether an editor moves its two slopes apart, rather than together as one through it.</summary>
    public bool Broken { get; init; }
}

/// <summary>How a clip's curve goes on from a key to the next.</summary>
public enum KeyEase
{
    /// <summary>As its curve says: smooth where the curve is, straight where it is not.</summary>
    Curve,

    /// <summary>A cubic to the next key, its slope at each of the two the slope between the keys either side.</summary>
    Smooth,

    /// <summary>A straight line to the next key.</summary>
    Linear,

    /// <summary>The key's value held until the next key, which it then jumps to.</summary>
    Constant,
}

/// <summary>Names a <see cref="KeyEase"/> as a clip file writes it after a key's time and value.</summary>
public static class KeyEases
{
    private static readonly string?[] Names = [null, "smooth", "linear", "constant"];

    /// <summary>As a file writes it: <c>smooth</c>, <c>linear</c> or <c>constant</c>; null for <see cref="KeyEase.Curve"/>, which a file writes nothing for.</summary>
    public static string? NameOf(KeyEase ease) => Names[(int)ease];

    /// <summary>The ease a file names; null for what names none.</summary>
    public static KeyEase? Named(string name)
    {
        int at = Array.IndexOf(Names, name);
        return at <= 0 ? null : (KeyEase)at;
    }
}

/// <summary>
/// The unit a curve writing a length of Bevy's UI writes it in: pixels unless it says otherwise,
/// named as CSS names them.
/// </summary>
public enum LengthUnit
{
    /// <summary><c>px</c>.</summary>
    Px,

    /// <summary><c>%</c>, of what Bevy measures the length against.</summary>
    Percent,

    /// <summary><c>vw</c>, a hundredth of the screen's width.</summary>
    Vw,

    /// <summary><c>vh</c>, a hundredth of its height.</summary>
    Vh,

    /// <summary><c>vmin</c>, of the shorter of the two.</summary>
    VMin,

    /// <summary><c>vmax</c>, of the longer.</summary>
    VMax,

    /// <summary><c>em</c>, the element's font size.</summary>
    Em,

    /// <summary><c>rem</c>, the root's font size.</summary>
    Rem,
}

/// <summary>Names a <see cref="LengthUnit"/> as a clip file writes it.</summary>
public static class LengthUnits
{
    private static readonly string[] Names = ["px", "%", "vw", "vh", "vmin", "vmax", "em", "rem"];

    /// <summary>As a file writes it: <c>px</c>, <c>%</c>, <c>vw</c>, <c>vh</c>, <c>vmin</c>, <c>vmax</c>, <c>em</c> or <c>rem</c>.</summary>
    public static string NameOf(LengthUnit unit) => Names[(int)unit];

    /// <summary>The unit a file names; null for what names none.</summary>
    public static LengthUnit? Named(string name)
    {
        int at = Array.IndexOf(Names, name);
        return at < 0 ? null : (LengthUnit)at;
    }
}

/// <summary>
/// One curve on a clip: a field of a component on the animator - <c>Footing.Plant</c> - or on what
/// is under it that its <see cref="Path"/> names - a UI element's <c>BackgroundColor.a</c> - that the
/// engine writes with the curve's value at the clip's time at every frame the clip plays, and, while
/// clips fade, with their curves for it weighed by how much of each is drawn.
/// </summary>
/// <param name="Field">
/// The field: the component's name, a dot, and where in it - a field's name, or the names down to a
/// number, a color's part (<c>r</c>, <c>g</c>, <c>b</c>, <c>a</c>), a length or an angle in degrees.
/// </param>
/// <param name="Smooth">Whether it is smooth between its keys rather than straight.</param>
/// <param name="Keys">Its keys, in the order of their times.</param>
public sealed record ClipCurve(string Field, bool Smooth, IReadOnlyList<CurveKey> Keys)
{
    /// <summary>
    /// What it writes on: the names from the animator down to it with a <c>/</c> between them -
    /// <c>Panel/Title</c> - as a model's clips name its nodes; empty for the animator itself.
    /// </summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>The unit a length it writes is in.</summary>
    public LengthUnit Unit { get; init; } = LengthUnit.Px;

    /// <summary>How the curve goes on from a key: as the key says, or, where it says nothing, as the curve does.</summary>
    public KeyEase EaseOf(CurveKey key) => key.Ease switch
    {
        KeyEase.Curve => Smooth ? KeyEase.Smooth : KeyEase.Linear,
        _ => key.Ease,
    };

    /// <summary>
    /// The slope the curve has at key <paramref name="at"/> where none is set, as the engine works it
    /// out: the slope between the keys either side of it - at an end, the slope to its one neighbor;
    /// nothing for a curve of one key.
    /// </summary>
    public float AutoSlope(int at)
    {
        if (Keys.Count < 2 || at < 0 || at >= Keys.Count)
        {
            return 0f;
        }

        (CurveKey a, CurveKey b) = (Keys[Math.Max(at - 1, 0)], Keys[Math.Min(at + 1, Keys.Count - 1)]);
        return b.Time > a.Time ? (b.Value - a.Value) / (b.Time - a.Time) : 0f;
    }

    /// <summary>The slopes key <paramref name="at"/> comes in and goes out at: each as it is set, its <see cref="AutoSlope"/> where not.</summary>
    public (float In, float Out) SlopesOf(int at)
    {
        CurveKey key = Keys[at];
        float auto = AutoSlope(at);
        return (key.In ?? auto, key.Out ?? auto);
    }

    /// <summary>
    /// The curve's value at <paramref name="time"/>, as the engine works it out: its first key's
    /// before it and its last's after it, and between two keys as the first of them goes on
    /// (<see cref="EaseOf"/>): its value held, a straight line, or a cubic through them, leaving the
    /// first at its slope out and coming into the second at its slope in (<see cref="SlopesOf"/>).
    /// </summary>
    /// <param name="time">Seconds from the clip's start.</param>
    public float Sample(float time)
    {
        if (Keys.Count == 0)
        {
            return 0f;
        }

        if (time <= Keys[0].Time)
        {
            return Keys[0].Value;
        }

        if (time >= Keys[^1].Time)
        {
            return Keys[^1].Value;
        }

        int at = 0;
        while (at + 1 < Keys.Count && Keys[at + 1].Time <= time)
        {
            at++;
        }

        (CurveKey from, CurveKey to) = (Keys[at], Keys[at + 1]);
        float span = to.Time - from.Time;
        if (span <= 0f)
        {
            return to.Value;
        }

        float s = (time - from.Time) / span;
        switch (EaseOf(from))
        {
            case KeyEase.Constant:
                return from.Value;
            case KeyEase.Linear:
                return from.Value + ((to.Value - from.Value) * s);
        }

        float m0 = SlopesOf(at).Out;
        float m1 = SlopesOf(at + 1).In;
        float s2 = s * s;
        float s3 = s2 * s;
        return (((2f * s3) - (3f * s2) + 1f) * from.Value)
            + ((s3 - (2f * s2) + s) * span * m0)
            + (((-2f * s3) + (3f * s2)) * to.Value)
            + ((s3 - s2) * span * m1);
    }

    /// <summary>Whether two say the same: the same path, field, unit and smoothness, and the same keys.</summary>
    public bool Equals(ClipCurve? other) =>
        other is not null && Path == other.Path && Field == other.Field && Unit == other.Unit
        && Smooth == other.Smooth && Keys.SequenceEqual(other.Keys);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Path, Field, Unit, Smooth, Keys.Count);

    /// <summary>
    /// Writes it as <c>{"path": .., "field": .., "unit": .., "smooth": .., "keys": [{"time": .., "value": ..}, ..]}</c>:
    /// the path only where it names something, the unit only where it is not pixels, smooth only when it
    /// is; each key, where the writer indents, on a line of its own (<see cref="KeyText"/>).
    /// </summary>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        if (Path.Length > 0)
        {
            writer.WriteString("path", Path);
        }

        writer.WriteString("field", Field);
        if (Unit != LengthUnit.Px)
        {
            writer.WriteString("unit", LengthUnits.NameOf(Unit));
        }

        if (Smooth)
        {
            writer.WriteBoolean("smooth", true);
        }

        KeyWriter.WriteList(writer, Keys.Select(key => KeyText(key, writer.Options.Indented)));
        writer.WriteEndObject();
    }

    /// <summary>
    /// A key as a file holds it, on one line: <c>{ "time": 0.5, "value": -0.36, "ease": "smooth", "in": 0, "out": 2, "broken": true }</c>,
    /// its ease only where it says one, each slope only where it is set, and broken only where it is;
    /// with no spaces where the file has none.
    /// </summary>
    internal static string KeyText(CurveKey key, bool spaced)
    {
        var text = new KeyWriter(spaced).Number("time", key.Time).Number("value", key.Value);
        if (KeyEases.NameOf(key.Ease) is { } ease)
        {
            text.Text("ease", ease);
        }

        if (key.In is { } slopeIn)
        {
            text.Number("in", slopeIn);
        }

        if (key.Out is { } slopeOut)
        {
            text.Number("out", slopeOut);
        }

        if (key.Broken)
        {
            text.Raw("broken", "true");
        }

        return text.ToString();
    }

    /// <summary>A number as JSON writes it: the shortest that reads back as the same <c>float</c>.</summary>
    internal static string Number(float value)
    {
        var written = new System.Buffers.ArrayBufferWriter<byte>(16);
        using (var json = new Utf8JsonWriter(written))
        {
            json.WriteNumberValue(value);
        }

        return System.Text.Encoding.UTF8.GetString(written.WrittenSpan);
    }

    /// <summary>
    /// One out of what <see cref="Write"/> wrote, its keys in the order of their times, or null for
    /// what is not one: a path with a name missing, or a unit CSS has no name for, among it.
    /// </summary>
    internal static ClipCurve? Read(JsonElement written)
    {
        if (written.ValueKind != JsonValueKind.Object
            || !written.TryGetProperty("field", out JsonElement field) || field.ValueKind != JsonValueKind.String
            || field.GetString() is not { } named || named.Split('.', 2) is not [{ Length: > 0 }, { Length: > 0 }]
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

        LengthUnit unit = LengthUnit.Px;
        if (written.TryGetProperty("unit", out JsonElement measured))
        {
            if (measured.ValueKind != JsonValueKind.String || LengthUnits.Named(measured.GetString()!) is not { } inUnit)
            {
                return null;
            }

            unit = inUnit;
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

        var read = new List<CurveKey>();
        foreach (JsonElement key in keys.EnumerateArray())
        {
            if (ReadKey(key) is not { } one)
            {
                return null;
            }

            read.Add(one);
        }

        return read.Count == 0 ? null : new ClipCurve(named, smooth, [.. read.OrderBy(key => key.Time)]) { Path = path, Unit = unit };
    }

    /// <summary>
    /// One key as <see cref="KeyText"/> wrote it: a time of zero or more and a finite value, and where it
    /// says them, an ease a <see cref="KeyEase"/> names, finite slopes and broken; null for anything else.
    /// </summary>
    private static CurveKey? ReadKey(JsonElement key)
    {
        if (key.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        float? time = null, value = null, slopeIn = null, slopeOut = null;
        KeyEase ease = KeyEase.Curve;
        bool broken = false;
        foreach (JsonProperty said in key.EnumerateObject())
        {
            float? number = said.Value.ValueKind == JsonValueKind.Number && said.Value.GetSingle() is var read && float.IsFinite(read) ? read : null;
            switch (said.Name)
            {
                case "time" when number is not null:
                    time = number;
                    break;
                case "value" when number is not null:
                    value = number;
                    break;
                case "in" when number is not null:
                    slopeIn = number;
                    break;
                case "out" when number is not null:
                    slopeOut = number;
                    break;
                case "ease" when said.Value.ValueKind == JsonValueKind.String && KeyEases.Named(said.Value.GetString()!) is { } named:
                    ease = named;
                    break;
                case "broken" when said.Value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                    broken = said.Value.ValueKind == JsonValueKind.True;
                    break;
                default:
                    return null;
            }
        }

        return time is >= 0f && value is { } at
            ? new CurveKey(time.Value, at) { Ease = ease, In = slopeIn, Out = slopeOut, Broken = broken }
            : null;
    }
}

/// <summary>A key of a clip file as the text of one JSON object, its fields in the order they are put, spaced as an indented file is or not at all.</summary>
internal sealed class KeyWriter(bool spaced)
{
    private readonly System.Text.StringBuilder _text = new();

    /// <summary>A field of a number, as JSON writes it (<see cref="ClipCurve.Number"/>).</summary>
    public KeyWriter Number(string name, float value) => Raw(name, ClipCurve.Number(value));

    /// <summary>A field of a name that needs no escaping.</summary>
    public KeyWriter Text(string name, string value) => Raw(name, $"\"{value}\"");

    /// <summary>A field of JSON as it is given.</summary>
    public KeyWriter Raw(string name, string json)
    {
        _text.Append(_text.Length == 0 ? (spaced ? "{ " : "{") : (spaced ? ", " : ","))
            .Append('"').Append(name).Append(spaced ? "\": " : "\":").Append(json);
        return this;
    }

    /// <inheritdoc/>
    public override string ToString() => _text.Length == 0 ? "{}" : _text + (spaced ? " }" : "}");

    /// <summary>
    /// Writes <c>"keys"</c>, a list of keys' texts: where the writer indents, each on a line of its own
    /// at the depth the writer is at, which it does not do for a raw value.
    /// </summary>
    internal static void WriteList(Utf8JsonWriter writer, IEnumerable<string> keys)
    {
        writer.WritePropertyName("keys");
        JsonWriterOptions options = writer.Options;
        if (!options.Indented)
        {
            writer.WriteRawValue($"[{string.Join(',', keys)}]");
            return;
        }

        string inner = options.NewLine + new string(options.IndentCharacter, (writer.CurrentDepth + 1) * options.IndentSize);
        string listed = string.Join(',' + inner, keys);
        writer.WriteRawValue(listed.Length == 0
            ? "[]"
            : $"[{inner}{listed}{options.NewLine}{new string(options.IndentCharacter, writer.CurrentDepth * options.IndentSize)}]");
    }
}
