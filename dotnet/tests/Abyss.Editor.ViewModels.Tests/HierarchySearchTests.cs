using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Finding something in a panel of four hundred rows.
/// </summary>
/// <remarks>
/// A search narrows the list to what was asked for, and a reveal shows a row named from elsewhere (a
/// viewport pick, a followed reference, a search result). Both meet the same obstacle: a row can be
/// hidden because its parent is closed, a search filters it, or it is the engine's and those are
/// hidden. Most tests here check the rule that a search hides rows without changing the tree, while a
/// reveal changes whatever it must.
/// </remarks>
public sealed class HierarchySearchTests
{
    /// <summary>A scene with a named root, three named children and two nameless ones.</summary>
    private static HierarchyViewModel Scene()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [
                Snapshots.Named(1, "Main Camera"),
                Snapshots.Named(2, "Cube Grid"),
                Snapshots.Child(3, 2, "Cube Left"),
                Snapshots.Child(4, 2, "Cube Right"),
                Snapshots.Child(5, 2),
                Snapshots.Child(6, 2),
            ]));

        return hierarchy;
    }

    private static string[] Labels(HierarchyViewModel hierarchy) =>
        [.. hierarchy.Entities.Select(row => row.Label)];

    /// <summary>A search shows what matched and the ancestors that lead to it.</summary>
    /// <remarks>
    /// <b>The ancestors are the point.</b> A bare list of matches is a list of rows with nowhere
    /// to be - the whole reason to search inside a tree rather than beside one is to find out
    /// where the answer lives.
    /// </remarks>
    [Fact]
    public void ASearchShowsWhatMatchedAndWhereItLives()
    {
        HierarchyViewModel hierarchy = Scene();

        hierarchy.Search = "left";

        Assert.Equal(["Cube Grid", "Cube Left"], Labels(hierarchy));
        Assert.Equal(1, hierarchy.Matched);
        Assert.True(hierarchy.Searching);

        // And the two are told apart, so a person can see which row they asked for.
        Assert.True(hierarchy.Entities[0].IsContext);
        Assert.False(hierarchy.Entities[1].IsContext);
        Assert.True(hierarchy.Entities[0].Emphasis < hierarchy.Entities[1].Emphasis);
    }

    /// <summary>The same box finds a name and finds a number.</summary>
    /// <remarks>
    /// A row reads as its name when it has one and as <c>#5</c> when it does not, and the search
    /// matches what the row reads - so there is one box rather than one per kind of identity.
    /// </remarks>
    [Fact]
    public void TheSameBoxFindsANameAndANumber()
    {
        HierarchyViewModel hierarchy = Scene();

        hierarchy.Search = "camera";
        Assert.Equal(["Main Camera"], Labels(hierarchy));

        hierarchy.Search = "#5";
        Assert.Equal(["Cube Grid", "#5"], Labels(hierarchy));

        // Case is ignored, because these are identifiers rather than prose.
        hierarchy.Search = "CUBE GRID";
        Assert.Equal(["Cube Grid"], Labels(hierarchy));
    }

    /// <summary>A match inside a closed subtree is still found.</summary>
    /// <remarks>
    /// <b>The test that decides whether the search is usable at all.</b> Respecting what was open
    /// would mean a search that only finds what was already visible, which is a search that answers
    /// the question you did not ask.
    /// </remarks>
    [Fact]
    public void AMatchInsideAClosedSubtreeIsStillFound()
    {
        HierarchyViewModel hierarchy = Scene();
        EntityViewModel root = hierarchy.Entities.Single(row => row.Label == "Cube Grid");

        root.IsExpanded = false;
        Assert.Equal(["Main Camera", "Cube Grid"], Labels(hierarchy));

        hierarchy.Search = "right";
        Assert.Equal(["Cube Grid", "Cube Right"], Labels(hierarchy));

        // Nothing was written to the tree: clearing the box puts back the closed subtree.
        Assert.False(root.IsExpanded);
        hierarchy.Search = string.Empty;
        Assert.Equal(["Main Camera", "Cube Grid"], Labels(hierarchy));
    }

    /// <summary>While searching, nothing offers to be collapsed.</summary>
    /// <remarks>
    /// The rows on screen are the result rather than the tree, so an arrow promising to close one
    /// would be promising something that does not happen. It comes back with the tree.
    /// </remarks>
    [Fact]
    public void NothingOffersToCollapseWhileSearching()
    {
        HierarchyViewModel hierarchy = Scene();
        Assert.True(hierarchy.Entities.Single(row => row.Label == "Cube Grid").CanCollapse);

        hierarchy.Search = "cube";

        EntityViewModel root = hierarchy.Entities.Single(row => row.Label == "Cube Grid");
        Assert.True(root.HasChildren);
        Assert.False(root.CanCollapse);

        hierarchy.Search = string.Empty;
        Assert.True(hierarchy.Entities.Single(row => row.Label == "Cube Grid").CanCollapse);
    }

    /// <summary>A search with no answers says so, and an empty world does not.</summary>
    /// <remarks>
    /// An empty list is ambiguous - a search that found nothing and a world holding nothing look
    /// identical - and the two want different words on screen.
    /// </remarks>
    [Fact]
    public void ASearchWithNoAnswersSaysSo()
    {
        HierarchyViewModel hierarchy = Scene();
        Assert.False(hierarchy.NothingMatches);

        hierarchy.Search = "zzz";

        Assert.Empty(hierarchy.Entities);
        Assert.True(hierarchy.NothingMatches);
        Assert.Equal(0, hierarchy.Matched);

        hierarchy.Search = string.Empty;
        Assert.False(hierarchy.NothingMatches);
        Assert.Equal(6, hierarchy.Entities.Count);
    }

    /// <summary>The header says how many answered and how many were asked.</summary>
    [Fact]
    public void TheHeaderSaysHowManyAnswered()
    {
        HierarchyViewModel hierarchy = Scene();
        Assert.Equal("6 entities", hierarchy.Summary);

        hierarchy.Search = "cube";
        Assert.Equal("3 matching · 6 of 6 entities", hierarchy.Summary);
    }

    /// <summary>A capture arriving mid-search does not disturb it.</summary>
    /// <remarks>
    /// The same rule every other refresh follows, applied to the one filter a person is holding in
    /// their hands: a search re-runs against the new rows rather than being cleared by them.
    /// </remarks>
    [Fact]
    public void ACaptureArrivingMidSearchDoesNotDisturbIt()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.Search = "left";

        EntityViewModel found = hierarchy.Entities[1];
        hierarchy.Selected = found;

        hierarchy.Apply(Snapshots.Of(
            2,
            [
                Snapshots.Named(1, "Main Camera"),
                Snapshots.Named(2, "Cube Grid"),
                Snapshots.Child(3, 2, "Cube Left"),
                Snapshots.Child(4, 2, "Cube Right"),
                Snapshots.Child(5, 2),
                Snapshots.Child(6, 2),
                Snapshots.Child(7, 2, "Cube Left Again"),
            ]));

        Assert.Equal("left", hierarchy.Search);
        Assert.Equal(["Cube Grid", "Cube Left", "Cube Left Again"], Labels(hierarchy));
        Assert.Same(found, hierarchy.Selected);
    }

    /// <summary>The engine's entities stay hidden unless they were asked for.</summary>
    /// <remarks>
    /// A search narrows what is listed; it does not overrule what a person has said they do not
    /// want to see. Turning the checkbox on brings them into the same search.
    /// </remarks>
    [Fact]
    public void ASearchDoesNotUncoverTheEnginesOwnEntities()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [Snapshots.Named(1, "Player"), Snapshots.Engine(2)],
            total: 2));

        hierarchy.Search = "#2";
        Assert.Empty(hierarchy.Entities);

        hierarchy.ShowEngineEntities = true;
        Assert.Equal(["#2"], Labels(hierarchy));
    }

    /// <summary>Clearing the search empties the box and puts the tree back.</summary>
    [Fact]
    public void ClearingTheSearchPutsTheTreeBack()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.Search = "left";

        hierarchy.ClearSearch.Execute();

        Assert.Equal(string.Empty, hierarchy.Search);
        Assert.False(hierarchy.Searching);
        Assert.Equal(6, hierarchy.Entities.Count);
    }

    /// <summary>Revealing an entity opens whatever it is inside and scrolls to it.</summary>
    /// <remarks>
    /// <b>This is what selecting from somewhere other than the list has to mean.</b> Setting the
    /// selection alone leaves a row that is not in the list, which reads as nothing having
    /// happened.
    /// </remarks>
    [Fact]
    public void RevealingAnEntityOpensWhateverItIsInside()
    {
        HierarchyViewModel hierarchy = Scene();
        List<EntityViewModel> scrolled = [];
        List<ulong> selected = [];
        hierarchy.ScrollTo += scrolled.Add;
        hierarchy.SelectionChanged += selected.Add;

        EntityViewModel root = hierarchy.Entities.Single(row => row.Label == "Cube Grid");
        root.IsExpanded = false;
        Assert.DoesNotContain(hierarchy.Entities, row => row.Label == "Cube Right");

        Assert.True(hierarchy.Reveal(4));

        Assert.True(root.IsExpanded);
        Assert.Equal("Cube Right", hierarchy.Selected?.Label);
        Assert.Equal("Cube Right", Assert.Single(scrolled).Label);
        Assert.Equal(4ul, selected[^1]);
    }

    /// <summary>Revealing clears a search that was hiding the row.</summary>
    /// <remarks>
    /// A search is a view somebody put on the tree and a reveal is a request to see one particular
    /// thing; when they disagree the request wins, because a reveal that revealed nothing would be
    /// a call that quietly failed.
    /// </remarks>
    [Fact]
    public void RevealingClearsASearchThatWasHidingTheRow()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.Search = "left";
        Assert.DoesNotContain(hierarchy.Entities, row => row.Label == "Main Camera");

        Assert.True(hierarchy.Reveal(1));

        Assert.Equal(string.Empty, hierarchy.Search);
        Assert.Equal("Main Camera", hierarchy.Selected?.Label);
        Assert.Contains(hierarchy.Entities, row => row.Label == "Main Camera");
    }

    /// <summary>Revealing keeps a search the row is listed under.</summary>
    /// <remarks>
    /// A rename undone reveals the entity renamed; emptying the search that found it would bring the
    /// list back whole under a box still reading the words. The ancestor counts too, because it is on
    /// screen as the way to what matched.
    /// </remarks>
    [Fact]
    public void RevealingKeepsASearchTheRowIsListedUnder()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.Search = "left";

        Assert.True(hierarchy.Reveal(3));
        Assert.Equal("left", hierarchy.Search);
        Assert.Equal("Cube Left", hierarchy.Selected?.Label);
        Assert.Equal(["Cube Grid", "Cube Left"], Labels(hierarchy));

        Assert.True(hierarchy.Reveal(2));
        Assert.Equal("left", hierarchy.Search);
        Assert.Equal("Cube Grid", hierarchy.Selected?.Label);
    }

    /// <summary>Revealing one of the engine's entities switches them on.</summary>
    [Fact]
    public void RevealingAnEngineEntitySwitchesThemOn()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [Snapshots.Named(1, "Player"), Snapshots.Engine(2)],
            total: 2));

        Assert.False(hierarchy.ShowEngineEntities);

        Assert.True(hierarchy.Reveal(2));

        Assert.True(hierarchy.ShowEngineEntities);
        Assert.Equal(2ul, hierarchy.SelectedId);
    }

    /// <summary>A search does not throw away what a person was looking at.</summary>
    /// <remarks>
    /// A search filters rows; it does not despawn them, so the selected row it hides stays picked
    /// and the inspector keeps it. The list stops highlighting, because there is nothing on screen
    /// to highlight, and the highlight comes back with the row.
    /// </remarks>
    [Fact]
    public void ASearchDoesNotThrowAwayTheSelection()
    {
        HierarchyViewModel hierarchy = Scene();
        List<ulong> announced = [];

        hierarchy.Selected = hierarchy.Entities.Single(row => row.Label == "Main Camera");
        hierarchy.SelectionChanged += announced.Add;

        hierarchy.Search = "left";

        // Off screen, still inspected, and nothing was announced - because nothing changed about
        // what is being looked at.
        Assert.Null(hierarchy.Selected);
        Assert.Equal(1ul, hierarchy.SelectedId);
        Assert.Empty(announced);

        hierarchy.Search = string.Empty;

        Assert.Equal("Main Camera", hierarchy.Selected?.Label);
        Assert.Equal(1ul, hierarchy.SelectedId);
        Assert.Empty(announced);
    }

    /// <summary>Despawning is still the one thing that ends a selection.</summary>
    /// <remarks>
    /// The other half of the rule above, and the reason it is a rule rather than "never clear it":
    /// an entity that has left the world is not off screen, it is gone, and an inspector still
    /// showing it would be showing something that is not there.
    /// </remarks>
    [Fact]
    public void DespawningStillEndsASelectionEvenMidSearch()
    {
        HierarchyViewModel hierarchy = Scene();
        List<ulong> announced = [];

        hierarchy.Selected = hierarchy.Entities.Single(row => row.Label == "Main Camera");
        hierarchy.SelectionChanged += announced.Add;
        hierarchy.Search = "left";

        hierarchy.Apply(Snapshots.Of(
            2,
            [
                Snapshots.Named(2, "Cube Grid"),
                Snapshots.Child(3, 2, "Cube Left"),
            ]));

        Assert.Equal(0ul, hierarchy.SelectedId);
        Assert.Equal(0ul, Assert.Single(announced));
    }

    /// <summary>Revealing something the list has never heard of says so rather than throwing.</summary>
    /// <remarks>
    /// Which is an entity that was despawned, or one past the end of the page the list is showing.
    /// The caller can then do something else - the editor shows it in the inspector anyway.
    /// </remarks>
    [Fact]
    public void RevealingSomethingUnknownSaysSo()
    {
        HierarchyViewModel hierarchy = Scene();

        Assert.False(hierarchy.Reveal(9999));
        Assert.Equal(0ul, hierarchy.SelectedId);
    }
    
    /// <summary>
    /// Enter in the search box picks the first row the search matched, not the row above it shown as
    /// the way to it, and brings it into view, leaving the search and every match on show. With no
    /// search, or nothing matched, it does nothing.
    /// </summary>
    [Fact]
    public void EnterPicksTheFirstMatchAndKeepsTheSearch()
    {
        HierarchyViewModel hierarchy = Scene();
        var kept = new List<ulong>();
        hierarchy.KeepInView += row => kept.Add(row.Id);

        hierarchy.PickFirstMatch();
        hierarchy.Search = "nothing is called this";
        hierarchy.PickFirstMatch();
        Assert.Empty(hierarchy.PickedIds);
        Assert.Empty(kept);

        hierarchy.Search = "left";
        hierarchy.PickFirstMatch();
        Assert.Equal([3UL], hierarchy.PickedIds);
        Assert.Equal([3UL], kept);
        Assert.Equal("left", hierarchy.Search);
        Assert.Equal(["Cube Grid", "Cube Left"], Labels(hierarchy));

        hierarchy.Search = "cube";
        hierarchy.PickFirstMatch();
        Assert.Equal([2UL], hierarchy.PickedIds);
    }
}
