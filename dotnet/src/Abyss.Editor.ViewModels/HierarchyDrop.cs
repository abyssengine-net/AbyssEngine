using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Where a row dragged over another would go against it.</summary>
public enum DropSide
{
    /// <summary>Before it, among its siblings.</summary>
    Above,

    /// <summary>Under it, as its last child.</summary>
    Onto,

    /// <summary>After it among its siblings, or first under it where its children are shown.</summary>
    Below,
}

/// <summary>
/// What letting go of dragged rows would do: where their entities go, and at what depth the line
/// that shows it is drawn - or why they cannot go there.
/// </summary>
/// <param name="Dragged">The rows being dragged, in the order they go there.</param>
/// <param name="To">Their new parent, zero for none, and the sibling they go before, zero for last.</param>
/// <param name="Depth">How deep in the tree they land, which is how far in the line that shows it starts.</param>
/// <param name="Refused">Why they cannot go there, or null when they can.</param>
public sealed record HierarchyDrop(IReadOnlyList<EntityViewModel> Dragged, Placement To, int Depth, string? Refused)
{
    /// <summary>Whether letting go does it.</summary>
    public bool CanDrop => Refused is null;
}
