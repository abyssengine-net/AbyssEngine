using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// More than one entity picked in the hierarchy, by Ctrl+click and Shift+click, and what is picked
/// moved, cut, copied, pasted, duplicated and deleted together, as one change.
/// </summary>
public sealed class HierarchyPickTests
{
    private static readonly string[] Instanced = ["PrefabInstance", "Transform"];

    /// <summary>What a prefab supplied inside an instance carries, as a load puts it on.</summary>
    private static readonly string[] Supplied = ["PrefabPart", "Transform"];

    /// <summary>
    /// Camera, Light, Cube, Cube (1), Floor, Sphere and Capsule with nothing above them, and Sphere
    /// Light under Sphere: eight rows, numbered as they are shown.
    /// </summary>
    private static HierarchyViewModel Scene()
    {
        var tree = new HierarchyViewModel();
        tree.Apply(Snapshots.Of(1, Entities()));
        return tree;
    }

    private static List<EntitySnapshot> Entities() =>
    [
        Snapshots.Named(1, "Camera"),
        Snapshots.Named(2, "Light"),
        Snapshots.Named(3, "Cube"),
        Snapshots.Named(4, "Cube (1)"),
        Snapshots.Named(5, "Floor"),
        Snapshots.Named(6, "Sphere"),
        Snapshots.Child(7, 6, "Sphere Light"),
        Snapshots.Named(8, "Capsule"),
    ];

    private static EntityViewModel Row(HierarchyViewModel tree, ulong id) =>
        tree.Entities.Single(row => row.Id == id);

    /// <summary>The rows highlighted as picked, in the order shown.</summary>
    private static ulong[] Highlighted(HierarchyViewModel tree) =>
        [.. tree.Entities.Where(row => row.IsPicked).Select(row => row.Id)];

    /// <summary>
    /// Entities made again as others - an instance built again of its prefab - stay picked, in the
    /// place they were picked, and a row that was shut stays shut, once a capture has them; a
    /// capture taken before they were made again changes neither.
    /// </summary>
    [Fact]
    public void WhatIsMadeAgainStaysPickedAndShut()
    {
        HierarchyViewModel tree = Scene();
        Row(tree, 6).IsExpanded = false;
        tree.Click(Row(tree, 6));
        tree.Click(Row(tree, 3), toggle: true);
        tree.Click(Row(tree, 6), toggle: true);
        tree.Click(Row(tree, 6), toggle: true);
        Assert.Equal([3UL, 6UL], tree.PickedIds);

        var said = new List<ulong>();
        tree.SelectionChanged += said.Add;
        tree.Remade([(6, 16), (7, 17)]);
        tree.Apply(Snapshots.Of(2, Entities()));
        Assert.Equal([3UL, 6UL], tree.PickedIds);

        List<EntitySnapshot> again = [.. Entities().Where(entity => entity.Id is not (6 or 7))];
        again.Add(Snapshots.Named(16, "Sphere"));
        again.Add(Snapshots.Child(17, 16, "Sphere Light"));
        tree.Apply(Snapshots.Of(3, again));

        Assert.Equal([3UL, 16UL], tree.PickedIds);
        Assert.Equal(16UL, tree.SelectedId);
        Assert.False(Row(tree, 16).IsExpanded);
        Assert.True(Row(tree, 16).IsPicked);
        Assert.Equal([16UL], said);
    }

    /// <summary>
    /// A click picks a row alone; Ctrl+click adds one, or takes it away when it is picked; the last
    /// picked is the one looked at, and every picked row is highlighted. Each change is said once,
    /// and a click that changes nothing says nothing.
    /// </summary>
    [Fact]
    public void ACtrlClickAddsARowAndTakesItAway()
    {
        HierarchyViewModel tree = Scene();
        var said = new List<ulong>();
        tree.SelectionChanged += said.Add;

        tree.Click(Row(tree, 2));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Click(Row(tree, 3), toggle: true);

        Assert.Equal([2UL, 5UL, 3UL], tree.PickedIds);
        Assert.Equal(3UL, tree.SelectedId);
        Assert.Same(Row(tree, 3), tree.Selected);
        Assert.Equal([2UL, 3UL, 5UL], Highlighted(tree));

        tree.Click(Row(tree, 3), toggle: true);
        Assert.Equal([2UL, 5UL], tree.PickedIds);
        Assert.Equal(5UL, tree.SelectedId);
        Assert.False(Row(tree, 3).IsPicked);

        tree.Click(Row(tree, 4));
        Assert.Equal([4UL], tree.PickedIds);
        Assert.Equal([4UL], Highlighted(tree));
        Assert.Equal([2UL, 5UL, 3UL, 5UL, 4UL], said);

        tree.Click(Row(tree, 4));
        Assert.Equal(5, said.Count);

        tree.Deselect();
        Assert.Empty(tree.PickedIds);
        Assert.Empty(Highlighted(tree));
        Assert.Equal((0UL, (EntityViewModel?)null), (tree.SelectedId, tree.Selected));
        Assert.Equal(0UL, said[^1]);
    }

    /// <summary>
    /// A Shift+click picks what is between: from what is picked towards the row clicked, starting
    /// again from the row clicked last; back towards it, what is between; and, with rows picked
    /// apart, it adds to them rather than starting again, gaps and all.
    /// </summary>
    [Fact]
    public void AShiftClickPicksWhatIsBetween()
    {
        HierarchyViewModel tree = Scene();

        // With nothing picked, the row alone.
        tree.Click(Row(tree, 4), range: true);
        Assert.Equal([4UL], tree.PickedIds);

        tree.Click(Row(tree, 2));
        tree.Click(Row(tree, 5), range: true);
        Assert.Equal([2UL, 3UL, 4UL, 5UL], tree.PickedIds);
        Assert.Equal(5UL, tree.SelectedId);

        // Back towards where it began: from the first to the row clicked. The row clicked last
        // again changes nothing.
        tree.Click(Row(tree, 3), range: true);
        Assert.Equal([2UL, 3UL], tree.PickedIds);
        tree.Click(Row(tree, 3), range: true);
        Assert.Equal([2UL, 3UL], tree.PickedIds);

        // Below two picked apart: what is after the last, added.
        tree.Click(Row(tree, 1));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Click(Row(tree, 8), range: true);
        Assert.Equal([1UL, 5UL, 6UL, 7UL, 8UL], tree.PickedIds);

        // Between two picked apart, towards the first from the row clicked last: from it to the last,
        // added, and the last of those looked at.
        tree.Click(Row(tree, 1));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Click(Row(tree, 3), range: true);
        Assert.Equal([1UL, 5UL, 3UL, 4UL], tree.PickedIds);
        Assert.Equal(4UL, tree.SelectedId);

        // And the other way, from the first towards it.
        tree.Click(Row(tree, 5));
        tree.Click(Row(tree, 1), toggle: true);
        tree.Click(Row(tree, 3), range: true);
        Assert.Equal([5UL, 1UL, 2UL, 3UL], tree.PickedIds);

        // Above two picked apart: what is before the first, added.
        tree.Click(Row(tree, 3));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Click(Row(tree, 1), range: true);
        Assert.Equal([3UL, 5UL, 1UL, 2UL], tree.PickedIds);

        // Shift wins over Ctrl: the range takes the place of the toggle.
        tree.Click(Row(tree, 2));
        tree.Click(Row(tree, 4), toggle: true, range: true);
        Assert.Equal([2UL, 3UL, 4UL], tree.PickedIds);
    }

    /// <summary>
    /// A right-click on a picked row keeps what is picked, for its menu; a drag begun on one carries
    /// all of it, in the order shown, and nothing under another of it; a release with no drag picks
    /// that row alone. On a row not picked, both take it alone - or, with Ctrl, with the rest - and a
    /// drag changes nothing picked until it is let go of.
    /// </summary>
    [Fact]
    public void APressOnAPickedRowKeepsThePicksForItsMenuAndADrag()
    {
        HierarchyViewModel tree = Scene();

        tree.Click(Row(tree, 5));
        tree.Click(Row(tree, 3), toggle: true);
        tree.Press(Row(tree, 5));
        Assert.Equal([5UL, 3UL], tree.PickedIds);
        tree.Press(Row(tree, 5), toggle: true);
        Assert.Equal([5UL, 3UL], tree.PickedIds);

        Assert.Equal([Row(tree, 3), Row(tree, 5)], tree.Dragged(Row(tree, 5)));
        Assert.Equal([Row(tree, 1)], tree.Dragged(Row(tree, 1)));
        Assert.Equal([Row(tree, 1), Row(tree, 3), Row(tree, 5)], tree.Dragged(Row(tree, 1), toggle: true));
        Assert.Equal([5UL, 3UL], tree.PickedIds);

        tree.Click(Row(tree, 3));
        Assert.Equal([3UL], tree.PickedIds);

        tree.Press(Row(tree, 8));
        Assert.Equal([8UL], tree.PickedIds);

        // What is under another of them goes with it.
        tree.Click(Row(tree, 7));
        tree.Click(Row(tree, 6), toggle: true);
        Assert.Equal([Row(tree, 6)], tree.Dragged(Row(tree, 7)));

        // A Shift+drag from the row clicked last, with nothing picked, carries that row.
        tree.Click(Row(tree, 2));
        tree.Click(Row(tree, 2), toggle: true);
        Assert.Empty(tree.PickedIds);
        Assert.Equal([Row(tree, 2)], tree.Dragged(Row(tree, 2), range: true));
    }

    /// <summary>Select All picks every row shown, the last looked at: while searched, what the search shows.</summary>
    [Fact]
    public void SelectAllPicksEveryRowShown()
    {
        HierarchyViewModel tree = Scene();

        tree.PickAll();
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL, 6UL, 7UL, 8UL], tree.PickedIds);
        Assert.Equal(8UL, tree.SelectedId);

        tree.Search = "Cube";
        tree.PickAll();
        Assert.Equal([3UL, 4UL], tree.PickedIds);
    }

    /// <summary>
    /// A rename is of one row: with two picked on screen F2 renames nothing, saying why, and with one
    /// picked on screen, that one, the rest still picked.
    /// </summary>
    [Fact]
    public void OnlyOnePickedRowIsRenamed()
    {
        HierarchyViewModel tree = Scene();
        Assert.Contains("Nothing picked", tree.Edits.WhyNotRenamed(), StringComparison.Ordinal);

        tree.Click(Row(tree, 3));
        tree.Click(Row(tree, 5), toggle: true);
        Assert.Contains("one is renamed at a time", tree.Edits.WhyNotRenamed(), StringComparison.Ordinal);
        Assert.False(tree.Edits.BeginRename());
        Assert.Null(tree.Edits.Renaming);

        tree.Search = "Floor";
        Assert.Null(tree.Edits.WhyNotRenamed());
        Assert.True(tree.Edits.BeginRename());
        Assert.Equal(5UL, tree.Edits.Renaming?.Id);
        Assert.Equal([3UL, 5UL], tree.PickedIds);
        tree.Edits.EndRename(false);

        tree.Search = "Camera";
        Assert.Contains("Nothing picked is on screen", tree.Edits.WhyNotRenamed(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Closing a row picks it in place of what was picked under it; an entity that goes leaves what
    /// is picked, and the one looked at is the last left, said as it goes.
    /// </summary>
    [Fact]
    public void PicksGoWithTheirEntitiesAndUnderAClosedRow()
    {
        HierarchyViewModel tree = Scene();
        var said = new List<ulong>();

        tree.Click(Row(tree, 2));
        tree.Click(Row(tree, 7), toggle: true);
        Row(tree, 6).IsExpanded = false;
        Assert.Equal([2UL, 6UL], tree.PickedIds);

        tree.Click(Row(tree, 2));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Click(Row(tree, 3), toggle: true);
        tree.SelectionChanged += said.Add;

        List<EntitySnapshot> left = Entities();
        left.RemoveAll(entity => entity.Id == 3);
        tree.Apply(Snapshots.Of(2, left));
        Assert.Equal([2UL, 5UL], tree.PickedIds);
        Assert.Equal(5UL, tree.SelectedId);

        left.RemoveAll(entity => entity.Id == 2);
        tree.Apply(Snapshots.Of(3, left));
        Assert.Equal([5UL], tree.PickedIds);
        Assert.Equal([5UL, 5UL], said);
    }

    /// <summary>
    /// What is picked is deleted as one change, the top of it only - what is under a picked entity
    /// goes with it - and let go of; nothing of it is deleted when one of it cannot be, which says
    /// why.
    /// </summary>
    [Fact]
    public void SeveralDeletedAreOneChange()
    {
        HierarchyViewModel tree = Scene();
        var changes = new List<Change>();
        tree.Edits.Changed += changes.Add;

        tree.Click(Row(tree, 7));
        tree.Click(Row(tree, 3), toggle: true);
        tree.Click(Row(tree, 6), toggle: true);
        tree.Click(Row(tree, 1), toggle: true);
        Assert.True(tree.Edits.Delete());

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("delete 3 entities", many.Name);
        Assert.Equal([1UL, 3UL, 6UL], many.Changes.Cast<DeleteChange>().Select(change => change.Entity));
        Assert.Equal(3, many.Changes.Cast<DeleteChange>().Select(change => change.Token).Distinct().Count());
        Assert.Empty(tree.PickedIds);

        tree.ShowEngineEntities = true;
        List<EntitySnapshot> more = [.. Entities(), Snapshots.Engine(9), Snapshots.Carrying(10, "Lamp", Instanced), Snapshots.Carrying(11, "Shade", Supplied, 10)];
        tree.Apply(Snapshots.Of(2, more));
        tree.Click(Row(tree, 2));
        tree.Click(Row(tree, 9), toggle: true);
        Assert.Contains("engine", tree.Edits.WhyNotDeleted(), StringComparison.Ordinal);
        Assert.False(tree.Edits.Delete());
        tree.Click(Row(tree, 11), toggle: true);
        tree.Click(Row(tree, 9), toggle: true);
        Assert.Contains("instance of a prefab, Lamp", tree.Edits.WhyNotDeleted(), StringComparison.Ordinal);
        Assert.Contains("instance of a prefab, Lamp", tree.Edits.WhyNotDuplicated(), StringComparison.Ordinal);
        Assert.Contains("instance of a prefab, Lamp", tree.Edits.WhyNotCopied(), StringComparison.Ordinal);
        Assert.Contains("keeps its prefab's arrangement", tree.Edits.WhyNotCut(), StringComparison.Ordinal);
        Assert.False(tree.Edits.Duplicate());
        Assert.False(tree.Edits.Copy());
        Assert.False(tree.Edits.Cut());
        Assert.Single(changes);

        tree.Deselect();
        Assert.Equal("Nothing is picked", tree.Edits.WhyNotDeleted());
        Assert.False(tree.Edits.Delete());
    }

    /// <summary>
    /// The instance a row is, or is in, is unpacked, or unpacked completely, as one change of all
    /// that are picked - each instance once, however many of its rows are picked - and a row in
    /// no instance says why it is not.
    /// </summary>
    [Fact]
    public void AnInstanceIsUnpackedFromItsRowOrOneInIt()
    {
        HierarchyViewModel tree = Scene();
        var changes = new List<Change>();
        tree.Edits.Changed += changes.Add;
        List<EntitySnapshot> more =
        [
            .. Entities(),
            Snapshots.Carrying(10, "Lamp", Instanced),
            Snapshots.Carrying(11, "Shade", Supplied, 10),
            Snapshots.Carrying(12, "Post", Instanced),
            Snapshots.Child(13, 10, "Bulb"),
        ];
        tree.Apply(Snapshots.Of(2, more));

        tree.Click(Row(tree, 3));
        Assert.Contains("Cube is not an instance of a prefab, nor in one", tree.Edits.WhyNotUnpacked(), StringComparison.Ordinal);
        Assert.False(tree.Edits.Unpack(completely: false));

        tree.Click(Row(tree, 11));
        tree.Click(Row(tree, 13), toggle: true);
        Assert.Null(tree.Edits.WhyNotUnpacked());
        Assert.True(tree.Edits.Unpack(completely: false));
        UnpackChange lamp = Assert.IsType<UnpackChange>(Assert.Single(changes));
        Assert.Equal((10UL, false, "unpack Lamp"), (lamp.Entity, lamp.Completely, lamp.Name));

        tree.Click(Row(tree, 10), toggle: true);
        tree.Click(Row(tree, 12), toggle: true);
        Assert.True(tree.Edits.Unpack(completely: true));
        ManyChange both = Assert.IsType<ManyChange>(changes[1]);
        Assert.Equal([10UL, 12UL], both.Changes.Cast<UnpackChange>().Select(change => change.Entity));
        Assert.All(both.Changes.Cast<UnpackChange>(), change => Assert.True(change.Completely));
    }

    /// <summary>
    /// What is picked is dragged together: where one row would go, in the order shown, before the
    /// first row after them that is not one of them; nowhere when they are there already, nor over
    /// one of them; refused, saying why, when one of them cannot go there. Let go of, they are moved
    /// as one change, and picked.
    /// </summary>
    [Fact]
    public void SeveralDraggedGoTogetherInTheirOrder()
    {
        HierarchyViewModel tree = Scene();
        var changes = new List<Change>();
        tree.Edits.Changed += changes.Add;

        tree.Click(Row(tree, 5));
        tree.Click(Row(tree, 3), toggle: true);
        IReadOnlyList<EntityViewModel> dragged = tree.Dragged(Row(tree, 5));

        Assert.Null(tree.Edits.DropAt(dragged, Row(tree, 3), DropSide.Onto));
        Assert.Equal(new Placement(0, 4), tree.Edits.DropAt(dragged, Row(tree, 2), DropSide.Below)?.To);

        HierarchyDrop onto = Assert.IsType<HierarchyDrop>(tree.Edits.DropAt(dragged, Row(tree, 8), DropSide.Onto));
        Assert.Equal((new Placement(8, 0), (string?)null), (onto.To, onto.Refused));
        Assert.Equal([Row(tree, 3), Row(tree, 5)], onto.Dragged);

        tree.Click(Row(tree, 1));
        Assert.True(tree.Edits.Drop(onto));
        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("move 2 entities", many.Name);
        Assert.Equal([(3UL, new Placement(8, 0)), (5UL, new Placement(8, 0))], many.Changes.Cast<MoveChange>().Select(move => (move.Entity, move.To)));
        Assert.Equal([3UL, 5UL], tree.PickedIds);

        // Where they are already: after Light, before Floor.
        tree.Click(Row(tree, 3));
        tree.Click(Row(tree, 4), toggle: true);
        dragged = tree.Dragged(Row(tree, 3));
        Assert.Null(tree.Edits.DropAt(dragged, Row(tree, 2), DropSide.Below));
        Assert.Null(tree.Edits.DropAt(dragged, Row(tree, 5), DropSide.Above));
        Assert.NotNull(tree.Edits.DropAtEnd(dragged));

        // Picked apart, and let go of between them: brought together, which is a change.
        tree.Click(Row(tree, 1));
        tree.Click(Row(tree, 4), toggle: true);
        Assert.Equal(new Placement(0, 3), tree.Edits.DropAt(tree.Dragged(Row(tree, 1)), Row(tree, 3), DropSide.Above)?.To);

        // Refused, when one of them would go under itself.
        tree.Click(Row(tree, 3));
        tree.Click(Row(tree, 6), toggle: true);
        HierarchyDrop under = Assert.IsType<HierarchyDrop>(tree.Edits.DropAt(tree.Dragged(Row(tree, 3)), Row(tree, 7), DropSide.Onto));
        Assert.Contains("cannot go under itself", under.Refused, StringComparison.Ordinal);
        Assert.False(tree.Edits.Drop(under));
        Assert.Single(changes);
    }

    /// <summary>
    /// What is cut together is pasted together, in the order it was picked, each last where it goes,
    /// as one change; one that cannot go there stays where it is and the rest go; nothing is pasted
    /// only when none can go, which says why.
    /// </summary>
    [Fact]
    public void SeveralCutArePastedTogetherLeavingWhatCannotGo()
    {
        HierarchyViewModel tree = Scene();
        var changes = new List<Change>();
        tree.Edits.Changed += changes.Add;

        tree.Click(Row(tree, 8));
        tree.Click(Row(tree, 1), toggle: true);
        tree.Click(Row(tree, 6), toggle: true);
        Assert.True(tree.Edits.Cut());
        Assert.Equal([8UL, 1UL, 6UL], tree.Edits.Clipboard.Select(clip => clip.Entity));
        Assert.All(tree.Edits.Clipboard, clip => Assert.Equal(0UL, clip.Token));
        Assert.Equal([1UL, 6UL, 7UL, 8UL], tree.Entities.Where(row => row.IsCut).Select(row => row.Id));

        // Beside Sphere Light: under Sphere, where Sphere cannot go.
        tree.Click(Row(tree, 7));
        Assert.Null(tree.Edits.WhyNotPasted());
        Assert.True(tree.Edits.Paste());

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("cut and paste 2 entities", many.Name);
        Assert.Equal(
            [(8UL, new Placement(6, 0), "Capsule"), (1UL, new Placement(6, 0), "Camera")],
            many.Changes.Cast<MoveChange>().Select(move => (move.Entity, move.To, move.Cut)));
        Assert.Equal([8UL, 1UL], tree.PickedIds);
        Assert.Empty(tree.Edits.Clipboard);
        Assert.DoesNotContain(tree.Entities, row => row.IsCut);

        tree.Click(Row(tree, 6));
        tree.Edits.Cut();
        tree.Click(Row(tree, 7));
        Assert.Contains("not pasted beside or under itself", tree.Edits.WhyNotPasted(), StringComparison.Ordinal);
        Assert.False(tree.Edits.Paste());
        Assert.Single(changes);
    }

    /// <summary>
    /// What is copied together is kept together, in the order it is shown, each under a number of its
    /// own, and pasted together as one change, each named beside what is there and the copies named
    /// before it.
    /// </summary>
    [Fact]
    public void SeveralCopiedArePastedTogether()
    {
        HierarchyViewModel tree = Scene();
        var changes = new List<Change>();
        tree.Edits.Changed += changes.Add;
        var held = new List<(int Now, int Was)>();
        tree.Edits.ClipboardChanged += (now, was) => held.Add((now.Count, was.Count));

        tree.Click(Row(tree, 4));
        tree.Click(Row(tree, 3), toggle: true);
        Assert.True(tree.Edits.Copy());
        Assert.Equal([3UL, 4UL], tree.Edits.Clipboard.Select(clip => clip.Entity));
        Assert.Equal(2, tree.Edits.Clipboard.Select(clip => clip.Token).Distinct().Count());
        Assert.Equal([(2, 0)], held);

        Assert.True(tree.Edits.Paste());
        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("paste 2 entities", many.Name);
        Assert.Equal(
            [("Cube", "Cube (2)"), ("Cube (1)", "Cube (3)")],
            many.Changes.Cast<PasteChange>().Select(paste => (paste.Title, paste.Called)));
        Assert.All(many.Changes.Cast<PasteChange>(), paste => Assert.Equal((0UL, true), (paste.Parent, paste.KeepWorld)));
        Assert.Equal(2, many.Changes.Cast<PasteChange>().Select(paste => paste.Token).Distinct().Count());

        tree.Click(Row(tree, 2));
        Assert.True(tree.Edits.Copy());
        Assert.Equal((1, 2), held[^1]);
    }

    /// <summary>
    /// What is picked is duplicated as one change, the copies of those under one parent after the last
    /// of them, in their order, each named beside what is there and the copies named before it.
    /// </summary>
    [Fact]
    public void SeveralDuplicatedAreOneChange()
    {
        HierarchyViewModel tree = Scene();
        var changes = new List<Change>();
        tree.Edits.Changed += changes.Add;

        tree.Click(Row(tree, 4));
        tree.Click(Row(tree, 7), toggle: true);
        tree.Click(Row(tree, 3), toggle: true);
        Assert.True(tree.Edits.Duplicate());

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("duplicate 3 entities", many.Name);

        // Named in the order shown, and made from the last: Sphere Light alone under Sphere, then
        // Cube (1) right after itself, then Cube before the copy of Cube (1).
        DuplicateChange[] made = [.. many.Changes.Cast<DuplicateChange>()];
        Assert.Equal([(7UL, "Sphere Light (1)"), (4UL, "Cube (3)"), (3UL, "Cube (2)")], made.Select(change => (change.Entity, change.Called)));
        Assert.Null(made[0].Before);
        Assert.Null(made[1].Before);
        Assert.Same(made[1].Copy, made[2].Before);
        Assert.Equal(3, made.Select(change => change.Token).Distinct().Count());
    }

    /// <summary>
    /// Several deleted come back with one Ctrl+Z, each where it was, and are picked; and go again with
    /// one Ctrl+Y.
    /// </summary>
    [Fact]
    public void SeveralDeletedComeBackWithOneUndo()
    {
        using World world = World.Create();
        EditorViewModel editor = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong[] made = [Spawned(world, "A"), Spawned(world, "B"), Spawned(world, "C"), Spawned(world, "D")];
        Show(editor);

        tree.Click(Row(tree, made[1]));
        tree.Click(Row(tree, made[2]), toggle: true);
        Assert.True(tree.Edits.Delete());
        Show(editor);
        Assert.Equal(["A", "D"], Names(world, tree));
        Assert.Equal("Undo delete 2 entities", editor.History.UndoName);

        editor.History.Undo.Execute();
        Show(editor);
        Assert.Equal(["A", "B", "C", "D"], Names(world, tree));
        Assert.Equal(["B", "C"], tree.PickedIds.Select(world.EntityName));

        editor.History.Redo.Execute();
        Show(editor);
        Assert.Equal(["A", "D"], Names(world, tree));
    }

    /// <summary>
    /// Several duplicated land after the last of them under each parent, in their order, and are
    /// picked; one Ctrl+Z takes every copy out, and one Ctrl+Y puts each back where it was.
    /// </summary>
    [Fact]
    public void SeveralDuplicatedLandAfterTheLastOfThem()
    {
        using World world = World.Create();
        EditorViewModel editor = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong parent = Spawned(world, "Parent");
        ulong first = Spawned(world, "First", parent);
        Spawned(world, "Second", parent);
        ulong third = Spawned(world, "Third", parent);
        Spawned(world, "Fourth", parent);
        ulong rock = Spawned(world, "Rock");
        Show(editor);

        tree.Click(Row(tree, first));
        tree.Click(Row(tree, rock), toggle: true);
        tree.Click(Row(tree, third), toggle: true);
        Assert.True(tree.Edits.Duplicate());
        Show(editor);

        string[] after = ["Parent", "First", "Second", "Third", "First (1)", "Third (1)", "Fourth", "Rock", "Rock (1)"];
        Assert.Equal(after, Names(world, tree));
        Assert.Equal(["First (1)", "Third (1)", "Rock (1)"], tree.PickedIds.Select(world.EntityName));
        Assert.Equal("Undo duplicate 3 entities", editor.History.UndoName);

        editor.History.Undo.Execute();
        Show(editor);
        Assert.Equal(["Parent", "First", "Second", "Third", "Fourth", "Rock"], Names(world, tree));

        editor.History.Redo.Execute();
        Show(editor);
        Assert.Equal(after, Names(world, tree));
    }

    /// <summary>
    /// Several copied are pasted under what is picked, in the order they are shown, and picked; one
    /// Ctrl+Z takes both copies out.
    /// </summary>
    [Fact]
    public void SeveralCopiedArePastedUnderWhatIsPicked()
    {
        using World world = World.Create();
        EditorViewModel editor = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong box = Spawned(world, "Box");
        ulong crate = Spawned(world, "Crate");
        ulong barrel = Spawned(world, "Barrel");
        Show(editor);

        tree.Click(Row(tree, barrel));
        tree.Click(Row(tree, crate), toggle: true);
        Assert.True(tree.Edits.Copy());
        Show(editor);

        tree.Click(Row(tree, box));
        Assert.True(tree.Edits.PasteAsChild());
        Show(editor);
        Assert.Equal(["Box", "Crate", "Barrel", "Crate", "Barrel"], Names(world, tree));
        Assert.All(tree.PickedIds, entity => Assert.Equal(box, world.ParentOf(entity)));
        Assert.Equal(["Crate", "Barrel"], tree.PickedIds.Select(world.EntityName));

        editor.History.Undo.Execute();
        Show(editor);
        Assert.Equal(["Box", "Crate", "Barrel"], Names(world, tree));
    }

    /// <summary>
    /// Several dragged under another go there in their order, where each is in the world kept, and one
    /// Ctrl+Z puts each back where it was, picked.
    /// </summary>
    [Fact]
    public void SeveralDraggedComeBackWithOneUndo()
    {
        using World world = World.Create();
        EditorViewModel editor = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong[] made = [Spawned(world, "A"), Spawned(world, "B"), Spawned(world, "C"), Spawned(world, "D")];
        ulong holder = Spawned(world, "Holder");
        world.WriteTransform(holder, Transform.Identity with { TranslationX = 5f });
        Show(editor);

        tree.Click(Row(tree, made[3]));
        tree.Click(Row(tree, made[1]), toggle: true);
        HierarchyDrop drop = Assert.IsType<HierarchyDrop>(tree.Edits.DropAt(tree.Dragged(Row(tree, made[1])), Row(tree, holder), DropSide.Onto));
        Assert.True(tree.Edits.Drop(drop));
        Show(editor);

        Assert.Equal(["A", "C", "Holder", "B", "D"], Names(world, tree));
        Assert.Equal((holder, holder), (world.ParentOf(made[1]), world.ParentOf(made[3])));
        Assert.Equal(-5f, world.ReadTransform(made[1])!.Value.TranslationX);

        tree.Click(Row(tree, made[0]));
        editor.History.Undo.Execute();
        Show(editor);
        Assert.Equal(["A", "B", "C", "D", "Holder"], Names(world, tree));
        Assert.Equal(0f, world.ReadTransform(made[1])!.Value.TranslationX);
        Assert.Equal([made[1], made[3]], tree.PickedIds);
    }

    /// <summary>
    /// With several picked, the inspector draws the one picked last with what they all carry; a
    /// number they differ in is a dash, and set, it is written into each of them in the world, and
    /// one undo puts each back. With one picked again, that one alone.
    /// </summary>
    [Fact]
    public void SeveralPickedAreEditedTogetherInTheInspector()
    {
        using World world = World.Create();
        EditorViewModel editor = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong a = Spawned(world, "A");
        ulong b = Spawned(world, "B", x: 3f);
        Show(editor);

        tree.Click(Row(tree, a));
        Show(editor);
        Assert.Equal((a, 0), (editor.Inspector.Entity, editor.Inspector.Several));
        Assert.NotEmpty(editor.Inspector.Components);

        tree.Click(Row(tree, b), toggle: true);
        Show(editor);
        Assert.Equal((b, 2), (editor.Inspector.Entity, editor.Inspector.Several));
        Assert.True(editor.Inspector.HasSelection);

        FieldRow position = Assert.IsType<FieldRow>(editor.Inspector.Sections.Single(section => section.Title == "Transform").Rows?[0]);
        FieldValueViewModel x = position.Field.Values[0];
        Assert.True(x.Mixed);

        x.Value = 5;
        Assert.Equal((5f, 5f), (world.ReadTransform(a)!.Value.TranslationX, world.ReadTransform(b)!.Value.TranslationX));

        editor.History.Undo.Execute();
        Show(editor);
        Assert.Equal((0f, 3f), (world.ReadTransform(a)!.Value.TranslationX, world.ReadTransform(b)!.Value.TranslationX));
        Assert.Equal(2, editor.Inspector.Several);

        tree.Click(Row(tree, a));
        Show(editor);
        Assert.Equal((a, 0), (editor.Inspector.Entity, editor.Inspector.Several));
        Assert.NotEmpty(editor.Inspector.Components);

        tree.PickAll();
        tree.Deselect();
        Assert.Equal((0UL, 0), (editor.Inspector.Entity, editor.Inspector.Several));
        Assert.False(editor.Inspector.HasSelection);
    }

    /// <summary>
    /// Several changes made as one are forgotten when the game's scripts are built again with a
    /// component one of them kept moved, as one of them alone is, and kept otherwise.
    /// </summary>
    [Fact]
    public void SeveralChangesAreForgottenTogether()
    {
        var kept = new DeletedEntity();
        kept.Record(new Placement(0, 0), [Snapshots.Component(9)]);
        var history = new History();
        history.Record(new ManyChange([new DeleteChange(1, "Crate", 1, new DeletedEntity()), new DeleteChange(2, "Barrel", 2, kept)], "delete 2 entities"));

        Assert.Equal("Undo delete 2 entities", history.UndoName);
        Assert.Equal(0, history.Move([], [Snapshots.Component(8)]));
        Assert.Equal(1, history.Count);
        Assert.Equal(1, history.Move([], [Snapshots.Component(9)]));
        Assert.Equal(0, history.Count);
    }

    /// <summary>What each row reads, in the order shown, from the world's names; empty for none.</summary>
    private static string[] Names(World world, HierarchyViewModel tree) =>
        [.. tree.Entities.Where(row => !row.IsEngine).Select(row => world.EntityName(row.Id) ?? string.Empty)];

    /// <summary>An editor on a world, making what it makes in a scene of that world.</summary>
    private static EditorViewModel Editor(World world)
    {
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        Show(editor);
        return editor;
    }

    private static void Show(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    /// <summary>
    /// An entity with a transform <paramref name="x"/> along and a name, last under
    /// <paramref name="parent"/>, or last at the top.
    /// </summary>
    private static ulong Spawned(World world, string name, ulong parent = 0, float x = 0f)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity with { TranslationX = x };
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        world.SetEntityName(entity, name);
        if (parent != 0)
        {
            world.Place(entity, parent, 0, keepWorld: false);
        }

        return entity;
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
