using System.Globalization;
using System.Text.Json.Nodes;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A UI document opened to be edited: built into a draft scene whose every element no query sees,
/// what is put in it after a draft too, and written back to its file as it was, its class kept.
/// </summary>
public sealed class UiDocumentDraftTests : IDisposable
{
    private const string Menu = """
        {
          "abyssScene": 9,
          "ui": { "class": "Settings" },
          "assets": [],
          "entities": [
            { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 }, "flex_direction": "Column" }, "UiStyleSheets": { "sheets": [ { "css": "ui/menu.css" } ] } } },
            { "id": 2, "name": "Title", "parent": 0, "components": { "Text": { "0": "Settings" }, "TextFont": { "font_size": { "Px": 48.0 } } } },
            { "id": 3, "name": "Resume", "parent": 0, "components": { "Node": { "width": { "Px": 120.0 }, "height": { "Px": 30.0 } }, "Button": {}, "UiClasses": { "0": "button" }, "UiFocusFirst": {}, "UiNavigation": { "down": "Music" } } },
            { "id": 4, "name": "Label", "parent": 2, "components": { "Text": { "0": "Resume" } } },
            { "id": 5, "name": "Music", "parent": 0, "components": { "Node": { "width": { "Px": 40.0 }, "height": { "Px": 20.0 } }, "Checkbox": {} } },
            { "id": 6, "name": "Volume", "parent": 0, "components": { "Node": { "width": { "Px": 200.0 }, "height": { "Px": 20.0 } }, "Slider": {}, "SliderValue": { "0": 0.5 }, "SliderStep": { "0": 0.1 } } },
            { "id": 7, "name": "Name", "parent": 0, "components": { "Node": { "width": { "Px": 200.0 }, "height": { "Px": 30.0 } }, "UiTextField": { "value": "Wanderer", "max_characters": 16 } } }
          ]
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-draft-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiDocumentDraftTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "ui"));
        File.WriteAllText(Path.Combine(_root, "ui", "menu.css"), ".button { width: 50px; }");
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

    private World Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        return world;
    }

    private string Written(string name, string text)
    {
        string path = Path.Combine(_root, "ui", name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Each entity of the world in <paramref name="scene"/>, by its kind.</summary>
    private static List<EntityKind> KindsIn(World world, SceneId scene)
    {
        var rows = new EntityRow[4096];
        int written = world.Entities(0, rows, out _);
        return [.. rows[..written].Where(row => row.Scene == scene).Select(row => row.Flags)];
    }

    /// <summary>A document's entities as text that says the same whatever order its keys are in and however its numbers are written.</summary>
    private static string Entities(string path) =>
        string.Join("\n", JsonNode.Parse(File.ReadAllText(path))!["entities"]!.AsArray().Select(Plain));

    private static string Plain(JsonNode? node) => node switch
    {
        JsonObject o => "{" + string.Join(",", o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}:{Plain(p.Value)}")) + "}",
        JsonArray a => "[" + string.Join(",", a.Select(Plain)) + "]",
        JsonValue v when v.TryGetValue(out double number) => number.ToString(CultureInfo.InvariantCulture),
        null => "null",
        _ => node.ToJsonString(),
    };

    /// <summary>
    /// A document opened is a draft scene named as its file is, its every element a draft, and what
    /// is put in it after is one too; its class is the file's.
    /// </summary>
    [Fact]
    public void ADocumentOpenedIsADraftAndWhatIsPutInItIsToo()
    {
        using World world = Editor();
        string path = Written("settings.ui", Menu);

        (SceneId scene, string? named) = UiDocumentDraft.Open(world, path, AssetDatabase.Open(_root), PrefabSource.None);

        Assert.Equal("Settings", named);
        Assert.Equal("settings.ui", world.SceneName(scene));
        List<EntityKind> kinds = KindsIn(world, scene);
        Assert.Equal(7, kinds.Count);
        Assert.All(kinds, kind => Assert.True(kind.HasFlag(EntityKind.Draft)));

        SceneDocument more = SceneJson.Parse("""
            { "abyssScene": 9, "assets": [], "entities": [ { "id": 9, "name": "More", "components": { "Node": {} } } ] }
            """);
        SceneFile.Apply(world, more, scene, AssetDatabase.Empty, PrefabSource.None);
        Assert.Equal(8, KindsIn(world, scene).Count(kind => kind.HasFlag(EntityKind.Draft)));
    }

    /// <summary>
    /// A document opened and written again is what it was — its elements, their names, their
    /// components and their values — and keeps its class, or takes the one it is given.
    /// </summary>
    [Fact]
    public void ADocumentWrittenAgainIsWhatItWas()
    {
        using World world = Editor();
        string path = Written("settings.ui", Menu);
        AssetDatabase database = AssetDatabase.Open(_root);
        (SceneId scene, string? named) = UiDocumentDraft.Open(world, path, database, PrefabSource.None);

        string again = Path.Combine(_root, "ui", "again.ui");
        UiDocumentDraft.Save(world, scene, again, database, PrefabSource.None, SceneWriting.Default, named);

        Assert.Equal(Entities(path), Entities(again));
        Assert.Equal("Settings", JsonNode.Parse(File.ReadAllText(again))!["ui"]!["class"]!.GetValue<string>());
        Assert.Equal("again.ui", world.SceneName(scene));

        UiDocumentDraft.Save(world, scene, again, database, PrefabSource.None, SceneWriting.Default, "Options");
        Assert.Equal("Options", JsonNode.Parse(File.ReadAllText(again))!["ui"]!["class"]!.GetValue<string>());
    }

    /// <summary>
    /// A template placed in a document is written as its instance, with what the document changed in
    /// it and nothing else — not what is the template's, nor the marks a load gives it — and is what
    /// its file is now as the document is opened again, keeping what the document changed.
    /// </summary>
    [Fact]
    public void ATemplatePlacedInADocumentIsWrittenWithWhatChangedInIt()
    {
        using World world = Editor();
        const string cardGuid = "0a1b2c3d4e5f40718293a4b5c6d7e8f9";
        const string badgeGuid = "f9e8d7c6b5a440393827160504030201";
        Written("badge.ui", """{ "abyssScene": 9, "entities": [ { "id": 31, "name": "Badge", "components": { "Text": { "0": "New" } } } ] }""");
        Written("badge.ui.abyss", $$"""{ "version": 3, "guid": "{{badgeGuid}}" }""");
        string card = Written("card.ui", Card("card"));
        Written("card.ui.abyss", $$"""{ "version": 3, "guid": "{{cardGuid}}" }""");
        string path = Written("shelf.ui", $$"""
            {
              "abyssScene": 9,
              "assets": [ { "name": "card", "kind": "prefab", "path": "ui/card.ui", "guid": "{{cardGuid}}" } ],
              "entities": [
                { "id": 1, "name": "Shelf", "components": { "Node": {} } },
                { "id": 2, "name": "Left", "parent": 0, "prefab": "card", "overrides": [ { "id": 22, "components": { "Text": { "0": "Sword" } } } ] }
              ]
            }
            """);
        AssetDatabase database = AssetDatabase.Open(_root);

        string Saved(BuiltPrefabs built, SceneId scene)
        {
            string again = Path.Combine(_root, "ui", "again.ui");
            UiDocumentDraft.Save(world, scene, again, database, built.Before(new PrefabFolder(database)), SceneWriting.Default, null);
            return Entities(again);
        }

        var built = new BuiltPrefabs();
        (SceneId scene, _) = UiDocumentDraft.Open(world, path, database, built.Reading(new PrefabFolder(database)));
        ulong[] entities = SceneFile.EntitiesIn(world, scene);
        Dictionary<ulong, ulong> named = SceneFile.Named(world, entities);
        ulong label = named.Single(each => each.Value == 22).Key;
        Assert.Equal("Sword", world.UiText(label));
        world.SetUiText(label, "Shield"u8);

        string written = Saved(built, scene);
        Assert.Equal(
            """{components:{Node:{}},id:1,name:"Shelf"}""" + "\n" +
            """{id:2,name:"Left",overrides:[{components:{Text:{0:"Shield"}},id:22}],parent:0,prefab:"card"}""",
            written);

        // The template's file written: opened again, the instance is what it says now, and what the
        // shelf changed in it.
        world.UnloadScene(scene);
        File.WriteAllText(card, Card("card wide"));
        built = new BuiltPrefabs();
        (scene, _) = UiDocumentDraft.Open(world, Path.Combine(_root, "ui", "again.ui"), database, built.Reading(new PrefabFolder(database)));
        named = SceneFile.Named(world, SceneFile.EntitiesIn(world, scene));
        Assert.Equal("Shield", world.UiText(named.Single(each => each.Value == 22).Key));
        Assert.Equal(written, Saved(built, scene));

        static string Card(string classes) => $$"""
            {
              "abyssScene": 9,
              "ui": { "class": "Card" },
              "assets": [ { "name": "badge", "kind": "prefab", "path": "ui/badge.ui", "guid": "{{badgeGuid}}" } ],
              "entities": [
                { "id": 21, "name": "Card", "components": { "Node": {}, "UiClasses": { "0": "{{classes}}" } } },
                { "id": 22, "name": "Name", "parent": 0, "components": { "Text": { "0": "Card" } } },
                { "id": 23, "name": "Badge", "parent": 0, "prefab": "badge" }
              ]
            }
            """;
    }

    /// <summary>The rules setting an element are read as the engine writes them, a selector it does not know null, and one the element sets over said to be.</summary>
    [Fact]
    public void TheRulesSettingAnElementAreReadAsTheEngineWritesThem()
    {
        IReadOnlyList<UiRule> rules = UiRule.ReadAll("""
            [
              { "component": 7, "name": "Node", "path": "width", "css": "width", "value": "50px", "sheet": "ui/menu.css", "selector": ".wide", "line": 2 },
              { "component": 9, "name": "BackgroundColor", "path": "0", "css": "background-color", "value": "#ff0000", "sheet": "ui/theme.css", "selector": null, "line": 0, "overridden": true }
            ]
            """);
        Assert.Equal(
            [
                new UiRule(new ComponentId(7), "Node", "width", "width", "50px", "ui/menu.css", ".wide", 2),
                new UiRule(new ComponentId(9), "BackgroundColor", "0", "background-color", "#ff0000", "ui/theme.css", null, 0, Overridden: true),
            ],
            rules);
        Assert.Empty(UiRule.ReadAll("[]"));
    }

    /// <summary>How an element is laid out on the canvas is read from the seven numbers the engine writes, in their order.</summary>
    [Fact]
    public void HowAnElementIsLaidOutIsReadInTheEnginesOrder()
    {
        UiCanvasLaid laid = UiCanvasLaid.Read(42, [200f, 100f, 300f, 40f, 1900f, 1060f, 2f]);
        Assert.Equal(new UiCanvasLaid(42, new(200f, 100f), new(300f, 40f), new(1900f, 1060f), 2f), laid);
    }
}
