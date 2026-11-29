using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Switches on one line for yes-or-no fields inside one of the emitter's values, each by what it is
/// called: a sub-emitter's Inherit, its Color, Size, Rotation and Lifetime.
/// </summary>
public sealed class PartTicksRow : InspectorRow
{
    private readonly bool[] _mixed;

    internal PartTicksRow(string label, string code, IReadOnlyList<(string Label, ChoicePart Part)> ticks)
        : base(label, code)
    {
        Ticks = ticks;
        _mixed = new bool[ticks.Count];
    }

    /// <summary>Each switch: what it is called, and where it is.</summary>
    public IReadOnlyList<(string Label, ChoicePart Part)> Ticks { get; }

    /// <summary>Whether the emitter holds them: not while their module is off.</summary>
    public bool There => Ticks.Count > 0 && Ticks[0].Part.Read() is JsonValue;

    /// <summary>Whether switch <paramref name="tick"/> is on.</summary>
    public bool On(int tick) => Ticks[tick].Part.Read() is JsonValue value && value.TryGetValue(out bool on) && on;

    /// <summary>Whether the others picked have switch <paramref name="tick"/> the other way.</summary>
    public bool Mixed(int tick) => _mixed[tick];

    /// <summary>Puts switch <paramref name="tick"/> on or off, on every entity picked.</summary>
    public void Set(int tick, bool on) =>
        Across<PartTicksRow>(row => row.Ticks[tick].Part.WriteOn(row.Ticks[tick].Part.Choice, JsonValue.Create(on), $"{Label} {Ticks[tick].Label}"));

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        for (int tick = 0; tick < Ticks.Count; tick++)
        {
            _mixed[tick] = peers.OfType<PartTicksRow>().Any(peer => peer.Ticks.Count > tick && peer.On(tick) != On(tick));
        }
    }
}
