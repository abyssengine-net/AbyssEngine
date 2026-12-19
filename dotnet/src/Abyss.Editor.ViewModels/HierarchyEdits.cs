using System.Globalization;
using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the hierarchy's rows do to the world: dragged under or beside another, Create, Rename,
/// Delete, Replace, Unpack, Duplicate, and Copy, Cut and Paste, each as a change to post and to
/// remember, and why each cannot be done where it cannot.
/// </summary>
public sealed class HierarchyEdits
{
    private readonly HierarchyViewModel _hierarchy;

    internal HierarchyEdits(HierarchyViewModel hierarchy) => _hierarchy = hierarchy;

    private EntityViewModel? _renaming;
    private string _renameText = string.Empty;

    /// <summary>
    /// The last number a deleted entity, or a copy, was kept under; see <see cref="Delete"/>,
    /// <see cref="Duplicate"/>, <see cref="Copy"/> and <see cref="Paste"/>.
    /// </summary>
    private ulong _kept;

    private IReadOnlyList<Clipboard> _clipboard = [];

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

        if (_hierarchy.Searching)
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
    /// <param name="dragged">What a drag carries; see <see cref="HierarchyViewModel.Dragged"/>.</param>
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
            _ when target.IsExpanded && _hierarchy.Children.TryGetValue(target.Id, out List<EntityViewModel>? under) && under.Count > 0 =>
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
                $"{elsewhere.Label} is in {_hierarchy.SceneNamed(elsewhere.Scene)}, and an entity is not moved to another scene by dragging");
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

        if (drop.To.Parent != 0 && _hierarchy.Known.TryGetValue(drop.To.Parent, out EntityViewModel? parent))
        {
            parent.IsExpanded = true;
        }

        _hierarchy.Pick([.. drop.Dragged.Select(row => row.Id)], drop.Dragged[^1].Id);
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
        : _hierarchy.UiStage && row is not null && row.Carries.Contains("Text", StringComparer.Ordinal) ? $"{row.Label} is text, which holds nothing but its text"
        : null;

    /// <summary>
    /// Makes <paramref name="what"/> as the last child of <paramref name="under"/>, or last at the top
    /// level for null.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A menu opened on a row makes a child of it; one opened on empty space, or the + button, makes it
    /// at the top level. A child sits at its parent with the parent's rotation and scale, a light too,
    /// whatever its own rotation. At the top level it goes where the Scene panel looks
    /// (<see cref="MadeAt"/>), unless it was dropped, which gives its own place.
    /// </para>
    /// <para>
    /// A name a sibling already has gets the first free number in brackets: <i>Point Light (1)</i>. The
    /// parent is opened so the new row is on screen; the editor selects the entity when it arrives,
    /// since only the world knows its id.
    /// </para>
    /// </remarks>
    /// <returns>Whether anything was asked of the world: nothing is made under the engine's own.</returns>
    public bool Create(NewEntity what, EntityViewModel? under)
    {
        ArgumentNullException.ThrowIfNull(what);

        // In a model's prefab, looked at, nothing is made.
        if (_hierarchy.ReadOnly)
        {
            return false;
        }

        // In a UI document open on its own, what is made is an element of it: an empty one in place
        // of an empty entity, nothing of a scene's, and under the document's top element when it is
        // made at the top, as a document is shown from its top element.
        if (_hierarchy.UiStage)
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
            under ??= _hierarchy.Roots.FirstOrDefault();
        }

        // In a prefab open on its own, under its top entity, as a prefab is one entity and what is under it.
        if (_hierarchy.Stage is not null && _hierarchy.StageKind == StageKind.Prefab)
        {
            under ??= _hierarchy.Roots.FirstOrDefault();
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
        if (!what.Directed)
        {
            Changed?.Invoke(new CreateChange(what, called, new Placement(parent, 0), new MadeEntity(), at));
            return true;
        }

        // A camera shot, read by the game's Look action, and shown by the scene's 3D cameras, as one
        // undo step: each with no director is given one.
        var made = new CreateChange(what.Looking(LookAction()), called, new Placement(parent, 0), new MadeEntity(), at);
        List<Change> changes = [made];
        changes.AddRange(_hierarchy.Known.Values
            .Where(row => row is { IsEngine: false, IsInterface: false }
                && row.Carries.Contains("Camera3d", StringComparer.Ordinal)
                && !row.Carries.Contains(NewEntity.CameraDirector, StringComparer.Ordinal))
            .OrderBy(row => row.Id)
            .Select(row => new AddComponentChange(row.Id, NewEntity.CameraDirector, new AddedComponents())));
        Changed?.Invoke(changes.Count == 1 ? made : new ManyChange(changes, made.Name));
        return true;
    }

    /// <summary>
    /// Where what a menu makes at the top is put: the editor's to say, as the middle of the Scene
    /// panel's view; the origin until it does.
    /// </summary>
    public Func<Vector3> MadeAt { get; set; } = static () => Vector3.Zero;

    /// <summary>
    /// The input action a camera shot made here is turned by, by its identity: the editor's to say, as
    /// the game's Look action; none until it does.
    /// </summary>
    public Func<ulong> LookAction { get; set; } = static () => 0;

    /// <summary>
    /// Makes <paramref name="what"/> under the entity that is picked, or at the top when none is; of
    /// several picked, under the last.
    /// </summary>
    /// <returns>Whether anything was asked of the world: not under the engine's own.</returns>
    public bool CreateChild(NewEntity what) => Create(what, Picked());




    /// <summary>The row whose new name is being typed where its name was, or null.</summary>
    public EntityViewModel? Renaming
    {
        get => _renaming;
        private set
        {
            if (Assignment.Changed(ref _renaming, value) && value is not null)
            {
                RenameStarted?.Invoke();
            }
        }
    }

    /// <summary>Raised when a row's new name starts to be typed, for the panel to be brought forward.</summary>
    public event Action? RenameStarted;

    /// <summary>What has been typed for the new name so far.</summary>
    public string RenameText
    {
        get => _renameText;
        set => _renameText = value ?? string.Empty;
    }

    /// <summary>
    /// Starts renaming <paramref name="row"/>, or the selected row on screen, from its name (empty for
    /// an unnamed entity).
    /// </summary>
    /// <remarks>
    /// F2 (Enter on a Mac) or Rename in a row's menu; an entity made here is renamed as it arrives.
    /// Only a row on screen can be renamed, since a hidden one has nowhere to type, and with no
    /// <paramref name="row"/> only while exactly one selected row is on screen. A given row that is not
    /// selected becomes the only selection. During a search, a row renamed out of the results leaves
    /// the list and stays selected.
    /// </remarks>
    /// <returns>Whether a name is being typed now.</returns>
    /// <seealso cref="WhyNotRenamed"/>
    public bool BeginRename(EntityViewModel? row = null)
    {
        row ??= PickedOnScreen();
        if (row is null || !_hierarchy.Entities.Contains(row))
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
            _hierarchy.Selected = row;
        }
        RenameText = row.Name ?? string.Empty;
        Renaming = row;
        _hierarchy.Scroll(row);
        return true;
    }

    /// <summary>
    /// Why <see cref="BeginRename"/> with no row renames nothing, or null when it renames the picked
    /// row: one row at a time, and only one on screen.
    /// </summary>
    public string? WhyNotRenamed() =>
        PickedOnScreen() is not null ? null
        : _hierarchy.Entities.Any(row => row.IsPicked) ? "Several are picked, and one is renamed at a time"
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
        if (_hierarchy.ReadOnly || replacing.Count == 0 || replacing.Any(each => WhyNotReplaced(each.Row) is not null))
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
    /// Deletes <paramref name="row"/>'s entity, or the selected rows' on screen, with everything under
    /// them, as one undo step.
    /// </summary>
    /// <remarks>
    /// Delete (Cmd+Backspace on a Mac) or Delete in a row's menu. It asks nothing, since Ctrl+Z puts it
    /// back. A deleted selection is cleared at once, not when a capture stops listing it. Nothing is
    /// deleted when one of several cannot be.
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
        Changed?.Invoke(Deleting([.. rows.Select(each => (each.Id, each.Label))]));
        return true;
    }

    /// <summary>
    /// The change that deletes <paramref name="entities"/>, each by its id and what a menu calls it, as one step
    /// that undo puts back: what Delete does to rows, for one who names entities by id - an AI agent - and
    /// checks them by its own rules. Nothing is asked of the world until the change is done.
    /// </summary>
    public Change Deleting(IReadOnlyList<(ulong Entity, string Title)> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentOutOfRangeException.ThrowIfZero(entities.Count);
        return ManyChange.Of([.. entities.Select(each => new DeleteChange(each.Entity, each.Title, ++_kept, new DeletedEntity()))], "delete");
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
    private EntityViewModel? Unpacks(EntityViewModel row) => HierarchyViewModel.Carries(row, "PrefabInstance") ? row : InInstance(row);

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
    /// Duplicates <paramref name="row"/>'s entity, or the selected rows' on screen, with everything
    /// under them, as one undo step; the copies are selected.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ctrl+D (Cmd+D on a Mac) or Duplicate in a row's menu. A copy has the same components and parent
    /// and goes right after its original; the copies of several under one parent go after the last of
    /// them, in order (<see cref="DuplicateChange.Before"/>). The editor selects them once they exist.
    /// </para>
    /// <para>
    /// A copy's name counts on from its number in brackets (<see cref="CopyName(string, ulong)"/>),
    /// unique among its siblings and the copies named before it. The entities under it keep their
    /// names, and an unnamed entity's copy has no name.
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
    /// Copies <paramref name="row"/>'s entity, or the selected rows' on screen, with everything under
    /// them, as they are now, to paste any number of times.
    /// </summary>
    /// <remarks>
    /// Ctrl+C (Cmd+C on a Mac) or Copy in a row's menu. It replaces what was copied or cut before and
    /// commits a name being typed first. It changes nothing in the world, so there is nothing to undo.
    /// Several are kept in display order, which a paste keeps, without the rows under another copied
    /// row, which come with it.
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
    /// the engine's own, the game's interface, and what a prefab put in an instance - since a paste
    /// moves what was cut.
    /// </summary>
    public string? WhyNotCut(EntityViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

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

    /// <summary>Why what is picked on screen cannot be cut, or null when it can; see <see cref="WhyNotCut(EntityViewModel)"/>.</summary>
    public string? WhyNotCut() => WhyNotPicked(WhyNotCut);

    /// <summary>
    /// Cuts <paramref name="row"/>'s entity, or the selected rows' on screen, with everything under
    /// them: they stay where they are, marked, until the next paste moves them.
    /// </summary>
    /// <remarks>
    /// Ctrl+X (Cmd+X on a Mac) or Cut in a row's menu. It replaces what was copied and commits a name
    /// being typed first. Escape, Copy, Duplicate and the paste that moves them clear the cut. Several
    /// are kept in selection order, without the rows under another cut row, which go with it.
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
    /// Why Paste cannot paste after the selected entity's siblings (or last at the top level with
    /// nothing selected), or with <paramref name="asChild"/> as the selected entity's last child; null
    /// when it can.
    /// </summary>
    /// <remarks>
    /// A copy goes wherever an entity can be made. A cut entity goes wherever it could be dragged: not
    /// beside or under itself, or anything under or above it. Of several cut, those that cannot go stay
    /// and the rest move; only when none can go is the first one's reason returned.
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
            return parent != 0 && _hierarchy.Known.TryGetValue(parent, out EntityViewModel? under) ? WhyNotMadeUnder(under) : null;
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
        if (!_hierarchy.Known.TryGetValue(clip.Entity, out EntityViewModel? cut))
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
    /// Pastes after the selected entity's siblings, or last at the top level with nothing selected: a
    /// copy of what was copied, or what was cut, moved there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ctrl+V (Cmd+V on a Mac) or Paste in a row's menu. Under a parent an entity keeps its local
    /// transform; at the top level it keeps its place in the world. A copy is placed where the original
    /// was when it was copied.
    /// </para>
    /// <para>
    /// A copy keeps its name unless a sibling has it, then it is numbered as for Duplicate. Each paste
    /// of a copy is its own undo step, and pasting several is one. Everything pasted is selected, and a
    /// cut is cleared once it has moved.
    /// </para>
    /// <para>
    /// At the top level a paste goes into the selected entity's scene. With nothing selected, a copy
    /// goes into the scene the editor makes new entities in, since the original's scene may be closed,
    /// and a cut entity stays in its own scene.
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
        return parent == 0 && _hierarchy.Stage is not null && _hierarchy.Roots.FirstOrDefault() is { } top ? top.Id : parent;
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

        if (parent != 0 && _hierarchy.Known.TryGetValue(parent, out EntityViewModel? under))
        {
            under.IsExpanded = true;
        }

        var changes = new List<Change>(_clipboard.Count);

        if (IsCut)
        {
            List<Clipboard> moving = [.. _clipboard.Where(clip => WhyNotMoved(clip, picked, parent) is null)];
            Hold([]);
            _hierarchy.Pick([.. moving.Select(clip => clip.Entity)], moving[^1].Entity);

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
        ClipboardChanged?.Invoke(clips, was);
    }

    /// <summary>Marks what was cut, and what is under it, and nothing else.</summary>
    private void MarkCut()
    {
        HashSet<ulong> cut = IsCut ? [.. _clipboard.Select(clip => clip.Entity)] : [];

        foreach (EntityViewModel each in _hierarchy.Known.Values)
        {
            each.IsCut = cut.Count > 0 && (cut.Contains(each.Id) || _hierarchy.UnderAny(each, cut));
        }
    }

    /// <summary>
    /// The picked rows on screen, but those under another of them, which go with it: in the order
    /// shown, or with <paramref name="inPickOrder"/> in the order they were picked.
    /// </summary>
    private List<EntityViewModel> PickedRows(bool inPickOrder = false)
    {
        HashSet<ulong> shown = [.. _hierarchy.Entities.Where(row => row.IsPicked).Select(row => row.Id)];
        IEnumerable<EntityViewModel> rows = inPickOrder
            ? _hierarchy.PickedIds.Where(shown.Contains).Select(entity => _hierarchy.Known[entity])
            : _hierarchy.Entities.Where(row => row.IsPicked);

        return [.. rows.Where(row => !_hierarchy.UnderAny(row, shown))];
    }

    /// <summary>The one picked row on screen, or null when none is, or more than one.</summary>
    private EntityViewModel? PickedOnScreen()
    {
        EntityViewModel? one = null;
        foreach (EntityViewModel row in _hierarchy.Entities)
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
        List<ulong> kept = [.. _hierarchy.PickedIds.Where(entity => !going.Contains(entity) && !(_hierarchy.Known.TryGetValue(entity, out EntityViewModel? row) && _hierarchy.UnderAny(row, going)))];

        if (kept.Count != _hierarchy.PickedIds.Count)
        {
            _hierarchy.Pick(kept, _hierarchy.Anchor);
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
        _hierarchy.Sticky != 0 && _hierarchy.Known.TryGetValue(_hierarchy.Sticky, out EntityViewModel? picked) ? picked : null;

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
        foreach (EntityViewModel row in _hierarchy.Known.Values)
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
        row.Parent != 0 && _hierarchy.Children.TryGetValue(row.Parent, out List<EntityViewModel>? siblings) ? siblings
            : _hierarchy.Grouped.TryGetValue(_hierarchy.GroupOf(row), out List<EntityViewModel>? heading) ? heading
            : _hierarchy.Roots;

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
            return _hierarchy.Stage is null || dragged.Parent == 0 ? null
                : _hierarchy.UiStage ? "A document is shown from its top element, so what is in it goes under that"
                : "A prefab is one entity and what is under it, so what is in it goes under its top one";
        }

        if (!_hierarchy.Known.TryGetValue(to.Parent, out EntityViewModel? parent))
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

        if (_hierarchy.UiStage && parent.Carries.Contains("Text", StringComparer.Ordinal))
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
        for (int step = 0; step < _hierarchy.Known.Count && walk.Parent != 0; step++)
        {
            if (!_hierarchy.Known.TryGetValue(walk.Parent, out EntityViewModel? parent))
            {
                return null;
            }

            if (HierarchyViewModel.Carries(parent, "PrefabInstance"))
            {
                return parent;
            }

            walk = parent;
        }

        return null;
    }


    /// <summary>Whether <paramref name="row"/> is under <paramref name="ancestor"/>.</summary>
    private bool Descends(EntityViewModel row, EntityViewModel ancestor)
    {
        // Bounded by the number of entities, so a parent chain that somehow looped would stop
        // rather than hang. The engine refuses to build one and a scene file refuses to load one;
        // this is the third place that has to be true and the cheapest place to make sure.
        for (int step = 0; step < _hierarchy.Known.Count && row.Parent != 0; step++)
        {
            if (!_hierarchy.Known.TryGetValue(row.Parent, out EntityViewModel? parent))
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

    /// <summary>
    /// After the rows are built again: a rename of a row no longer there let go of, with nothing
    /// given, and a cut of what has gone forgotten, since nothing despawned can be moved; what is
    /// still cut marked again.
    /// </summary>
    internal void Refreshed()
    {
        // And a rename, with nothing given, of a row that is no longer there.
        if (_renaming is { } renaming && _hierarchy.RowOf(renaming.Id) is null)
        {
            Renaming = null;
        }

        // And a cut, of what has gone, since nothing despawned since can be moved: a copy is kept,
        // and is still pasted.
        if (IsCut && _clipboard.All(cut => _hierarchy.RowOf(cut.Entity) is null))
        {
            Hold([]);
        }
        else
        {
            MarkCut();
        }
    }
}
