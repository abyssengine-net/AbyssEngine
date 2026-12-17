using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The world's entities as a tree of rows, and which of them are selected.
/// </summary>
/// <remarks>
/// <para>
/// Several entities can be selected. The last one selected is the active one: the one the
/// Inspector shows, a new child goes under and a paste goes beside. An edit to a selection is one
/// undo step, and an entity under another selected one goes with it.
/// </para>
/// <para>
/// The rows are the visible ones in depth-first order, each with its depth, so the panel draws only
/// what is on screen and a collapsed subtree costs nothing. A refresh splices them in place and
/// keeps one <see cref="EntityViewModel"/> per entity while it exists, so the selection and open
/// subtrees stay with their entities.
/// </para>
/// <para>
/// A capture lags a frame or two behind the clicks, so a refresh never changes the selection except
/// to drop rows that left the list.
/// </para>
/// <para>
/// The engine's own entities (those Bevy's markers name) are hidden by default, and the header
/// counts them. A search shows the matches with their ancestors opened, without writing
/// <see cref="EntityViewModel.IsExpanded"/>, so clearing it restores the tree. It matches
/// components too; see <see cref="EntityQuery"/>.
/// </para>
/// </remarks>
public sealed class HierarchyViewModel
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

    /// <summary>Creates an empty hierarchy.</summary>
    public HierarchyViewModel()
    {
        Entities = new ReadOnlyObservableCollection<EntityViewModel>(_rows);
        ExpandEverything = new RelayCommand(() => ExpandAll(true));
        CollapseEverything = new RelayCommand(() => ExpandAll(false));
        ClearSearch = new RelayCommand(() => Search = string.Empty);
        Edits = new HierarchyEdits(this);
    }

    /// <summary>What the rows do to the world: drags, Create, Rename, Delete, Duplicate, Copy, Cut and Paste.</summary>
    public HierarchyEdits Edits { get; }

    /// <summary>What the edits read of the rows: each entity's row, by its id.</summary>
    internal IReadOnlyDictionary<ulong, EntityViewModel> Known => _known;

    /// <summary>Each entity's rows under it, by its id.</summary>
    internal IReadOnlyDictionary<ulong, List<EntityViewModel>> Children => _children;

    /// <summary>The rows at the top, under no other.</summary>
    internal List<EntityViewModel> Roots => _roots;

    /// <summary>The rows of each scene's heading, by the scene.</summary>
    internal IReadOnlyDictionary<ulong, List<EntityViewModel>> Grouped => _grouped;

    /// <summary>The row clicked last, which a Shift+click picks from.</summary>
    internal ulong Anchor => _anchor;

    /// <summary>What the selection means while a search hides its row.</summary>
    internal ulong Sticky => _sticky;

    /// <summary>The first entity with nothing over it in the last capture - a prefab's open on its own, its top one - or null where none is.</summary>
    public EntityViewModel? FirstRoot => _roots.FirstOrDefault();

    internal static bool Carries(EntityViewModel row, string component) =>
        row.Carries.Contains(component, StringComparer.Ordinal);

    /// <summary>The row of the entity <paramref name="id"/> in the last capture, listed or not; null for none.</summary>
    public EntityViewModel? RowOf(ulong id) => _known.GetValueOrDefault(id);

    /// <summary>The rows under the entity <paramref name="id"/>, in their order; none for one with nothing under it.</summary>
    public IReadOnlyList<EntityViewModel> ChildrenOf(ulong id) =>
        _children.TryGetValue(id, out List<EntityViewModel>? under) ? under : [];

    /// <summary>Opens every row that has children.</summary>
    public RelayCommand ExpandEverything { get; }

    /// <summary>Closes every row that has children.</summary>
    public RelayCommand CollapseEverything { get; }

    /// <summary>Empties the search box.</summary>
    public RelayCommand ClearSearch { get; }

    /// <summary>
    /// Raised when what is picked changes, with the last picked entity's id, or zero for none;
    /// <see cref="PickedIds"/> has all of them.
    /// </summary>
    public event Action<ulong>? SelectionChanged;

    /// <summary>Asks whoever is drawing the list to bring a row into view.</summary>
    /// <remarks>
    /// Which rows exist and which is picked are decided here; where the list is scrolled to is the
    /// panel's to know, so this says which row and the panel scrolls, as the inspector does for focus.
    /// </remarks>
    public event Action<EntityViewModel>? ScrollTo;

    /// <summary>Asks for <paramref name="row"/> to be scrolled to; see <see cref="ScrollTo"/>.</summary>
    internal void Scroll(EntityViewModel row) => ScrollTo?.Invoke(row);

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
    /// The scene headings in order, each shown before the row at its
    /// <see cref="SceneHeadingViewModel.At"/>, then one for the entities in no scene, if there are
    /// any. Empty in a world with no scene.
    /// </summary>
    /// <remarks>
    /// Every scene has a heading, an empty one too, in the order the scenes were made; during a search
    /// only the scenes with a listed row do. The entities in no scene are those a game spawned outside
    /// one, which no unload removes, and the engine's own when they are shown.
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
                _selected = value;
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
    /// Selects what a click on <paramref name="row"/> selects: the row alone; with
    /// <paramref name="toggle"/>, the selection with the row added or removed; with
    /// <paramref name="range"/>, the selection plus the rows from the anchor to this one.
    /// </summary>
    /// <remarks>
    /// Unlike Explorer, Shift+click adds to the selection instead of replacing it, and Shift wins over
    /// Ctrl. Every click, Shift+click included, makes the row the anchor the next Shift+click starts
    /// from; the last row it selects becomes the active one.
    /// </remarks>
    /// <param name="row">The row clicked.</param>
    /// <param name="toggle">Whether Ctrl (Cmd on a Mac) was held.</param>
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
    /// The rows a drag starting on <paramref name="row"/> carries, in display order: the selection if
    /// the row is in it, otherwise what a click on the row would select. A row under another carried
    /// row is left out, since it moves with that one. The selection does not change until the drop.
    /// </summary>
    /// <remarks>
    /// A press on a selected row keeps the selection for the drag and selects on release if nothing
    /// was dragged. With Ctrl held, the row is carried too.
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
    /// Selects the row above the anchor; with <paramref name="range"/>, extends the selection to it as
    /// one run.
    /// </summary>
    /// <remarks>
    /// The arrow keys move from the anchor, or from above the first row when the anchor is not listed,
    /// and set it as a click does. They stop at the first and last rows and scroll the row reached into
    /// view (<see cref="KeepInView"/>). Unlike Shift+click, a range by arrow key does not add to rows
    /// selected apart; see <see cref="Picking"/>.
    /// </remarks>
    /// <param name="range">Whether Shift or Ctrl (Cmd on a Mac) was held.</param>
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
    /// What Enter in the search box does: picks the first row the search matched, past the rows shown
    /// only as the way to it, and brings it into view, leaving the search as it is, so the other matches
    /// stay on show. With no search, or nothing matched, it does nothing.
    /// </summary>
    public void PickFirstMatch()
    {
        if (!Searching)
        {
            return;
        }

        foreach (EntityViewModel row in _rows)
        {
            if (_matches.Contains(row.Id))
            {
                Pick([row.Id], row.Id);
                KeepInView?.Invoke(row);
                return;
            }
        }
    }

    /// <summary>
    /// Selects what a click in the Scene panel selects from <paramref name="under"/>, the entities
    /// under the pointer: the topmost on the first click, then each one below it on further clicks at
    /// the same spot. With <paramref name="add"/> it is added, or removed if it is the active entity;
    /// with <paramref name="toggle"/> it is removed if it or its prefab instance is selected, and
    /// added otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An entity in a prefab instance is selected as the instance's outermost root first, and as itself
    /// on the next click; further clicks go down the list and wrap to the top. A root that is itself
    /// the topmost is selected once, not twice. Shift and Ctrl act on the instance, or on the entity
    /// itself when the active entity is in that instance. A click on nothing clears the selection
    /// unless Shift or Ctrl is held.
    /// </para>
    /// <para>
    /// The selection is revealed and scrolled to in the hierarchy. Entities the hierarchy does not
    /// list, such as the engine's own while they are hidden, cannot be selected.
    /// </para>
    /// </remarks>
    /// <param name="under">The entities under the pointer, topmost first.</param>
    /// <param name="add">Whether Shift was held.</param>
    /// <param name="toggle">Whether Ctrl (Cmd on a Mac) was held.</param>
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
    /// Selects what a rectangle dragged in the Scene panel selects: the entities seen in it,
    /// <paramref name="seen"/>, combined with the selection at the press, <paramref name="before"/>,
    /// as <paramref name="how"/> says. The entity active at the press stays active while it is
    /// selected.
    /// </summary>
    /// <remarks>
    /// Called again each time the rectangle changes, always from <paramref name="before"/>. An entity
    /// in a prefab instance counts as the instance's outermost root, as for a first click; removing the
    /// instance removes the entity too if it was selected itself. Entities the hierarchy does not list
    /// cannot be selected. The result is revealed in the hierarchy in its order, and the active entity
    /// is scrolled to when it changes.
    /// </remarks>
    /// <param name="before">The selection when the rectangle was pressed, in its order.</param>
    /// <param name="seen">The entities seen in the rectangle, in any order.</param>
    /// <param name="how">How the rectangle combines them.</param>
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
    /// one (see <see cref="HierarchyEdits.WhyNotMadeUnder"/>), so the root is the highest entity above it that is an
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
    internal void Pick(IReadOnlyList<ulong> picks, ulong anchor)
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
        _selected = shown;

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

        SelectionChanged?.Invoke(_sticky);
    }

    /// <summary>Whether <paramref name="row"/> is under any of <paramref name="entities"/>.</summary>
    internal bool UnderAny(EntityViewModel row, HashSet<ulong> entities)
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
        private set => _total = value;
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
            if (Assignment.Changed(ref _showEngineEntities, value))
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
            if (Assignment.Changed(ref _showInterface, value))
            {
                Rebuild();
                ShowInterfaceChanged?.Invoke();
            }
        }
    }

    /// <summary>Raised when <see cref="ShowInterface"/> changes, for the game's interface to be listed or let go of.</summary>
    public event Action? ShowInterfaceChanged;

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
            if (!Assignment.Changed(ref _search, value ?? string.Empty))
            {
                return;
            }

            _query = EntityQuery.Parse(_search);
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
    internal bool UiStage => _stage is not null && StageKind == StageKind.UiDocument;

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

    /// <summary>Shows an entity's row, selects it and scrolls to it.</summary>
    /// <remarks>
    /// For selections made outside the list (the Scene panel, a reference, a search result), whose row
    /// may be hidden. It opens the ancestors, clears a search that hides the row, and shows the
    /// engine's own entities if the row is one of them, so the selection is never invisible. A search
    /// that lists the row is kept, so undoing a rename keeps a search that was showing it.
    /// </remarks>
    /// <param name="entity">The packed entity id.</param>
    /// <returns>
    /// <see langword="false"/> if no row is held for the entity: it was not in the last capture
    /// (despawned, or past the page the list shows).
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
            }

            // Asked before the engine's entities are switched on: a row of theirs is not listed
            // while they are off, so a search is emptied for it, and switching them on changes
            // nothing about that.
            if (_search.Length > 0 && !_listed.Contains(row.Id))
            {
                _search = string.Empty;
                _query = EntityQuery.None;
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

        Edits.Refreshed();

        if (SelectedId != before || _picked.Count != picked)
        {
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
    internal ulong GroupOf(EntityViewModel row) =>
        row.IsInterface ? SceneHeadingViewModel.InterfaceScene.Value
        : _headings.ContainsKey(row.Scene.Value) ? row.Scene.Value
        : 0;

    /// <summary>What a scene is called, as its heading reads; <c>no scene</c> for none.</summary>
    internal string SceneNamed(SceneId scene) =>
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

}

