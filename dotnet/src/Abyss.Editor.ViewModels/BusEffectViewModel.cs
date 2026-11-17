using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The effect picked in the Audio panel, as the Inspector shows it: its kind, whether it is on, and
/// each of its settings, changed as they are dragged and saved with the mix as they are let go of.
/// </summary>
/// <remarks>
/// <para>
/// <b>One for the mix, following what is picked</b>: the effect it shows is whichever
/// <see cref="AudioMixViewModel.Picked"/> names, so moving it in its bus's list keeps it shown, and
/// another picked shows that one.
/// </para>
/// <para>
/// It is a setting of the game's mix, so it is what the Inspector shows in place of a file or an
/// entity: picking one of those puts it down, and picking it puts them down.
/// </para>
/// </remarks>
public sealed class BusEffectViewModel : InspectedFileViewModel
{
    private readonly AudioMixViewModel _mix;

    internal BusEffectViewModel(AudioMixViewModel mix) => _mix = mix;

    /// <inheritdoc/>
    public override string Path => AudioMix.PathName;

    /// <inheritdoc/>
    public override string Kind => "Bus Effect";

    /// <summary>The bus it is on, or null while nothing is picked.</summary>
    public AudioBus? Bus => _mix.Picked is { } picked ? _mix.Buses.FirstOrDefault(bus => bus.Id == picked.Bus) : null;

    /// <summary>Where it is in its bus's list, the top one 0; -1 while nothing is picked.</summary>
    public int Index => _mix.Picked?.Index ?? -1;

    /// <summary>The effect, as it is now; null while nothing is picked.</summary>
    public BusEffect? Effect => Bus is { } bus && Index >= 0 && Index < bus.Effects.Count ? bus.Effects[Index] : null;

    /// <summary>Why it cannot be changed now — no game open, or its file could not be read — or null when it can.</summary>
    public string? WhyNot => _mix.WhyNot;

    /// <summary>What the inspector's title reads: <c>Effect 0 on Music</c>.</summary>
    public string Where => Bus is { } bus ? $"Effect {Index} on {bus.Name}" : string.Empty;

    /// <summary>Ticks it on, or off, turning it dry.</summary>
    public bool SetOn(bool on) => Bus is { } bus && _mix.SetEffectOn(bus.Id, Index, on);

    /// <summary>Changes one of its settings, heard as it is dragged and saved once it is let go of; see <see cref="AudioMixViewModel.SetEffectValue"/>.</summary>
    public bool Set(BusEffectValue value, float amount, bool finished) => Bus is { } bus && _mix.SetEffectValue(bus.Id, Index, value, amount, finished);

    /// <summary>Puts every setting back where a new one starts.</summary>
    public bool Reset() => Bus is { } bus && _mix.ResetEffect(bus.Id, Index);

    /// <summary>Moves it one up its bus's list, or one down for <paramref name="steps"/> of 1.</summary>
    public bool Move(int steps) => Bus is { } bus && _mix.MoveEffect(bus.Id, Index, Index + steps);

    /// <summary>Takes it away.</summary>
    public bool Remove() => Bus is { } bus && _mix.RemoveEffect(bus.Id, Index);

    /// <summary>
    /// A setting's value as the Inspector reads it: <c>2.40 kHz</c>, <c>500 Hz</c>, <c>8.5 ms</c>,
    /// <c>120 ms</c>, <c>-6.0 dB</c>, <c>4.0:1</c>, <c>50%</c>, <c>0.90</c>, or a choice's name.
    /// </summary>
    public static string Text(BusEffectField field, float value)
    {
        ArgumentNullException.ThrowIfNull(field);

        IFormatProvider culture = System.Globalization.CultureInfo.InvariantCulture;
        return field.IsChoice ? field.Choices[Math.Clamp((int)MathF.Round(value), 0, field.Choices.Count - 1)]
            : field.Unit switch
            {
                "%" => string.Create(culture, $"{MathF.Round(value * 100f):0}%"),
                "Hz" when value >= 10_000f => string.Create(culture, $"{value / 1000f:0.0} kHz"),
                "Hz" when value >= 1000f => string.Create(culture, $"{value / 1000f:0.00} kHz"),
                "Hz" => string.Create(culture, $"{value:0} Hz"),
                "ms" when value < 10f => string.Create(culture, $"{value:0.0} ms"),
                "ms" => string.Create(culture, $"{value:0} ms"),
                "dB" => string.Create(culture, $"{value:0.0} dB"),
                ":1" => string.Create(culture, $"{value:0.0}:1"),
                _ => string.Create(culture, $"{value:0.00}"),
            };
    }
}
