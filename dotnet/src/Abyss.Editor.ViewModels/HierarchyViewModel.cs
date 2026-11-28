using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One row of the hierarchy.</summary>
/// <remarks>
/// A row is labeled by the entity's name when it has one - Bevy's <c>Name</c>, which this engine
/// adopted - and by its index when it does not. The generation is shown only when the slot has
/// been reused, because a row reading <c>#412</c> is easier to scan than one reading
/// <c>#412 v0</c> four hundred times over.
/// </remarks>
public sealed class EntityViewModel : ObservableObject
{
    private string _label = string.Empty;
    private int _depth;
    private bool _hasChildren;
    private bool _canCollapse;
    private bool _isContext;
    private bool _expanded = true;
    private bool _cut;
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
    /// An entity's name when it has one and its number when it does not - and it can change under
    /// a row that is already there, because naming is an ordinary edit, so this is a notifying
    /// property.
    /// </remarks>
    public string Label
    {
        get => _label;
        private set => Set(ref _label, value);
    }

    /// <summary>The entity's name, or null when nothing named it: what renaming it starts from.</summary>
    public string? Name { get; private set; }

    /// <summary>How many ancestors are above this row, which is how far it is indented.</summary>
    public int Depth
    {
        get => _depth;
        internal set
        {
            if (Set(ref _depth, value))
            {
                Notify(nameof(Indent));
            }
        }
    }

    /// <summary>The indent in pixels, because a template cannot multiply.</summary>
    public double Indent => _depth * 14d;

    /// <summary>Whether anything hangs off this row.</summary>
    public bool HasChildren
    {
        get => _hasChildren;
        internal set => Set(ref _hasChildren, value);
    }

    /// <summary>Whether this row can be opened and closed right now.</summary>
    /// <remarks>
    /// <b>Not the same question as <see cref="HasChildren"/>, and the difference is a search.</b>
    /// While one is running, what is on screen is the result rather than the tree: every row on
    /// the way to a match is shown whether or not its parent was open, so an arrow offering to
    /// close it would be offering something that does not happen. The arrow goes and its space
    /// stays, which keeps the labels lined up.
    /// </remarks>
    public bool CanCollapse
    {
        get => _canCollapse;
        internal set => Set(ref _canCollapse, value);
    }

    /// <summary>Whether this row is on screen only because something below it matched.</summary>
    /// <remarks>
    /// A search shows a match and the ancestors that lead to it, because a match with no context
    /// is a row with nowhere to be. Those ancestors are drawn faintly, so the difference between
    /// "this is what you asked for" and "this is where it lives" is visible rather than inferred.
    /// </remarks>
    public bool IsContext
    {
        get => _isContext;
        internal set
        {
            if (Set(ref _isContext, value))
            {
                Notify(nameof(Emphasis));
            }
        }
    }

    /// <summary>How strongly to draw the row, because a template cannot choose.</summary>
    public double Emphasis => _isContext ? 0.45 : 1d;

    /// <summary>
    /// Whether it was cut, itself or with something above it, and waits to be pasted: marked, as is
    /// everything under what was cut.
    /// </summary>
    public bool IsCut
    {
        get => _cut;
        internal set => Set(ref _cut, value);
    }

    /// <summary>Whether it is one of the entities picked, which its row is highlighted for.</summary>
    /// <remarks>
    /// Kept on the row, as <see cref="IsCut"/> is, so a list of a hundred thousand rows asks nothing of
    /// the picks to draw each; see <see cref="HierarchyViewModel.PickedIds"/>.
    /// </remarks>
    public bool IsPicked
    {
        get => _picked;
        internal set => Set(ref _picked, value);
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
            if (Set(ref _expanded, value))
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
            Notify(nameof(IsInactive));
        }

        Name = entity.Name is { Length: > 0 } name ? name : null;
        Label = Name ?? Numbered(entity);
    }

    /// <summary>What an entity with no name is listed as: its number, and its generation once reused.</summary>
    internal static string Numbered(EntitySnapshot entity) =>
        entity.Generation == 0 ? $"#{entity.Index}" : $"#{entity.Index} v{entity.Generation}";
}

/// <summary>
/// What is in the world, as a tree, and which of them are picked.
/// </summary>
/// <remarks>
/// <para>
/// <b>Several can be picked, and the last is the one looked at.</b> A click picks a row, Ctrl+click
/// adds it or takes it away, and Shift+click picks the rows between it and what is picked; see
/// <see cref="Click"/>. Up, Down, Home, End, Page Up and Page Down move it, and grow it with Shift,
/// and Left and Right close and open it; see <see cref="Up"/> and <see cref="Left"/>. What is picked
/// is moved, cut, copied, pasted, duplicated and deleted together, as one change that one Ctrl+Z
/// takes back; a picked entity under another picked one goes with that one. The last picked is
/// also what a new child goes under and what a paste goes beside.
/// </para>
/// <para>
/// <b>A tree projected onto a flat list, rather than a tree control.</b> The rows are the
/// <i>visible</i> ones in depth-first order, each carrying its own depth, so the control stays an
/// ordinary virtualising list: a world with everything collapsed is a handful of rows however many
/// entities are under them, and a hundred thousand expanded ones recycle containers the way a list
/// does. A nested control would have to materialize a container per expanded node instead.
/// </para>
/// <para>
/// <b>Rows are spliced rather than rebuilt.</b> Clearing the collection and refilling it ten times
/// a second would be simpler to write and unusable to hold: the selection is lost, the scroll
/// position jumps to the top, and a list a person is reading rearranges itself under them. So a
/// refresh walks the wanted sequence against the rows already there and inserts, moves or removes
/// only where they differ - which on a world that is not spawning anything is no change at all.
/// </para>
/// <para>
/// <b>A row object outlives its position.</b> The same <see cref="EntityViewModel"/> is reused for
/// an entity for as long as the entity exists, so reparenting it, collapsing its parent and
/// opening it again all move one object rather than making a new one. That is what keeps a
/// selection and an expanded subtree pointing at the same thing.
/// </para>
/// <para>
/// <b>The engine's own entities are hidden by default, and the header says how many.</b> A Bevy
/// world holds a resource per entity and a good deal else besides - four hundred cubes arrive in a
/// world of five hundred and eighty - so a panel listing everything buries the scene. Which ones
/// those are is the engine's answer, from upstream's own markers, and not a rule invented here;
/// nothing is removed from the count, so a person can see what is being left out and ask for it.
/// </para>
/// <para>
/// <b>A capture never overrules a person.</b> Captures lag - a click lands between one and the
/// next - so the snapshot's idea of what is selected is a frame or two old and taking it literally
/// would undo the click that had just been made. The only thing a refresh may do to the selection
/// is drop it when the row it points at has left the list, which is what despawning looks like
/// from here.
/// </para>
/// <para>
/// <b>A search filters the tree without changing it.</b> Rows that match are shown along with the
/// ancestors that lead to them, and every one of those ancestors is descended into whether or not
/// it was open - otherwise a match inside a closed subtree would be a match nobody can see, which
/// is the opposite of searching. Nothing writes to <see cref="EntityViewModel.IsExpanded"/> while
/// this is happening, so clearing the box puts back exactly the tree that was there.
/// </para>
/// <para>
/// <b>A search asks what an entity carries as well as what it is called.</b> The question somebody
/// has in front of four hundred cubes is rarely "which one reads <i>Cube 212</i>" and usually
/// "which of these has a <c>Spin</c> on it", and <c>t:spin</c> answers it - see
/// <see cref="EntityQuery"/> for the syntax. The answer comes from the world rather than from
/// anything a person wrote on the entity, and it is live: an entity that gains a spin joins the
/// result on the next capture.
/// </para>
/// </remarks>
public sealed class HierarchyViewModel : ObservableObject
{
    private readonly ObservableCollection<EntityViewModel> _rows = [];

    /// <summary>Every entity in the last capture, whether or not its row is visible.</summary>
    /// <remarks>
    /// Keyed by entity so a row survives being hidden: collapsing a parent takes its children out
    /// of the list, and they have to come back as themselves rather than as new rows that have
    /// forgotten whether <i>they</i> were expanded.
    /// </remarks>
    private readonly Dictionary<ulong, EntityViewModel> _known = [];

    private readonly Dictionary<ulong, List<EntityViewModel>> _children = [];
    private readonly List<EntityViewModel> _roots = [];
    private readonly List<EntityViewModel> _wanted = [];

    /// <summary>The rows with no parent that are listed, by the scene whose heading they are under; zero for none.</summary>
    private readonly Dictionary<ulong, List<EntityViewModel>> _grouped = [];

    /// <summary>Each scene's heading, by scene, so whether it is folded outlives a capture.</summary>
    private readonly Dictionary<ulong, SceneHeadingViewModel> _headings = [];

    /// <summary>The headings shown, in order; see <see cref="Headings"/>.</summary>
    private readonly List<SceneHeadingViewModel> _shownHeadings = [];

    /// <summary>The heading of the entities in no scene.</summary>
    private readonly SceneHeadingViewModel _outside = new(SceneId.None, OutsideScenes);

    /// <summary>The heading of the game's interface, listed while it is asked for as the game plays.</summary>
    private readonly SceneHeadingViewModel _interface = new(SceneHeadingViewModel.InterfaceScene, GamesInterface);

    private bool _showInterface;

    /// <summary>Every scene in the last capture, in the order they were made.</summary>
    private IReadOnlyList<SceneSnapshot> _scenes = [];

    /// <summary>The file of each scene in the last capture that has one, by its path under the assets.</summary>
    public IReadOnlyList<string> ScenePaths => [.. _scenes.Select(scene => scene.Path).Where(path => path.Length > 0)];

    /// <summary>The UI document open on its own; see <see cref="Stage"/>.</summary>
    private SceneId? _stage;

    /// <summary>Every document's draft scene opened, which is listed only while it is open; forgotten as it goes.</summary>
    private readonly HashSet<ulong> _drafts = [];

    /// <summary>The rows the search text matched, as opposed to the ones shown around them.</summary>
    private readonly HashSet<ulong> _matches = [];

    /// <summary>Those, plus every ancestor that has to be on screen for them to have a place.</summary>
    private readonly HashSet<ulong> _listed = [];

    /// <summary>Whether a list of components satisfies the search, worked out once per list.</summary>
    /// <remarks>
    /// Keyed by the list object rather than by what is in it, because a capture hands every entity
    /// carrying the same components the <i>same</i> list - so four thousand rows in a dozen
    /// archetypes are a dozen questions rather than four thousand. A capture that did not share
    /// them would still be answered correctly, only without the saving.
    /// </remarks>
    private readonly Dictionary<IReadOnlyList<string>, bool> _carried =
        new(ReferenceEqualityComparer.Instance);

    private EntityViewModel? _selected;

    /// <summary>What is being inspected, which is not always a row that is on screen.</summary>
    /// <remarks>
    /// <b>The selection outlives being filtered out.</b> A search hides rows without despawning
    /// anything, so an inspector that emptied itself the moment somebody typed in the box would be
    /// throwing away what they were looking at in order to help them look for it. The list stops
    /// highlighting anything, because there is nothing on screen to highlight; this is what the
    /// selection still means, and the row is highlighted again when it comes back. The only thing
    /// that clears it is the entity leaving the world.
    /// </remarks>
    private ulong _sticky;

    /// <summary>Every entity picked, in the order it was picked; the last is <see cref="_sticky"/>.</summary>
    /// <remarks>
    /// An order and not only a set: the last picked is the active one, and what is cut is pasted in
    /// the order it was picked.
    /// </remarks>
    private readonly List<ulong> _picked = [];

    /// <summary>The same, to ask of quickly.</summary>
    private readonly HashSet<ulong> _pickedSet = [];

    /// <summary>Entities made again as others, told from any thread, waiting to be taken in.</summary>
    private readonly ConcurrentQueue<(ulong Was, ulong Is)> _told = new();

    /// <summary>
    /// Each entity made again, by the entity it is now and the one it was, until a capture has
    /// it: what carries its pick and whether its row was open over to it.
    /// </summary>
    private readonly Dictionary<ulong, ulong> _cameFrom = [];

    /// <summary>
    /// The row clicked last, which a Shift+click picks from; every click sets it, a Shift+click too.
    /// </summary>
    private ulong _anchor;

    /// <summary>
    /// What was under the pointer at the top when the Scene panel was last clicked at one spot, and
    /// the entities from it down to what that click picked: what the next click there goes on from.
    /// See <see cref="PickInScene"/>; let go of when what is picked changes some other way.
    /// </summary>
    private ulong _cycleTopmost;

    /// <inheritdoc cref="_cycleTopmost"/>
    private List<ulong> _cyclePrefix = [];

    /// <summary>Whether what is picked is being changed by a click in the Scene panel, which keeps <see cref="_cycleTopmost"/>.</summary>
    private bool _cycling;

    private string _search = string.Empty;
    private EntityQuery _query = EntityQuery.None;
    private int _total;
    private int _shown;
    private bool _showEngineEntities;
    private bool _refreshing;
    private EntityViewModel? _renaming;
    private string _renameText = string.Empty;

    /// <summary>
    /// The last number a deleted entity, or a copy, was kept under; see <see cref="Delete"/>,
    /// <see cref="Duplicate"/>, <see cref="Copy"/> and <see cref="Paste"/>.
    /// </summary>
    private ulong _kept;

    private IReadOnlyList<Clipboard> _clipboard = [];

    /// <summary>Creates an empty hierarchy.</summary>
    public HierarchyViewModel()
    {
        Entities = new ReadOnlyObservableCollection<EntityViewModel>(_rows);
        ExpandEverything = new RelayCommand(() => ExpandAll(true));
        CollapseEverything = new RelayCommand(() => ExpandAll(false));
        ClearSearch = new RelayCommand(() => Search = string.Empty);
        GoToFirstMatch = new RelayCommand(Land);
    }

    /// <summary>Opens every row that has children.</summary>
    public RelayCommand ExpandEverything { get; }

    /// <summary>Closes every row that has children.</summary>
    public RelayCommand CollapseEverything { get; }

    /// <summary>Empties the search box.</summary>
    public RelayCommand ClearSearch { get; }

    /// <summary>Selects the first match and scrolls to it, leaving the search where it is.</summary>
    /// <remarks>
    /// Deliberately not <see cref="Reveal(ulong)"/>, which clears the search: pressing Return in a search
    /// box should take you to the first answer and keep the rest of them on screen.
    /// </remarks>
    public RelayCommand GoToFirstMatch { get; }

    /// <summary>
    /// Raised when what is picked changes, with the last picked entity's id, or zero for none;
    /// <see cref="PickedIds"/> has all of them.
    /// </summary>
    public event Action<ulong>? SelectionChanged;

    /// <summary>Asks whoever is drawing the list to bring a row into view.</summary>
    /// <remarks>
    /// <b>The one thing this layer cannot do for itself.</b> Which rows exist and which one is
    /// selected are decided here and tested here; where the viewport happens to be is a fact about
    /// a scrolling control, and this project has no toolkit in it to ask. So it says which row and
    /// the panel does the scrolling, in four lines of code-behind - the same split the inspector
    /// uses for focus.
    /// </remarks>
    public event Action<EntityViewModel>? ScrollTo;

    /// <summary>
    /// Asks whoever is drawing the list to scroll just far enough to have a row on screen, and not at
    /// all when it is: what a key that moves the pick asks for, so the row it reaches is in view,
    /// where <see cref="ScrollTo"/> puts the row in the middle.
    /// </summary>
    public event Action<EntityViewModel>? KeepInView;

    /// <summary>The visible rows, in tree order.</summary>
    public ReadOnlyObservableCollection<EntityViewModel> Entities { get; }

    /// <summary>What the heading of the entities in no scene reads.</summary>
    public const string OutsideScenes = "Outside Scenes";

    /// <summary>What the heading of the game's interface reads.</summary>
    public const string GamesInterface = "Game's Interface";

    /// <summary>
    /// The scenes' headings, in order, each coming before the row at its <see cref="SceneHeadingViewModel.At"/>;
    /// and last, when there are any entities in no scene, theirs. Empty in a world with no scene,
    /// whose rows are listed as they always were.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every scene is headed, an empty one too</b>, in the order the scenes were made, with its
    /// entities under it in their order. While a search runs, only a scene with something listed
    /// is.
    /// </para>
    /// <para>
    /// <b>The entities in no scene come last</b>: what a game spawned without one, which no unload
    /// takes, and the engine's own when they are shown.
    /// </para>
    /// </remarks>
    public IReadOnlyList<SceneHeadingViewModel> Headings => _shownHeadings;

    /// <summary>A scene's heading, shown or not - a search may hide it - or null for a scene the last capture did not list.</summary>
    public SceneHeadingViewModel? HeadingOf(SceneId scene) => _headings.GetValueOrDefault(scene.Value);

    /// <summary>Shows or hides the entities under a heading.</summary>
    /// <remarks>
    /// What is picked stays picked, as it does when a search hides it: folding a scene tidies the
    /// list rather than letting go of what somebody was looking at.
    /// </remarks>
    public void Fold(SceneHeadingViewModel heading, bool open)
    {
        ArgumentNullException.ThrowIfNull(heading);

        if (heading.IsExpanded == open)
        {
            return;
        }

        heading.IsExpanded = open;
        Rebuild();
    }

    /// <summary>The last picked entity's row, or <see langword="null"/> when it is not on screen.</summary>
    /// <remarks>
    /// <para>
    /// This is the row the list shows as the one looked at. <see cref="SelectedId"/> is the entity,
    /// and the two differ exactly while its row is filtered out of the list - see the note on the
    /// field behind it. Every picked row is highlighted; see <see cref="EntityViewModel.IsPicked"/>.
    /// </para>
    /// <para>
    /// Setting it picks that row and nothing else, as a plain click does; null picks nothing.
    /// </para>
    /// </remarks>
    public EntityViewModel? Selected
    {
        get => _selected;
        set
        {
            // During a refresh the control may null this out as rows come and go; what the
            // selection ends up being is settled once, at the end, rather than announced per step.
            if (_refreshing)
            {
                Set(ref _selected, value);
                return;
            }

            Pick(value is null ? [] : [value.Id], value?.Id ?? 0);
        }
    }

    /// <summary>The last picked entity's id, or zero.</summary>
    public ulong SelectedId => _sticky;

    /// <summary>What the row of <paramref name="entity"/> reads, or null for an entity the hierarchy has not listed.</summary>
    public string? LabelOf(ulong entity) => _known.TryGetValue(entity, out EntityViewModel? row) ? row.Label : null;

    /// <summary>
    /// What a slot naming an entity offers to pick: every entity of the last capture, as the tree has
    /// them, a child after its parent and how deep it is - folded or searched away or not - the
    /// engine's own and the game's interface left out.
    /// </summary>
    public IReadOnlyList<(EntityViewModel Row, int Depth)> Pickable()
    {
        var under = new Dictionary<ulong, List<EntityViewModel>>();
        var tops = new List<EntityViewModel>();
        foreach (EntityViewModel row in _known.Values.OrderBy(static row => row.Order).ThenBy(static row => row.Index))
        {
            if (row.IsEngine || row.IsInterface)
            {
                continue;
            }

            if (row.Parent != 0 && _known.ContainsKey(row.Parent))
            {
                if (!under.TryGetValue(row.Parent, out List<EntityViewModel>? siblings))
                {
                    siblings = [];
                    under[row.Parent] = siblings;
                }

                siblings.Add(row);
            }
            else
            {
                tops.Add(row);
            }
        }

        var pickable = new List<(EntityViewModel Row, int Depth)>();
        void Walk(EntityViewModel row, int depth)
        {
            pickable.Add((row, depth));
            foreach (EntityViewModel child in under.GetValueOrDefault(row.Id) ?? [])
            {
                Walk(child, depth + 1);
            }
        }

        foreach (EntityViewModel top in tops)
        {
            Walk(top, 0);
        }

        return pickable;
    }

    /// <summary>Every entity picked, in the order each was picked; the last is <see cref="SelectedId"/>.</summary>
    public IReadOnlyList<ulong> PickedIds => _picked;

    /// <summary>The first entity at the top, where there is one: a UI document's top element, which it is shown from.</summary>
    public ulong? Top => _roots.Count > 0 ? _roots[0].Id : null;

    /// <summary>Lets go of every entity picked, because something else is being looked at instead.</summary>
    /// <remarks>
    /// The same as <c>Selected = null</c>, and there for whoever reads that as a no-op: a picked row a
    /// search has filtered out leaves <see cref="Selected"/> already null while
    /// <see cref="SelectedId"/> still names the entity.
    /// </remarks>
    public void Deselect() => Pick([], _anchor);

    /// <summary>
    /// Picks what a click on <paramref name="row"/> picks: that row alone; with
    /// <paramref name="toggle"/> - Ctrl, or Cmd on a Mac - it added to what is picked, or taken away
    /// when it is picked; with <paramref name="range"/> - Shift - the rows between it and what is
    /// picked.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A Shift+click adds, which Explorer's does not.</b> It picks from the row clicked last, and
    /// adds to what is picked rather than starting again: with two rows picked apart, one below them
    /// adds itself and the rows between it and the lower one, and one between them adds the rows
    /// between it and the one on the far side of the row clicked last, gaps and all. A Shift+click
    /// with Ctrl is a Shift+click too.
    /// </para>
    /// <para>
    /// Every click is the row clicked last after it, a Shift+click too, which the next Shift+click
    /// picks from; the last row the click picked is the one looked at.
    /// </para>
    /// </remarks>
    /// <param name="row">The row clicked.</param>
    /// <param name="toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    /// <param name="range">Whether Shift was held.</param>
    public void Click(EntityViewModel row, bool toggle = false, bool range = false)
    {
        ArgumentNullException.ThrowIfNull(row);
        Pick(Clicked(row.Id, toggle, range, keep: false), row.Id);
    }

    /// <summary>
    /// Picks what a right-click on <paramref name="row"/> picks, which a menu then acts on: what is
    /// picked, when the row is one of it, and otherwise what a click picks.
    /// </summary>
    /// <remarks>
    /// A press on a row that is picked does not let go of the rest, so a menu opened on it acts on
    /// all of them.
    /// </remarks>
    public void Press(EntityViewModel row, bool toggle = false, bool range = false)
    {
        ArgumentNullException.ThrowIfNull(row);
        Pick(Clicked(row.Id, toggle, range, keep: true), row.Id);
    }

    /// <summary>
    /// The rows a drag begun on <paramref name="row"/> carries, in the order they are shown: what is
    /// picked, when the row is one of it, or what a click on it would pick; nothing under another of
    /// them, which goes with it. What is picked does not change until they are let go of.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A press on a picked row keeps what is picked for the drag and picks on the release, if
    /// nothing was dragged; a drag with Ctrl held carries the row too; what is dragged goes in the
    /// order it is shown, so the rows keep that order where they are dropped, and a row not among it
    /// is dragged alone.
    /// </para>
    /// <para>
    /// Nothing under another of them is carried by itself, as it goes with the one it is under.
    /// </para>
    /// </remarks>
    public IReadOnlyList<EntityViewModel> Dragged(EntityViewModel row, bool toggle = false, bool range = false)
    {
        ArgumentNullException.ThrowIfNull(row);

        List<ulong> dragged = Clicked(row.Id, toggle, range, keep: true);
        if (!dragged.Contains(row.Id))
        {
            return [row];
        }

        var carried = new HashSet<ulong>(dragged);
        return [.. _rows.Where(shown => carried.Contains(shown.Id) && !UnderAny(shown, carried))];
    }

    /// <summary>
    /// Picks every row on screen, in the order shown, on Ctrl+A and on a row's menu.
    /// </summary>
    public void PickAll() => Pick([.. _rows.Select(row => row.Id)], _anchor);

    /// <summary>
    /// Picks the row above the one clicked last; with <paramref name="range"/> - Shift or Ctrl, or
    /// Cmd on a Mac - the rows from what is picked to it, as one run.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A key moves from the row clicked last, which a key sets as a click does, and from above the
    /// first row when that is not shown; no further than the first row or the last; and picks the
    /// row it reaches as a click on it with Shift does when either key is held, except that a row Up
    /// or Down reaches adds nothing to rows picked apart; see <see cref="Picking"/>.
    /// </para>
    /// <para>
    /// The row reached is scrolled to, if it is not on screen; see <see cref="KeepInView"/>.
    /// </para>
    /// </remarks>
    /// <param name="range">Whether Shift or Ctrl, or Cmd on a Mac, was held.</param>
    public void Up(bool range = false) => Offset(-1, range, arrow: true);

    /// <summary>
    /// Picks the row below the one clicked last, or the first row when that is not shown; with
    /// <paramref name="range"/>, the rows from what is picked to it, as one run. See <see cref="Up"/>.
    /// </summary>
    /// <param name="range">Whether Shift or Ctrl, or Cmd on a Mac, was held.</param>
    public void Down(bool range = false) => Offset(1, range, arrow: true);

    /// <summary>
    /// Picks the first row; with <paramref name="range"/>, the rows between, by the rule a
    /// Shift+click picks by.
    /// </summary>
    /// <param name="range">Whether Shift or Ctrl, or Cmd on a Mac, was held.</param>
    public void Home(bool range = false) => Offset(-_rows.Count, range, arrow: false);

    /// <summary>
    /// Picks the last row; with <paramref name="range"/>, the rows between, by the rule a
    /// Shift+click picks by.
    /// </summary>
    /// <param name="range">Whether Shift or Ctrl, or Cmd on a Mac, was held.</param>
    public void End(bool range = false) => Offset(_rows.Count, range, arrow: false);

    /// <summary>
    /// Picks the row a page above the one clicked last, where a page is as many rows as the list has
    /// room for; nothing when no row has been clicked.
    /// </summary>
    /// <param name="rows">How many rows the list has room for.</param>
    /// <param name="range">Whether Shift or Ctrl, or Cmd on a Mac, was held.</param>
    public void PageUp(int rows, bool range = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);

        if (_known.ContainsKey(_anchor))
        {
            Offset(-rows, range, arrow: false);
        }
    }

    /// <summary>
    /// Picks the row a page below the one clicked last; see <see cref="PageUp"/>.
    /// </summary>
    /// <param name="rows">How many rows the list has room for.</param>
    /// <param name="range">Whether Shift or Ctrl, or Cmd on a Mac, was held.</param>
    public void PageDown(int rows, bool range = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);

        if (_known.ContainsKey(_anchor))
        {
            Offset(rows, range, arrow: false);
        }
    }

    /// <summary>
    /// Closes what is picked: one row picked is closed, and every row under it with
    /// <paramref name="under"/> - Alt; or, when it is closed already or has nothing under it, the row
    /// it is under is picked, or from a row with nothing above it, the nearest above it with rows
    /// under it. Several picked are closed, those that are open, and nothing is picked instead.
    /// </summary>
    /// <remarks>
    /// The row picked instead is picked as a click on it with Shift is when <paramref name="range"/>
    /// is held. While a search is shown nothing is closed, as nothing has an arrow; see
    /// <see cref="EntityViewModel.CanCollapse"/>.
    /// </remarks>
    /// <param name="range">Whether Shift or Ctrl, or Cmd on a Mac, was held.</param>
    /// <param name="under">Whether Alt was held, which closes every row under each too.</param>
    public void Left(bool range = false, bool under = false) => Turn(false, range, under);

    /// <summary>
    /// Opens what is picked: one row picked is opened, and every row under it with
    /// <paramref name="under"/> - Alt; or, when it is open already or has nothing under it, the next
    /// row below it with rows under it is picked. Several picked are opened, those that are closed,
    /// and nothing is picked instead. See <see cref="Left"/>.
    /// </summary>
    /// <param name="range">Whether Shift or Ctrl, or Cmd on a Mac, was held.</param>
    /// <param name="under">Whether Alt was held, which opens every row under each too.</param>
    public void Right(bool range = false, bool under = false) => Turn(true, range, under);

    /// <summary>
    /// Opens or closes a row, and with <paramref name="under"/> every row under it too, as an Alt+click
    /// on its arrow does.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="open">Whether to open it rather than close it.</param>
    /// <param name="under">Whether every row under it goes the same way.</param>
    public void Fold(EntityViewModel row, bool open, bool under = false)
    {
        ArgumentNullException.ThrowIfNull(row);
        Fold([row], open, under);
    }

    /// <summary>
    /// What Up or Down in the search box does as it gives the keys to the rows: scrolls to the row
    /// clicked last, when it is shown, and picks the first row when it is not.
    /// </summary>
    public void FromSearch()
    {
        if (_rows.Count == 0)
        {
            return;
        }

        int last = Shown(_anchor);
        if (last < 0)
        {
            Pick([_rows[0].Id], _rows[0].Id);
            last = 0;
        }

        KeepInView?.Invoke(_rows[last]);
    }

    /// <summary>
    /// Picks what a click in the Scene panel picks, from what is under the pointer,
    /// <paramref name="under"/>: the topmost, on a first click; and clicked again at the same spot,
    /// each below it in turn. With <paramref name="add"/> - Shift - it is added, or taken away when
    /// it is what is looked at; with <paramref name="toggle"/> - Ctrl, or Cmd on a Mac - taken away
    /// when it or what it is part of is picked, and added otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An entity in an instance of a prefab is picked as the instance first - its outermost root -
    /// and as itself on the next click there; each after that picks the next entity below what is
    /// picked, past the root, and the bottom goes back to the top. A click on nothing lets go of what
    /// is picked, and one with Shift or Ctrl on nothing leaves it. Shift or Ctrl adds the instance
    /// too, or the entity itself where what is looked at is part of that instance. A root that is the
    /// topmost itself is not picked first and again, which would pick the same entity twice.
    /// </para>
    /// <para>
    /// What is picked is uncovered and scrolled to in the hierarchy. What the hierarchy does not
    /// hold, and the engine's own entities while they are left out, cannot be picked.
    /// </para>
    /// </remarks>
    /// <param name="under">The entities under the pointer, topmost first.</param>
    /// <param name="add">Whether Shift was held.</param>
    /// <param name="toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    public void PickInScene(IReadOnlyList<ulong> under, bool add = false, bool toggle = false)
    {
        ArgumentNullException.ThrowIfNull(under);

        List<ulong> stack = [.. under.Where(Pickable).Distinct()];

        if (add || toggle)
        {
            PickAlso(stack, toggle);
            return;
        }

        ulong chosen = Cycle(stack);

        _cycling = true;
        try
        {
            if (chosen == 0)
            {
                Deselect();
            }
            else
            {
                Show([chosen]);
            }
        }
        finally
        {
            _cycling = false;
        }
    }

    /// <summary>
    /// Picks what a click on a bone the Scene panel draws picks: its joint,
    /// <paramref name="joint"/>, itself rather than the instance it is part of, since the bone is the
    /// joint's alone. With <paramref name="add"/> - Shift - it is added, or taken away when it is
    /// what is looked at; with <paramref name="toggle"/> - Ctrl, or Cmd on a Mac - taken away when it
    /// is picked, and added otherwise. What is picked is uncovered and scrolled to in the hierarchy.
    /// A joint the hierarchy does not hold is not picked.
    /// </summary>
    /// <param name="joint">The joint.</param>
    /// <param name="add">Whether Shift was held.</param>
    /// <param name="toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    public void PickJoint(ulong joint, bool add = false, bool toggle = false)
    {
        if (!Pickable(joint))
        {
            return;
        }

        bool away = toggle ? _pickedSet.Contains(joint) : add && _picked.Count > 0 && _sticky == joint;
        if (away)
        {
            List<ulong> kept = [.. _picked.Where(entity => entity != joint)];
            Pick(kept, kept.Contains(_anchor) ? _anchor : kept.LastOrDefault());
            return;
        }

        Show(add || toggle ? [.. _picked.Where(entity => entity != joint), joint] : [joint]);
    }

    /// <summary>
    /// Picks what a rectangle dragged out in the Scene panel picks: what is seen in it,
    /// <paramref name="seen"/>, with what was picked as it was pressed, <paramref name="before"/>, as
    /// <paramref name="how"/> says - alone, or added with Shift, or taken away with Ctrl, or Cmd on a
    /// Mac. What was looked at as it was pressed is looked at still, while it is picked.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An entity in an instance of a prefab is covered as the instance, its outermost root, as a
    /// click picks it first; taken away, the entity goes too, where it was picked itself. What the
    /// hierarchy does not hold, and the engine's own entities while they are left out, cannot be
    /// picked, as by a click.
    /// </para>
    /// <para>
    /// What it picks is uncovered in the hierarchy, in the order the hierarchy lists it, and the one
    /// looked at is scrolled to when it changes. Asked again as the rectangle changes, each time
    /// from <paramref name="before"/>.
    /// </para>
    /// </remarks>
    /// <param name="before">What was picked as the rectangle was pressed, in the order it was.</param>
    /// <param name="seen">What is seen in the rectangle, in any order.</param>
    /// <param name="how">What the rectangle does with it.</param>
    public void PickInBox(IReadOnlyList<ulong> before, IReadOnlyList<ulong> seen, BoxPick how)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(seen);

        List<ulong> covered = [.. seen.Where(Pickable).Select(RootOrItself).Where(Pickable).Distinct()];
        if (how == BoxPick.TakeAway)
        {
            covered.AddRange(seen.Where(Pickable));
        }
        else
        {
            Uncover([.. covered.Select(entity => _known[entity])]);
        }

        var place = new Dictionary<ulong, int>(_rows.Count);
        for (int at = 0; at < _rows.Count; at++)
        {
            place[_rows[at].Id] = at;
        }

        covered = [.. covered.Distinct().OrderBy(entity => place.GetValueOrDefault(entity, int.MaxValue))];

        ulong looked = _picked.Count > 0 ? _sticky : 0;
        List<ulong> picks = Picking.Boxed([.. before.Where(_known.ContainsKey)], covered, how);
        Pick(picks, picks.Count > 0 ? picks[^1] : 0);

        if (picks.Count > 0 && picks[^1] != looked && _known.TryGetValue(picks[^1], out EntityViewModel? row) && _rows.Contains(row))
        {
            KeepInView?.Invoke(row);
        }
    }

    /// <summary>Whether a click in the Scene panel can pick <paramref name="entity"/>.</summary>
    private bool Pickable(ulong entity) =>
        _known.TryGetValue(entity, out EntityViewModel? row) && (!row.IsEngine || _showEngineEntities);

    /// <summary>
    /// What a click with neither Shift nor Ctrl picks from <paramref name="stack"/>, top to bottom,
    /// going on from the last click at that spot; zero for nothing. Where it got to is kept as the
    /// entities it passed.
    /// </summary>
    private ulong Cycle(List<ulong> stack)
    {
        if (stack.Count == 0)
        {
            return 0;
        }

        ulong topmost = stack[0];
        ulong root = RootOf(topmost) is var found && found != topmost ? found : 0;
        ulong first = root != 0 ? root : topmost;
        ulong looked = _picked.Count > 0 ? _sticky : 0;

        if (looked == 0 || topmost != _cycleTopmost)
        {
            // Something new at the top: its root, unless that is what is looked at already.
            bool rootLooked = looked != 0 && looked == root;
            _cycleTopmost = topmost;
            _cyclePrefix = [topmost];
            return rootLooked ? topmost : first;
        }

        if (root != 0 && looked == root)
        {
            // The root picked, by the last click or another way: the entity itself, then on.
            if (_cyclePrefix is [ulong only] && only == topmost)
            {
                return topmost;
            }

            _cyclePrefix = [topmost];
            return root;
        }

        int at = stack.IndexOf(looked);
        List<ulong> prefix = at >= 0 ? stack[..(at + 1)] : [topmost];
        if (!prefix.SequenceEqual(_cyclePrefix))
        {
            // What is under the pointer changed since: from the top again.
            _cyclePrefix = [topmost];
            return first;
        }

        int next = Math.Max(at, 0) + 1;
        if (next < stack.Count && stack[next] == root)
        {
            next++;
        }

        if (next >= stack.Count)
        {
            _cyclePrefix = [topmost];
            return first;
        }

        _cyclePrefix = stack[..(next + 1)];
        return stack[next];
    }

    /// <summary>
    /// What a click with Shift or Ctrl does with what is under the pointer: takes away what is looked
    /// at, with Shift, where it is the topmost; with Ctrl, what is picked of the topmost and what is
    /// above it up to its root, or to the top where it has none; and otherwise adds it, or its root,
    /// and looks at it. On nothing, nothing changes.
    /// </summary>
    private void PickAlso(List<ulong> stack, bool toggle)
    {
        if (stack.Count == 0)
        {
            return;
        }

        ulong hovered = stack[0];
        List<ulong> away = [];

        if (!toggle && _picked.Count > 0 && _sticky == hovered)
        {
            away.Add(hovered);
        }
        else if (toggle)
        {
            // Up to the root, the root too, or to the top where there is none.
            ulong root = RootOf(hovered);
            ulong walk = hovered;
            for (int step = 0; step <= _known.Count && _known.TryGetValue(walk, out EntityViewModel? row); step++)
            {
                if (_pickedSet.Contains(walk))
                {
                    away.Add(walk);
                }

                if (walk == root || row.Parent == 0)
                {
                    break;
                }

                walk = row.Parent;
            }
        }

        if (away.Count > 0)
        {
            List<ulong> kept = [.. _picked.Where(entity => !away.Contains(entity))];
            Pick(kept, kept.Contains(_anchor) ? _anchor : kept.LastOrDefault());
            return;
        }

        ulong hoveredRoot = RootOrItself(hovered);
        ulong added = _picked.Count > 0 && hoveredRoot == RootOrItself(_sticky) ? hovered : hoveredRoot;
        Show([.. _picked.Where(entity => entity != added), added]);
    }

    /// <summary>The outermost root of the prefab instance an entity is part of, or the entity where it has none.</summary>
    private ulong RootOrItself(ulong entity) => RootOf(entity) is var root && root != 0 ? root : entity;

    /// <summary>
    /// The outermost root of the prefab instance <paramref name="entity"/> is part of, or zero where
    /// it is part of none, and for one with nothing above it. An instance's root under an entity of
    /// no instance is its own.
    /// </summary>
    /// <remarks>
    /// Everything under an instance's root came from its prefab here, since nothing can be put under
    /// one (see <see cref="WhyNotMadeUnder"/>), so the root is the highest entity above it that is an
    /// instance's root.
    /// </remarks>
    private ulong RootOf(ulong entity)
    {
        if (!_known.TryGetValue(entity, out EntityViewModel? row))
        {
            return 0;
        }

        ulong root = 0;
        EntityViewModel walk = row;
        for (int step = 0; step < _known.Count && walk.Parent != 0; step++)
        {
            if (!_known.TryGetValue(walk.Parent, out EntityViewModel? parent))
            {
                break;
            }

            if (Carries(parent, "PrefabInstance"))
            {
                root = parent.Id;
            }

            walk = parent;
        }

        return root != 0 || row.Parent == 0 ? root : Carries(row, "PrefabInstance") ? row.Id : 0;
    }

    /// <summary>
    /// Picks <paramref name="picks"/>, in that order, the last looked at, with what hides them cleared,
    /// and keeps the last in view, so what is picked elsewhere is found in the list too.
    /// </summary>
    private void Show(IReadOnlyList<ulong> picks)
    {
        List<EntityViewModel> rows = [.. picks.Where(_known.ContainsKey).Select(entity => _known[entity])];
        Uncover(rows);

        ulong looked = picks[^1];
        Pick(picks, picks.Contains(_anchor) ? _anchor : looked);

        if (_known.TryGetValue(looked, out EntityViewModel? row) && _rows.Contains(row))
        {
            KeepInView?.Invoke(row);
        }
    }

    /// <summary>
    /// Picks the row <paramref name="rows"/> on from the one clicked last, or from above the first
    /// when that is not shown, and no further than the first or the last, as a click on it does, or a
    /// click with Shift with <paramref name="range"/>.
    /// </summary>
    private void Offset(int rows, bool range, bool arrow)
    {
        if (_rows.Count == 0)
        {
            return;
        }

        Reach((int)Math.Clamp((long)Shown(_anchor) + rows, 0, _rows.Count - 1), range, arrow);
    }

    /// <summary>
    /// Picks the row shown at <paramref name="at"/> as a key does: as a click on it, or a click with
    /// Shift with <paramref name="range"/>; and asks for it to be kept in view.
    /// </summary>
    private void Reach(int at, bool range, bool arrow)
    {
        EntityViewModel row = _rows[at];
        Pick(Picking.Clicked([.. _rows.Select(shown => shown.Id)], _picked, _anchor, row.Id, toggle: false, range, keep: false, arrow), row.Id);
        KeepInView?.Invoke(row);
    }

    /// <summary>Opens what is picked, or closes it, as Right or Left does; see <see cref="Left"/>.</summary>
    private void Turn(bool open, bool range, bool under)
    {
        if (_picked.Count > 1)
        {
            Fold([.. _rows.Where(row => row.IsPicked && row.CanCollapse && row.IsExpanded != open)], open, under);
            return;
        }

        int at = _picked.Count == 1 ? Shown(_picked[0]) : -1;
        if (at < 0)
        {
            return;
        }

        EntityViewModel row = _rows[at];
        if (row.CanCollapse && row.IsExpanded != open)
        {
            Fold([row], open, under);
            return;
        }

        // Right: the next row down with rows under it. Left: the row it is under, or from a row with
        // nothing above it, the nearest above it with rows under it.
        int way = open ? 1 : -1;
        for (int to = at + way; to >= 0 && to < _rows.Count; to += way)
        {
            if ((open || row.Depth == 0) ? _rows[to].HasChildren : _rows[to].Depth < row.Depth)
            {
                Reach(to, range, arrow: false);
                return;
            }
        }
    }

    /// <summary>
    /// Opens or closes <paramref name="rows"/>, and with <paramref name="under"/> every row under each
    /// that has rows under it, in one rebuild; what is picked under a row closed is gathered to it, as
    /// when one is closed by its arrow; see <see cref="OnToggled"/>.
    /// </summary>
    private void Fold(IReadOnlyList<EntityViewModel> rows, bool open, bool under)
    {
        if (rows.Count == 0)
        {
            return;
        }

        List<EntityViewModel> folded = [.. rows];
        if (under)
        {
            var tops = new HashSet<ulong>(rows.Select(row => row.Id));
            var parents = new HashSet<ulong>(_known.Values.Select(row => row.Parent));
            folded.AddRange(_known.Values.Where(row => !tops.Contains(row.Id) && parents.Contains(row.Id) && UnderAny(row, tops)));
        }

        // The fields rather than the properties, as ExpandAll sets them: one rebuild with all of it
        // decided, rather than one per row.
        foreach (EntityViewModel row in folded)
        {
            row.Toggled = null;
            row.IsExpanded = open;
            row.Toggled = OnToggled;
        }

        if (!open)
        {
            Gather(rows);
        }

        Rebuild();
    }

    /// <summary>Where <paramref name="entity"/>'s row is shown, or -1.</summary>
    private int Shown(ulong entity)
    {
        for (int at = 0; at < _rows.Count; at++)
        {
            if (_rows[at].Id == entity)
            {
                return at;
            }
        }

        return -1;
    }

    /// <summary>
    /// What a click on <paramref name="clicked"/> picks; with <paramref name="keep"/>, what is picked
    /// stays when it is one of it and neither key takes it away; see <see cref="Picking"/>.
    /// </summary>
    private List<ulong> Clicked(ulong clicked, bool toggle, bool range, bool keep) =>
        Picking.Clicked([.. _rows.Select(row => row.Id)], _picked, _anchor, clicked, toggle, range, keep);

    /// <summary>
    /// Picks <paramref name="picks"/>, in that order, the last looked at, with <paramref name="anchor"/>
    /// the row a Shift+click picks from; and says so, once, if anything changed.
    /// </summary>
    private void Pick(IReadOnlyList<ulong> picks, ulong anchor)
    {
        _anchor = anchor;

        bool same = picks.SequenceEqual(_picked);
        if (!same)
        {
            _picked.Clear();
            _pickedSet.Clear();

            foreach (ulong entity in picks)
            {
                if (_pickedSet.Add(entity))
                {
                    _picked.Add(entity);
                }
            }

            foreach (EntityViewModel row in _known.Values)
            {
                row.IsPicked = _pickedSet.Contains(row.Id);
            }
        }

        ulong looked = _picked.Count > 0 ? _picked[^1] : 0;
        EntityViewModel? shown = looked != 0 && _known.TryGetValue(looked, out EntityViewModel? looking) && _rows.Contains(looking) ? looking : null;
        bool moved = looked != _sticky;

        _sticky = looked;
        Set(ref _selected, shown, nameof(Selected));

        if (same && !moved)
        {
            return;
        }

        // A click at one spot in the Scene panel goes on from the last only while nothing else has
        // changed what is picked.
        if (!_cycling)
        {
            _cycleTopmost = 0;
            _cyclePrefix = [];
        }

        Notify(nameof(SelectedId));
        Notify(nameof(PickedIds));
        SelectionChanged?.Invoke(_sticky);
    }

    /// <summary>Whether <paramref name="row"/> is under any of <paramref name="entities"/>.</summary>
    private bool UnderAny(EntityViewModel row, HashSet<ulong> entities)
    {
        for (int step = 0; step < _known.Count && row.Parent != 0; step++)
        {
            if (entities.Contains(row.Parent))
            {
                return true;
            }

            if (!_known.TryGetValue(row.Parent, out EntityViewModel? parent))
            {
                return false;
            }

            row = parent;
        }

        return false;
    }

    /// <summary>How many entities the world holds altogether.</summary>
    public int Total
    {
        get => _total;
        private set => Set(ref _total, value);
    }

    /// <summary>Whether the engine's own bookkeeping entities are listed.</summary>
    /// <remarks>
    /// Off by default. They are real entities and a person debugging the engine wants them, which
    /// is why this is a switch rather than a decision taken once in code.
    /// </remarks>
    public bool ShowEngineEntities
    {
        get => _showEngineEntities;
        set
        {
            if (Set(ref _showEngineEntities, value))
            {
                Rebuild();
            }
        }
    }

    /// <summary>
    /// Whether the UI documents the game shows are listed, as the game plays, under a heading of
    /// their own: looked at and picked, and nothing of them arranged, deleted or saved. Off, the
    /// game's interface is left out, as the hierarchy lists a scene's entities.
    /// </summary>
    public bool ShowInterface
    {
        get => _showInterface;
        set
        {
            if (Set(ref _showInterface, value))
            {
                Rebuild();
            }
        }
    }

    /// <summary>What a person has typed to find something, or empty.</summary>
    /// <remarks>
    /// <para>
    /// A plain word is matched against what the row reads - a name, or <c>#412</c> for an entity
    /// nothing named - so the same box finds <c>Player</c> and finds entity 412. <c>t:camera</c>
    /// is matched against what the entity carries. Words are separated by spaces and every one has
    /// to hold. <see cref="EntityQuery"/> has the whole syntax and where it comes from.
    /// </para>
    /// <para>
    /// Case is ignored and so is the culture, because these are identifiers rather than prose.
    /// </para>
    /// </remarks>
    public string Search
    {
        get => _search;
        set
        {
            if (!Set(ref _search, value ?? string.Empty))
            {
                return;
            }

            _query = EntityQuery.Parse(_search);
            Notify(nameof(Searching));
            Rebuild();
        }
    }

    /// <summary>Whether anything is being searched for.</summary>
    /// <remarks>
    /// Whether the box asks anything, which is not the same as whether it holds anything: spaces,
    /// or a <c>t:</c> with no name after it yet, ask nothing, and the tree stays a tree.
    /// </remarks>
    public bool Searching => !_query.IsEmpty;

    /// <summary>How many rows the search text matched.</summary>
    public int Matched => _matches.Count;

    /// <summary>Whether a search is running and found nothing.</summary>
    /// <remarks>
    /// Worth its own property because an empty list is ambiguous: a panel showing nothing could be
    /// a search with no answers or a world with no entities, and the two want different words.
    /// </remarks>
    public bool NothingMatches => Searching && _matches.Count == 0;

    /// <summary>What the panel's header reads.</summary>
    public string Summary => Searching
        ? $"{_matches.Count:N0} matching · {_shown:N0} of {_total:N0} entities"
        : _shown >= _total
            ? $"{_total:N0} entities"
            : $"{_shown:N0} of {_total:N0} entities";

    /// <summary>
    /// The scene of the UI document open on its own, whose heading and elements are all that is
    /// listed while it is; null while none is open, and the documents opened before are not listed.
    /// </summary>
    /// <remarks>
    /// A document's draft scene closed is not listed even in a capture taken before it went, and its
    /// elements, drafts, are listed only while it is open.
    /// </remarks>
    public SceneId? Stage
    {
        get => _stage;
        set
        {
            if (value is { } opened)
            {
                _drafts.Add(opened.Value);
            }

            _stage = value;
        }
    }

    /// <summary>
    /// What is open on its own, while <see cref="Stage"/> is: a UI document, whose rules are a
    /// document's, a prefab, or a model's prefab, in which nothing is made, moved or changed.
    /// </summary>
    public StageKind StageKind { get; set; }

    /// <summary>Whether a UI document is open on its own, whose elements hold what a document's do.</summary>
    private bool UiStage => _stage is not null && StageKind == StageKind.UiDocument;

    /// <summary>Whether what is open on its own is looked at and never changed: a model's prefab, which its import makes.</summary>
    public bool ReadOnly => _stage is not null && StageKind == StageKind.Model;

    /// <summary>Brings the rows up to date with a capture. Interface thread.</summary>
    public void Apply(InspectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        // A scene is an entity, and a heading rather than one of the entities listed. A document
        // open on its own is all that is listed, and a document's elements nowhere else.
        IReadOnlyList<SceneSnapshot> scenes = snapshot.Scenes ?? [];
        IReadOnlyList<EntitySnapshot> entities = snapshot.Entities;
        if (_stage is { } stage)
        {
            _scenes = [.. scenes.Where(scene => scene.Id == stage)];
            entities = [.. entities.Where(entity => entity.Scene == stage)];
            Total = entities.Count;
        }
        else
        {
            _drafts.IntersectWith(scenes.Select(scene => scene.Id.Value));
            _scenes = [.. scenes.Where(scene => !_drafts.Contains(scene.Id.Value))];
            entities = [.. entities.Where(entity => (entity.Kind & EntityKind.Draft) == 0)];
            Total = snapshot.Total - scenes.Count;
        }

        Head(_scenes);
        Remember(entities);
        Rebuild();
    }

    /// <summary>Puts an entity on screen, selects it, and scrolls to it.</summary>
    /// <remarks>
    /// <para>
    /// <b>This is what "selected from somewhere other than the list" means.</b> Picking an entity
    /// in the viewport, following a reference, jumping to a search result - each of those names an
    /// entity whose row may be inside a closed subtree, filtered out by a search, or a hundred
    /// rows below the fold, and in every one of those cases setting the selection alone leaves a
    /// panel that looks like nothing happened.
    /// </para>
    /// <para>
    /// <b>So it clears whatever is hiding the row rather than failing quietly.</b> Ancestors are
    /// opened, a search is emptied, and the engine's own entities are switched on if the row is
    /// one of them. Each of those is a visible change to a control a person can see and put back -
    /// which is strictly better than a call that silently did not reveal anything.
    /// </para>
    /// <para>
    /// <b>Only what is hiding it.</b> A search the row is listed under - matched, or the way to
    /// something that matched - is left alone, so undoing a rename, which reveals the entity
    /// renamed, keeps a search that was showing it.
    /// </para>
    /// </remarks>
    /// <param name="entity">The packed identity to show.</param>
    /// <returns>
    /// <see langword="false"/> if no row is held for that entity, which means it was not in the
    /// last capture - despawned, or beyond the page the list is showing.
    /// </returns>
    public bool Reveal(ulong entity) => Reveal([entity]);

    /// <summary>
    /// Puts entities on screen, picks them in the order they are shown, the last looked at, and
    /// scrolls to that one.
    /// </summary>
    /// <remarks>What hides each row is cleared, as <see cref="Reveal(ulong)"/> clears it for one.</remarks>
    /// <param name="entities">The packed identities to show, in the order to pick them.</param>
    /// <returns>
    /// Whether a row is held for every one of them; those that have one are picked either way.
    /// </returns>
    public bool Reveal(IReadOnlyList<ulong> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);

        List<EntityViewModel> rows = [.. entities.Where(_known.ContainsKey).Select(entity => _known[entity])];
        if (rows.Count == 0)
        {
            return false;
        }

        Uncover(rows);

        // In the order they are shown, whatever order they were made or put back in.
        var place = new Dictionary<ulong, int>(_rows.Count);
        for (int at = 0; at < _rows.Count; at++)
        {
            place[_rows[at].Id] = at;
        }

        rows = [.. rows.OrderBy(row => place.GetValueOrDefault(row.Id, int.MaxValue))];
        Pick([.. rows.Select(row => row.Id)], rows[^1].Id);
        ScrollTo?.Invoke(rows[^1]);
        return rows.Count == entities.Count;
    }

    /// <summary>
    /// Clears what hides each of <paramref name="rows"/> - its parents closed, a search it does not
    /// answer, or the engine's entities left out - in one rebuild.
    /// </summary>
    private void Uncover(IReadOnlyList<EntityViewModel> rows)
    {
        foreach (EntityViewModel row in rows)
        {
            // The fields rather than the properties: each of these would rebuild on its own, and
            // what is wanted is one rebuild with all of it already decided.
            if (row.IsEngine && !_showEngineEntities)
            {
                _showEngineEntities = true;
                Notify(nameof(ShowEngineEntities));
            }

            // Asked before the engine's entities are switched on: a row of theirs is not listed
            // while they are off, so a search is emptied for it, and switching them on changes
            // nothing about that.
            if (_search.Length > 0 && !_listed.Contains(row.Id))
            {
                _search = string.Empty;
                _query = EntityQuery.None;
                Notify(nameof(Search));
                Notify(nameof(Searching));
            }

            Open(row);

            // And the heading it is under, folded or not.
            HeadingOf(row).IsExpanded = true;
        }

        Rebuild();
    }

    /// <summary>Opens or closes every row that has children; opening, every scene's heading too.</summary>
    /// <remarks>
    /// Closing leaves the headings open, so what is left is every scene's entities with no parent:
    /// the shape of each, rather than a list of scenes.
    /// </remarks>
    public void ExpandAll(bool expanded)
    {
        if (expanded)
        {
            foreach (SceneHeadingViewModel heading in _headings.Values.Append(_outside))
            {
                heading.IsExpanded = true;
            }
        }

        foreach (EntityViewModel row in _known.Values)
        {
            // Set the field rather than the property: one rebuild at the end beats one per row.
            row.Toggled = null;
            row.IsExpanded = expanded;
            row.Toggled = OnToggled;
        }

        Rebuild();
    }

    /// <summary>Brings the headings into step with the scenes, each keeping whether it is folded.</summary>
    private void Head(IReadOnlyList<SceneSnapshot> scenes)
    {
        var alive = new HashSet<ulong>(scenes.Count);

        foreach (SceneSnapshot scene in scenes)
        {
            alive.Add(scene.Id.Value);

            if (!_headings.TryGetValue(scene.Id.Value, out SceneHeadingViewModel? heading))
            {
                heading = new SceneHeadingViewModel(scene.Id, scene.Name);
                _headings[scene.Id.Value] = heading;
            }

            heading.Name = scene.Name;
            heading.Path = scene.Path;
            heading.State = scene.State;
            heading.Progress = scene.Progress;
        }

        foreach (ulong gone in _headings.Keys.Where(scene => !alive.Contains(scene)).ToList())
        {
            _headings.Remove(gone);
        }
    }

    /// <summary>
    /// Says that entities were made again as others - a prefab's instance built again of it,
    /// what Stop brought back - so that what was picked of them, and whether their rows were open,
    /// follows them. Any thread; taken in with the first capture that has them.
    /// </summary>
    /// <param name="remade">Each as the entity it was and the one it is now.</param>
    public void Remade(IEnumerable<(ulong Was, ulong Is)> remade)
    {
        ArgumentNullException.ThrowIfNull(remade);

        foreach ((ulong was, ulong now) in remade)
        {
            _told.Enqueue((was, now));
        }
    }

    /// <summary>Brings <see cref="_known"/> into step with a capture, reusing every row it can.</summary>
    private void Remember(IReadOnlyList<EntitySnapshot> incoming)
    {
        while (_told.TryDequeue(out (ulong Was, ulong Is) told))
        {
            _cameFrom[told.Is] = told.Was;
        }

        foreach (EntitySnapshot entity in incoming)
        {
            if (_known.TryGetValue(entity.Id, out EntityViewModel? have))
            {
                have.Update(entity);
                continue;
            }

            // Open or shut as the row of what it was made again from was, before anything is told
            // that it was opened or shut.
            var row = new EntityViewModel(entity)
            {
                IsExpanded = !_cameFrom.TryGetValue(entity.Id, out ulong was)
                    || !_known.TryGetValue(was, out EntityViewModel? before)
                    || before.IsExpanded,
                Toggled = OnToggled,
            };
            _known[entity.Id] = row;
        }

        if (_cameFrom.Count > 0)
        {
            Follow(incoming);
        }

        if (_known.Count == incoming.Count)
        {
            return;
        }

        // Something was despawned. Built as a set rather than by searching the list per row,
        // because a world that lost one entity should not cost a scan per entity.
        var alive = new HashSet<ulong>(incoming.Count);
        foreach (EntitySnapshot entity in incoming)
        {
            alive.Add(entity.Id);
        }

        foreach (ulong gone in _known.Keys.Where(id => !alive.Contains(id)).ToList())
        {
            _known.Remove(gone);
        }
    }

    /// <summary>
    /// Carries what was picked over from each entity made again that this capture has, in the
    /// place it was picked; and forgets one whose new entity is gone too.
    /// </summary>
    private void Follow(IReadOnlyList<EntitySnapshot> incoming)
    {
        var alive = new HashSet<ulong>(incoming.Count);
        foreach (EntitySnapshot entity in incoming)
        {
            alive.Add(entity.Id);
        }

        ulong looked = _sticky;
        bool moved = false;

        foreach ((ulong now, ulong was) in _cameFrom.ToList())
        {
            if (!alive.Contains(now))
            {
                if (!alive.Contains(was))
                {
                    _cameFrom.Remove(now);
                }

                continue;
            }

            _cameFrom.Remove(now);

            int at = _picked.IndexOf(was);
            if (at >= 0)
            {
                _picked[at] = now;
                _pickedSet.Remove(was);
                _pickedSet.Add(now);
                _known[now].IsPicked = true;
                moved = true;
            }

            if (_sticky == was)
            {
                _sticky = now;
            }

            if (_anchor == was)
            {
                _anchor = now;
            }
        }

        if (!moved)
        {
            return;
        }

        // The same pick, of other entities: said, so what shows the one looked at shows it again.
        Notify(nameof(SelectedId));
        Notify(nameof(PickedIds));
        if (_sticky != looked)
        {
            SelectionChanged?.Invoke(_sticky);
        }
    }

    /// <summary>Projects the tree onto the visible rows and splices them in. </summary>
    private void Rebuild()
    {
        _children.Clear();
        _roots.Clear();
        _wanted.Clear();

        // In the order the engine keeps them among their siblings - a parent's children in Bevy's
        // own order, and the entities with no parent in the one the engine keeps for them - and by
        // index for what has none, which is the order they were made in: the newest at the bottom,
        // until they are dragged up or down.
        List<EntityViewModel> ordered = [.. _known.Values.OrderBy(static row => row.Order).ThenBy(static row => row.Index)];
        _shown = 0;

        Find(ordered);

        foreach (EntityViewModel row in ordered)
        {
            if (!Visible(row))
            {
                continue;
            }

            // Counted before the search is applied, so the header can say how many rows were
            // searched as well as how many answered.
            _shown++;

            if (!Listed(row))
            {
                continue;
            }

            // An entity whose parent is not being shown - filtered out, or simply not in this page -
            // is a root here. Hiding it along with its parent would hide a game's entity because
            // of something the engine owns, which is the opposite of the point.
            if (row.Parent != 0
                && _known.TryGetValue(row.Parent, out EntityViewModel? parent)
                && Visible(parent))
            {
                if (!_children.TryGetValue(row.Parent, out List<EntityViewModel>? siblings))
                {
                    siblings = [];
                    _children[row.Parent] = siblings;
                }

                siblings.Add(row);
                continue;
            }

            _roots.Add(row);
        }

        foreach (EntityViewModel row in ordered)
        {
            row.HasChildren = _children.ContainsKey(row.Id);
            row.CanCollapse = row.HasChildren && !Searching;
            row.IsContext = Searching && !_matches.Contains(row.Id);
            row.Above = row.Parent != 0 && _known.TryGetValue(row.Parent, out EntityViewModel? above) ? above : null;
        }

        EmitHeaded();

        ulong before = _sticky;
        int picked = _picked.Count;

        // Despawning is the one thing that ends a pick. Being filtered out is not.
        if (_picked.RemoveAll(entity => !_known.ContainsKey(entity)) > 0)
        {
            _pickedSet.RemoveWhere(entity => !_known.ContainsKey(entity));
            _sticky = _picked.Count > 0 ? _picked[^1] : 0;
        }

        _refreshing = true;
        try
        {
            Splice();

            // The highlight follows the inspected entity rather than the other way round, so a row
            // that was filtered out and has come back is highlighted again as itself.
            Selected = _sticky != 0
                && _known.TryGetValue(_sticky, out EntityViewModel? shown)
                && _rows.Contains(shown)
                    ? shown
                    : null;
        }
        finally
        {
            _refreshing = false;
        }

        // And a rename, with nothing given, of a row that is no longer there.
        if (_renaming is { } renaming && !_known.ContainsKey(renaming.Id))
        {
            Renaming = null;
        }

        // And a cut, of what has gone, since nothing despawned since can be moved: a copy is kept,
        // and is still pasted.
        if (IsCut && _clipboard.All(cut => !_known.ContainsKey(cut.Entity)))
        {
            Hold([]);
        }
        else
        {
            MarkCut();
        }

        Notify(nameof(Summary));
        Notify(nameof(Matched));
        Notify(nameof(NothingMatches));

        if (SelectedId != before || _picked.Count != picked)
        {
            Notify(nameof(SelectedId));
            Notify(nameof(PickedIds));
            SelectionChanged?.Invoke(SelectedId);
        }
    }

    private bool Visible(EntityViewModel row) => _showEngineEntities || !row.IsEngine;

    /// <summary>Whether the search lets this row through, as a match or as somebody's ancestor.</summary>
    private bool Listed(EntityViewModel row) => !Searching || _listed.Contains(row.Id);

    /// <summary>Works out what the search text matched, and what has to come with it.</summary>
    /// <remarks>
    /// Two sets rather than one, because the panel needs to tell them apart: a match is what was
    /// asked for and an ancestor is context, and drawing them identically would leave a person
    /// reading four rows to find the one they typed.
    /// </remarks>
    private void Find(List<EntityViewModel> ordered)
    {
        _matches.Clear();
        _listed.Clear();

        // Per rebuild rather than kept: the query may have changed, and a capture may have handed
        // over new lists. What is saved is the work within one pass, which is where the rows are.
        _carried.Clear();

        if (!Searching)
        {
            return;
        }

        foreach (EntityViewModel row in ordered)
        {
            if (!Visible(row) || !_query.MatchesLabel(row.Label) || !Carries(row))
            {
                continue;
            }

            _matches.Add(row.Id);
            _listed.Add(row.Id);

            // Up the chain until something is already listed, at which point everything above it
            // is listed too - which is what keeps this linear rather than one walk per match.
            EntityViewModel walk = row;
            for (int step = 0; step < _known.Count && walk.Parent != 0; step++)
            {
                if (!_known.TryGetValue(walk.Parent, out EntityViewModel? parent)
                    || !Visible(parent)
                    || !_listed.Add(parent.Id))
                {
                    break;
                }

                walk = parent;
            }
        }
    }

    /// <summary>Whether a row carries what the search asks for, answered once per list.</summary>
    private bool Carries(EntityViewModel row)
    {
        if (!_query.AsksWhatItCarries)
        {
            return true;
        }

        if (!_carried.TryGetValue(row.Carries, out bool answer))
        {
            answer = _query.MatchesCarried(row.Carries);
            _carried[row.Carries] = answer;
        }

        return answer;
    }

    /// <summary>Opens every ancestor of a row, without setting off a rebuild per step.</summary>
    private void Open(EntityViewModel row)
    {
        // Bounded by the number of entities, the way `Descends` is, so a parent chain that somehow
        // looped would stop rather than hang.
        for (int step = 0; step < _known.Count && row.Parent != 0; step++)
        {
            if (!_known.TryGetValue(row.Parent, out EntityViewModel? parent))
            {
                return;
            }

            parent.Toggled = null;
            parent.IsExpanded = true;
            parent.Toggled = OnToggled;
            row = parent;
        }
    }

    /// <summary>Selects the first row the search matched and asks for it to be scrolled to.</summary>
    private void Land()
    {
        if (!Searching)
        {
            return;
        }

        foreach (EntityViewModel row in _rows)
        {
            if (!_matches.Contains(row.Id))
            {
                continue;
            }

            Selected = row;
            ScrollTo?.Invoke(row);
            return;
        }
    }

    /// <summary>
    /// Adds the rows with no parent under their scenes' headings, scene by scene in the order they
    /// were made, and those in no scene last; or as they come, in a world with no scene.
    /// </summary>
    private void EmitHeaded()
    {
        _grouped.Clear();
        _shownHeadings.Clear();

        if (_scenes.Count == 0)
        {
            foreach (EntityViewModel root in _roots)
            {
                Emit(root, 0);
            }

            return;
        }

        foreach (EntityViewModel root in _roots)
        {
            ulong group = GroupOf(root);
            if (!_grouped.TryGetValue(group, out List<EntityViewModel>? rows))
            {
                rows = [];
                _grouped[group] = rows;
            }

            rows.Add(root);
        }

        foreach (SceneSnapshot scene in _scenes)
        {
            EmitUnder(_headings[scene.Id.Value]);
        }

        EmitUnder(_outside);
        EmitUnder(_interface);
    }

    /// <summary>Adds one heading, and the rows under it unless it is folded.</summary>
    private void EmitUnder(SceneHeadingViewModel heading)
    {
        List<EntityViewModel> rows = _grouped.GetValueOrDefault(heading.Scene.Value) ?? [];

        // The entities in no scene are headed only when there are any; and while a search runs,
        // a scene only when something in it is listed.
        if ((heading.IsOutside || Searching) && rows.Count == 0)
        {
            return;
        }

        heading.At = _wanted.Count;
        heading.Count = rows.Count;
        _shownHeadings.Add(heading);

        // Folded, unless a search runs: a match under a folded heading would be one nobody could
        // see, as it would under a closed row.
        if (!heading.IsExpanded && !Searching)
        {
            return;
        }

        foreach (EntityViewModel root in rows)
        {
            Emit(root, 0);
        }
    }

    /// <summary>
    /// Which heading a row with no parent is listed under: its scene's, or zero for the entities in
    /// none - and for one in a scene the capture did not list.
    /// </summary>
    private ulong GroupOf(EntityViewModel row) =>
        row.IsInterface ? SceneHeadingViewModel.InterfaceScene.Value
        : _headings.ContainsKey(row.Scene.Value) ? row.Scene.Value
        : 0;

    /// <summary>What a scene is called, as its heading reads; <c>no scene</c> for none.</summary>
    private string SceneNamed(SceneId scene) =>
        _headings.TryGetValue(scene.Value, out SceneHeadingViewModel? heading) ? heading.Name : "no scene";

    /// <summary>The heading a row is listed under, found from the row at the top of it.</summary>
    private SceneHeadingViewModel HeadingOf(EntityViewModel row)
    {
        // Bounded by the number of entities, as `Open` is, so a parent chain that somehow looped
        // would stop rather than hang.
        for (int step = 0; step < _known.Count && row.Parent != 0; step++)
        {
            if (!_known.TryGetValue(row.Parent, out EntityViewModel? parent) || !Visible(parent))
            {
                break;
            }

            row = parent;
        }

        return _headings.GetValueOrDefault(GroupOf(row)) ?? _outside;
    }

    /// <summary>Adds a row and, if it is open, everything under it.</summary>
    /// <remarks>
    /// Depth-first and iterative in spirit but written as recursion, because a hierarchy deep
    /// enough to overflow a stack is one the engine would already have refused: a parent chain
    /// that loops has no root and so is never reached from one.
    /// </remarks>
    private void Emit(EntityViewModel row, int depth)
    {
        row.Depth = depth;
        _wanted.Add(row);

        // While a search is running every listed row is descended into, whatever it was left open
        // or closed at. A match inside a closed subtree would otherwise be a match nobody can see,
        // and nothing here writes to `IsExpanded` - so clearing the box restores the tree exactly.
        if ((!row.IsExpanded && !Searching)
            || !_children.TryGetValue(row.Id, out List<EntityViewModel>? children))
        {
            return;
        }

        foreach (EntityViewModel child in children)
        {
            Emit(child, depth + 1);
        }
    }

    /// <summary>Walks <see cref="_wanted"/> against <see cref="_rows"/> and moves only what differs.</summary>
    /// <remarks>
    /// A row that is wanted but sitting further down is taken out of where it is and put where it
    /// goes, so the object - and therefore the selection and the scroll anchor - survives. That
    /// scan is what makes a wholesale reordering quadratic, and a wholesale reordering is what
    /// reparenting a subtree looks like; everything else is a run of inserts or removals.
    /// </remarks>
    private void Splice()
    {
        var want = new HashSet<ulong>(_wanted.Count);
        foreach (EntityViewModel row in _wanted)
        {
            want.Add(row.Id);
        }

        int at = 0;

        foreach (EntityViewModel target in _wanted)
        {
            while (at < _rows.Count && !want.Contains(_rows[at].Id))
            {
                _rows.RemoveAt(at);
            }

            if (at < _rows.Count && ReferenceEquals(_rows[at], target))
            {
                at++;
                continue;
            }

            for (int later = at + 1; later < _rows.Count; later++)
            {
                if (ReferenceEquals(_rows[later], target))
                {
                    _rows.RemoveAt(later);
                    break;
                }
            }

            _rows.Insert(at, target);
            at++;
        }

        while (_rows.Count > at)
        {
            _rows.RemoveAt(_rows.Count - 1);
        }
    }

    /// <summary>A person opened or closed a row.</summary>
    /// <remarks>
    /// Closing a row that holds a pick picks <i>it</i> in place of what is under it rather than
    /// dropping those, because the alternative is an inspector that empties itself when somebody
    /// tidies the tree. The collapsed row is what now stands for what was picked.
    /// </remarks>
    private void OnToggled(EntityViewModel row)
    {
        if (!row.IsExpanded)
        {
            Gather([row]);
        }

        Rebuild();
    }

    /// <summary>
    /// Picks each of <paramref name="closed"/> that something picked is under in place of it: the
    /// highest, where they are one under another; after the rest of what is picked, where it is not
    /// one of it already; and the last of them the row clicked last.
    /// </summary>
    /// <remarks>One walk up from each pick, so closing every row picked costs no more than closing one.</remarks>
    private void Gather(IReadOnlyList<EntityViewModel> closed)
    {
        var ids = new HashSet<ulong>(closed.Select(row => row.Id));
        List<ulong> kept = [];
        List<ulong> gathered = [];
        var seen = new HashSet<ulong>();

        foreach (ulong entity in _picked)
        {
            ulong over = Highest(entity, ids);
            if (over == 0)
            {
                kept.Add(entity);
            }
            else if (seen.Add(over))
            {
                gathered.Add(over);
            }
        }

        if (gathered.Count == 0)
        {
            return;
        }

        var have = new HashSet<ulong>(kept);
        kept.AddRange(gathered.Where(have.Add));
        Pick(kept, gathered[^1]);
    }

    /// <summary>The highest of <paramref name="rows"/> that <paramref name="entity"/> is under, or zero for none.</summary>
    private ulong Highest(ulong entity, HashSet<ulong> rows)
    {
        ulong highest = 0;
        if (!_known.TryGetValue(entity, out EntityViewModel? row))
        {
            return highest;
        }

        // Bounded by the number of entities, as Descends is.
        for (int step = 0; step < _known.Count && row.Parent != 0; step++)
        {
            if (rows.Contains(row.Parent))
            {
                highest = row.Parent;
            }

            if (!_known.TryGetValue(row.Parent, out EntityViewModel? parent))
            {
                break;
            }

            row = parent;
        }

        return highest;
    }

    /// <summary>
    /// Something a person did to the world from here - a row dragged, an entity made, renamed or
    /// deleted: a change to post and to remember.
    /// </summary>
    public event Action<Change>? Changed;

    /// <summary>
    /// Why a row cannot be dragged, or null when it can: nothing of the engine's own, nothing a
    /// prefab put in an instance, and nothing while the list is searched, which shows only part of
    /// what is there to arrange.
    /// </summary>
    public string? WhyNotDragged(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (Searching)
        {
            return "The hierarchy is searched, and shows only part of what there is to arrange: empty the search first";
        }

        if (row.IsEngine)
        {
            return $"{row.Label} is the engine's own, which nobody arranges";
        }

        if (row.IsInterface)
        {
            return $"{row.Label} is part of the game's interface, which its document arranges";
        }

        return row.IsPrefabPart && InInstance(row) is { } instance
            ? $"{row.Label} is in an instance of a prefab, {instance.Label}, which keeps its prefab's arrangement"
            : null;
    }

    /// <summary>
    /// What letting go of <paramref name="dragged"/> over <paramref name="target"/> would do: above
    /// it or below it among its siblings, or onto it as its last child - or why it cannot go there.
    /// Null where it would change nothing.
    /// </summary>
    /// <remarks>
    /// Below a row whose children are shown is its first child, which is where the line drawn under
    /// it, at their depth, says it goes.
    /// </remarks>
    public HierarchyDrop? DropAt(EntityViewModel dragged, EntityViewModel target, DropSide side) =>
        DropAt([dragged], target, side);

    /// <summary>
    /// What letting go of the rows <paramref name="dragged"/> over <paramref name="target"/> would do:
    /// put them, in their order, where one row would go - or why they cannot go there. Null where it
    /// would change nothing, and over any of them.
    /// </summary>
    /// <remarks>
    /// Before the first row after them that is not one of them, when the row they would go before is:
    /// dropped below a row, what is dragged goes after it, and a row of what is dragged is not where
    /// anything goes. Refused if any of them is refused: a drag onto what is under one of the rows
    /// dragged is refused whole.
    /// </remarks>
    /// <param name="dragged">What a drag carries; see <see cref="Dragged"/>.</param>
    /// <param name="target">The row it is over.</param>
    /// <param name="side">Which part of the row it is over.</param>
    public HierarchyDrop? DropAt(IReadOnlyList<EntityViewModel> dragged, EntityViewModel target, DropSide side)
    {
        ArgumentNullException.ThrowIfNull(dragged);
        ArgumentNullException.ThrowIfNull(target);

        // Over one of them, which is where every drag starts: nothing to mark and nothing to say.
        if (dragged.Contains(target))
        {
            return null;
        }

        List<EntityViewModel> siblings = SiblingsOf(target);
        int at = siblings.IndexOf(target);

        (ulong parent, ulong before, int depth) = side switch
        {
            DropSide.Onto => (target.Id, 0UL, target.Depth + 1),
            DropSide.Above => (target.Parent, target.Id, target.Depth),
            _ when target.IsExpanded && _children.TryGetValue(target.Id, out List<EntityViewModel>? under) && under.Count > 0 =>
                (target.Id, NextOf(under, 0, dragged), target.Depth + 1),
            _ => (target.Parent, NextOf(siblings, at + 1, dragged), target.Depth),
        };

        // Beside it or under it is in its scene, and a child is in its parent's: which the engine
        // would see to, leaving an undo that put it back where it was in a scene it was not in.
        if (dragged.FirstOrDefault(row => row.Scene != target.Scene) is { } elsewhere)
        {
            return new HierarchyDrop(
                dragged,
                new Placement(parent, before),
                depth,
                $"{elsewhere.Label} is in {SceneNamed(elsewhere.Scene)}, and an entity is not moved to another scene by dragging");
        }

        return Offered(dragged, new Placement(parent, before), depth);
    }

    /// <summary>What letting go below every row would do: put it last among the entities with no parent.</summary>
    public HierarchyDrop? DropAtEnd(EntityViewModel dragged) => DropAtEnd([dragged]);

    /// <summary>What letting go of the rows <paramref name="dragged"/> below every row would do: put them last at the top, in their order.</summary>
    public HierarchyDrop? DropAtEnd(IReadOnlyList<EntityViewModel> dragged)
    {
        ArgumentNullException.ThrowIfNull(dragged);
        return Offered(dragged, new Placement(0, 0), 0);
    }

    /// <summary>
    /// Moves the entities where a drop says, in their order, keeping where each is in the world;
    /// their new parent is opened and they are picked, so they are on screen where they went.
    /// Several are one change.
    /// </summary>
    /// <returns>Whether anything was asked of the world: not for a drop that is refused.</returns>
    public bool Drop(HierarchyDrop drop)
    {
        ArgumentNullException.ThrowIfNull(drop);

        if (!drop.CanDrop || drop.Dragged.Any(row => WhyNotDragged(row) is not null))
        {
            return false;
        }

        if (drop.To.Parent != 0 && _known.TryGetValue(drop.To.Parent, out EntityViewModel? parent))
        {
            parent.IsExpanded = true;
        }

        Pick([.. drop.Dragged.Select(row => row.Id)], drop.Dragged[^1].Id);
        Changed?.Invoke(ManyChange.Of([.. drop.Dragged.Select(row => new MoveChange(row.Id, drop.To, new MovedFrom()))], "move"));
        return true;
    }

    /// <summary>A drop of <paramref name="dragged"/> at <paramref name="to"/>: refused, saying why, or null where it changes nothing.</summary>
    private HierarchyDrop? Offered(IReadOnlyList<EntityViewModel> dragged, Placement to, int depth)
    {
        if (dragged.Count == 0)
        {
            return null;
        }

        if (dragged.Select(row => Refused(row, to)).FirstOrDefault(why => why is not null) is string refused)
        {
            return new HierarchyDrop(dragged, to, depth, refused);
        }

        return Unchanged(dragged, to) ? null : new HierarchyDrop(dragged, to, depth, null);
    }

    /// <summary>The first row of <paramref name="rows"/> from <paramref name="from"/> on that is not dragged, or zero for none.</summary>
    private static ulong NextOf(List<EntityViewModel> rows, int from, IReadOnlyList<EntityViewModel> dragged)
    {
        for (int at = Math.Max(from, 0); at < rows.Count; at++)
        {
            if (!dragged.Contains(rows[at]))
            {
                return rows[at].Id;
            }
        }

        return 0;
    }

    /// <summary>
    /// Why nothing can be made under <paramref name="row"/>, or null when something can: nothing
    /// under the engine's own. Null for the top, where anything can.
    /// </summary>
    /// <remarks>
    /// Under an instance of a prefab it can, which a drag into one cannot: a scene can say an entity
    /// was added below an instance's root, and not that one of the prefab's moved.
    /// </remarks>
    public string? WhyNotMadeUnder(EntityViewModel? row) =>
        row is { IsEngine: true } ? $"{row.Label} is the engine's own, which nothing goes under"
        : row is { IsInterface: true } ? $"{row.Label} is part of the game's interface, which its document makes"
        : UiStage && row is not null && row.Carries.Contains("Text", StringComparer.Ordinal) ? $"{row.Label} is text, which holds nothing but its text"
        : null;

    /// <summary>
    /// Makes <paramref name="what"/> under <paramref name="under"/>, last among its children, or last
    /// among the entities with no parent for null.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Where it goes is where the menu was opened.</b> A menu opened on a row makes it that row's
    /// child; one opened on empty space, or the + button, makes it at the top. Made under a parent it
    /// is where its parent is, turned as it is, at its scale - a light's own turn included; at the
    /// top it is where the Scene panel looks (<see cref="MadeAt"/>), but for what was dropped, which
    /// says where itself.
    /// </para>
    /// <para>
    /// <b>Its name is its own among the entities beside it.</b> A name one of them has already gets
    /// the first number in brackets after it that none of them has: <i>Point Light (1)</i>.
    /// </para>
    /// <para>
    /// The parent is opened so the new row is on screen; the entity is picked when it arrives, which
    /// is the editor's to see to, since only the world knows what it is.
    /// </para>
    /// </remarks>
    /// <returns>Whether anything was asked of the world: not under the engine's own.</returns>
    public bool Create(NewEntity what, EntityViewModel? under)
    {
        ArgumentNullException.ThrowIfNull(what);

        // In a model's prefab, looked at, nothing is made.
        if (ReadOnly)
        {
            return false;
        }

        // In a UI document open on its own, what is made is an element of it: an empty one in place
        // of an empty entity, nothing of a scene's, and under the document's top element when it is
        // made at the top, as a document is shown from its top element.
        if (UiStage)
        {
            if (what is { IsUi: false, Dropped: true, Image: { } image })
            {
                what = UiControls.ImageOf(what.Name, image);
            }
            else if (!what.IsUi && what != NewEntity.Empty)
            {
                return false;
            }

            what = what.IsUi ? what : UiControls.Element;
            under ??= _roots.FirstOrDefault();
        }

        // In a prefab open on its own, under its top entity, as a prefab is one entity and what is under it.
        if (_stage is not null && StageKind == StageKind.Prefab)
        {
            under ??= _roots.FirstOrDefault();
        }

        if (WhyNotMadeUnder(under) is not null)
        {
            return false;
        }

        ulong parent = under?.Id ?? 0;
        if (under is not null)
        {
            under.IsExpanded = true;
        }

        // A UI document's element is laid out by its document, not put anywhere in the world.
        Vector3? at = parent == 0 && !what.Dropped && !what.IsUi ? MadeAt() : null;
        string called = Unique(what.Name, parent);
        Changed?.Invoke(new CreateChange(what, called, new Placement(parent, 0), new MadeEntity(), at));
        return true;
    }

    /// <summary>
    /// Where what a menu makes at the top is put: the editor's to say, as the middle of the Scene
    /// panel's view; the origin until it does.
    /// </summary>
    public Func<Vector3> MadeAt { get; set; } = static () => Vector3.Zero;

    /// <summary>
    /// Makes <paramref name="what"/> under the entity that is picked, or at the top when none is; of
    /// several picked, under the last.
    /// </summary>
    /// <returns>Whether anything was asked of the world: not under the engine's own.</returns>
    public bool CreateChild(NewEntity what) => Create(what, Picked());

    /// <summary>The first entity with nothing over it in the last capture - a prefab's open on its own, its top one - or null where none is.</summary>
    public EntityViewModel? FirstRoot => _roots.FirstOrDefault();

    /// <summary>The row of the entity <paramref name="id"/> in the last capture, listed or not; null for none.</summary>
    public EntityViewModel? RowOf(ulong id) => _known.GetValueOrDefault(id);

    /// <summary>The rows under the entity <paramref name="id"/>, in their order; none for one with nothing under it.</summary>
    public IReadOnlyList<EntityViewModel> ChildrenOf(ulong id) =>
        _children.TryGetValue(id, out List<EntityViewModel>? under) ? under : [];

    /// <summary>The row whose new name is being typed where its name was, or null.</summary>
    public EntityViewModel? Renaming
    {
        get => _renaming;
        private set => Set(ref _renaming, value);
    }

    /// <summary>What has been typed for the new name so far.</summary>
    public string RenameText
    {
        get => _renameText;
        set => Set(ref _renameText, value ?? string.Empty);
    }

    /// <summary>
    /// Starts typing a new name for <paramref name="row"/>, or for the picked row on screen, where its name
    /// is in the list: from its name, or from nothing for an entity with none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>F2, or Enter on a Mac, and Rename on a row's menu.</b> An entity made here is named as it
    /// arrives, too.
    /// </para>
    /// <para>
    /// <b>While the list is searched too</b>: a row renamed out of what the search finds leaves the
    /// list, as any row it does not find, and stays picked.
    /// </para>
    /// <para>
    /// Only a row on screen: one a search or a closed parent hides has nowhere to type its name. And
    /// with none given, only while one picked row is on screen, as one name is typed at a time. A
    /// row given that is not picked is picked alone.
    /// </para>
    /// </remarks>
    /// <returns>Whether a name is being typed now.</returns>
    /// <seealso cref="WhyNotRenamed"/>
    public bool BeginRename(EntityViewModel? row = null)
    {
        row ??= PickedOnScreen();
        if (row is null || !_rows.Contains(row))
        {
            return false;
        }

        // Another's, being typed, is given as it is, as a click elsewhere gives it.
        if (_renaming is not null && !ReferenceEquals(_renaming, row))
        {
            EndRename(true);
        }

        if (!row.IsPicked)
        {
            Selected = row;
        }
        RenameText = row.Name ?? string.Empty;
        Renaming = row;
        ScrollTo?.Invoke(row);
        return true;
    }

    /// <summary>
    /// Why <see cref="BeginRename"/> with no row renames nothing, or null when it renames the picked
    /// row: one row at a time, and only one on screen.
    /// </summary>
    public string? WhyNotRenamed() =>
        PickedOnScreen() is not null ? null
        : _rows.Any(row => row.IsPicked) ? "Several are picked, and one is renamed at a time"
        : "Nothing picked is on screen";

    /// <summary>
    /// Ends a rename: <paramref name="give"/> renames the entity to what was typed - Enter, or a
    /// click elsewhere - and otherwise it keeps its name - Escape.
    /// </summary>
    /// <remarks>
    /// What was typed is taken without the spaces around it, so a name holds no space typed by
    /// accident, as the Project panel takes a file's; and then as the inspector's header takes a
    /// name: nothing typed takes the name away, and the row reads the entity's number. Nothing is
    /// asked of the world when the name is the one it had.
    /// </remarks>
    /// <returns>Whether the entity was renamed.</returns>
    public bool EndRename(bool give)
    {
        if (_renaming is not { } row)
        {
            return false;
        }

        Renaming = null;

        string typed = _renameText.Trim();
        string? name = typed.Length == 0 ? null : typed;
        if (!give || name == row.Name)
        {
            return false;
        }

        Changed?.Invoke(new NameChange(row.Id, row.Name, name));
        return true;
    }

    /// <summary>
    /// Why <paramref name="row"/> cannot be deleted, or null when it can: nothing of the engine's
    /// own, and nothing a prefab put in an instance, which the next load would bring back.
    /// </summary>
    public string? WhyNotDeleted(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.IsEngine)
        {
            return $"{row.Label} is the engine's own, which nobody deletes";
        }

        if (row.IsInterface)
        {
            return $"{row.Label} is part of the game's interface, which its document takes away";
        }

        return row.IsPrefabPart && InInstance(row) is { } instance
            ? $"{row.Label} is in an instance of a prefab, {instance.Label}, which keeps its prefab's entities"
            : null;
    }

    /// <summary>
    /// Why <paramref name="row"/>'s entity cannot have another put in its place - as an entity made a
    /// prefab has an instance of it - or null where it can: not the engine's own, an interface's, or
    /// what a prefab supplied in an instance of it.
    /// </summary>
    public string? WhyNotReplaced(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.IsEngine ? $"{row.Label} is the engine's own"
            : row.IsInterface ? $"{row.Label} is part of the game's interface, which its document shows"
            : row.IsPrefabPart && InInstance(row) is { } instance ? $"{row.Label} is in an instance of a prefab, {instance.Label}, which keeps its prefab's entities: unpack it first"
            : null;
    }

    /// <summary>
    /// Puts <paramref name="with"/> in <paramref name="row"/>'s entity's place: made under its parent,
    /// just before it, and the entity taken out with everything under it - one change, called
    /// <paramref name="title"/>, which one Ctrl+Z takes back whole.
    /// </summary>
    /// <returns>Whether anything was asked of the world: not where <see cref="WhyNotReplaced"/> says why not.</returns>
    public bool Replace(EntityViewModel row, NewEntity with, string title)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(with);
        return Replace([(row, with)], title);
    }

    /// <summary>
    /// Puts each of <paramref name="replacing"/>'s entities in its row's place, as
    /// <see cref="Replace(EntityViewModel, NewEntity, string)"/> does one: one change for all of
    /// them, which one Ctrl+Z takes back. Nothing where any cannot be.
    /// </summary>
    /// <returns>Whether they were.</returns>
    public bool Replace(IReadOnlyList<(EntityViewModel Row, NewEntity With)> replacing, string title)
    {
        ArgumentNullException.ThrowIfNull(replacing);
        ArgumentException.ThrowIfNullOrEmpty(title);
        if (ReadOnly || replacing.Count == 0 || replacing.Any(each => WhyNotReplaced(each.Row) is not null))
        {
            return false;
        }

        if (_renaming is { } renaming && replacing.Any(each => ReferenceEquals(renaming, each.Row) || Descends(renaming, each.Row)))
        {
            Renaming = null;
        }

        Unpick([.. replacing.Select(each => each.Row)]);
        Changed?.Invoke(new ManyChange(
            [
                .. replacing.SelectMany(each => (Change[])
                [
                    new CreateChange(each.With, each.With.Name, new Placement(each.Row.Parent, each.Row.Id), new MadeEntity()),
                    new DeleteChange(each.Row.Id, each.Row.Label, ++_kept, new DeletedEntity()),
                ]),
            ],
            title));
        return true;
    }

    /// <summary>
    /// The instance of a prefab <paramref name="row"/> is the top of, or is in, the nearest above it:
    /// what Open Prefab opens the prefab of, and Unpack unpacks; null for a row in none.
    /// </summary>
    public EntityViewModel? InstanceOf(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Unpacks(row);
    }

    /// <summary>Why what is picked on screen cannot be deleted, or null when it can; see <see cref="WhyNotDeleted(EntityViewModel)"/>.</summary>
    public string? WhyNotDeleted() => WhyNotPicked(WhyNotDeleted);

    /// <summary>
    /// Deletes <paramref name="row"/>'s entity, or the picked rows' on screen, and everything under
    /// them: gone at once, and one Ctrl+Z puts all of it back.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Delete, or Cmd+Backspace on a Mac, and Delete on a row's menu.</b> This asks nothing, since
    /// one Ctrl+Z puts it back.
    /// </para>
    /// <para>
    /// What was picked, if it goes, is let go of at once, rather than when a capture no longer lists
    /// it.
    /// </para>
    /// <para>
    /// <b>Several are one change</b>, and nothing of them is deleted when one of them cannot be.
    /// </para>
    /// </remarks>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool Delete(EntityViewModel? row = null)
    {
        List<EntityViewModel> rows = row is null ? PickedRows() : [row];
        if (rows.Count == 0 || rows.Any(each => WhyNotDeleted(each) is not null))
        {
            return false;
        }

        if (_renaming is { } renaming && rows.Any(each => ReferenceEquals(renaming, each) || Descends(renaming, each)))
        {
            Renaming = null;
        }

        Unpick(rows);
        Changed?.Invoke(ManyChange.Of([.. rows.Select(each => new DeleteChange(each.Id, each.Label, ++_kept, new DeletedEntity()))], "delete"));
        return true;
    }

    /// <summary>
    /// Why the instance <paramref name="row"/> is, or is in, cannot be unpacked, or null when it
    /// can: nothing to unpack where it is in no instance of a prefab.
    /// </summary>
    public string? WhyNotUnpacked(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return Unpacks(row) is null ? $"{row.Label} is not an instance of a prefab, nor in one" : null;
    }

    /// <summary>Why what is picked on screen cannot be unpacked, or null when it can; see <see cref="WhyNotUnpacked(EntityViewModel)"/>.</summary>
    public string? WhyNotUnpacked() => WhyNotPicked(WhyNotUnpacked);

    /// <summary>
    /// Unpacks the instance <paramref name="row"/> is, or is in - or each the picked rows are -
    /// making its entities the scene's own: each instance it held is left an instance of its own
    /// prefab, unless <paramref name="completely"/>. One Ctrl+Z packs them all again.
    /// </summary>
    /// <remarks>
    /// <b>Prefab, then Unpack or Unpack Completely, on a row's menu.</b> A row inside an instance
    /// unpacks the instance it is in, the outermost; see <see cref="Abyss.Core.Scenes.PrefabUnpack"/>.
    /// </remarks>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool Unpack(bool completely, EntityViewModel? row = null)
    {
        List<EntityViewModel> rows = row is null ? PickedRows() : [row];
        if (rows.Count == 0 || rows.Any(each => WhyNotUnpacked(each) is not null))
        {
            return false;
        }

        EntityViewModel[] instances = [.. rows.Select(each => Unpacks(each)!).Distinct()];
        Changed?.Invoke(ManyChange.Of(
            [.. instances.Select(each => new UnpackChange(each.Id, each.Label, completely, new UnpackedInstance()))],
            completely ? "unpack completely" : "unpack"));
        return true;
    }

    /// <summary>The instance a row unpacks: the one it is the root of, or the one it is in, outermost.</summary>
    private EntityViewModel? Unpacks(EntityViewModel row) => Carries(row, "PrefabInstance") ? row : InInstance(row);

    /// <summary>
    /// Why <paramref name="row"/> cannot be duplicated, or null when it can: nothing of the engine's
    /// own, and nothing a prefab put in an instance, as for a delete.
    /// </summary>
    /// <remarks>
    /// Below an instance's root, a scene can say an entity was added, and a copy would be one; but
    /// the copy of one of the prefab's would carry the prefab's names for it and what is under it,
    /// which is how a scene tells the prefab's entities from its own.
    /// </remarks>
    public string? WhyNotDuplicated(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.IsEngine)
        {
            return $"{row.Label} is the engine's own, which nobody duplicates";
        }

        if (row.IsInterface)
        {
            return $"{row.Label} is part of the game's interface, which its document makes";
        }

        return row.IsPrefabPart && InInstance(row) is { } instance
            ? $"{row.Label} is in an instance of a prefab, {instance.Label}, which keeps its prefab's entities"
            : null;
    }

    /// <summary>Why what is picked on screen cannot be duplicated, or null when it can; see <see cref="WhyNotDuplicated(EntityViewModel)"/>.</summary>
    public string? WhyNotDuplicated() => WhyNotPicked(WhyNotDuplicated);

    /// <summary>
    /// Duplicates <paramref name="row"/>'s entity, or the picked rows' on screen, with everything
    /// under them: a copy beside it, named as a copy, and picked; one Ctrl+Z takes the copy out again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Ctrl+D, or Cmd+D on a Mac, and Duplicate on a row's menu.</b>
    /// </para>
    /// <para>
    /// <b>The copy is what it copies, and everything under it</b>, components and all, under the same
    /// parent as the original. It goes right after the original; and it is picked, which is the
    /// editor's to see to once it is there.
    /// </para>
    /// <para>
    /// <b>Its name is numbered</b>, counting on from the number in brackets it has - see
    /// <see cref="CopyName(string, ulong)"/>. What is under it keeps its names; an entity with no name
    /// has a copy with none.
    /// </para>
    /// <para>
    /// <b>Several are one change</b>, and the copies of those under one parent go after the last of
    /// them, in their order; see <see cref="DuplicateChange.Before"/>. Each is named as a copy beside
    /// what is there and the copies named before it, and every copy is picked.
    /// </para>
    /// </remarks>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool Duplicate(EntityViewModel? row = null)
    {
        List<EntityViewModel> rows = row is null ? PickedRows() : [row];
        if (rows.Count == 0 || rows.Any(each => WhyNotDuplicated(each) is not null))
        {
            return false;
        }

        List<string?> names = [];
        foreach (EntityViewModel each in rows)
        {
            names.Add(Given(each));
        }

        // What was cut is not any more: a duplicate lets go of it, as a copy does.
        if (IsCut)
        {
            Hold([]);
        }

        // Named in their order, each beside what is there and the copies named before it.
        var taken = new Dictionary<ulong, HashSet<string>>();
        var called = new string?[rows.Count];
        for (int at = 0; at < rows.Count; at++)
        {
            if (names[at] is { } name)
            {
                if (!taken.TryGetValue(rows[at].Parent, out HashSet<string>? beside))
                {
                    beside = Beside(rows[at].Parent);
                    taken[rows[at].Parent] = beside;
                }

                called[at] = CopyName(name, beside);
                beside.Add(called[at]!);
            }
        }

        // Made from the last, so that the last under each parent has its copy right after it, and
        // each before it has its copy before the copy of the one after it.
        var changes = new List<Change>(rows.Count);
        var after = new Dictionary<ulong, CopiedEntity>();
        for (int at = rows.Count - 1; at >= 0; at--)
        {
            EntityViewModel each = rows[at];
            var change = new DuplicateChange(each.Id, each.Label, called[at], ++_kept, new CopiedEntity())
            {
                Before = after.GetValueOrDefault(each.Parent),
            };

            after[each.Parent] = change.Copy;
            changes.Add(change);
        }

        Changed?.Invoke(ManyChange.Of(changes, "duplicate"));
        return true;
    }

    /// <summary>
    /// Why <paramref name="row"/> cannot be copied, or null when it can: nothing of the engine's own,
    /// and nothing a prefab put in an instance, as for a duplicate, which is a copy pasted beside it.
    /// </summary>
    public string? WhyNotCopied(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.IsEngine)
        {
            return $"{row.Label} is the engine's own, which nobody copies";
        }

        if (row.IsInterface)
        {
            return $"{row.Label} is part of the game's interface, which its document makes";
        }

        return row.IsPrefabPart && InInstance(row) is { } instance
            ? $"{row.Label} is in an instance of a prefab, {instance.Label}, which keeps its prefab's entities"
            : null;
    }

    /// <summary>Why what is picked on screen cannot be copied, or null when it can; see <see cref="WhyNotCopied(EntityViewModel)"/>.</summary>
    public string? WhyNotCopied() => WhyNotPicked(WhyNotCopied);

    /// <summary>
    /// Copies <paramref name="row"/>'s entity, or the picked rows' on screen, with everything under
    /// them: kept as it is now, to paste as often as is asked.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Ctrl+C, or Cmd+C on a Mac, and Copy on a row's menu.</b>
    /// </para>
    /// <para>
    /// <b>What was copied or cut before is let go of.</b> A name being typed is given first, as for a
    /// duplicate. Nothing is asked of the world that anybody could undo: a copy changes nothing there.
    /// </para>
    /// <para>
    /// <b>Several are kept in the order they are shown</b>, which a paste pastes them in; nothing
    /// under another of them, which is kept with it.
    /// </para>
    /// </remarks>
    /// <returns>Whether it was copied.</returns>
    public bool Copy(EntityViewModel? row = null) => Keep(row, cut: false);

    /// <summary>
    /// What <see cref="Copy"/> and <see cref="Cut"/> share: what they keep - a copy in the order shown,
    /// a cut in the order picked - and why they keep nothing.
    /// </summary>
    private bool Keep(EntityViewModel? row, bool cut)
    {
        List<EntityViewModel> rows = row is null ? PickedRows(inPickOrder: cut) : [row];
        if (rows.Count == 0 || rows.Any(each => (cut ? WhyNotCut(each) : WhyNotCopied(each)) is not null))
        {
            return false;
        }

        var kept = new List<Clipboard>(rows.Count);
        foreach (EntityViewModel each in rows)
        {
            string? name = Given(each);
            kept.Add(new Clipboard(each.Id, name ?? each.Label, name, cut ? 0 : ++_kept, cut));
        }

        Hold(kept);
        return true;
    }

    /// <summary>
    /// Why <paramref name="row"/> cannot be cut, or null when it can: nothing that cannot be moved -
    /// the engine's own, and what a prefab put in an instance - since a paste moves what was cut.
    /// </summary>
    public string? WhyNotCut(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.IsEngine)
        {
            return $"{row.Label} is the engine's own, which nobody arranges";
        }

        return row.IsPrefabPart && InInstance(row) is { } instance
            ? $"{row.Label} is in an instance of a prefab, {instance.Label}, which keeps its prefab's arrangement"
            : null;
    }

    /// <summary>Why what is picked on screen cannot be cut, or null when it can; see <see cref="WhyNotCut(EntityViewModel)"/>.</summary>
    public string? WhyNotCut() => WhyNotPicked(WhyNotCut);

    /// <summary>
    /// Cuts <paramref name="row"/>'s entity, or the picked rows' on screen, with everything under them:
    /// it stays where it is, marked, and the next paste moves it there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Ctrl+X, or Cmd+X on a Mac, and Cut on a row's menu.</b> A cut keeps the entities and marks
    /// them and what is under them, and lets go of what was copied; Escape lets go of what was cut,
    /// and so does Copy, a duplicate and the paste that moves it. A name being typed is given first.
    /// </para>
    /// <para>
    /// <b>Several are kept in the order they were picked</b>, and only the top of what is picked:
    /// nothing under another of them, which goes with it.
    /// </para>
    /// </remarks>
    /// <returns>Whether it was cut.</returns>
    public bool Cut(EntityViewModel? row = null) => Keep(row, cut: true);

    /// <summary>
    /// What was copied or cut last, to paste, in the order it is pasted - a copy's as shown, a cut's
    /// as picked; empty for nothing.
    /// </summary>
    public IReadOnlyList<Clipboard> Clipboard => _clipboard;

    /// <summary>
    /// Raised when what is copied or cut changes, with what it is now and what it was, either empty:
    /// the engine keeps a copy and lets go of the one before.
    /// </summary>
    public event Action<IReadOnlyList<Clipboard>, IReadOnlyList<Clipboard>>? ClipboardChanged;

    /// <summary>Lets go of what was cut, as Escape does in the hierarchy; a copy is kept.</summary>
    /// <returns>Whether anything was cut.</returns>
    public bool ForgetCut()
    {
        if (!IsCut)
        {
            return false;
        }

        Hold([]);
        return true;
    }

    /// <summary>Lets go of what was copied or cut, so nothing is pasted.</summary>
    public void ForgetClipboard()
    {
        if (_clipboard.Count > 0)
        {
            Hold([]);
        }
    }

    /// <summary>Whether what is held was cut rather than copied: all of it is one or the other.</summary>
    private bool IsCut => _clipboard.Count > 0 && _clipboard[0].IsCut;

    /// <summary>
    /// Why nothing is pasted where Paste puts it - after the picked entity's siblings, or last at the
    /// top when nothing is picked - or, with <paramref name="asChild"/>, last under the picked entity;
    /// null when it can be.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A copy goes wherever something can be made. What was cut goes wherever it could be dragged,
    /// and not beside or under itself, nor anything under it or above it.
    /// </para>
    /// <para>
    /// Of several cut, those that cannot go are left where they are and the rest are moved; nothing
    /// is pasted only when none can go, and then it says why the first cannot.
    /// </para>
    /// </remarks>
    public string? WhyNotPasted(bool asChild = false)
    {
        if (_clipboard.Count == 0)
        {
            return "Nothing is copied or cut";
        }

        EntityViewModel? picked = Picked();
        if (asChild && picked is null)
        {
            return "Nothing is picked to paste under";
        }

        ulong parent = PasteParent(picked, asChild);

        if (!IsCut)
        {
            return parent != 0 && _known.TryGetValue(parent, out EntityViewModel? under) ? WhyNotMadeUnder(under) : null;
        }

        string? first = null;
        foreach (Clipboard clip in _clipboard)
        {
            if (WhyNotMoved(clip, picked, parent) is not string why)
            {
                return null;
            }

            first ??= why;
        }

        return first;
    }

    /// <summary>Why what <paramref name="clip"/> cut cannot be pasted under <paramref name="parent"/>, beside or under <paramref name="picked"/>, or null.</summary>
    private string? WhyNotMoved(Clipboard clip, EntityViewModel? picked, ulong parent)
    {
        if (!_known.TryGetValue(clip.Entity, out EntityViewModel? cut))
        {
            return "What was cut is not in the hierarchy any more";
        }

        if (picked is not null && (ReferenceEquals(picked, cut) || Descends(picked, cut) || Descends(cut, picked)))
        {
            return $"{cut.Label} is not pasted beside or under itself, nor anything under it or above it";
        }

        return Refused(cut, new Placement(parent, 0), searched: false);
    }

    /// <summary>
    /// Pastes what was copied or cut after the picked entity's siblings, or last at the top when
    /// nothing is picked: a copy of what was copied, which is picked and named as a copy is where it
    /// lands; or what was cut, moved there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Ctrl+V, or Cmd+V on a Mac, and Paste on a row's menu.</b> What was cut goes beside the
    /// picked entity, last among its siblings, or last at the top when nothing is picked; a copy goes
    /// where what was cut would.
    /// </para>
    /// <para>
    /// <b>Under a parent, it holds the transform it holds; at the top, it stays where it is in the
    /// world.</b> A copy is where what was copied was when it was copied.
    /// </para>
    /// <para>
    /// <b>A copy keeps its name, or is numbered as a duplicate is where the entities beside it
    /// already have it.</b> It is picked when it arrives; what was cut is picked as it moves, and is
    /// let go of. A copy is pasted as often as is asked, each a change of its own that one Ctrl+Z
    /// takes out.
    /// </para>
    /// <para>
    /// <b>Several are one change</b>, each last where it goes in the order it was kept, and every one
    /// is picked. Copies are named beside what is there and the copies named before them.
    /// </para>
    /// <para>
    /// <b>At the top, into the picked entity's scene</b>, or with nothing picked a copy into the scene
    /// the editor makes what it makes in; what was copied may be of a scene closed since, or another
    /// one open. What was cut, with nothing picked, stays in its own.
    /// </para>
    /// </remarks>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool Paste() => PasteAt(asChild: false, keepWorld: false);

    /// <summary>
    /// Pastes what was copied or cut last under the picked entity: holding the transform it holds,
    /// or, with <paramref name="keepWorld"/>, staying where it is in the world.
    /// </summary>
    /// <remarks>
    /// Ctrl+Shift+V, or Cmd+Shift+V on a Mac, pastes as a child with its local transform, and Paste
    /// Special on a row's menu has both: "Paste as Child (Keep Local Transform)" and "Paste as Child
    /// (Keep World Transform)".
    /// </remarks>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool PasteAsChild(bool keepWorld = false) => PasteAt(asChild: true, keepWorld);

    /// <summary>
    /// What a paste goes under: what is picked, or what that is under; and in a document open on its
    /// own, its top element rather than nothing, as a document is shown from its top element.
    /// </summary>
    private ulong PasteParent(EntityViewModel? picked, bool asChild)
    {
        ulong parent = asChild ? picked!.Id : picked?.Parent ?? 0;
        return parent == 0 && _stage is not null && _roots.FirstOrDefault() is { } top ? top.Id : parent;
    }

    private bool PasteAt(bool asChild, bool keepWorld)
    {
        if (WhyNotPasted(asChild) is not null)
        {
            return false;
        }

        EntityViewModel? picked = Picked();
        ulong parent = PasteParent(picked, asChild);
        bool world = asChild ? keepWorld : parent == 0;

        if (parent != 0 && _known.TryGetValue(parent, out EntityViewModel? under))
        {
            under.IsExpanded = true;
        }

        var changes = new List<Change>(_clipboard.Count);

        if (IsCut)
        {
            List<Clipboard> moving = [.. _clipboard.Where(clip => WhyNotMoved(clip, picked, parent) is null)];
            Hold([]);
            Pick([.. moving.Select(clip => clip.Entity)], moving[^1].Entity);

            foreach (Clipboard clip in moving)
            {
                changes.Add(new MoveChange(clip.Entity, new Placement(parent, 0), new MovedFrom()) { KeepWorld = world, Cut = clip.Title, Into = picked?.Scene });
            }

            Changed?.Invoke(ManyChange.Of(changes, "cut and paste"));
            return true;
        }

        HashSet<string> taken = Beside(parent);
        foreach (Clipboard clip in _clipboard)
        {
            string? called = clip.Name is { } name && taken.Contains(name) ? CopyName(name, taken) : clip.Name;
            if (called is not null)
            {
                taken.Add(called);
            }

            changes.Add(new PasteChange(clip.Title, called, parent, world, clip, ++_kept, new CopiedEntity()) { Into = picked?.Scene });
        }

        Changed?.Invoke(ManyChange.Of(changes, "paste"));
        return true;
    }

    /// <summary>
    /// The name <paramref name="row"/>'s entity has, after a name being typed is given, as a click
    /// on the menu gives it: what was typed, for that row.
    /// </summary>
    private string? Given(EntityViewModel row)
    {
        string? name = row.Name;
        if (_renaming is { } renaming)
        {
            string typed = _renameText.Trim();
            if (EndRename(true) && ReferenceEquals(renaming, row))
            {
                name = typed.Length == 0 ? null : typed;
            }
        }

        return name;
    }

    /// <summary>Holds what was copied or cut, or nothing, and says so.</summary>
    private void Hold(IReadOnlyList<Clipboard> clips)
    {
        IReadOnlyList<Clipboard> was = _clipboard;
        _clipboard = clips;
        MarkCut();
        Notify(nameof(Clipboard));
        ClipboardChanged?.Invoke(clips, was);
    }

    /// <summary>Marks what was cut, and what is under it, and nothing else.</summary>
    private void MarkCut()
    {
        HashSet<ulong> cut = IsCut ? [.. _clipboard.Select(clip => clip.Entity)] : [];

        foreach (EntityViewModel each in _known.Values)
        {
            each.IsCut = cut.Count > 0 && (cut.Contains(each.Id) || UnderAny(each, cut));
        }
    }

    /// <summary>
    /// The picked rows on screen, but those under another of them, which go with it: in the order
    /// shown, or with <paramref name="inPickOrder"/> in the order they were picked.
    /// </summary>
    private List<EntityViewModel> PickedRows(bool inPickOrder = false)
    {
        HashSet<ulong> shown = [.. _rows.Where(row => row.IsPicked).Select(row => row.Id)];
        IEnumerable<EntityViewModel> rows = inPickOrder
            ? _picked.Where(shown.Contains).Select(entity => _known[entity])
            : _rows.Where(row => row.IsPicked);

        return [.. rows.Where(row => !UnderAny(row, shown))];
    }

    /// <summary>The one picked row on screen, or null when none is, or more than one.</summary>
    private EntityViewModel? PickedOnScreen()
    {
        EntityViewModel? one = null;
        foreach (EntityViewModel row in _rows)
        {
            if (!row.IsPicked)
            {
                continue;
            }

            if (one is not null)
            {
                return null;
            }

            one = row;
        }

        return one;
    }

    /// <summary>
    /// Why what is picked on screen cannot have done to it what <paramref name="why"/> says of each -
    /// the first that cannot, or that nothing is picked - or null when all of it can.
    /// </summary>
    private string? WhyNotPicked(Func<EntityViewModel, string?> why)
    {
        List<EntityViewModel> rows = PickedRows();
        return rows.Count == 0 ? "Nothing is picked" : rows.Select(why).FirstOrDefault(reason => reason is not null);
    }

    /// <summary>Lets go of every pick that is one of <paramref name="rows"/> or under one of them.</summary>
    private void Unpick(IReadOnlyList<EntityViewModel> rows)
    {
        HashSet<ulong> going = [.. rows.Select(row => row.Id)];
        List<ulong> kept = [.. _picked.Where(entity => !going.Contains(entity) && !(_known.TryGetValue(entity, out EntityViewModel? row) && UnderAny(row, going)))];

        if (kept.Count != _picked.Count)
        {
            Pick(kept, _anchor);
        }
    }

    /// <summary>
    /// What a copy of an entity called <paramref name="name"/> under <paramref name="parent"/> is
    /// called: the name with a number in brackets after it that nothing beside it is called, counting
    /// on from the number the name has already, so a copy of <i>Cube (1)</i> is <i>Cube (2)</i>.
    /// </summary>
    public string CopyName(string name, ulong parent)
    {
        ArgumentNullException.ThrowIfNull(name);
        return CopyName(name, Beside(parent));
    }

    /// <summary>What a copy of an entity called <paramref name="name"/> is called, where <paramref name="taken"/> are the names beside it.</summary>
    private static string CopyName(string name, HashSet<string> taken)
    {
        (string stem, int number) = Numbered(name);

        for (int next = number + 1; ; next++)
        {
            string numbered = $"{stem} ({next.ToString(CultureInfo.InvariantCulture)})";
            if (!taken.Contains(numbered))
            {
                return numbered;
            }
        }
    }

    /// <summary>
    /// <paramref name="name"/> without the number in brackets at its end, and that number; the whole
    /// name and zero for one without.
    /// </summary>
    private static (string Stem, int Number) Numbered(string name)
    {
        if (name.Length > 4 && name[^1] == ')')
        {
            int open = name.LastIndexOf(" (", StringComparison.Ordinal);
            if (open > 0
                && int.TryParse(name.AsSpan(open + 2, name.Length - open - 3), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                && number < int.MaxValue)
            {
                return (name[..open], number);
            }
        }

        return (name, 0);
    }

    /// <summary>The picked entity's row, or null.</summary>
    private EntityViewModel? Picked() =>
        _sticky != 0 && _known.TryGetValue(_sticky, out EntityViewModel? picked) ? picked : null;

    /// <summary><paramref name="name"/>, or it with the first number after it that nothing under <paramref name="parent"/> is called.</summary>
    private string Unique(string name, ulong parent)
    {
        HashSet<string> taken = Beside(parent);

        if (!taken.Contains(name))
        {
            return name;
        }

        for (int number = 1; ; number++)
        {
            string numbered = $"{name} ({number})";
            if (!taken.Contains(numbered))
            {
                return numbered;
            }
        }
    }

    /// <summary>What every entity under <paramref name="parent"/>, or at the top for zero, reads.</summary>
    private HashSet<string> Beside(ulong parent)
    {
        HashSet<string> taken = new(StringComparer.Ordinal);
        foreach (EntityViewModel row in _known.Values)
        {
            if (row.Parent == parent)
            {
                taken.Add(row.Label);
            }
        }

        return taken;
    }

    /// <summary>
    /// The rows shown beside <paramref name="row"/>, in their order: under the same parent, or, with
    /// none, under the same heading.
    /// </summary>
    private List<EntityViewModel> SiblingsOf(EntityViewModel row) =>
        row.Parent != 0 && _children.TryGetValue(row.Parent, out List<EntityViewModel>? siblings) ? siblings
            : _grouped.TryGetValue(GroupOf(row), out List<EntityViewModel>? heading) ? heading
            : _roots;

    /// <summary>
    /// Why <paramref name="dragged"/> cannot go to <paramref name="to"/>, or null when it can; while
    /// the list is searched too, but for a paste of what was cut, where it goes is not a row a
    /// search leaves out.
    /// </summary>
    private string? Refused(EntityViewModel dragged, Placement to, bool searched = true)
    {
        if ((searched ? WhyNotDragged(dragged) : WhyNotCut(dragged)) is string why)
        {
            return why;
        }

        // A document open on its own is shown from its top element: one beside it would be shown by
        // nothing.
        if (to.Parent == 0)
        {
            return _stage is null || dragged.Parent == 0 ? null
                : UiStage ? "A document is shown from its top element, so what is in it goes under that"
                : "A prefab is one entity and what is under it, so what is in it goes under its top one";
        }

        if (!_known.TryGetValue(to.Parent, out EntityViewModel? parent))
        {
            return "Where it would go is not in the hierarchy any more";
        }

        if (ReferenceEquals(parent, dragged) || Descends(parent, dragged))
        {
            return $"{dragged.Label} cannot go under itself, or under anything under it";
        }

        if (parent.IsEngine)
        {
            return $"{parent.Label} is the engine's own, which nothing goes under";
        }

        if (UiStage && parent.Carries.Contains("Text", StringComparer.Ordinal))
        {
            return $"{parent.Label} is text, which holds nothing but its text";
        }

        // Anything may go inside an instance: what the scene adds there is the scene's, written as
        // an addition to the instance. What the prefab supplied stays where it is, which is why
        // dragging it is refused rather than this.
        return null;
    }

    /// <summary>
    /// Whether <paramref name="to"/> is where <paramref name="dragged"/> are already: under its parent,
    /// one after another in their order, right before what they would go before.
    /// </summary>
    private bool Unchanged(IReadOnlyList<EntityViewModel> dragged, Placement to)
    {
        if (dragged.Any(row => row.Parent != to.Parent))
        {
            return false;
        }

        List<EntityViewModel> siblings = SiblingsOf(dragged[0]);
        int first = siblings.IndexOf(dragged[0]);
        for (int at = 0; at < dragged.Count; at++)
        {
            if (first < 0 || first + at >= siblings.Count || !ReferenceEquals(siblings[first + at], dragged[at]))
            {
                return false;
            }
        }

        int after = first + dragged.Count;
        return to.Before == (after < siblings.Count ? siblings[after].Id : 0);
    }

    /// <summary>The root of the instance <paramref name="row"/> is inside, below its root, or null.</summary>
    private EntityViewModel? InInstance(EntityViewModel row)
    {
        EntityViewModel walk = row;
        for (int step = 0; step < _known.Count && walk.Parent != 0; step++)
        {
            if (!_known.TryGetValue(walk.Parent, out EntityViewModel? parent))
            {
                return null;
            }

            if (Carries(parent, "PrefabInstance"))
            {
                return parent;
            }

            walk = parent;
        }

        return null;
    }

    private static bool Carries(EntityViewModel row, string component) =>
        row.Carries.Contains(component, StringComparer.Ordinal);

    /// <summary>Whether <paramref name="row"/> is under <paramref name="ancestor"/>.</summary>
    private bool Descends(EntityViewModel row, EntityViewModel ancestor)
    {
        // Bounded by the number of entities, so a parent chain that somehow looped would stop
        // rather than hang. The engine refuses to build one and a scene file refuses to load one;
        // this is the third place that has to be true and the cheapest place to make sure.
        for (int step = 0; step < _known.Count && row.Parent != 0; step++)
        {
            if (!_known.TryGetValue(row.Parent, out EntityViewModel? parent))
            {
                return false;
            }

            if (ReferenceEquals(parent, ancestor))
            {
                return true;
            }

            row = parent;
        }

        return false;
    }
}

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
