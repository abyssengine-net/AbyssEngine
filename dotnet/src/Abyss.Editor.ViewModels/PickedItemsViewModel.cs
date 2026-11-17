namespace Abyss.Editor.ViewModels;

/// <summary>Some of what is picked in the Project panel, of one kind: its files, or its folders.</summary>
/// <param name="Label">How many, and of what: <c>2 images</c>, <c>1 folder</c>.</param>
/// <param name="Items">Them, in the order the panel shows them.</param>
public sealed record PickedKind(string Label, IReadOnlyList<ProjectItemViewModel> Items);

/// <summary>
/// Several files and folders picked in the Project panel, as the inspector shows them: how many of
/// each kind there are, each a button that picks those alone.
/// </summary>
/// <remarks>
/// <para>
/// <b>Several things the inspector cannot show together</b>: a header counting them, "Narrow the
/// selection:", and a button for each kind, reading how many and of what, which picks those alone;
/// the most first, and those of as many by name.
/// </para>
/// <para>
/// Import settings are edited a file at a time, so even files of one kind are narrowed from here.
/// </para>
/// </remarks>
public sealed class PickedItemsViewModel : InspectedFileViewModel
{
    private readonly Action<IReadOnlyList<ProjectItemViewModel>> _narrow;

    internal PickedItemsViewModel(IReadOnlyList<ProjectItemViewModel> picked, Action<IReadOnlyList<ProjectItemViewModel>> narrow)
    {
        _narrow = narrow;
        Count = picked.Count;
        Kind = Counted(picked);

        Kinds =
        [
            .. picked
                .GroupBy(KindOf)
                .Select(kind => new PickedKind(Plural(kind.Count(), kind.Key), [.. kind]))
                .OrderByDescending(kind => kind.Items.Count)
                .ThenBy(kind => kind.Label, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>No one file: empty.</summary>
    public override string Path => string.Empty;

    /// <summary>How many files and folders are picked, in words: <c>3 files and 1 folder</c>.</summary>
    public override string Kind { get; }

    /// <summary>How many are picked.</summary>
    public int Count { get; }

    /// <summary>How many of each kind are picked, the most first.</summary>
    public IReadOnlyList<PickedKind> Kinds { get; }

    /// <summary>Picks those of <paramref name="kind"/> alone, as a click on its button does.</summary>
    public void Narrow(PickedKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        _narrow(kind.Items);
    }

    /// <summary>How many files and folders <paramref name="items"/> are, in words: <c>2 files</c>, <c>3 files and 1 folder</c>.</summary>
    internal static string Counted(IReadOnlyCollection<ProjectItemViewModel> items)
    {
        int folders = items.Count(item => item.IsFolder);
        int files = items.Count - folders;

        return (files, folders) switch
        {
            (_, 0) => Plural(files, "file"),
            (0, _) => Plural(folders, "folder"),
            _ => $"{Plural(files, "file")} and {Plural(folders, "folder")}",
        };
    }

    /// <summary>What kind of thing an item is, in the words the browser uses for it.</summary>
    private static string KindOf(ProjectItemViewModel item) => item switch
    {
        FolderViewModel => "folder",
        SliceEntryViewModel => "slice",
        AssetEntryViewModel { Flavor: AssetFlavor.Image } => "image",
        AssetEntryViewModel { Flavor: AssetFlavor.Model } => "model",
        AssetEntryViewModel { Flavor: AssetFlavor.Prefab } => "prefab",
        AssetEntryViewModel { Flavor: AssetFlavor.Scene } => "scene",
        AssetEntryViewModel { Flavor: AssetFlavor.Script } => "script",
        AssetEntryViewModel { Flavor: AssetFlavor.Shader } => "shader",
        AssetEntryViewModel { Flavor: AssetFlavor.Material } => "material",
        AssetEntryViewModel { Flavor: AssetFlavor.Audio } => "sound clip",
        AssetEntryViewModel { Flavor: AssetFlavor.Controller } => "animator controller",
        AssetEntryViewModel { Flavor: AssetFlavor.UiDocument } => "UI document",
        AssetEntryViewModel { Flavor: AssetFlavor.StyleSheet } => "stylesheet",
        AssetEntryViewModel { Flavor: AssetFlavor.DataAsset } => "data asset",
        AssetEntryViewModel { Flavor: AssetFlavor.Font } => "font",
        AssetEntryViewModel { Flavor: AssetFlavor.Text } => "text file",
        _ => "other file",
    };

    private static string Plural(int count, string what) => count == 1 ? $"1 {what}" : $"{count:N0} {what}s";
}
