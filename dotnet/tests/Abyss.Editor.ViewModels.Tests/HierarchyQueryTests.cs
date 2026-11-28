using System.Collections;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Finding an entity by what it carries, rather than by what it is called.
/// </summary>
/// <remarks>
/// <para>
/// The question somebody has in front of four hundred entities is "which of these has a
/// <c>Spin</c> on it", and the answer to that is in the world rather than in anything a person
/// typed onto the entity.
/// </para>
/// <para>
/// The syntax is <c>t:</c> for part of a component's name, <c>t=</c> for all of it, spaces between
/// terms and every term required, and <see cref="EntityQuery"/> says why each piece is as it is.
/// These tests are about the behavior a person sees; the last one is about the cost, because a
/// search that asked about every row every capture would be the thing that made the panel slow.
/// </para>
/// </remarks>
public sealed class HierarchyQueryTests
{
    private static readonly string[] Plain = ["GlobalTransform", "Transform"];
    private static readonly string[] Spinning = ["GlobalTransform", "Spin", "Transform"];
    private static readonly string[] Lit = ["GlobalTransform", "PointLight", "Transform"];
    private static readonly string[] Seeing = ["Camera3d", "GlobalTransform", "Transform"];

    /// <summary>
    /// A camera, a grid, and under the grid two spinning cubes, a still one and a lamp.
    /// </summary>
    private static HierarchyViewModel Scene()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, Rows(Plain)));
        return hierarchy;
    }

    /// <summary>The scene's rows, with the right-hand cube carrying whatever it is given.</summary>
    private static EntitySnapshot[] Rows(IReadOnlyList<string> right) =>
    [
        Snapshots.Carrying(1, "Main Camera", Seeing),
        Snapshots.Carrying(2, "Cube Grid", Plain),
        Snapshots.Carrying(3, "Cube Left", Spinning, parent: 2),
        Snapshots.Carrying(4, "Cube Right", right, parent: 2),
        Snapshots.Carrying(5, "Lamp Left", Lit, parent: 2),
        Snapshots.Carrying(6, null, Spinning, parent: 2),
    ];

    private static string[] Labels(HierarchyViewModel hierarchy) =>
        [.. hierarchy.Entities.Select(row => row.Label)];

    /// <summary>A search finds what an entity carries, and shows where it lives.</summary>
    /// <remarks>
    /// Including the nameless one - which a search by name could only have found by its number,
    /// and only if somebody already knew the number.
    /// </remarks>
    [Fact]
    public void ASearchFindsWhatAnEntityCarries()
    {
        HierarchyViewModel hierarchy = Scene();

        hierarchy.Search = "t:spin";

        Assert.Equal(["Cube Grid", "Cube Left", "#6"], Labels(hierarchy));
        Assert.Equal(2, hierarchy.Matched);

        // The grid carries no spin; it is there because two of its children do.
        Assert.True(hierarchy.Entities[0].IsContext);
        Assert.False(hierarchy.Entities[1].IsContext);
    }

    /// <summary>A component and a name narrow each other, in either order.</summary>
    [Fact]
    public void AComponentAndANameNarrowEachOther()
    {
        HierarchyViewModel hierarchy = Scene();

        hierarchy.Search = "t:spin left";
        Assert.Equal(["Cube Grid", "Cube Left"], Labels(hierarchy));

        hierarchy.Search = "left t:light";
        Assert.Equal(["Cube Grid", "Lamp Left"], Labels(hierarchy));

        // Two components are two conditions, and one entity has to meet both.
        hierarchy.Search = "t:spin t:light";
        Assert.True(hierarchy.NothingMatches);
    }

    /// <summary>A name in any script is found, whatever case it is typed in.</summary>
    /// <remarks>
    /// The person using this editor types Russian. The comparison ignores case ordinally, which
    /// folds Cyrillic and Greek as it folds Latin - including <c>ё</c>, which a comparison that only
    /// knew the basic alphabet would miss.
    /// </remarks>
    [Fact]
    public void ANameInAnyScriptIsFoundInAnyCase()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1,
        [
            Snapshots.Carrying(1, "Куб", Plain),
            Snapshots.Carrying(2, "Ёлка", Plain),
            Snapshots.Carrying(3, "Ωμέγα", Plain),
            Snapshots.Carrying(4, "Cube", Plain),
        ]));

        hierarchy.Search = "куб";
        Assert.Equal(["Куб"], Labels(hierarchy));

        hierarchy.Search = "КУБ";
        Assert.Equal(["Куб"], Labels(hierarchy));

        hierarchy.Search = "ёл";
        Assert.Equal(["Ёлка"], Labels(hierarchy));

        hierarchy.Search = "ΩΜΈΓΑ";
        Assert.Equal(["Ωμέγα"], Labels(hierarchy));
    }

    /// <summary><c>t:</c> is part of a name and <c>t=</c> is all of it.</summary>
    /// <remarks>
    /// Part of a name is what somebody typing wants - results arrive with the first few letters -
    /// and all of it is what somebody who knows exactly what they mean wants, because
    /// <c>t:transform</c> also finds every <c>GlobalTransform</c>.
    /// </remarks>
    [Fact]
    public void PartOfANameIsNotAllOfIt()
    {
        HierarchyViewModel hierarchy = Scene();

        hierarchy.Search = "t:light";
        Assert.Equal(1, hierarchy.Matched);

        hierarchy.Search = "t=light";
        Assert.True(hierarchy.NothingMatches);

        // Case is ignored in both, because these are identifiers rather than prose.
        hierarchy.Search = "t=POINTLIGHT";
        Assert.Equal(["Cube Grid", "Lamp Left"], Labels(hierarchy));
    }

    /// <summary>
    /// A game's component is named in full, <c>Abyss.Orbit.Wobble</c>: <c>t=</c> names it by that or
    /// by its own name, and by no other part of it.
    /// </summary>
    [Fact]
    public void AComponentNamedInFullIsNamedByItsOwnNameToo()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, Rows(["Abyss.Orbit.Wobble", "Transform"])));

        foreach (string named in new[] { "t=abyss.orbit.wobble", "t=Wobble", "t:orbit" })
        {
            hierarchy.Search = named;
            Assert.Equal(["Cube Grid", "Cube Right"], Labels(hierarchy));
        }

        hierarchy.Search = "t=Orbit";
        Assert.True(hierarchy.NothingMatches);
        hierarchy.Search = "t=Orbit.Wobble";
        Assert.True(hierarchy.NothingMatches);
    }

    /// <summary><c>type:</c> spelled out works as well as <c>t:</c>, in any case.</summary>
    [Fact]
    public void TypeSpelledOutWorksAsWellAsT()
    {
        HierarchyViewModel hierarchy = Scene();

        string[] spellings = ["t:spin", "T:Spin", "type:spin", "TYPE:SPIN"];

        foreach (string typed in spellings)
        {
            hierarchy.Search = typed;
            Assert.Equal(2, hierarchy.Matched);
        }

        hierarchy.Search = "type=Spin";
        Assert.Equal(2, hierarchy.Matched);
    }

    /// <summary>A prefix with nothing after it is not a search yet.</summary>
    /// <remarks>
    /// <c>t:</c> is what the box holds for the moment between the colon and the first letter of a
    /// component's name. Treating it as a search would empty the panel for one keystroke and fill it
    /// again on the next, and the flash would be the only thing a person noticed.
    /// </remarks>
    [Fact]
    public void APrefixWithNothingAfterItIsNotASearchYet()
    {
        HierarchyViewModel hierarchy = Scene();

        string[] unfinished = ["t:", "type:", "t=", "   "];

        foreach (string typed in unfinished)
        {
            hierarchy.Search = typed;

            Assert.False(hierarchy.Searching);
            Assert.False(hierarchy.NothingMatches);
            Assert.Equal(6, hierarchy.Entities.Count);
            Assert.True(hierarchy.Entities.Single(row => row.Label == "Cube Grid").CanCollapse);
        }
    }

    /// <summary>A colon in a name is still a name.</summary>
    /// <remarks>
    /// A term with a prefix the search does not know is looked for in the row, because
    /// <c>Door:Left</c> is a name somebody can give an entity - and a mistyped prefix then finds
    /// nothing, which the panel says.
    /// </remarks>
    [Fact]
    public void AColonInANameIsStillAName()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [Snapshots.Carrying(1, "Door:Left", Plain), Snapshots.Carrying(2, "Door:Right", Plain)]));

        hierarchy.Search = "door:left";
        Assert.Equal(["Door:Left"], Labels(hierarchy));

        hierarchy.Search = "tpye:spin";
        Assert.True(hierarchy.NothingMatches);
    }

    /// <summary>An entity that gains a component joins the result on the next capture.</summary>
    /// <remarks>
    /// The answer comes from the world, so it moves when the world does - and the search stays
    /// where it is, the rule every refresh already follows.
    /// </remarks>
    [Fact]
    public void AnEntityThatGainsAComponentJoinsTheResult()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.Search = "t:spin";
        Assert.DoesNotContain("Cube Right", Labels(hierarchy));

        hierarchy.Apply(Snapshots.Of(2, Rows(Spinning)));

        Assert.Equal("t:spin", hierarchy.Search);
        Assert.Contains("Cube Right", Labels(hierarchy));
        Assert.Equal(3, hierarchy.Matched);
    }

    /// <summary>What an entity carries is asked about once per list, not once per row.</summary>
    /// <remarks>
    /// <b>This is the one that keeps the panel usable on a big scene.</b> A capture hands every
    /// entity carrying the same components the same list, so four hundred cubes in one archetype
    /// are one question - and the rebuild behind a search runs ten times a second.
    /// </remarks>
    [Fact]
    public void WhatAnEntityCarriesIsAskedOncePerList()
    {
        var shared = new Counting(Spinning);
        var hierarchy = new HierarchyViewModel();

        hierarchy.Apply(Snapshots.Of(
            1,
            [.. Enumerable.Range(1, 400).Select(index =>
                Snapshots.Carrying((uint)index, $"Cube {index}", shared))]));

        Assert.Equal(0, shared.Asked);

        hierarchy.Search = "t:spin";

        Assert.Equal(400, hierarchy.Matched);
        Assert.Equal(1, shared.Asked);
    }

    /// <summary>A list that counts how many times it has been read through.</summary>
    private sealed class Counting(IReadOnlyList<string> names) : IReadOnlyList<string>
    {
        public int Asked { get; private set; }

        public int Count => names.Count;

        public string this[int index] => names[index];

        public IEnumerator<string> GetEnumerator()
        {
            Asked++;
            return names.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
