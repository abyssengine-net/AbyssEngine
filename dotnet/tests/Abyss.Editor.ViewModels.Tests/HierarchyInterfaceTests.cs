using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The game's interface in the hierarchy: the UI documents the game shows listed, on asking and only
/// while it plays, under a heading of their own after the scenes and what is in none; looked at and
/// picked, and nothing of them arranged, deleted, copied or made under.
/// </summary>
public sealed class HierarchyInterfaceTests : IDisposable
{
    private static readonly SceneId Orbit = new(100);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-hierarchy-ui-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private static EntitySnapshot In(SceneId scene, uint index, string name, uint parent = 0, EntityKind kind = EntityKind.Ordinary) =>
        new(index, index, 0, name, parent, kind, null, uint.MaxValue, scene);

    /// <summary>
    /// What the world lists of the game's interface comes under the Game's Interface heading, after
    /// the scenes and what is in none, as what is in none does; and nothing of it can be arranged,
    /// deleted, duplicated, copied or made under.
    /// </summary>
    [Fact]
    public void TheGamesInterfaceIsHeadedOfItsOwnAndLeftAsItsDocumentsSayIt()
    {
        var hierarchy = new HierarchyViewModel();
        bool told = false;
        hierarchy.ShowInterfaceChanged += () => told = true;
        hierarchy.ShowInterface = true;
        Assert.True(told);

        hierarchy.Apply(Snapshots.Of(
            1,
            [
                In(Orbit, 1, "Main Camera"),
                In(SceneId.None, 2, "Comet"),
                In(SceneId.None, 3, "Screen", kind: EntityKind.Ui),
                In(SceneId.None, 4, "Cards", parent: 3, kind: EntityKind.Ui),
                In(SceneId.None, 5, "Card", parent: 4, kind: EntityKind.Ui),
            ],
            total: 5) with { Scenes = [new SceneSnapshot(Orbit, "orbit", string.Empty)] });
        hierarchy.ExpandEverything.Execute();

        Assert.Equal(["Main Camera", "Comet", "Screen", "Cards", "Card"], hierarchy.Entities.Select(row => row.Label));
        Assert.Equal(
            [("orbit", 0), (HierarchyViewModel.OutsideScenes, 1), (HierarchyViewModel.GamesInterface, 2)],
            hierarchy.Headings.Select(heading => (heading.Name, heading.At)));
        SceneHeadingViewModel heading = hierarchy.Headings[^1];
        Assert.True(heading.IsInterface && heading.IsOutside);
        Assert.False(hierarchy.Headings[1].IsInterface);

        EntityViewModel card = hierarchy.Entities.Single(row => row.Label == "Card");
        Assert.True(card.IsInterface);
        Assert.Contains("game's interface", hierarchy.Edits.WhyNotDragged(card), StringComparison.Ordinal);
        Assert.Contains("game's interface", hierarchy.Edits.WhyNotDeleted(card), StringComparison.Ordinal);
        Assert.Contains("game's interface", hierarchy.Edits.WhyNotMadeUnder(card), StringComparison.Ordinal);
        Assert.Contains("game's interface", hierarchy.Edits.WhyNotDuplicated(card), StringComparison.Ordinal);
        Assert.Contains("game's interface", hierarchy.Edits.WhyNotCopied(card), StringComparison.Ordinal);
        Assert.Contains("game's interface", hierarchy.Edits.WhyNotCut(card), StringComparison.Ordinal);
        Assert.False(hierarchy.Edits.Cut(card));
        Assert.Null(hierarchy.Edits.WhyNotDeleted(hierarchy.Entities.Single(row => row.Label == "Comet")));
        Assert.Null(hierarchy.Edits.WhyNotCut(hierarchy.Entities.Single(row => row.Label == "Comet")));
    }

    /// <summary>
    /// A UI document the game shows is no row of the hierarchy's while it is edited, nor as it plays
    /// until the hierarchy asks for the game's interface; asked for, its elements are listed under
    /// the heading, and as the game stops, no more.
    /// </summary>
    [Fact]
    public void TheEditorListsTheGamesInterfaceOnAskingAsItPlays()
    {
        Directory.CreateDirectory(Path.Combine(_root, "ui"));
        File.WriteAllText(Path.Combine(_root, "ui", "menu.ui"), UiDocumentFiles.New("ui/menu.ui"));
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        AssetGuid id = world.SceneLoader.Database.IdOf("ui/menu.ui");
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "ui/menu.ui", "guid": "{{id}}" } } } }
              ]
            }
            """));
        for (int frame = 0; frame < 2_000 && world.Ui.ShownCount == 0; frame++)
        {
            world.SceneLoader.Step();
            world.StepAsync(1f / 60f);
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(1, world.Ui.ShownCount);
        var editor = new EditorViewModel(new Immediately(world));
        string[] Rows()
        {
            editor.Refresh();
            editor.Show();
            editor.Hierarchy.ExpandEverything.Execute();
            return [.. editor.Hierarchy.Entities.Select(row => row.Label)];
        }

        Assert.DoesNotContain("Screen", Rows());
        editor.Hierarchy.ShowInterface = true;
        Assert.DoesNotContain("Screen", Rows());

        editor.Play.Report(PlayState.Playing);
        string[] playing = Rows();
        Assert.Contains("Screen", playing);
        Assert.Contains("Play", playing);
        Assert.Contains(editor.Hierarchy.Headings, heading => heading.IsInterface);

        editor.Hierarchy.ShowInterface = false;
        Assert.DoesNotContain("Screen", Rows());
        editor.Hierarchy.ShowInterface = true;
        editor.Play.Report(PlayState.Editing);
        Assert.DoesNotContain("Screen", Rows());
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
