using System.Text.Json;

namespace Abyss.Core;

/// <summary>One key of a clip's curve: a time on the clip, in seconds, the field's value there, and how the curve goes on to the next.</summary>
/// <param name="Time">Seconds from the clip's start.</param>
/// <param name="Value">The value.</param>
public readonly record struct CurveKey(float Time, float Value)
{
    /// <summary>How the curve goes on from it to the next key; as the curve says where it says nothing.</summary>
    public KeyEase Ease { get; init; }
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
/// One curve on a clip: a field of a component on the animator — <c>Footing.Plant</c> — or on what
/// is under it that its <see cref="Path"/> names — a UI element's <c>BackgroundColor.a</c> — that the
/// engine writes with the curve's value at the clip's time at every frame the clip plays, and, while
/// clips fade, with their curves for it weighed by how much of each is drawn.
/// </summary>
/// <param name="Field">
/// The field: the component's name, a dot, and where in it — a field's name, or the names down to a
/// number, a color's part (<c>r</c>, <c>g</c>, <c>b</c>, <c>a</c>), a length or an angle in degrees.
/// </param>
/// <param name="Smooth">Whether it is smooth between its keys rather than straight.</param>
/// <param name="Keys">Its keys, in the order of their times.</param>
public sealed record ClipCurve(string Field, bool Smooth, IReadOnlyList<CurveKey> Keys)
{
    /// <summary>
    /// What it writes on: the names from the animator down to it with a <c>/</c> between them —
    /// <c>Panel/Title</c> — as a model's clips name its nodes; empty for the animator itself.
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
    /// The curve's value at <paramref name="time"/>, as the engine works it out: its first key's
    /// before it and its last's after it, and between two keys as the first of them goes on
    /// (<see cref="EaseOf"/>): its value held, a straight line, or a cubic through them whose slope
    /// at each key is the slope between the keys either side of it.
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

        float Slope(int a, int b) =>
            Keys[b].Time > Keys[a].Time ? (Keys[b].Value - Keys[a].Value) / (Keys[b].Time - Keys[a].Time) : 0f;
        float m0 = Slope(Math.Max(at - 1, 0), at + 1);
        float m1 = Slope(at, Math.Min(at + 2, Keys.Count - 1));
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
    /// Writes it as <c>{"path": .., "field": .., "unit": .., "smooth": .., "keys": [[time, value], [time, value, ease], ..]}</c>:
    /// the path only where it names something, the unit only where it is not pixels, smooth only when it
    /// is, and a key's ease only where it says one.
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

        writer.WriteStartArray("keys");
        foreach (CurveKey key in Keys)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(key.Time);
            writer.WriteNumberValue(key.Value);
            if (KeyEases.NameOf(key.Ease) is { } ease)
            {
                writer.WriteStringValue(ease);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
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
            if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() is not (2 or 3)
                || key[0].ValueKind != JsonValueKind.Number || key[1].ValueKind != JsonValueKind.Number)
            {
                return null;
            }

            KeyEase ease = KeyEase.Curve;
            if (key.GetArrayLength() == 3)
            {
                if (key[2].ValueKind != JsonValueKind.String || KeyEases.Named(key[2].GetString()!) is not { } says)
                {
                    return null;
                }

                ease = says;
            }

            float time = key[0].GetSingle();
            float value = key[1].GetSingle();
            if (!float.IsFinite(time) || time < 0f || !float.IsFinite(value))
            {
                return null;
            }

            read.Add(new CurveKey(time, value) { Ease = ease });
        }

        return read.Count == 0 ? null : new ClipCurve(named, smooth, [.. read.OrderBy(key => key.Time)]) { Path = path, Unit = unit };
    }
}
