namespace Abyss.Core.Scenes;

/// <summary>What giving a component the values a scene file holds of it would write; see <see cref="SceneFile.WritesOf"/>.</summary>
/// <param name="Numbers">Each field of numbers or text, and what it is given.</param>
/// <param name="Choices">Each enum, by its path, and the value it is given as Bevy's reflection writes it.</param>
/// <param name="Refused">Each value the component cannot take, saying why; empty where it takes them all.</param>
internal sealed record SceneWrites(
    IReadOnlyList<SceneNumbersWrite> Numbers,
    IReadOnlyList<SceneChoiceWrite> Choices,
    IReadOnlyList<string> Refused);

/// <summary>A field of numbers given values, or a shared text given a string.</summary>
/// <param name="Field">The field, as this world lays the component out.</param>
/// <param name="Values">Every value of it, in order; empty for a shared text.</param>
/// <param name="Text">For a shared text, the string it is given; null for any other field.</param>
/// <param name="Entity">Whether it names an entity, its one value the entity's id.</param>
internal readonly record struct SceneNumbersWrite(ComponentField Field, IReadOnlyList<FieldValue> Values, string? Text, bool Entity);

/// <summary>An enum given a value: its path in the component, and the value as Bevy's reflection writes it.</summary>
internal readonly record struct SceneChoiceWrite(string Path, string Value);
