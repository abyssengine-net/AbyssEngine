using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One row of the hierarchy.</summary>
/// <remarks>
/// A row is labeled by the entity's name when it has one - Bevy's <c>Name</c>, which this engine
/// adopted - and by its index when it does not. The generation is shown only when the slot has
/// been reused, because a row reading <c>#412</c> is easier to scan than one reading
/// <c>#412 v0</c> four hundred times over.
/// </remarks>
public sealed class EntityViewModel
{
    private int _depth;
    private bool _hasChildren;
    private bool _isContext;
    private bool _expanded = true;
    private bool _picked;
    private bool _inactive;
    private bool _instance;
    private bool _part;
    private IReadOnlyList<string>? _instanceOf;
    private IReadOnlyList<string>? _inactiveOf;

    /// <summary>Creates a row.</summary>
    /// <param name="entity">What the engine reported.</param>
    public EntityViewModel(EntitySnapshot entity)
    {
        Id = entity.Id;
        Index = entity.Index;
        Generation = entity.Generation;
        Update(entity);
    }

    /// <summary>The packed identity, as every engine call wants it.</summary>
    public ulong Id { get; }

    /// <summary>The slot.</summary>
    public uint Index { get; }

    /// <summary>How many times that slot has been reused.</summary>
    public uint Generation { get; }

    /// <summary>The packed identity of this entity's parent, or zero.</summary>
    public ulong Parent { get; private set; }

    /// <summary>Where it comes among its siblings, from zero; see <see cref="EntitySnapshot.Order"/>.</summary>
    public uint Order { get; private set; }

    /// <summary>The scene it is in, or <see cref="SceneId.None"/> for none: which group of the hierarchy it is listed in.</summary>
    public SceneId Scene { get; private set; }

    /// <summary>
    /// Whether it is an instance of a prefab or what a prefab supplied in one: drawn in the
    /// prefab's teal, so what came from a prefab is told apart from what the scene made - what the
    /// scene added inside an instance included.
    /// </summary>
    /// <remarks>
    /// Worked out when it is asked for, which is when the row is drawn, as <see cref="IsInactive"/>
    /// is, and for the same reason: its own list asked once.
    /// </remarks>
    public bool IsInPrefab
    {
        get
        {
            Read();
            return _instance || _part;
        }
    }

    /// <summary>
    /// Whether a prefab supplied it inside an instance: its prefab's, which keeps the prefab's
    /// arrangement, where what a scene added there is the scene's to move; see <see cref="Abyss.Core.Scenes.PrefabPart"/>.
    /// </summary>
    public bool IsPrefabPart
    {
        get
        {
            Read();
            return _part;
        }
    }

    /// <summary>Reads what its list says of prefabs, once a list.</summary>
    private void Read()
    {
        if (!ReferenceEquals(_instanceOf, Carries))
        {
            _instanceOf = Carries;
            _instance = Carries.Contains("PrefabInstance");
            _part = Carries.Contains("PrefabPart");
        }
    }

    /// <summary>The row of the entity it is a child of, where the hierarchy holds one; null for none.</summary>
    internal EntityViewModel? Above { get; set; }

    /// <summary>Whether this entity is part of a UI document the game shows, listed while the game's interface is asked for.</summary>
    public bool IsInterface { get; private set; }

    /// <summary>Whether this entity is the engine's own bookkeeping rather than a game's.</summary>
    public bool IsEngine { get; private set; }

    /// <summary>The names of the components this entity carries, as of the last capture.</summary>
    /// <remarks>
    /// Not drawn - the inspector is where a person reads what an entity carries - but searched, so
    /// that <c>t:spin</c> finds every entity with a spin on it. It changes under a row that is
    /// already there when the entity gains or loses a component, which is an ordinary edit.
    /// </remarks>
    public IReadOnlyList<string> Carries { get; private set; } = [];

    /// <summary>
    /// Whether it is switched off, itself or by something above it, which its row is drawn faintly
    /// for.
    /// </summary>
    /// <remarks>
    /// Worked out when it is asked for - which is when the row is drawn - and kept until the row
    /// carries a different list, rather than at every capture: a capture hands every entity of an
    /// archetype the same list, and asking it once per row ten times a second is the cost
    /// <c>HierarchyQueryTests.WhatAnEntityCarriesIsAskedOncePerList</c> exists to keep out.
    /// </remarks>
    public bool IsInactive
    {
        get
        {
            if (!ReferenceEquals(_inactiveOf, Carries))
            {
                _inactiveOf = Carries;
                _inactive = Carries.Contains("Disabled") || Carries.Contains("DisabledByParent");
            }

            return _inactive;
        }
    }

    /// <summary>What the row reads.</summary>
    /// <remarks>
    /// An entity's name when it has one and its number when it does not; naming is an ordinary edit,
    /// so it changes under a row that is already there.
    /// </remarks>
    public string Label { get; private set; } = string.Empty;

    /// <summary>The entity's name, or null when nothing named it: what renaming it starts from.</summary>
    public string? Name { get; private set; }

    /// <summary>How many ancestors are above this row, which is how far it is indented.</summary>
    public int Depth
    {
        get => _depth;
        internal set => _depth = value;
    }

    /// <summary>The indent in pixels, because a template cannot multiply.</summary>
    public double Indent => _depth * 14d;

    /// <summary>Whether anything hangs off this row.</summary>
    public bool HasChildren
    {
        get => _hasChildren;
        internal set => _hasChildren = value;
    }

    /// <summary>Whether this row can be opened and closed right now.</summary>
    /// <remarks>
    /// <b>Not the same question as <see cref="HasChildren"/>, and the difference is a search.</b>
    /// While one is running, what is on screen is the result rather than the tree: every row on
    /// the way to a match is shown whether or not its parent was open, so an arrow offering to
    /// close it would be offering something that does not happen. The arrow goes and its space
    /// stays, which keeps the labels lined up.
    /// </remarks>
    public bool CanCollapse { get; internal set; }

    /// <summary>Whether this row is on screen only because something below it matched.</summary>
    /// <remarks>
    /// A search shows a match and the ancestors that lead to it, because a match with no context
    /// is a row with nowhere to be. Those ancestors are drawn faintly, so the difference between
    /// "this is what you asked for" and "this is where it lives" is visible rather than inferred.
    /// </remarks>
    public bool IsContext
    {
        get => _isContext;
        internal set => _isContext = value;
    }

    /// <summary>How strongly to draw the row, because a template cannot choose.</summary>
    public double Emphasis => _isContext ? 0.45 : 1d;

    /// <summary>
    /// Whether it was cut, itself or with something above it, and waits to be pasted: marked, as is
    /// everything under what was cut.
    /// </summary>
    public bool IsCut { get; internal set; }

    /// <summary>Whether it is one of the entities picked, which its row is highlighted for.</summary>
    /// <remarks>
    /// Kept on the row, as <see cref="IsCut"/> is, so a list of a hundred thousand rows asks nothing of
    /// the picks to draw each; see <see cref="HierarchyViewModel.PickedIds"/>.
    /// </remarks>
    public bool IsPicked
    {
        get => _picked;
        internal set => _picked = value;
    }

    /// <summary>Whether this row's children are shown.</summary>
    /// <remarks>
    /// <b>Expansion lives on the row rather than in the panel's own set</b>, and the row outlives
    /// a refresh, so a subtree somebody closed stays closed while the world carries on changing
    /// under it. It dies with the entity, which is the only moment the answer stops meaning
    /// anything.
    /// </remarks>
    public bool IsExpanded
    {
        get => _expanded;
        set
        {
            if (Assignment.Changed(ref _expanded, value))
            {
                Toggled?.Invoke(this);
            }
        }
    }

    /// <summary>Told when a person opens or closes this row. Set by the hierarchy that owns it.</summary>
    internal Action<EntityViewModel>? Toggled { get; set; }

    /// <summary>Takes a fresh capture of the same entity.</summary>
    internal void Update(EntitySnapshot entity)
    {
        Parent = entity.Parent;
        Order = entity.Order;
        Scene = entity.Scene;
        IsEngine = entity.IsEngine;
        IsInterface = entity.IsInterface;
        IReadOnlyList<string> carries = entity.Carries ?? [];
        if (!ReferenceEquals(carries, Carries))
        {
            Carries = carries;
        }

        Name = entity.Name is { Length: > 0 } name ? name : null;
        Label = Name ?? Numbered(entity);
    }

    /// <summary>What an entity with no name is listed as: its number, and its generation once reused.</summary>
    internal static string Numbered(EntitySnapshot entity) =>
        entity.Generation == 0 ? $"#{entity.Index}" : $"#{entity.Index} v{entity.Generation}";
}
