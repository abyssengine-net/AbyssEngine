namespace Abyss.Editor.ViewModels;

/// <summary>
/// An editor for a component and the components that come with it: what the inspector shows in
/// their place, one section instead of one for each.
/// </summary>
/// <remarks>
/// <para>
/// <b>A custom editor.</b> Every component is shown by the generic editor - its fields, in
/// the order the engine describes them - until one of these is registered for it, which takes it
/// on instead. The generic one is not a class per component: a component from Bevy or a plugin has
/// no C# type for a generator to write one from, and an editor written in editor-only code is out
/// of a game's generator's sight. So the choice between them is made here, when the inspector is
/// shown, and the generator's part is what it says about a field rather than how to draw it.
/// </para>
/// <para>
/// <b>What it is for and what comes with it are both named</b>, by the names the engine gives
/// them. The first is the one it is for: what Add Component will put on an entity, under the
/// editor's title. The rest are shown in its section rather than on their own, and Add Component
/// does not offer them, since they come with the first - a camera's <c>Camera</c> and
/// <c>Projection</c> with its <c>Camera3d</c> - so only what the first brings belongs there. What
/// Bevy puts on an entity alongside, and works out for itself, needs no naming here - the
/// inspector leaves that out of its normal view whichever editor shows the rest.
/// </para>
/// <para>
/// <b>What it shows is rows it asks for</b>, through <see cref="Build"/>: a field's numbers under a
/// name of its own, a rotation as angles. An editor that asks for none shows the fields of what it
/// takes on, under its title.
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
