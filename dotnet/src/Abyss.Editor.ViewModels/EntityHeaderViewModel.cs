using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The top of the inspector for an entity: what it is called, whether it is switched on, and
/// whether it is drawn.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every entity has one</b>, whatever it carries. An entity with no <c>Name</c> shows an empty
/// field, and typing into it gives it one; emptying the field takes the name away again, so the
/// file does not keep a name nobody gave it. The checkbox is Bevy's <c>Disabled</c>, absent while
/// it is ticked, and unticking it switches off what is under the entity too — see
/// <c>abyss_core::active</c>.
/// </para>
/// <para>
/// <b>It is the entity's, not an editor's.</b> <c>Name</c>, <c>Disabled</c> and the
/// <c>DisabledByParent</c> the engine keeps are shown here and nowhere else in the normal view.
/// </para>
/// <para>
/// <b>The eye is Bevy's <c>Visibility</c></b>: Inherited, Hidden or Visible. An entity with none is
/// drawn as Inherited, and the first change gives it one, in the same step of the undo history;
/// it keeps it after. Hidden only stops it being drawn: unlike the checkbox, its systems still see
/// it. Visible draws it even under a hidden parent, so a click only hides and shows again
/// (<see cref="ToggleVisibility"/>), and Visible is picked on purpose.
/// </para>
/// <para>
/// Both values are held the way a number in a field is: nothing a capture says changes the name
/// while somebody is typing it, and a value somebody set stays on screen until the world reports
/// it back, or until <see cref="FieldValueViewModel.Patience"/> captures have said otherwise.
/// </para>
/// </remarks>
public sealed class EntityHeaderViewModel : ObservableObject
{
    private readonly InspectorViewModel _inspector;
    private readonly Held<string> _name = new(string.Empty);
    private readonly Held<bool> _active = new(true);
    private bool _activeInHierarchy = true;
    private string _placeholder = string.Empty;
    private bool _nameMixed;
    private bool _activeMixed;
    private readonly Held<(bool Carried, EntityVisibility State)> _visibility = new((false, EntityVisibility.Inherited));
    private string? _hiddenBy;
    private bool _visibilityMixed;
    private readonly Held<int> _layer = new(0);
    private bool _layerMixed;
    private bool _hasChildren;

    internal EntityHeaderViewModel(InspectorViewModel inspector) => _inspector = inspector;

    /// <summary>
    /// What the entity is called, or empty when nothing named it. Setting it renames the entity;
    /// setting it empty takes its name away.
    /// </summary>
    /// <remarks>
    /// With several picked, setting it gives each of them the name, as one change: it is a property
    /// of all of them.
    /// </remarks>
    public string Name
    {
        get => _name.Value;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _inspector.Across(header => header.Rename(value));
        }
    }

    /// <summary>
    /// With several picked, whether what they are called differs, which the panel shows as a dash:
    /// they are named differently, or some have no name, and those are listed by number. False
    /// while one is picked.
    /// </summary>
    public bool NameMixed
    {
        get => _nameMixed;
        private set => Set(ref _nameMixed, value);
    }

    /// <summary>With several picked, whether some are switched on and some off; false while one is picked.</summary>
    public bool ActiveMixed
    {
        get => _activeMixed;
        private set => Set(ref _activeMixed, value);
    }

    /// <summary>
    /// Whether the entity is drawn, as its eye shows it: Inherited for one with no <c>Visibility</c>.
    /// Setting it gives it one where it has none, and with several picked sets each of them, as one
    /// change.
    /// </summary>
    public EntityVisibility Visibility
    {
        get => _visibility.Value.State;
        set => _inspector.Across(header => header.Show(value));
    }

    /// <summary>With several picked, whether some are drawn otherwise than this one; false while one is picked.</summary>
    public bool VisibilityMixed
    {
        get => _visibilityMixed;
        private set => Set(ref _visibilityMixed, value);
    }

    /// <summary>
    /// What above it hides it, by name, while it is set Inherited and so is hidden with it — which
    /// dims the eye and is said under the header; null otherwise. With several picked, the one the
    /// panel shows in front.
    /// </summary>
    public string? HiddenAbove => Visibility == EntityVisibility.Inherited ? _hiddenBy : null;

    /// <summary>
    /// What a click on the eye does: hides it, or shows it again as Inherited where it is hidden;
    /// with several picked, differently drawn, hides them all.
    /// </summary>
    public void ToggleVisibility() =>
        Visibility = !VisibilityMixed && Visibility == EntityVisibility.Hidden ? EntityVisibility.Inherited : EntityVisibility.Hidden;

    private void Show(EntityVisibility value)
    {
        (bool carried, EntityVisibility was) = _visibility.Value;
        if (_inspector.Entity == 0 || (value == was && (carried || value == EntityVisibility.Inherited)))
        {
            return;
        }

        _visibility.Commit((true, value));
        Notify(nameof(Visibility));
        Notify(nameof(HiddenAbove));
        _inspector.Raise(new VisibilityChange(_inspector.Entity, carried ? was : null, value));
    }

    /// <summary>
    /// The layer it is on, of the project's 32: Default, 0, unless it says otherwise. Set with
    /// <see cref="SetLayer"/>, which asks whether what is under it goes too.
    /// </summary>
    public int Layer => _layer.Value;

    /// <summary>With several picked, whether some are on another layer than this one; false while one is picked.</summary>
    public bool LayerMixed
    {
        get => _layerMixed;
        private set => Set(ref _layerMixed, value);
    }

    /// <summary>Whether anything is under it, of which the panel asks whether it goes on the layer too.</summary>
    public bool HasChildren
    {
        get => _hasChildren;
        private set => Set(ref _hasChildren, value);
    }

    /// <summary>
    /// Puts it on layer <paramref name="layer"/> — and where <paramref name="children"/>, everything
    /// under it, every level down — as one change, each picked if several are.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is not one of the 32.</exception>
    public void SetLayer(int layer, bool children)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, LayerSettings.Count);
        _inspector.Across(header => header.Place(layer, children));
    }

    private void Place(int layer, bool children)
    {
        int was = _layer.Value;
        List<ulong> below = children ? _inspector.Below(_inspector.Entity) : [];
        if (_inspector.Entity == 0 || (layer == was && below.Count == 0))
        {
            return;
        }

        _layer.Commit(layer);
        Notify(nameof(Layer));
        _inspector.Raise(new LayerChange(_inspector.Entity, was, layer, below, new LayersWere()));
    }

    /// <summary>Says whether the others picked, <paramref name="peers"/>, are called, switched or drawn otherwise.</summary>
    internal void Compare(IReadOnlyList<EntityHeaderViewModel> peers)
    {
        NameMixed = peers.Count > 0 && (Name.Length == 0 || peers.Any(peer => peer.Name != Name));
        ActiveMixed = peers.Any(peer => peer.Active != Active);
        VisibilityMixed = peers.Any(peer => peer.Visibility != Visibility);
        LayerMixed = peers.Any(peer => peer.Layer != Layer);
        Notify(nameof(HiddenAbove));
    }

    private void Rename(string value)
    {
        string was = _name.Value;
        if (value == was || _inspector.Entity == 0)
        {
            return;
        }

        _name.Commit(value);
        Notify(nameof(Name));
        _inspector.Raise(new NameChange(_inspector.Entity, Named(was), Named(value)));
    }

    /// <summary>What the field shows while it is empty: the entity's number, as the hierarchy lists it.</summary>
    public string Placeholder
    {
        get => _placeholder;
        private set => Set(ref _placeholder, value);
    }

    /// <summary>Whether somebody is typing in the name right now; set by the panel from its focus.</summary>
    /// <remarks>While it is, a capture does not change the name. See <see cref="FieldValueViewModel.Editing"/>.</remarks>
    public bool NameEditing
    {
        get => _name.Editing;
        set
        {
            if (_name.Editing == value)
            {
                return;
            }

            _name.Editing = value;
            Notify();
            Notify(nameof(Name));
        }
    }

    /// <summary>
    /// Whether the entity is switched on itself, which is what the checkbox shows. Setting it
    /// switches the entity, and what is under it, on or off, and with several picked, each of them,
    /// as one change.
    /// </summary>
    public bool Active
    {
        get => _active.Value;
        set => _inspector.Across(header => header.Switch(value));
    }

    private void Switch(bool value)
    {
        bool was = _active.Value;
        if (value == was || _inspector.Entity == 0)
        {
            return;
        }

        _active.Commit(value);
        Notify(nameof(Active));
        Notify(nameof(SwitchedOffAbove));
        _inspector.Raise(new ActiveChange(_inspector.Entity, was, value));
    }

    /// <summary>
    /// Whether it is switched on and so is everything above it: whether it is updated and drawn.
    /// </summary>
    public bool ActiveInHierarchy
    {
        get => _activeInHierarchy;
        private set
        {
            if (Set(ref _activeInHierarchy, value))
            {
                Notify(nameof(SwitchedOffAbove));
            }
        }
    }

    /// <summary>
    /// Whether it is ticked and off anyway, because something above it is switched off — which the
    /// panel says, since a ticked box on something not drawn is otherwise a puzzle.
    /// </summary>
    public bool SwitchedOffAbove => Active && !ActiveInHierarchy;

    /// <summary>Brings the header up to date with a capture. Interface thread.</summary>
    /// <param name="name">What it is called, or null.</param>
    /// <param name="active">Whether it is switched on itself.</param>
    /// <param name="activeInHierarchy">Whether it and everything above it are.</param>
    /// <param name="placeholder">What the name field shows while empty.</param>
    /// <param name="visibility">Its <c>Visibility</c>, or null for none.</param>
    /// <param name="hiddenBy">What above it hides it, by name, or null.</param>
    /// <param name="layer">The layer it is on.</param>
    /// <param name="hasChildren">Whether anything is under it.</param>
    internal void Push(string? name, bool active, bool activeInHierarchy, string placeholder, EntityVisibility? visibility = null, string? hiddenBy = null, int layer = 0, bool hasChildren = false)
    {
        if (_layer.Push(layer))
        {
            Notify(nameof(Layer));
        }

        HasChildren = hasChildren;
        if (_visibility.Push((visibility is not null, visibility ?? EntityVisibility.Inherited)))
        {
            Notify(nameof(Visibility));
        }

        _hiddenBy = hiddenBy;
        Notify(nameof(HiddenAbove));

        if (_name.Push(name ?? string.Empty))
        {
            Notify(nameof(Name));
        }

        if (_active.Push(active))
        {
            Notify(nameof(Active));
        }

        ActiveInHierarchy = activeInHierarchy;
        Placeholder = placeholder;
        Notify(nameof(SwitchedOffAbove));
    }

    /// <summary>Stops holding what was asked for; see <see cref="InspectorViewModel.Release"/>.</summary>
    internal void Release()
    {
        _name.Release();
        _active.Release();
        _visibility.Release();
        _layer.Release();
    }

    /// <summary>Starts again for another entity, holding nothing.</summary>
    internal void Forget()
    {
        _name.Reset(string.Empty);
        _active.Reset(true);
        _visibility.Reset((false, EntityVisibility.Inherited));
        _layer.Reset(0);
        HasChildren = false;
        _hiddenBy = null;
        ActiveInHierarchy = true;
        Placeholder = string.Empty;
        Notify(nameof(Name));
        Notify(nameof(Active));
        Notify(nameof(Visibility));
        Notify(nameof(Layer));
        Notify(nameof(HiddenAbove));
        Notify(nameof(NameEditing));
    }

    /// <summary>A name as the engine takes it: none at all rather than an empty one.</summary>
    private static string? Named(string name) => name.Length == 0 ? null : name;
}

/// <summary>
/// A value the world reports and a person can change: held while they are changing it, and after,
/// until the world agrees or has disagreed for long enough.
/// </summary>
/// <remarks>The rule <see cref="FieldValueViewModel"/> follows, for values that are not numbers.</remarks>
internal sealed class Held<T>
    where T : notnull
{
    private readonly IEqualityComparer<T> _same;
    private T _value;
    private T _held;
    private T _missed;
    private bool _holding;
    private bool _hasMissed;
    private int _patience;

    /// <param name="value">What the world says to begin with.</param>
    /// <param name="same">
    /// What counts as the world agreeing; the type's own equality if not said. An enum's value is
    /// JSON, and the engine writes <c>1.0</c> where the panel wrote <c>1</c>.
    /// </param>
    internal Held(T value, IEqualityComparer<T>? same = null)
    {
        _same = same ?? EqualityComparer<T>.Default;
        _value = value;
        _held = value;
        _missed = value;
    }

    /// <summary>What to show.</summary>
    internal T Value => _value;

    /// <summary>Whether somebody is changing it right now. Leaving puts back what the world said meanwhile.</summary>
    internal bool Editing
    {
        get;
        set
        {
            field = value;

            if (!value && _hasMissed)
            {
                _hasMissed = false;
                Push(_missed);
            }
        }
    }

    /// <summary>Shows what somebody set, and keeps showing it until the world reports it back.</summary>
    internal void Commit(T value)
    {
        _value = value;
        _held = value;
        _holding = true;
        _patience = FieldValueViewModel.Patience;
    }

    /// <summary>Offers what the world says. Returns whether what is shown changed.</summary>
    internal bool Push(T value)
    {
        if (Editing)
        {
            _missed = value;
            _hasMissed = true;
            return false;
        }

        if (_holding)
        {
            if (_same.Equals(value, _held) || --_patience <= 0)
            {
                _holding = false;
            }
            else
            {
                return false;
            }
        }

        if (_same.Equals(value, _value))
        {
            return false;
        }

        _value = value;
        return true;
    }

    /// <summary>Stops holding a committed value; the focus hold stays, since somebody is still there.</summary>
    internal void Release()
    {
        _holding = false;
        _hasMissed = false;
    }

    /// <summary>Forgets everything, for another entity.</summary>
    internal void Reset(T value)
    {
        _value = value;
        _holding = false;
        _hasMissed = false;
        Editing = false;
    }
}
