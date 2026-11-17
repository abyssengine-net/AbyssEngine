using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The hierarchy: a list of what is in the world that a person can actually use while the world
/// is running.
/// </summary>
/// <remarks>
/// Every test here is about the same thing from a different side — that a capture arriving ten
/// times a second must not disturb what the person in front of it is doing. A list that rebuilt
/// itself would pass a test asking whether it shows the right entities and still be unusable.
/// </remarks>
public sealed class HierarchyViewModelTests
{
    private static HierarchyViewModel WithThree()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(3)]));
        return hierarchy;
    }

    /// <summary>A named entity reads as its name, and a nameless one as its number.</summary>
    [Fact]
    public void ARowReadsAsTheEntitysName()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [Snapshots.Named(1, "Main Camera"), Snapshots.Entity(2)]));

        Assert.Equal("Main Camera", hierarchy.Entities[0].Label);
        Assert.Equal("#2", hierarchy.Entities[1].Label);
    }

    /// <summary>
    /// A name given or taken away changes the row without replacing it.
    /// </summary>
    /// <remarks>
    /// The same rule every other refresh follows: the row a person has selected must survive.
    /// Naming is an ordinary edit, so the label has to be able to change underneath one.
    /// </remarks>
    [Fact]
    public void RenamingChangesTheRowRatherThanReplacingIt()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [Snapshots.Entity(1)]));

        EntityViewModel row = hierarchy.Entities[0];
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Named(1, "Player")]));

        Assert.Same(row, hierarchy.Entities[0]);
        Assert.Equal("Player", row.Label);
        Assert.Contains(nameof(EntityViewModel.Label), changed);

        hierarchy.Apply(Snapshots.Of(3, [Snapshots.Entity(1)]));

        Assert.Same(row, hierarchy.Entities[0]);
        Assert.Equal("#1", row.Label);
    }

    /// <summary>A refresh that changes nothing keeps the very same rows.</summary>
    /// <remarks>
    /// Reference equality on purpose. Rows that merely <i>equal</i> the old ones would still have
    /// reset the selection, the scroll position and the keyboard focus in a real control, so
    /// asserting on their contents would let the bug through.
    /// </remarks>
    [Fact]
    public void RowsSurviveARefreshThatChangesNothing()
    {
        HierarchyViewModel hierarchy = WithThree();
        EntityViewModel[] before = [.. hierarchy.Entities];

        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(3)]));

        Assert.Equal(3, hierarchy.Entities.Count);
        for (int i = 0; i < before.Length; i++)
        {
            Assert.Same(before[i], hierarchy.Entities[i]);
        }
    }

    /// <summary>A new entity is inserted where it belongs, and nothing else moves.</summary>
    [Fact]
    public void ANewEntityIsSplicedIntoIndexOrder()
    {
        HierarchyViewModel hierarchy = WithThree();
        EntityViewModel first = hierarchy.Entities[0];
        EntityViewModel last = hierarchy.Entities[2];

        hierarchy.Apply(Snapshots.Of(
            2,
            [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(3), Snapshots.Entity(4)]));

        Assert.Equal(4, hierarchy.Entities.Count);
        Assert.Same(first, hierarchy.Entities[0]);
        Assert.Same(last, hierarchy.Entities[2]);
        Assert.Equal(4u, hierarchy.Entities[3].Index);
    }

    /// <summary>A despawned entity leaves the list and the rows around it stay put.</summary>
    [Fact]
    public void ADespawnedEntityLeavesTheList()
    {
        HierarchyViewModel hierarchy = WithThree();
        EntityViewModel first = hierarchy.Entities[0];
        EntityViewModel third = hierarchy.Entities[2];

        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Entity(1), Snapshots.Entity(3)]));

        Assert.Equal(2, hierarchy.Entities.Count);
        Assert.Same(first, hierarchy.Entities[0]);
        Assert.Same(third, hierarchy.Entities[1]);
    }

    /// <summary>
    /// A slot that has been reused is a different entity, and gets a different row.
    /// </summary>
    /// <remarks>
    /// This is why a row is keyed on the packed id rather than on the index. Bevy hands an index
    /// back out after a despawn with the generation stepped on, and a list keyed on the index
    /// would quietly leave the old row selected — so an inspector would show one entity's
    /// components under another entity's identity.
    /// </remarks>
    [Fact]
    public void AReusedSlotIsNotTheSameEntity()
    {
        HierarchyViewModel hierarchy = WithThree();
        EntityViewModel before = hierarchy.Entities[1];

        hierarchy.Apply(Snapshots.Of(
            2,
            [Snapshots.Entity(1), Snapshots.Entity(2, generation: 1), Snapshots.Entity(3)]));

        Assert.Equal(3, hierarchy.Entities.Count);
        Assert.NotSame(before, hierarchy.Entities[1]);
        Assert.Equal(1u, hierarchy.Entities[1].Generation);
        Assert.Equal("#2 v1", hierarchy.Entities[1].Label);
    }

    /// <summary>A selection survives every refresh that leaves its entity alive.</summary>
    [Fact]
    public void ASelectionSurvivesARefresh()
    {
        HierarchyViewModel hierarchy = WithThree();
        hierarchy.Selected = hierarchy.Entities[1];
        ulong selected = hierarchy.SelectedId;

        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(4)]));
        hierarchy.Apply(Snapshots.Of(3, [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(4)]));

        Assert.Equal(selected, hierarchy.SelectedId);
    }

    /// <summary>
    /// A capture taken before a click does not undo the click.
    /// </summary>
    /// <remarks>
    /// The capture is always a little behind — a click lands between one and the next — so its
    /// idea of what is selected is stale by construction. Taking it literally would make the
    /// selection snap back to the previous row a tenth of a second after every click, which is the
    /// kind of bug that is obvious in use and invisible in a screenshot.
    /// </remarks>
    [Fact]
    public void AStaleCaptureDoesNotUndoAClick()
    {
        HierarchyViewModel hierarchy = WithThree();
        hierarchy.Selected = hierarchy.Entities[0];
        hierarchy.Selected = hierarchy.Entities[2];
        ulong clicked = hierarchy.SelectedId;

        // The engine was still inspecting the first row when this was taken.
        hierarchy.Apply(Snapshots.Of(
            2,
            [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(3)],
            selected: hierarchy.Entities[0].Id));

        Assert.Equal(clicked, hierarchy.SelectedId);
    }

    /// <summary>Despawning the selected entity clears the selection, and says so once.</summary>
    [Fact]
    public void DespawningTheSelectedEntityClearsTheSelection()
    {
        HierarchyViewModel hierarchy = WithThree();
        var announced = new List<ulong>();
        hierarchy.SelectionChanged += id => announced.Add(id);

        hierarchy.Selected = hierarchy.Entities[1];
        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Entity(1), Snapshots.Entity(3)]));

        Assert.Null(hierarchy.Selected);
        Assert.Equal(0ul, hierarchy.SelectedId);
        Assert.Equal([Snapshots.Entity(2).Id, 0ul], announced);
    }

    /// <summary>A refresh that keeps the selection announces nothing.</summary>
    /// <remarks>
    /// Anything listening re-reads the world when the selection changes, so a refresh that fired
    /// the event every time would turn a readout into a re-read ten times a second.
    /// </remarks>
    [Fact]
    public void ARefreshThatKeepsTheSelectionIsSilent()
    {
        HierarchyViewModel hierarchy = WithThree();
        hierarchy.Selected = hierarchy.Entities[1];

        int announcements = 0;
        hierarchy.SelectionChanged += _ => announcements++;
        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(3)]));

        Assert.Equal(0, announcements);
    }

    /// <summary>The header says how much of the world is on screen.</summary>
    [Fact]
    public void TheHeaderReportsAPageHonestly()
    {
        var hierarchy = new HierarchyViewModel();

        hierarchy.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], total: 2));
        Assert.Equal("2 entities", hierarchy.Summary);

        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Entity(1), Snapshots.Entity(2)], total: 1_200));
        Assert.Equal("2 of 1,200 entities", hierarchy.Summary);
    }

    /// <summary>An empty world empties the list.</summary>
    [Fact]
    public void AnEmptyCaptureEmptiesTheList()
    {
        HierarchyViewModel hierarchy = WithThree();

        hierarchy.Apply(Snapshots.Of(2, []));

        Assert.Empty(hierarchy.Entities);
        Assert.Equal(0, hierarchy.Total);
    }

    /// <summary>A child sits under its parent and is indented by one.</summary>
    [Fact]
    public void AChildSitsUnderItsParent()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Named(1, "Root"),
            Snapshots.Child(2, parent: 1, "Child"),
            Snapshots.Named(3, "Other"),
        ]));

        Assert.Equal(["Root", "Child", "Other"], hierarchy.Entities.Select(row => row.Label));
        Assert.Equal([0, 1, 0], hierarchy.Entities.Select(row => row.Depth));
        Assert.Equal([true, false, false], hierarchy.Entities.Select(row => row.HasChildren));
    }

    /// <summary>Depth goes as far down as the world does.</summary>
    [Fact]
    public void ATreeNestsAsDeeplyAsTheWorldDoes()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Entity(1),
            Snapshots.Child(2, parent: 1),
            Snapshots.Child(3, parent: 2),
            Snapshots.Child(4, parent: 3),
        ]));

        Assert.Equal([0, 1, 2, 3], hierarchy.Entities.Select(row => row.Depth));
        Assert.Equal([0d, 14d, 28d, 42d], hierarchy.Entities.Select(row => row.Indent));
    }

    /// <summary>Closing a row takes its whole subtree out of the list.</summary>
    /// <remarks>
    /// The point of projecting a tree onto a flat list: a collapsed subtree is not a container the
    /// control is keeping around, it is rows that are not there.
    /// </remarks>
    [Fact]
    public void ClosingARowHidesEverythingUnderIt()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Named(1, "Root"),
            Snapshots.Child(2, parent: 1, "Child"),
            Snapshots.Child(3, parent: 2, "Grandchild"),
            Snapshots.Named(4, "Other"),
        ]));

        hierarchy.Entities[0].IsExpanded = false;

        Assert.Equal(["Root", "Other"], hierarchy.Entities.Select(row => row.Label));

        hierarchy.Entities[0].IsExpanded = true;
        Assert.Equal(
            ["Root", "Child", "Grandchild", "Other"],
            hierarchy.Entities.Select(row => row.Label));
    }

    /// <summary>Opening a row rebuilds the list, so nothing may open one while walking it.</summary>
    /// <remarks>
    /// <b>A constraint on views, written down where the constraint comes from.</b> A row folding is
    /// a change of shape — its children appear or disappear — so the collection a panel is drawing
    /// from is rewritten underneath it, and an immediate-mode panel that folds a row where it is
    /// clicked ends the frame in an exception rather than in a fold.
    /// <para>
    /// That is not a defect here. Splicing the rows is what keeps the selection and the scroll
    /// position, and a collection that could be rewritten mid-enumeration would be hiding this
    /// rather than answering it. The panel's answer is to remember the fold and apply it after the
    /// rows are drawn; <c>Abyss.Editor.App.Tests.PanelsTests</c> clicks a real arrow to prove it.
    /// </para>
    /// </remarks>
    [Fact]
    public void OpeningARowWhileWalkingTheRowsIsRefused()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Named(1, "Root"),
            Snapshots.Child(2, parent: 1, "Child"),
        ]));

        Assert.True(hierarchy.Entities[0].CanCollapse);

        Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (EntityViewModel row in hierarchy.Entities)
            {
                row.IsExpanded = !row.IsExpanded;
            }
        });
    }

    /// <summary>A row that was closed stays closed while the world carries on changing.</summary>
    [Fact]
    public void ClosingSurvivesARefresh()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Child(2, parent: 1)]));

        EntityViewModel root = hierarchy.Entities[0];
        root.IsExpanded = false;

        hierarchy.Apply(Snapshots.Of(2, [
            Snapshots.Entity(1),
            Snapshots.Child(2, parent: 1),
            Snapshots.Entity(3),
        ]));

        Assert.Same(root, hierarchy.Entities[0]);
        Assert.False(root.IsExpanded);
        Assert.Equal(["#1", "#3"], hierarchy.Entities.Select(row => row.Label));
    }

    /// <summary>Opening a row again gives back the same row objects.</summary>
    /// <remarks>
    /// Which is what makes a subtree remember its own shape: a grandchild that was closed before
    /// its parent was closed is still closed when the parent opens.
    /// </remarks>
    [Fact]
    public void AHiddenRowComesBackAsItself()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Entity(1),
            Snapshots.Child(2, parent: 1),
            Snapshots.Child(3, parent: 2),
        ]));

        EntityViewModel child = hierarchy.Entities[1];
        child.IsExpanded = false;
        hierarchy.Entities[0].IsExpanded = false;
        hierarchy.Entities[0].IsExpanded = true;

        Assert.Same(child, hierarchy.Entities[1]);
        Assert.False(child.IsExpanded);
        Assert.Equal(2, hierarchy.Entities.Count);
    }

    /// <summary>Closing a row that holds the selection selects that row.</summary>
    /// <remarks>
    /// Rather than dropping the selection, which would empty the inspector because somebody tidied
    /// the tree. The collapsed row is what now stands for what was selected.
    /// </remarks>
    [Fact]
    public void ClosingARowTakesTheSelectionWithIt()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Entity(1),
            Snapshots.Child(2, parent: 1),
            Snapshots.Child(3, parent: 2),
        ]));

        EntityViewModel root = hierarchy.Entities[0];
        hierarchy.Selected = hierarchy.Entities[2];

        root.IsExpanded = false;

        Assert.Same(root, hierarchy.Selected);
        Assert.Equal(root.Id, hierarchy.SelectedId);
    }

    /// <summary>Reparenting moves the row rather than replacing it.</summary>
    [Fact]
    public void ReparentingMovesTheRow()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Named(1, "First"),
            Snapshots.Named(2, "Second"),
            Snapshots.Named(3, "Wanderer"),
        ]));

        EntityViewModel wanderer = hierarchy.Entities[2];
        hierarchy.Selected = wanderer;

        hierarchy.Apply(Snapshots.Of(2, [
            Snapshots.Named(1, "First"),
            Snapshots.Named(2, "Second"),
            Snapshots.Child(3, parent: 1, "Wanderer"),
        ]));

        Assert.Equal(["First", "Wanderer", "Second"], hierarchy.Entities.Select(row => row.Label));
        Assert.Same(wanderer, hierarchy.Entities[1]);
        Assert.Equal(1, wanderer.Depth);
        Assert.Same(wanderer, hierarchy.Selected);
    }

    /// <summary>The engine's own entities are left out, and the header says how many.</summary>
    /// <remarks>
    /// <b>Nothing is concealed.</b> The total counts every entity in the world, so a panel showing
    /// four hundred of five hundred and eighty says so rather than quietly pretending the other
    /// hundred and eighty are not there.
    /// </remarks>
    [Fact]
    public void TheEnginesOwnEntitiesAreHiddenAndCounted()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Named(1, "Camera"),
            Snapshots.Engine(2),
            Snapshots.Engine(3),
        ]));

        Assert.Equal(["Camera"], hierarchy.Entities.Select(row => row.Label));
        Assert.Equal("1 of 3 entities", hierarchy.Summary);

        hierarchy.ShowEngineEntities = true;

        Assert.Equal(["Camera", "#2", "#3"], hierarchy.Entities.Select(row => row.Label));
        Assert.Equal("3 entities", hierarchy.Summary);
    }

    /// <summary>A game's entity under a hidden one is still shown, as a root.</summary>
    /// <remarks>
    /// Hiding a game's entity because of something the engine owns would be the opposite of the
    /// point. It cannot happen today — nothing parents a scene entity to a resource — and the rule
    /// is worth pinning before something does.
    /// </remarks>
    [Fact]
    public void AnEntityWhoseParentIsHiddenIsARoot()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Engine(1),
            Snapshots.Child(2, parent: 1, "Orphan"),
        ]));

        Assert.Equal(["Orphan"], hierarchy.Entities.Select(row => row.Label));
        Assert.Equal(0, hierarchy.Entities[0].Depth);
    }

    /// <summary>An entity whose parent is not in this page is a root too.</summary>
    [Fact]
    public void AnEntityWhoseParentIsNotInThePageIsARoot()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [Snapshots.Child(2, parent: 99, "Stray")], total: 2));

        Assert.Equal(["Stray"], hierarchy.Entities.Select(row => row.Label));
        Assert.Equal(0, hierarchy.Entities[0].Depth);
    }

    /// <summary>Everything can be opened or closed at once.</summary>
    [Fact]
    public void EverythingCanBeOpenedOrClosedAtOnce()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [
            Snapshots.Entity(1),
            Snapshots.Child(2, parent: 1),
            Snapshots.Child(3, parent: 2),
        ]));

        hierarchy.ExpandAll(false);
        Assert.Single(hierarchy.Entities);

        hierarchy.ExpandAll(true);
        Assert.Equal(3, hierarchy.Entities.Count);
    }

    /// <summary>
    /// A row switched off, itself or by something above it, says so, and is drawn faintly.
    /// </summary>
    [Fact]
    public void ARowSwitchedOffSaysSo()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [
                Snapshots.Carrying(1, "Lamp", ["Transform", "Disabled"]),
                Snapshots.Carrying(2, "Bulb", ["Transform", "DisabledByParent"], parent: 1),
                Snapshots.Carrying(3, "Crate", ["Transform"]),
            ]));

        Assert.Equal([true, true, false], hierarchy.Entities.Select(row => row.IsInactive));
    }
}
