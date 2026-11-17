using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>A kind of effect a bus of the mix runs, by the engine's number for it.</summary>
public enum BusEffectKind : uint
{
    /// <summary>A room's reverberation.</summary>
    Reverb = 0,

    /// <summary>Takes away what is above a frequency.</summary>
    LowPass = 1,

    /// <summary>Takes away what is below a frequency.</summary>
    HighPass = 2,

    /// <summary>Lifts or lowers the lows, a band in the middle, and the highs.</summary>
    Eq = 3,

    /// <summary>An echo, which feeds back into itself.</summary>
    Delay = 4,

    /// <summary>Turns down what is louder than a threshold.</summary>
    Compressor = 5,

    /// <summary>Clips what is driven past full scale.</summary>
    Distortion = 6,
}

/// <summary>A setting of a bus's effect, by the engine's number for it: what a game's code changes with <see cref="WorldAudio.SetBusEffect"/>.</summary>
public enum BusEffectValue : uint
{
    /// <summary>How much a reverb's room reverberates, from 0 to 0.99: a bigger room the more.</summary>
    RoomSize = 0,

    /// <summary>How fast the highs leave a reverb, from 0 to 1.</summary>
    Damping = 1,

    /// <summary>How stereo a reverb is, from 0, mono, to 1.</summary>
    StereoWidth = 2,

    /// <summary>How much of what an effect makes is heard, from 0, none of it, to 1, all of it.</summary>
    Mix = 3,

    /// <summary>A filter's frequency, in hertz, from 20 to 20,000.</summary>
    Cutoff = 4,

    /// <summary>How much a filter rings at its cutoff, from 0 to 1.</summary>
    Resonance = 5,

    /// <summary>An EQ's low shelf, in decibels, from -24 to +24.</summary>
    LowGain = 6,

    /// <summary>Where an EQ's low shelf turns, in hertz.</summary>
    LowFrequency = 7,

    /// <summary>An EQ's bell, in decibels, from -24 to +24.</summary>
    MidGain = 8,

    /// <summary>Where an EQ's bell is, in hertz.</summary>
    MidFrequency = 9,

    /// <summary>How narrow an EQ's bell is: its Q, from 0.1 to 10.</summary>
    MidWidth = 10,

    /// <summary>An EQ's high shelf, in decibels, from -24 to +24.</summary>
    HighGain = 11,

    /// <summary>Where an EQ's high shelf turns, in hertz.</summary>
    HighFrequency = 12,

    /// <summary>How long a delay is, in milliseconds; set as its bus's tracks are made, not from code.</summary>
    Time = 13,

    /// <summary>How much of a delay feeds back into it, in decibels, from -60 to 0.</summary>
    Feedback = 14,

    /// <summary>What a compressor turns down above, in decibels, from -60 to 0.</summary>
    Threshold = 15,

    /// <summary>How much a compressor turns down, from 1 to 20: four makes four decibels over its threshold one.</summary>
    Ratio = 16,

    /// <summary>How fast a compressor comes in, in milliseconds.</summary>
    Attack = 17,

    /// <summary>How fast a compressor lets go, in milliseconds.</summary>
    Release = 18,

    /// <summary>What a compressor turns what it made up by, in decibels, from 0 to 24.</summary>
    MakeupGain = 19,

    /// <summary>How a distortion clips: 0 hard, 1 soft.</summary>
    Clip = 20,

    /// <summary>How far a distortion drives what it is given, in decibels, from 0 to 48.</summary>
    Drive = 21,
}

/// <summary>One setting of a kind of bus effect, as the engine describes it.</summary>
/// <param name="Value">Which setting it is.</param>
/// <param name="Key">What <c>settings/audio.json</c> calls it: <c>cutoff</c>.</param>
/// <param name="Name">What the inspector calls it: <c>Cutoff</c>.</param>
/// <param name="Least">The least it goes.</param>
/// <param name="Most">The most it goes.</param>
/// <param name="Start">Where a new effect starts.</param>
/// <param name="Unit"><c>Hz</c>, <c>ms</c>, <c>dB</c>, <c>%</c> for a share shown as a percentage, <c>:1</c> for a ratio, or empty.</param>
/// <param name="Log">Whether a slider moves through it as a logarithm, as through a frequency or a time.</param>
/// <param name="Choices">For one of a few, what each is called, by its number; empty otherwise.</param>
/// <param name="ChoiceKeys">What <c>settings/audio.json</c> calls each of <paramref name="Choices"/>.</param>
public sealed record BusEffectField(
    BusEffectValue Value,
    string Key,
    string Name,
    float Least,
    float Most,
    float Start,
    string Unit,
    bool Log,
    IReadOnlyList<string> Choices,
    IReadOnlyList<string> ChoiceKeys)
{
    /// <summary>Whether it is one of a few rather than a number.</summary>
    public bool IsChoice => Choices.Count > 0;

    /// <summary><paramref name="amount"/> kept to its range, and to a whole one for a choice; null for no number.</summary>
    public float? Held(float amount) =>
        float.IsNaN(amount) ? null : IsChoice ? MathF.Round(Math.Clamp(amount, Least, Most)) : Math.Clamp(amount, Least, Most);
}

/// <summary>A kind of bus effect, its names and its settings, as the engine describes it.</summary>
/// <param name="Kind">Which it is.</param>
/// <param name="Key">What <c>settings/audio.json</c> calls it: <c>lowPass</c>.</param>
/// <param name="Name">What the editor calls it: <c>Low Pass</c>.</param>
/// <param name="Fields">Its settings, in the order the inspector shows them.</param>
public sealed record BusEffectType(BusEffectKind Kind, string Key, string Name, IReadOnlyList<BusEffectField> Fields)
{
    /// <summary>Where its setting <paramref name="value"/> is among its fields, or -1 for one it has not.</summary>
    public int IndexOf(BusEffectValue value)
    {
        for (int at = 0; at < Fields.Count; at++)
        {
            if (Fields[at].Value == value)
            {
                return at;
            }
        }

        return -1;
    }
}

/// <summary>
/// The kinds of effect a bus runs and their settings: the engine's own table
/// (<c>abyss_core::audio::effect</c>), read once, so the editor shows and checks what the engine
/// plays.
/// </summary>
public static class BusEffects
{
    private static readonly Lazy<IReadOnlyList<BusEffectType>> Table = new(Read);

    /// <summary>Every kind, in the order the editor lists them.</summary>
    public static IReadOnlyList<BusEffectType> All => Table.Value;

    /// <summary>The kind <paramref name="kind"/>.</summary>
    public static BusEffectType Of(BusEffectKind kind) => All.First(type => type.Kind == kind);

    /// <summary>The kind <c>settings/audio.json</c> calls <paramref name="key"/>, or null.</summary>
    public static BusEffectType? Keyed(string key) => All.FirstOrDefault(type => type.Key == key);

    private static unsafe IReadOnlyList<BusEffectType> Read()
    {
        string json = World.CallForText(AbyssFfi.abyss_audio_effects, nameof(AbyssFfi.abyss_audio_effects));
        using JsonDocument document = JsonDocument.Parse(json);

        var types = new List<BusEffectType>();
        foreach (JsonElement kind in document.RootElement.EnumerateArray())
        {
            var fields = new List<BusEffectField>();
            foreach (JsonElement field in kind.GetProperty("fields").EnumerateArray())
            {
                fields.Add(new BusEffectField(
                    (BusEffectValue)field.GetProperty("value").GetUInt32(),
                    field.GetProperty("key").GetString()!,
                    field.GetProperty("name").GetString()!,
                    field.GetProperty("least").GetSingle(),
                    field.GetProperty("most").GetSingle(),
                    field.GetProperty("start").GetSingle(),
                    field.GetProperty("unit").GetString()!,
                    field.GetProperty("log").GetBoolean(),
                    [.. field.GetProperty("choices").EnumerateArray().Select(choice => choice.GetString()!)],
                    [.. field.GetProperty("choiceKeys").EnumerateArray().Select(choice => choice.GetString()!)]));
            }

            types.Add(new BusEffectType(
                (BusEffectKind)kind.GetProperty("kind").GetUInt32(),
                kind.GetProperty("key").GetString()!,
                kind.GetProperty("name").GetString()!,
                fields));
        }

        return types;
    }
}

/// <summary>One effect on a bus of the mix: its kind, whether it is on, and its settings in its kind's order.</summary>
public sealed record BusEffect
{
    private readonly float[] _values;

    /// <summary>A new effect of <paramref name="kind"/>, on, every setting where it starts.</summary>
    public BusEffect(BusEffectKind kind)
        : this(kind, true, [.. BusEffects.Of(kind).Fields.Select(field => field.Start)])
    {
    }

    private BusEffect(BusEffectKind kind, bool on, float[] values)
    {
        Kind = kind;
        On = on;
        _values = values;
    }

    /// <summary>What kind it is.</summary>
    public BusEffectKind Kind { get; }

    /// <summary>Whether it is on; one off is turned dry.</summary>
    public bool On { get; init; }

    /// <summary>Its kind, with its names and settings.</summary>
    public BusEffectType Type => BusEffects.Of(Kind);

    /// <summary>Its settings, in its kind's order.</summary>
    public IReadOnlyList<float> Values => _values;

    /// <summary>Its setting <paramref name="value"/>, or null for one its kind has not.</summary>
    public float? Get(BusEffectValue value) => Type.IndexOf(value) is var at and >= 0 ? _values[at] : null;

    /// <summary>It with its setting <paramref name="value"/> at <paramref name="amount"/>, kept to its range; itself for a setting its kind has not, or no number.</summary>
    public BusEffect With(BusEffectValue value, float amount)
    {
        int at = Type.IndexOf(value);
        if (at < 0 || Type.Fields[at].Held(amount) is not { } held)
        {
            return this;
        }

        float[] values = [.. _values];
        values[at] = held;
        return new BusEffect(Kind, On, values);
    }

    /// <summary>Whether two are the same effect: one kind, both on or off, every setting the same.</summary>
    public bool Equals(BusEffect? other) =>
        other is not null && Kind == other.Kind && On == other.On && _values.AsSpan().SequenceEqual(other._values);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        hash.Add(On);
        foreach (float value in _values)
        {
            hash.Add(value);
        }

        return hash.ToHashCode();
    }
}
