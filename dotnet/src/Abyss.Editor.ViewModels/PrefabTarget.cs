namespace Abyss.Editor.ViewModels;

/// <summary>A prefab an instance's change can be applied to, as Apply names it: <c>Apply to Chest</c>.</summary>
/// <param name="Prefab">The prefab.</param>
/// <param name="Name">Its file's name, without its extension.</param>
public sealed record PrefabTarget(Abyss.Core.AssetGuid Prefab, string Name);

/// <summary>What an instance did of its prefab, as its Overrides list shows it, read by the engine.</summary>
/// <param name="Instance">The instance's top, as its row named it when it was read.</param>
/// <param name="Items">Each thing it did, entity by entity; none where it did nothing.</param>
public sealed record InstanceOverrides(ulong Instance, IReadOnlyList<Abyss.Core.Scenes.PrefabOverride> Items);
