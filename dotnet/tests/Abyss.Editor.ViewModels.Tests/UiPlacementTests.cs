using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A UI document placed in the one open on its own: an instance of it under the element it was let go
/// of on, or the top one, its rows a prefab's, and taken back by an undo; refused while none is open,
/// for the document open itself, and for one that holds it, which would then hold itself.
/// </summary>
public sealed class UiPlacementTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-placement-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiPlacementTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "ui"));
        Directory.CreateDirectory(Path.Combine(_root, "scripts"));
        Write("menu.ui", "11111111111111111111111111111111", """
            {
              "abyssScene": 14,
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": {} } },
                { "id": 2, "name": "List", "parent": 0, "components": { "Node": {} } }
              ]
            }
            """);
        Write("card.ui", "22222222222222222222222222222222", """
            {
              "abyssScene": 14,
              "assets": [],
              "entities": [
                { "id": 21, "name": "Card", "components": { "Node": {}, "Button": {} } },
                { "id": 22, "name": "Name", "parent": 0, "components": { "Text": { "0": "Card" } } }
              ]
            }
            """);
        Write("frame.ui", "33333333333333333333333333333333", """
            {
              "abyssScene": 14,
              "assets": [ { "name": "menu", "kind": "prefab", "path": "ui/menu.ui", "guid": "11111111111111111111111111111111" } ],
              "entities": [
                { "id": 31, "name": "Frame", "components": { "Node": {} } },
                { "id": 32, "name": "Menu", "parent": 0, "prefab": "menu" }
              ]
            }
            """);
        Write("outer.ui", "44444444444444444444444444444444", """
            {
              "abyssScene": 14,
              "assets": [ { "name": "frame", "kind": "prefab", "path": "ui/frame.ui", "guid": "33333333333333333333333333333333" } ],
              "entities": [
                { "id": 41, "name": "Outer", "components": { "Node": {} } },
                { "id": 42, "name": "Frame", "parent": 0, "prefab": "frame" }
              ]
            }
            """);
    }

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

    /// <summary>
    /// A card placed in the menu open on its own is an instance of it under the element it was let go
    /// of on, named after its file, its rows a prefab's and picked as it arrives; another goes under the
    /// top element; an undo takes it back. The menu itself, and what holds it at any depth, are refused,
    /// and anything while no document is open.
    /// </summary>
    [Fact]
    public void ADocumentIsPlacedInTheOneOpenUnlessItWouldHoldItself()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "ui", "menu.ui"))), scene, database, PrefabSource.None);
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, scene, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(_root, database, ["scripts"]);

        Assert.Contains("open on its own", editor.WhyNotPlaced("ui/card.ui"), StringComparison.Ordinal);
        Assert.False(editor.Place("ui/card.ui", null));

        editor.EnterStage(new DocumentStage("ui/menu.ui", scene));
        Show(editor);
        Assert.Equal("menu is the document open, which cannot hold itself", editor.WhyNotPlaced("ui/menu.ui"));
        Assert.Equal("frame holds menu, which would then hold itself", editor.WhyNotPlaced("ui/frame.ui"));
        Assert.Equal("outer holds menu, which would then hold itself", editor.WhyNotPlaced("ui/outer.ui"));
        Assert.False(editor.Place("ui/frame.ui", null));
        Assert.Null(editor.WhyNotPlaced("ui/card.ui"));

        EntityViewModel top = editor.Hierarchy.Entities.Single(row => row.Label == "Screen");
        EntityViewModel list = editor.Hierarchy.Entities.Single(row => row.Label == "List");
        Assert.True(editor.Place("ui/card.ui", list));
        Assert.True(editor.Place("ui/card.ui", null));
        Show(editor);

        Assert.Equal(2, Instances(world, scene).Length);
        EntityViewModel first = Assert.Single(editor.Hierarchy.ChildrenOf(list.Id));
        Assert.Equal("card", first.Label);
        Assert.True(first.IsInPrefab);
        Assert.True(Assert.Single(editor.Hierarchy.ChildrenOf(first.Id)).IsInPrefab, "its parts are the template's");
        EntityViewModel second = editor.Hierarchy.ChildrenOf(top.Id)[^1];
        Assert.Equal(("card", true), (second.Label, second.IsInPrefab));
        Assert.Equal(second.Id, editor.Hierarchy.SelectedId);

        editor.History.Undo.Execute(null);
        Show(editor);
        Assert.Single(Instances(world, scene));
    }

    /// <summary>The roots of the instances in <paramref name="scene"/>.</summary>
    private static ulong[] Instances(World world, SceneId scene)
    {
        ComponentId mark = world.ComponentByName("PrefabInstance")!.Value;
        return [.. SceneFile.EntitiesIn(world, scene).Where(entity => world.ComponentsOf(entity).Any(held => held.Value == mark.Value))];
    }

    private void Write(string name, string guid, string text)
    {
        File.WriteAllText(Path.Combine(_root, "ui", name), text);
        File.WriteAllText(Path.Combine(_root, "ui", name + ".abyss"), $$"""{ "version": 3, "guid": "{{guid}}" }""");
    }

    private static void Show(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
