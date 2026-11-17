using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The hierarchy's keys: Up, Down, Home, End, Page Up and Page Down move what is picked from the row
/// clicked last, and grow it with Shift or Ctrl; Left and Right close and open it, or move it where
/// there is nothing to close or open; and Up or Down in the search box gives the keys to the rows.
/// </summary>
public sealed class HierarchyKeysTests
{
    /// <summary>
    /// Camera, Light, Cube, Cube (1), Floor, Sphere and Capsule with nothing above them, and Sphere
    /// Light under Sphere: eight rows, numbered as they are shown.
    /// </summary>
    private static HierarchyViewModel Scene() =>
        Tree(
            Snapshots.Named(1, "Camera"),
            Snapshots.Named(2, "Light"),
            Snapshots.Named(3, "Cube"),
            Snapshots.Named(4, "Cube (1)"),
            Snapshots.Named(5, "Floor"),
            Snapshots.Named(6, "Sphere"),
            Snapshots.Child(7, 6, "Sphere Light"),
            Snapshots.Named(8, "Capsule"));

    /// <summary>
    /// Arm, under it Hand, under that Finger; Post; and Lamp, under it Bulb: six rows, numbered as
    /// they are shown, every one open.
    /// </summary>
    private static HierarchyViewModel Nested() =>
        Tree(
            Snapshots.Named(1, "Arm"),
            Snapshots.Child(2, 1, "Hand"),
            Snapshots.Child(3, 2, "Finger"),
            Snapshots.Named(4, "Post"),
            Snapshots.Named(5, "Lamp"),
            Snapshots.Child(6, 5, "Bulb"));

    private static HierarchyViewModel Tree(params EntitySnapshot[] entities)
    {
        var tree = new HierarchyViewModel();
        tree.Apply(Snapshots.Of(1, [.. entities]));
        return tree;
    }

    private static EntityViewModel Row(HierarchyViewModel tree, ulong id) =>
        tree.Entities.Single(row => row.Id == id);

    private static ulong[] Shown(HierarchyViewModel tree) => [.. tree.Entities.Select(row => row.Id)];

    /// <summary>
    /// Down picks the row below the one clicked last, and the first row when none was; Up the row
    /// above; neither goes past an end; Home and End pick the first and the last. What a key picks
    /// is the row clicked last after it, what is looked at, and is kept in view; a row clicked last
    /// and let go of is still where a key moves from, and one a search hides is not.
    /// </summary>
    [Fact]
    public void UpAndDownMoveThePickFromTheRowClickedLast()
    {
        HierarchyViewModel tree = Scene();
        var kept = new List<ulong>();
        tree.KeepInView += row => kept.Add(row.Id);

        tree.Down();
        Assert.Equal([1UL], tree.PickedIds);
        tree.Up();
        Assert.Equal([1UL], tree.PickedIds);

        tree.Click(Row(tree, 5));
        tree.Down();
        tree.Down();
        Assert.Equal([7UL], tree.PickedIds);
        tree.Up();
        Assert.Equal([6UL], tree.PickedIds);
        Assert.Equal(6UL, tree.SelectedId);
        Assert.Same(Row(tree, 6), tree.Selected);

        tree.End();
        Assert.Equal([8UL], tree.PickedIds);
        tree.Down();
        Assert.Equal([8UL], tree.PickedIds);
        tree.Home();
        Assert.Equal([1UL], tree.PickedIds);
        Assert.Equal([1UL, 1UL, 6UL, 7UL, 6UL, 8UL, 8UL, 1UL], kept);

        tree.Click(Row(tree, 3));
        tree.Deselect();
        tree.Down();
        Assert.Equal([4UL], tree.PickedIds);

        // Sphere Light, clicked last and then hidden by a search: from above the first row shown.
        tree.Click(Row(tree, 7));
        tree.Search = "Cube";
        Assert.Equal([3UL, 4UL], Shown(tree));
        tree.Up();
        Assert.Equal([3UL], tree.PickedIds);

        // With no rows shown, no key picks anything.
        tree.Search = "nothing is called this";
        tree.Down();
        tree.End();
        Assert.Equal([3UL], tree.PickedIds);
    }

    /// <summary>
    /// With Shift or Ctrl, a key picks what a Shift+click on the row it reaches picks, the row
    /// clicked last after it: Up and Down grow and shrink one run of rows, and the last of it is
    /// looked at; a row Up or Down reaches picks one run even from rows picked apart, where Home,
    /// End and a Shift+click add to them.
    /// </summary>
    [Fact]
    public void ShiftWithAKeyPicksTheRowsBetween()
    {
        HierarchyViewModel tree = Scene();

        tree.Click(Row(tree, 2));
        tree.Down(range: true);
        tree.Down(range: true);
        Assert.Equal([2UL, 3UL, 4UL], tree.PickedIds);
        tree.Up(range: true);
        Assert.Equal([2UL, 3UL], tree.PickedIds);
        tree.Up(range: true);
        tree.Up(range: true);
        Assert.Equal([1UL, 2UL], tree.PickedIds);
        Assert.Equal(2UL, tree.SelectedId);

        // At the first row already, Shift+Up changes nothing; and without Shift, a key picks the row
        // it reaches alone, one of those picked too.
        tree.Up(range: true);
        Assert.Equal([1UL, 2UL], tree.PickedIds);
        tree.Down();
        Assert.Equal([2UL], tree.PickedIds);

        // Camera and Floor picked apart: Shift+Down picks one run from the first to Sphere, where a
        // Shift+click on Sphere adds Sphere to them.
        tree.Click(Row(tree, 1));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Down(range: true);
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL, 6UL], tree.PickedIds);

        tree.Click(Row(tree, 1));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Click(Row(tree, 6), range: true);
        Assert.Equal([1UL, 5UL, 6UL], tree.PickedIds);

        // Camera and Cube picked apart: Shift+End adds what is after Cube, and leaves Light out.
        tree.Click(Row(tree, 1));
        tree.Click(Row(tree, 3), toggle: true);
        tree.End(range: true);
        Assert.Equal([1UL, 3UL, 4UL, 5UL, 6UL, 7UL, 8UL], tree.PickedIds);

        // And Shift+Home from Capsule, above two picked apart: Camera and Light added.
        tree.Click(Row(tree, 4));
        tree.Click(Row(tree, 8), toggle: true);
        tree.Home(range: true);
        Assert.Equal([4UL, 8UL, 1UL, 2UL, 3UL], tree.PickedIds);

        // Where Shift+Up from the same two picks one run, from Cube to Capsule.
        tree.Click(Row(tree, 8));
        tree.Click(Row(tree, 4), toggle: true);
        tree.Up(range: true);
        Assert.Equal([3UL, 4UL, 5UL, 6UL, 7UL, 8UL], tree.PickedIds);
    }

    /// <summary>
    /// Page Down and Page Up move a page of rows from the row clicked last, no further than an end;
    /// with Shift they pick the rows between; with no row clicked they do nothing, and a page of
    /// fewer than no rows is refused.
    /// </summary>
    [Fact]
    public void PageUpAndPageDownMoveAPageOfRows()
    {
        HierarchyViewModel tree = Scene();

        tree.PageDown(3);
        tree.PageUp(3);
        Assert.Empty(tree.PickedIds);

        tree.Click(Row(tree, 1));
        tree.PageDown(3);
        Assert.Equal([4UL], tree.PickedIds);
        tree.PageDown(3);
        tree.PageDown(3);
        Assert.Equal([8UL], tree.PickedIds);
        tree.PageUp(3, range: true);
        Assert.Equal([5UL, 6UL, 7UL, 8UL], tree.PickedIds);
        Assert.Equal(8UL, tree.SelectedId);
        tree.PageUp(3);
        Assert.Equal([2UL], tree.PickedIds);
        tree.PageUp(3);
        Assert.Equal([1UL], tree.PickedIds);

        Assert.Throws<ArgumentOutOfRangeException>(() => tree.PageDown(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.PageUp(-1));
    }

    /// <summary>
    /// Left closes the row picked, and on a closed row or one with nothing under it picks the row it
    /// is under, or from a row with nothing above it the nearest above with rows under it; Right
    /// opens it, and on an open row or one with nothing under it picks the next with rows under it.
    /// With Shift, the rows between are picked; with nothing picked, neither does anything.
    /// </summary>
    [Fact]
    public void LeftAndRightCloseAndOpenTheRowPickedOrMoveFromIt()
    {
        HierarchyViewModel tree = Nested();

        tree.Left();
        tree.Right();
        Assert.Empty(tree.PickedIds);
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL, 6UL], Shown(tree));

        tree.Click(Row(tree, 3));
        tree.Left();
        Assert.Equal([2UL], tree.PickedIds);
        tree.Left();
        Assert.Equal([1UL, 2UL, 4UL, 5UL, 6UL], Shown(tree));
        Assert.Equal([2UL], tree.PickedIds);
        tree.Left();
        Assert.Equal([1UL], tree.PickedIds);
        tree.Left();
        Assert.Equal([1UL, 4UL, 5UL, 6UL], Shown(tree));

        // Arm, closed and with nothing above it: nothing above has rows under it.
        tree.Left();
        Assert.Equal([1UL], tree.PickedIds);
        Assert.Equal(4, tree.Entities.Count);

        tree.Right();
        Assert.Equal([1UL, 2UL, 4UL, 5UL, 6UL], Shown(tree));
        tree.Right();
        Assert.Equal([2UL], tree.PickedIds);
        tree.Right();
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL, 6UL], Shown(tree));
        tree.Right();
        Assert.Equal([5UL], tree.PickedIds);

        // Post, with nothing above it: the nearest above with rows under it is Hand, not Finger.
        tree.Click(Row(tree, 4));
        tree.Left();
        Assert.Equal([2UL], tree.PickedIds);

        tree.Click(Row(tree, 4));
        tree.Left(range: true);
        Assert.Equal([2UL, 3UL, 4UL], tree.PickedIds);
        Assert.Equal(4UL, tree.SelectedId);

        // Bulb, the last row, with nothing after it to open.
        tree.Click(Row(tree, 6));
        tree.Right();
        Assert.Equal([6UL], tree.PickedIds);

        // Thumb, under Hand with Finger above it: the row it is under, not the one above it.
        HierarchyViewModel hand = Tree(Snapshots.Named(1, "Hand"), Snapshots.Child(2, 1, "Finger"), Snapshots.Child(3, 1, "Thumb"));
        hand.Click(Row(hand, 3));
        hand.Left();
        Assert.Equal([1UL], hand.PickedIds);
    }

    /// <summary>
    /// With several picked, Left closes those that are open and Right opens those that are closed,
    /// picking nothing else; what is picked under a row closed is picked as that row, as when its
    /// arrow closes it; with Alt, every row under each closes or opens too, as an Alt+click on an
    /// arrow does.
    /// </summary>
    [Fact]
    public void SeveralPickedAreClosedAndOpenedTogetherAndAltTurnsWhatIsUnder()
    {
        HierarchyViewModel tree = Nested();

        tree.Click(Row(tree, 1));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Left();
        Assert.Equal([1UL, 4UL, 5UL], Shown(tree));
        Assert.Equal([1UL, 5UL], tree.PickedIds);
        tree.Right();
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL, 6UL], Shown(tree));

        // Every row picked and closed: Hand and Finger picked as Arm, Bulb as Lamp.
        tree.PickAll();
        tree.Left();
        Assert.Equal([1UL, 4UL, 5UL], Shown(tree));
        Assert.Equal([1UL, 4UL, 5UL], tree.PickedIds);
        Assert.False(Row(tree, 5).IsExpanded);
        tree.Right();

        // Arm open with Hand closed under it, and Lamp closed: Alt+Right opens Lamp and what is under
        // it, and leaves Arm, and so Hand, as they are.
        tree.Click(Row(tree, 5));
        tree.Left();
        tree.Click(Row(tree, 1));
        tree.Click(Row(tree, 5), toggle: true);
        tree.Right(under: true);
        Assert.Equal([1UL, 2UL, 4UL, 5UL, 6UL], Shown(tree));

        tree.Click(Row(tree, 1));
        tree.Left(under: true);
        Assert.Equal([1UL, 4UL, 5UL, 6UL], Shown(tree));
        tree.Right();
        Assert.Equal([1UL, 2UL, 4UL, 5UL, 6UL], Shown(tree));
        tree.Left();
        tree.Right(under: true);
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL, 6UL], Shown(tree));

        tree.Fold(Row(tree, 1), open: false, under: true);
        tree.Fold(Row(tree, 1), open: true);
        Assert.Equal([1UL, 2UL, 4UL, 5UL, 6UL], Shown(tree));
        Assert.False(Row(tree, 2).IsExpanded);

        // Finger picked as Hand when Hand closes, and Hand as Arm, which is then the row clicked last.
        tree.Fold(Row(tree, 2), open: true);
        tree.Click(Row(tree, 3));
        tree.Fold(Row(tree, 2), open: false);
        Assert.Equal([2UL], tree.PickedIds);
        tree.Fold(Row(tree, 1), open: false);
        Assert.Equal([1UL], tree.PickedIds);
        tree.Down();
        Assert.Equal([4UL], tree.PickedIds);

        tree.Fold(Row(tree, 1), open: true, under: true);
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL, 6UL], Shown(tree));
        Assert.Throws<ArgumentNullException>(() => tree.Fold(null!, open: true));

        // A row a key closed still closes when it is told to.
        Row(tree, 5).IsExpanded = false;
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL], Shown(tree));
    }

    /// <summary>
    /// Up or Down in the search box keeps what is picked and brings the row clicked last into view,
    /// when it is shown, and otherwise picks the first row; with no rows, it does nothing.
    /// </summary>
    [Fact]
    public void UpOrDownInTheSearchBoxPicksTheFirstRowOrKeepsThePick()
    {
        HierarchyViewModel tree = Scene();
        var kept = new List<ulong>();
        tree.KeepInView += row => kept.Add(row.Id);

        tree.FromSearch();
        Assert.Equal([1UL], tree.PickedIds);

        tree.Click(Row(tree, 5));
        tree.Deselect();
        tree.FromSearch();
        Assert.Empty(tree.PickedIds);

        tree.Search = "Cube";
        tree.FromSearch();
        Assert.Equal([3UL], tree.PickedIds);
        Assert.Equal([1UL, 5UL, 3UL], kept);

        tree.Search = "nothing is called this";
        tree.FromSearch();
        Assert.Equal([3UL], tree.PickedIds);
        Assert.Equal(3, kept.Count);
    }
}
