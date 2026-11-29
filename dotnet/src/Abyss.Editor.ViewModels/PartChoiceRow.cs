using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One of a few words inside one of the emitter's values: a module's Space.</summary>
public sealed class PartChoiceRow : InspectorRow
{
    internal PartChoiceRow(string label, string code, ChoicePart part, IReadOnlyList<string> variants)
        : base(label, code)
    {
        Part = part;
        Variants = variants;
    }

    /// <summary>Where it is.</summary>
    public ChoicePart Part { get; }

    /// <summary>The words it may be.</summary>
    public IReadOnlyList<string> Variants { get; }

    /// <summary>Whether the emitter holds it: not while its module is off.</summary>
    public bool There => Part.Read() is JsonValue;

    /// <summary>The word it is.</summary>
    public string Variant => Part.Read() is JsonValue word && word.TryGetValue(out string? text) ? text : Variants[0];

    /// <summary>What a word is shown as where it is not its words spaced: FPS for <c>Fps</c>.</summary>
    public IReadOnlyDictionary<string, string>? Names { get; init; }

    /// <summary>What <paramref name="variant"/> is shown as.</summary>
    public string NameOf(string variant) => Names?.GetValueOrDefault(variant) ?? Words.Of(variant);

    /// <summary>Makes it <paramref name="variant"/>, on every entity picked.</summary>
    public void Choose(string variant) =>
        Across<PartChoiceRow>(row => row.Part.WriteOn(row.Part.Choice, JsonValue.Create(variant), $"{Label} to {variant}"));
}
