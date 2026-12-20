namespace Abyss.Editor.ViewModels;

/// <summary>
/// An editor for a component and the components that come with it: one Inspector section in place of
/// one for each.
/// </summary>
/// <remarks>
/// <para>
/// Every component is shown by the generic editor, its fields in the engine's order, until one of
/// these is registered for it. The generic editor is not a class per component: a Bevy or plugin
/// component has no C# type to generate one from, and an editor in editor-only code is out of the
/// game's generator's reach. So the choice is made here when the Inspector is shown, and the
/// generator only describes fields, not how to draw them.
/// </para>
/// <para>
/// It names its components by their engine names. The first is the one it is for, which Add
/// Component adds under the editor's title. The rest are shown in its section, not on their own, and
/// Add Component does not offer them, since they come with the first (a camera's <c>Camera</c> and
/// <c>Projection</c> with its <c>Camera3d</c>). What Bevy adds and computes alongside needs no naming:
/// the normal view hides it whichever editor shows the rest.
/// </para>
/// <para>
/// It shows the rows it asks for through <see cref="Build"/>, such as a field's numbers under a name
/// of its own or a rotation as angles. One that asks for none shows the fields of its components
/// under its title.
/// </para>
/// </remarks>
public abstract class ComponentEditor
{
    /// <summary>What its section is headed: <c>Transform</c>, <c>Light</c>.</summary>
    public abstract string Title { get; }

    /// <summary>
    /// The components it takes on, by the engine's names: the one it is for, then any it shows
    /// along with it.
    /// </summary>
    public abstract IReadOnlyList<string> Components { get; }

    /// <summary>
    /// The rows its section shows for one entity, in place of the fields - or null to show the
    /// fields as the generic editor does.
    /// </summary>
    /// <remarks>
    /// Asked once each time the section is made, which is when an entity is picked or gains or
    /// loses a component. The rows then follow the entity through every capture on their own.
    /// </remarks>
    protected internal virtual IReadOnlyList<InspectorRow>? Build(InspectorRows rows) => null;

    /// <summary>
    /// What a section of it is headed, for an entity carrying <paramref name="component"/>, the first
    /// it takes on of what the entity carries: <see cref="Title"/>, or for an editor of several kinds
    /// of thing, that kind's.
    /// </summary>
    /// <param name="component">The component, by the engine's name.</param>
    protected internal virtual string TitleOf(string component) => Title;

    /// <summary>
    /// Whether a component it takes on is one of its rows stands for being there or not - a marker a
    /// switch puts on and takes off - so that entities picked together share its section whether
    /// they carry it or not, the switch saying where they differ.
    /// </summary>
    /// <param name="component">The component, by the engine's name.</param>
    protected internal virtual bool Optional(string component) => false;

    /// <summary>
    /// What Add Component offers a component it takes on as, for an entity carrying
    /// <paramref name="carried"/>: its title for the one it is for, and nothing for the rest, which
    /// come with that one; an editor for more than one kind of thing offers each.
    /// </summary>
    /// <param name="component">The component, by the engine's name.</param>
    /// <param name="carried">What the entity carries, by the engine's names.</param>
    protected internal virtual string? Offered(string component, IReadOnlySet<string> carried) =>
        component == Components[0] ? Title : null;

    /// <summary>
    /// Why Add Component cannot put a component it offers on an entity carrying
    /// <paramref name="carried"/>, which the line then says grayed; null where it can.
    /// </summary>
    /// <param name="component">The component, by the engine's name.</param>
    /// <param name="carried">What the entity carries, by the engine's names.</param>
    protected internal virtual string? WhyNotAdd(string component, IReadOnlySet<string> carried) => null;

    /// <summary>
    /// What its section says on the right of its header, of what the entity carries: which kind of
    /// material, for one that shows either. Null for nothing.
    /// </summary>
    /// <param name="members">What it takes on that the entity carries, the component it is for first.</param>
    protected internal virtual string? Detail(IReadOnlyList<ComponentViewModel> members) => null;

    /// <summary>
    /// Whether its section offers editing in the Scene view, the button over its rows, for what the
    /// entities picked carry now: always, unless what it edits there is not drawn, as a Line's points
    /// along a spline.
    /// </summary>
    /// <param name="members">What it takes on that the entity carries, the component it is for first.</param>
    protected internal virtual bool EditsInScene(IReadOnlyList<ComponentViewModel> members) => true;
}

/// <summary>Which editor takes on which component.</summary>
/// <remarks>
/// One editor to a component. A second editor for a component already taken is refused rather
/// than quietly winning or losing, because which of two editors somebody sees should not depend on
/// the order two pieces of code happened to run in.
/// </remarks>
public sealed class ComponentEditors
{
    private readonly Dictionary<string, ComponentEditor> _byComponent = new(StringComparer.Ordinal);
    private readonly List<ComponentEditor> _all = [];

    /// <summary>Every editor registered, in the order they were.</summary>
    public IReadOnlyList<ComponentEditor> All => _all;

    /// <summary>Raised when an editor is registered, so an inspector showing an entity regroups it.</summary>
    internal event Action? Changed;

    /// <summary>Registers an editor for the components it names.</summary>
    /// <exception cref="ArgumentException">It names no component, or names one twice.</exception>
    /// <exception cref="InvalidOperationException">Another editor already takes on one of them.</exception>
    public void Register(ComponentEditor editor)
    {
        ArgumentNullException.ThrowIfNull(editor);

        if (editor.Components.Count == 0)
        {
            throw new ArgumentException($"The {editor.Title} editor takes on no component.", nameof(editor));
        }

        if (editor.Components.Distinct(StringComparer.Ordinal).Count() != editor.Components.Count)
        {
            throw new ArgumentException($"The {editor.Title} editor names a component twice.", nameof(editor));
        }

        foreach (string component in editor.Components)
        {
            if (_byComponent.TryGetValue(component, out ComponentEditor? other))
            {
                throw new InvalidOperationException(
                    $"'{component}' is already taken on by the {other.Title} editor.");
            }
        }

        foreach (string component in editor.Components)
        {
            _byComponent[component] = editor;
        }

        _all.Add(editor);
        Changed?.Invoke();
    }

    /// <summary>The editor that takes on a component, or null if the generic one shows it.</summary>
    public ComponentEditor? For(string component) => _byComponent.GetValueOrDefault(component);
}
