using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The hierarchy heads each scene's entities with the scene, and the entities in no scene with
/// a heading of their own: folded and opened, searched, revealed, and dragged within a scene and
/// not out of it.
/// </summary>
public sealed class HierarchySceneTests
{
    private static readonly SceneId Orbit = new(100);
    private static readonly SceneId Moons = new(200);

    private static readonly SceneSnapshot[] Both =
    [
        new(Orbit, "orbit", @"C:\games\orbit\assets\scenes\orbit.scene"),
        new(Moons, "moons", string.Empty),
    ];

    private static EntitySnapshot In(
        SceneId scene,
        uint index,
        string name,
        uint parent = 0,
        EntityKind kind = EntityKind.Ordinary) =>
        new(index, index, 0, name, parent, kind, null, uint.MaxValue, scene);

    /// <summary>
    /// orbit: Main Camera, and Orbits with Middle and Pyramid under it; moons: Moon; in no scene,
    /// Comet, and an entity of the engine's own.
    /// </summary>
    private static InspectionSnapshot Captured(long sequence = 1) =>
        Snapshots.Of(
            sequence,
            [
                In(Orbit, 1, "Main Camera"),
                In(Orbit, 2, "Orbits"),
                In(Orbit, 3, "Middle", parent: 2),
                In(Orbit, 4, "Pyramid", parent: 2),
                In(Moons, 5, "Moon"),
                In(SceneId.None, 6, "Comet"),
                In(SceneId.None, 7, "Bookkeeping", kind: EntityKind.Engine),
            ],
            total: 9) with { Scenes = Both };

    private static HierarchyViewModel Headed()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Captured());
        return hierarchy;
    }

    private static List<string> Rows(HierarchyViewModel hierarchy) => [.. hierarchy.Entities.Select(row => row.Label)];

    private static List<(string Name, int At)> Headings(HierarchyViewModel hierarchy) =>
        [.. hierarchy.Headings.Select(heading => (heading.Name, heading.At))];

    private static EntityViewModel Row(HierarchyViewModel hierarchy, ulong id) =>
        hierarchy.Entities.Single(row => row.Id == id);

    private static SceneHeadingViewModel Heading(HierarchyViewModel hierarchy, string name) =>
        hierarchy.Headings.Single(heading => heading.Name == name);

    /// <summary>
    /// Each scene is headed in the order they were made, its entities under it in their order, and
    /// those in no scene last; a scene is an entity, and is not counted among those listed.
    /// </summary>
    [Fact]
    public void EachSceneIsHeadedOverItsEntitiesAndThoseInNoneComeLast()
    {
        HierarchyViewModel hierarchy = Headed();

        Assert.Equal(["Main Camera", "Orbits", "Middle", "Pyramid", "Moon", "Comet"], Rows(hierarchy));
        Assert.Equal([("orbit", 0), ("moons", 4), (HierarchyViewModel.OutsideScenes, 5)], Headings(hierarchy));
        Assert.Equal([2, 1, 1], hierarchy.Headings.Select(heading => heading.Count));
        Assert.Equal(@"C:\games\orbit\assets\scenes\orbit.scene", Heading(hierarchy, "orbit").Path);
        Assert.True(Heading(hierarchy, HierarchyViewModel.OutsideScenes).IsOutside);
        Assert.Equal(7, hierarchy.Total);
        Assert.Equal(0, Row(hierarchy, 1).Depth);
        Assert.Equal(1, Row(hierarchy, 3).Depth);
    }

    /// <summary>
    /// A scene with nothing in it is headed all the same; the entities in no scene are only when
    /// there are some to list, the engine's own once they are shown.
    /// </summary>
    [Fact]
    public void AnEmptySceneIsHeadedAndNoSceneOnlyWithSomethingInIt()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [In(Orbit, 1, "Main Camera"), In(SceneId.None, 7, "Bookkeeping", kind: EntityKind.Engine)])
            with { Scenes = [new(Orbit, "orbit", ""), new(Moons, "Untitled", "")] });

        Assert.Equal([("orbit", 0), ("Untitled", 1)], Headings(hierarchy));

        hierarchy.ShowEngineEntities = true;
        Assert.Equal([("orbit", 0), ("Untitled", 1), (HierarchyViewModel.OutsideScenes, 1)], Headings(hierarchy));
        Assert.Equal(["Main Camera", "Bookkeeping"], Rows(hierarchy));
    }

    /// <summary>
    /// Folding a scene hides its rows and keeps what is picked, as a search does; the headings after
    /// it come up. Opening it brings the rows back as they were.
    /// </summary>
    [Fact]
    public void FoldingASceneHidesItsRowsAndKeepsWhatIsPicked()
    {
        HierarchyViewModel hierarchy = Headed();
        hierarchy.Click(Row(hierarchy, 4));

        hierarchy.Fold(Heading(hierarchy, "orbit"), false);

        Assert.Equal(["Moon", "Comet"], Rows(hierarchy));
        Assert.Equal([("orbit", 0), ("moons", 0), (HierarchyViewModel.OutsideScenes, 1)], Headings(hierarchy));
        Assert.Equal(4UL, hierarchy.SelectedId);
        Assert.False(Heading(hierarchy, "orbit").IsExpanded);

        hierarchy.Apply(Captured(2));
        Assert.False(Heading(hierarchy, "orbit").IsExpanded, "folded through a capture");

        hierarchy.Fold(Heading(hierarchy, "orbit"), true);
        Assert.Equal(["Main Camera", "Orbits", "Middle", "Pyramid", "Moon", "Comet"], Rows(hierarchy));
        Assert.True(Row(hierarchy, 4).IsPicked);
    }

    /// <summary>Revealing an entity in a folded scene opens the scene, as it opens a closed parent.</summary>
    [Fact]
    public void RevealingAnEntityInAFoldedSceneOpensIt()
    {
        HierarchyViewModel hierarchy = Headed();
        hierarchy.Fold(Heading(hierarchy, "orbit"), false);

        Assert.True(hierarchy.Reveal(3));

        Assert.True(Heading(hierarchy, "orbit").IsExpanded);
        Assert.Contains("Middle", Rows(hierarchy));
        Assert.Equal(3UL, hierarchy.SelectedId);
    }

    /// <summary>A search heads only the scenes with something listed, and looks inside a folded one.</summary>
    [Fact]
    public void ASearchHeadsOnlyTheScenesWithSomethingListed()
    {
        HierarchyViewModel hierarchy = Headed();
        hierarchy.Fold(Heading(hierarchy, "orbit"), false);

        hierarchy.Search = "Moon";
        Assert.Equal([("moons", 0)], Headings(hierarchy));
        Assert.Equal(["Moon"], Rows(hierarchy));

        hierarchy.Search = "Pyramid";
        Assert.Equal([("orbit", 0)], Headings(hierarchy));
        Assert.Equal(["Orbits", "Pyramid"], Rows(hierarchy));

        hierarchy.Search = string.Empty;
        Assert.Equal(["Moon", "Comet"], Rows(hierarchy));
    }

    /// <summary>
    /// Expanding everything opens the headings too; collapsing everything leaves them open, so each
    /// scene's entities with no parent are what is left.
    /// </summary>
    [Fact]
    public void ExpandingEverythingOpensTheHeadings()
    {
        HierarchyViewModel hierarchy = Headed();
        hierarchy.Fold(Heading(hierarchy, "moons"), false);

        hierarchy.ExpandAll(false);
        Assert.Equal(["Main Camera", "Orbits", "Comet"], Rows(hierarchy));
        Assert.True(Heading(hierarchy, "orbit").IsExpanded);

        hierarchy.ExpandAll(true);
        Assert.Equal(["Main Camera", "Orbits", "Middle", "Pyramid", "Moon", "Comet"], Rows(hierarchy));
        Assert.True(Heading(hierarchy, "moons").IsExpanded);
    }

    /// <summary>A world with no scene is listed as it always was, with no heading.</summary>
    [Fact]
    public void AWorldWithNoSceneHasNoHeadings()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [Snapshots.Named(1, "Light"), Snapshots.Child(2, 1, "Bulb")]));

        Assert.Empty(hierarchy.Headings);
        Assert.Equal(["Light", "Bulb"], Rows(hierarchy));
    }

    /// <summary>
    /// A row is dragged within its scene and not out of it - beside or under a row of another
    /// scene, or of none, is refused, saying which scene it is in; and below the last of a scene's
    /// rows is the end of that scene, not before the next scene's first.
    /// </summary>
    [Fact]
    public void AnEntityIsDraggedWithinItsSceneAndNotOutOfIt()
    {
        HierarchyViewModel hierarchy = Headed();
        EntityViewModel camera = Row(hierarchy, 1);
        EntityViewModel orbits = Row(hierarchy, 2);

        HierarchyDrop? comet = hierarchy.Edits.DropAt(Row(hierarchy, 6), camera, DropSide.Above);
        Assert.False(comet!.CanDrop);
        Assert.Equal("Comet is in no scene, and an entity is not moved to another scene by dragging", comet.Refused);

        HierarchyDrop? moon = hierarchy.Edits.DropAt(Row(hierarchy, 5), orbits, DropSide.Onto);
        Assert.Equal("Moon is in moons, and an entity is not moved to another scene by dragging", moon!.Refused);

        Assert.True(hierarchy.Edits.DropAt(camera, Row(hierarchy, 4), DropSide.Onto)!.CanDrop);

        orbits.IsExpanded = false;
        HierarchyDrop? last = hierarchy.Edits.DropAt(camera, orbits, DropSide.Below);
        Assert.Equal(new Placement(0, 0), last!.To);
    }

    /// <summary>
    /// An instance of a prefab, and what its prefab supplied in it however deep, is its prefab's,
    /// which its rows are drawn in the teal of; what the scene added inside it is not, nor anything
    /// else.
    /// </summary>
    [Fact]
    public void AnInstanceAndWhatIsInItAreTheirPrefabs()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [
                Snapshots.Carrying(1, "Pylon", ["PrefabInstance", "Transform"]),
                Snapshots.Carrying(2, "Lamp", ["PrefabPart", "Transform"], parent: 1),
                Snapshots.Carrying(3, "Bulb", ["PrefabPart", "Transform"], parent: 2),
                Snapshots.Carrying(4, "Sign", ["Transform"], parent: 2),
                Snapshots.Carrying(5, "Crate", ["Transform"]),
            ]));

        Assert.Equal(
            [true, true, true, false, false],
            hierarchy.Entities.Select(row => row.IsInPrefab));
        Assert.Equal(
            [false, true, true, false, false],
            hierarchy.Entities.Select(row => row.IsPrefabPart));
    }

    /// <summary>
    /// What the scene added inside an instance is the scene's to drag, cut, copy, duplicate and
    /// delete; what the prefab supplied there is not, and each says whose it is.
    /// </summary>
    [Fact]
    public void WhatTheSceneAddedInsideAnInstanceIsItsToMove()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [
                Snapshots.Carrying(1, "Pylon", ["PrefabInstance", "Transform"]),
                Snapshots.Carrying(2, "Lamp", ["PrefabPart", "Transform"], parent: 1),
                Snapshots.Carrying(3, "Sign", ["Transform"], parent: 2),
            ]));

        EntityViewModel lamp = hierarchy.Entities.Single(row => row.Id == 2);
        EntityViewModel sign = hierarchy.Entities.Single(row => row.Id == 3);
        Func<EntityViewModel, string?>[] asks =
        [
            hierarchy.Edits.WhyNotDragged,
            hierarchy.Edits.WhyNotCut,
            hierarchy.Edits.WhyNotCopied,
            hierarchy.Edits.WhyNotDuplicated,
            hierarchy.Edits.WhyNotDeleted,
        ];

        Assert.All(asks, ask => Assert.Null(ask(sign)));
        Assert.All(asks, ask => Assert.Contains("instance of a prefab, Pylon", ask(lamp), StringComparison.Ordinal));
    }

    /// <summary>
    /// A scene is unloaded from its heading only while the game plays, and not the one that is
    /// open, which Stop puts back; the entities in no scene are no scene to unload.
    /// </summary>
    [Fact]
    public void OnlyASceneTheGameLoadedIsUnloadedFromItsHeading()
    {
        using World world = World.Create();
        SceneId open = world.CreateScene("orbit", string.Empty);
        SceneId loaded = world.CreateScene("moons", string.Empty);
        var editor = new EditorViewModel(new Immediately(world)) { OpenScene = open };

        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1, [In(SceneId.None, 6, "Comet")])
            with { Scenes = [new(open, "orbit", ""), new(loaded, "moons", "")] });

        SceneHeadingViewModel orbit = Heading(hierarchy, "orbit");
        SceneHeadingViewModel moons = Heading(hierarchy, "moons");
        SceneHeadingViewModel outside = Heading(hierarchy, HierarchyViewModel.OutsideScenes);

        Assert.Equal("A scene is unloaded while the game plays; Stop puts back what was open", editor.WhyNotUnloaded(moons));
        Assert.False(editor.Unload(moons));

        editor.Play.Report(PlayState.Playing);
        Assert.Equal("orbit is the scene that is open, which Stop puts back as it was", editor.WhyNotUnloaded(orbit));
        Assert.Equal("What is in no scene is not unloaded with one", editor.WhyNotUnloaded(outside));
        Assert.Null(editor.WhyNotUnloaded(moons));

        // As a game unloads one: hidden at once, and gone over the frames after.
        Assert.True(editor.Unload(moons));
        Assert.Equal(SceneState.Unloading, world.SceneLoader.StateOf(loaded));
        world.SceneLoader.Step();
        Assert.Equal([open], world.Scenes());

        // One unloading already says so; and unloaded by the game in between, it is nothing to unload,
        // and nothing goes wrong.
        hierarchy.Apply(Snapshots.Of(2, [In(SceneId.None, 6, "Comet")])
            with { Scenes = [new(open, "orbit", ""), new(loaded, "moons", "", SceneState.Unloading, 1f)] });
        Assert.Equal("moons is being unloaded already", editor.WhyNotUnloaded(moons));
        hierarchy.Apply(Snapshots.Of(3, [In(SceneId.None, 6, "Comet")])
            with { Scenes = [new(open, "orbit", ""), new(loaded, "moons", "")] });
        Assert.True(editor.Unload(moons));
        world.SceneLoader.Step();
        Assert.Equal([open], world.Scenes());
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
