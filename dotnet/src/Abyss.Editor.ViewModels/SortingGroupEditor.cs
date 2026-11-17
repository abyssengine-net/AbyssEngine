namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's <c>SortingGroup</c> as one section: its Sorting Layer, its Order in Layer and Sort At
/// Root, named as a sprite's sorting is.
/// </summary>
/// <remarks>
/// <para>
/// Everything under the entity carrying it — its own sprite too — is drawn together: sorted among the
/// rest as one, by its <b>Sorting Layer</b> and <b>Order in Layer</b> at the entity's place along the
/// project's Sort Axis, and among themselves by their own. Groups inside groups nest.
/// </para>
/// <para>
/// <b>Sort At Root</b> leaves out the groups above it, so the group sorts among everything at the
/// top as if it had no parent.
/// </para>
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
