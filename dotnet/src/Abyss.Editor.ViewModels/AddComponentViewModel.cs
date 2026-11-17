using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One line of the Add Component list.</summary>
/// <param name="Title">What the line reads: an editor's title, or the component's name in words.</param>
/// <param name="Component">The component adding it puts on, by the name that finds it again.</param>
/// <param name="Module">Where it comes from — <c>bevy_light</c>, or <c>game</c>.</param>
/// <param name="Editor">The editor that shows it, or null for the generic one.</param>
/// <param name="WhyNot">Why it cannot be put on the entity, which the line then says grayed; null where it can.</param>
public sealed record AddableEntry(string Title, string Component, string Module, ComponentEditor? Editor, string? WhyNot = null);

/// <summary>
/// Add Component: a list of what can be put on the entity, found by typing.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is on it</b> is what the engine can make a value of — Bevy's components, a plugin's, a
/// game's own — less what the entity already carries, what Bevy works out for itself, and the
/// entity's own parts, which the header and the hierarchy set. A component an editor is for is
/// listed under the editor's title.
/// </para>
/// <para>
/// <b>The list is read when it is opened</b>, not at every capture: it is a walk of Bevy's type
/// registry, and it is the same from one capture to the next. <see cref="CatalogWanted"/> asks for
/// it, and it arrives with the next capture, a frame or two later.
/// </para>
/// </remarks>
public sealed class AddComponentViewModel : ObservableObject
{
    private readonly InspectorViewModel _inspector;
    private IReadOnlyList<AddableComponent>? _catalog;
    private IReadOnlyList<AddableEntry> _results = [];
    private string _search = string.Empty;

    internal AddComponentViewModel(InspectorViewModel inspector) => _inspector = inspector;

    /// <summary>Raised when the list is opened, to have the engine read what can be added.</summary>
    public event Action? CatalogWanted;

    /// <summary>Whether the engine has said what can be added yet.</summary>
    public bool Loaded => _catalog is not null;

    /// <summary>What has been typed; every word of it has to be in a line for the line to show.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                Refilter();
            }
        }
    }

    /// <summary>What the list shows: what starts with what was typed first, then the rest, by title.</summary>
    public IReadOnlyList<AddableEntry> Results
    {
        get => _results;
        private set => Set(ref _results, value);
    }

    /// <summary>Starts the list afresh, and asks the engine what can be added now.</summary>
    public void Open()
    {
        Search = string.Empty;
        Refilter();
        CatalogWanted?.Invoke();
    }

    /// <summary>
    /// Puts a component on the entity, as a click on its line does, and with several picked, on
    /// each of them that does not carry it, as one change; nothing for a line that says why not.
    /// </summary>
    public void Add(AddableEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.WhyNot is null)
        {
            _inspector.Add(entry.Component);
        }
    }

    /// <summary>Takes what the engine says can be added. Interface thread.</summary>
    internal void Offer(IReadOnlyList<AddableComponent> catalog)
    {
        _catalog = catalog;
        Notify(nameof(Loaded));
        Refilter();
    }

    /// <summary>Works the list out again: something was typed, or the entity gained or lost a component.</summary>
    internal void Refilter()
    {
        if (_catalog is null)
        {
            Results = [];
            return;
        }

        HashSet<string> carried = _inspector.Carried();
        string[] words = _search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<AddableEntry>();

        foreach (AddableComponent component in _catalog)
        {
            if (carried.Contains(component.Name) || InspectorViewModel.IsEntityPart(component.Name))
            {
                continue;
            }

            // What an editor shows along with the one it is for comes with that one, and is not
            // offered on its own: Bevy's Camera beside Camera3d would be a second "Camera". An editor
            // for more than one kind of thing offers each, a 2D camera beside a 3D one.
            ComponentEditor? editor = _inspector.Editors.For(component.Name);
            string? offered = editor?.Offered(component.Name, carried);
            if (editor is not null && offered is null)
            {
                continue;
            }

            // In words, as the section it makes is headed, and found by the code's name as well; a
            // game's component by its own name, its namespace where the module is said.
            string title = offered ?? Words.Of(InspectorViewModel.OwnName(component.Name));
            string module = InspectorViewModel.NamespaceOf(component.Name) ?? component.Module;

            if (words.All(word =>
                    title.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                    component.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                found.Add(new AddableEntry(title, component.Name, module, editor, editor?.WhyNotAdd(component.Name, carried)));
            }
        }

        string first = words.Length > 0 ? words[0] : string.Empty;
        Results =
        [
            .. found
                .OrderBy(entry => first.Length > 0 && entry.Title.StartsWith(first, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase),
        ];
    }
}
