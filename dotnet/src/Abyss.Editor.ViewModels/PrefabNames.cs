namespace Abyss.Editor.ViewModels;

/// <summary>What the prefab an instance is of is called, and the one it is a variant of: what the Inspector's Prefab row says.</summary>
/// <param name="Name">The prefab's file's name, without its extension: <c>Red Chest</c>.</param>
/// <param name="Base">What the prefab it is a variant of is called, likewise, or null for one that is no variant.</param>
public sealed record PrefabNames(string Name, string? Base);
