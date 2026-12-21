using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A number inside one of a component's values: an emitter's Noise's strength, a Terrain layer's Metallic.</summary>
public sealed class PartNumberRow : InspectorRow
{
    internal PartNumberRow(string label, string code, ChoicePart part, string format)
        : base(label, code)
    {
        Part = part;
        Format = format;
    }

    /// <summary>Where it is.</summary>
    public ChoicePart Part { get; }

    /// <summary>How it is written.</summary>
    public string Format { get; }

    /// <summary>Whether the value holds it: not while an emitter's module is off.</summary>
    public bool There => Part.Read() is JsonValue;

    /// <summary>Its number.</summary>
    public float Value => ParticleNumberRow.Number(Part.Read());

    /// <summary>Whether a value is being dragged: held against the world meanwhile.</summary>
    public bool Editing
    {
        get => Part.Choice.Editing;
        set => Part.Choice.Editing = value;
    }

    /// <summary>Whether it is a whole number - a sheet's tiles - written as one, and dragged a whole step at a time.</summary>
    public bool Whole { get; init; }

    /// <summary>The least it may be; less is written as this.</summary>
    public float Least { get; init; } = float.NegativeInfinity;

    /// <summary>The most it may be; more is written as this.</summary>
    public float Most { get; init; } = float.PositiveInfinity;

    /// <summary>Gives it <paramref name="value"/>, on every entity picked: between <see cref="Least"/> and <see cref="Most"/>, and a whole number where it is one.</summary>
    public void Set(float value)
    {
        float kept = MathF.Min(MathF.Max(value, Least), Most);
        JsonNode written = Whole ? JsonValue.Create((long)MathF.Round(kept)) : JsonValue.Create(kept);
        Across<PartNumberRow>(row => row.Part.WriteOn(row.Part.Choice, written.DeepClone(), Label));
    }
}
