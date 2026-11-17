namespace Abyss.Editor.ViewModels;

/// <summary>What taking a section off an entity would do; see <see cref="InspectorViewModel.RemovalOf"/>.</summary>
/// <param name="Allowed">Whether it can be taken off.</param>
/// <param name="Reason">Why not, when it cannot: what depends on it.</param>
/// <param name="Components">
/// What would go and be kept for an undo: the section's components. Empty when it cannot be taken
/// off.
/// </param>
/// <param name="Along">
/// What Bevy works out for them that nothing staying requires, which goes too and is not kept: the
/// undo brings them back fresh, as Bevy made them the first time.
/// </param>
public sealed record Removal(
    bool Allowed,
    string Reason,
    IReadOnlyList<ComponentViewModel> Components,
    IReadOnlyList<ComponentViewModel> Along);
