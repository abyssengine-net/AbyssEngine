namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's <c>SortingGroup</c> as one section: Sorting Layer, Order in Layer and Sort At Root,
/// named as for a sprite.
/// </summary>
/// <remarks>
/// Everything under the entity, its own sprite included, is drawn together: sorted among the rest as
/// one by its Sorting Layer and Order in Layer at the entity's position along the project's Sort Axis,
/// and among itself by its own values. Groups nest. Sort At Root ignores the groups above, so the group
/// sorts at the top level as if it had no parent.
/// </remarks>
public sealed class SortingGroupEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "SortingGroup";

    /// <inheritdoc/>
    public override string Title => "Sorting Group";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.Numbers(Component, "layer", "Sorting Layer") is { } layer
        && rows.Numbers(Component, "order", "Order in Layer") is { } order
        && rows.Numbers(Component, "sort_at_root", "Sort At Root") is { } root
            ? [layer, order, root]
            : null;
}
