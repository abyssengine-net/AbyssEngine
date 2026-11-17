namespace Abyss.Editor.ViewModels;

/// <summary>
/// One section of the inspector's normal view: an editor's, or one component's in the generic
/// editor.
/// </summary>
/// <param name="Title">
/// Which it is, as the code names it: an editor's title, or the component's name. What an undo is
/// named by, as a field's name is; <see cref="Header"/> is what the panel reads.
/// </param>
/// <param name="Components">
/// What it shows, never empty: the one component for the generic editor, and for a registered one
/// what it takes on that the entity carries, the component it is for first.
/// </param>
/// <param name="Editor">The editor it belongs to, or null for the generic one.</param>
/// <param name="Rows">
/// What the editor shows in place of the fields, or null to show the fields; see
/// <see cref="ComponentEditor.Build"/>.
/// </param>
public sealed record InspectorSection(
    string Title,
    IReadOnlyList<ComponentViewModel> Components,
    ComponentEditor? Editor,
    IReadOnlyList<InspectorRow>? Rows = null)
{
    /// <summary>
    /// The component the section is opened and closed by, so it stays as somebody left it through
    /// every capture and every regrouping.
    /// </summary>
    public ComponentViewModel Lead => Components[0];

    /// <summary>
    /// What the section is headed: an editor's title, or the component's name in words; see
    /// <see cref="InspectorViewModel.HeaderOf"/>. The
    /// <see cref="Title"/> where none is given.
    /// </summary>
    public string Header
    {
        get => field ?? Title;
        init;
    }

    /// <summary>The namespace a script's component is in, its full name being <see cref="Title"/>; null for any other.</summary>
    public string? Namespace { get; init; }

    /// <summary>
    /// What the header says on its right, or null; see <see cref="ComponentEditor.Detail"/>. Asked as
    /// it is read, so it follows the fields as they change: a panel's picture as its size is dragged.
    /// A script's component says its <see cref="Namespace"/>.
    /// </summary>
    public string? Detail => Editor?.Detail(Components) ?? Namespace;
}

/// <summary>A section of what an instance took off of what its prefab gives the entity, as the Inspector draws it struck through.</summary>
/// <param name="Header">What it is headed, as the component's own section is.</param>
/// <param name="Names">What a scene says was taken off, of the components it would hold; see <see cref="Abyss.Core.Scenes.SceneOverride.Removed"/>.</param>
public sealed record RemovedSection(string Header, IReadOnlyList<string> Names);
