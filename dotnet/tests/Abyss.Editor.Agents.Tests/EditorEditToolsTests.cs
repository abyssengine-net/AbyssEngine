using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;

namespace Abyss.Editor.Agents.Tests;

/// <summary>
/// The tools that change what the editor has open, called as the server calls them: each change one step of the
/// editor's undo, named for the agent, which puts it back; refused where the editor's panels refuse it, and while
/// the editor waits on the developer to answer it.
/// </summary>
public sealed class EditorEditToolsTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-agent-edits-{Guid.NewGuid():N}", "Lantern");
    private readonly List<World> _worlds = [];

    public EditorEditToolsTests() => Directory.CreateDirectory(Path.Combine(Assets, "scenes"));

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Fields are set as a scene file writes them, a component's and the Transform's, each one undo step named for
    /// the agent, answered with the component's values after; undo puts each back.
    /// </summary>
    [Fact]
    public async Task FieldsAreSetAsOneUndoStepEach()
    {
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();
        ulong camera = ids[1];

        JsonNode set = Parse(await tools.SetField(camera, "FogVolume", Json("""{ "density_factor": 0.9 }""")));
        Assert.Equal("Player/Camera", (string?)set["path"]);
        Assert.Equal(0.9, (double)set["FogVolume"]!["density_factor"]!, 5);
        Assert.Equal("Undo Agent: set FogVolume", editor.History.UndoName);

        JsonNode moved = Parse(await tools.SetField(camera, "Transform", Json("""{ "translation.y": 2.5 }""")));
        Assert.Equal(2.5, (double)moved["Transform"]!["translation.y"]!, 5);

        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        JsonNode back = Parse(await tools.Inspect(camera))["entity"]!;
        Assert.Equal(0.4, (double)back["components"]!["FogVolume"]!["density_factor"]!, 5);
        Assert.Equal(0.0, (double?)back["transform"]?["translation.y"] ?? 0.0, 5);
        Assert.False(editor.History.CanUndo);
    }

    /// <summary>
    /// What cannot be set is refused, saying why, and nothing is done: a component there is none of, one the entity
    /// has not, one of its own parts, what the engine works out, a field the component has not, the wrong count of
    /// values; and anything while the editor waits on the developer, whose question is said.
    /// </summary>
    [Fact]
    public async Task FieldsThatCannotBeSetAreRefused()
    {
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();
        (ulong camera, ulong lamp) = (ids[1], ids[3]);

        await Refused("there is no component called Fog: inspect writes the entity's", tools.SetField(camera, "Fog", Json("{}")));
        await Refused("Лампа has no FogVolume: add_component adds it", tools.SetField(lamp, "FogVolume", Json("""{ "density_factor": 1 }""")));
        await Refused("Name is the entity's own, which rename_entity and move_entity change", tools.SetField(camera, "Name", Json("{}")));
        await Refused("GlobalTransform is worked out by the engine from the entity's other components", tools.SetField(camera, "GlobalTransform", Json("{}")));
        await Refused("'FogVolume' has no field called 'thickness'", tools.SetField(camera, "FogVolume", Json("""{ "thickness": 1 }""")));
        await Refused("'FogVolume.density_factor' holds 1 value, and was given 2", tools.SetField(camera, "FogVolume", Json("""{ "density_factor": [1, 2] }""")));
        await Refused("the fields of FogVolume are an object of each field's name and its value, not array", tools.SetField(camera, "FogVolume", Json("[1]")));
        Assert.False(editor.History.CanUndo);

        editor.Questions.AskSceneChanged("Level", () => { }, () => { });
        McpException waiting = await Assert.ThrowsAsync<McpException>(() => tools.SetField(camera, "FogVolume", Json("""{ "density_factor": 1 }""")));
        Assert.Equal($"the editor waits for the developer to answer it, and does nothing else until they do: {editor.Asking}", waiting.Message);
        Assert.Contains("Level", editor.Asking, StringComparison.Ordinal);
        Assert.False(editor.History.CanUndo);
    }

    /// <summary>
    /// A component is added with fields given, as the Inspector adds one, and removed; each one undo step. One the
    /// entity has already, or one the Inspector does not add, is refused.
    /// </summary>
    [Fact]
    public async Task AComponentIsAddedWithItsFieldsAndRemoved()
    {
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();
        ulong lamp = ids[3];

        JsonNode added = Parse(await tools.AddComponent(lamp, "PointLight", Json("""{ "intensity": 5000, "range": 7 }""")));
        Assert.Equal(5000.0, (double)added["PointLight"]!["intensity"]!, 3);
        Assert.Equal(7.0, (double)added["PointLight"]!["range"]!, 3);
        Assert.Contains("PointLight", Components(added));
        Assert.Equal("Undo Agent: add PointLight", editor.History.UndoName);

        await Refused("Лампа has a PointLight already: set_field sets its fields", tools.AddComponent(lamp, "PointLight"));
        await Refused("GlobalTransform is not a component the Inspector adds: the components tool lists those", tools.AddComponent(lamp, "GlobalTransform"));
        await Refused("there is no component called Teapot: the components tool lists those the Inspector adds", tools.AddComponent(lamp, "Teapot"));

        JsonNode removed = Parse(await tools.RemoveComponent(lamp, "PointLight"));
        Assert.DoesNotContain("PointLight", Components(removed));
        Assert.Equal("Undo Agent: remove Point Light", editor.History.UndoName);
        await Refused("it has no PointLight to remove", tools.RemoveComponent(lamp, "PointLight"));

        editor.History.Undo.Execute();
        Assert.Contains("PointLight", Components(Parse(await tools.Inspect(lamp))));
        editor.History.Undo.Execute();
        Assert.DoesNotContain("PointLight", Components(Parse(await tools.Inspect(lamp))));
    }

    /// <summary>
    /// A component named without its namespace, as a package's and the game's are named, is refused naming the one
    /// meant, by every tool that takes a component's name.
    /// </summary>
    [Fact]
    public async Task AComponentNamedWithoutItsNamespaceIsRefusedNamingIt()
    {
        (EditorTools tools, _, IReadOnlyList<ulong> ids) = Editor();
        _worlds[^1].RegisterComponent<Wick>("Lantern.Wick");

        await Refused("there is no component called Wick: did you mean Lantern.Wick?", tools.SetField(ids[3], "Wick", Json("{}")));
        await Refused("there is no component called wick: did you mean Lantern.Wick?", tools.AddComponent(ids[3], "wick"));
        await Refused("there is no component called Wick: did you mean Lantern.Wick?", tools.FindEntities(["Transform", "Wick"]));
        await Refused("there is no component called pointlight: did you mean PointLight?", tools.FindEntities(["pointlight"]));
        Assert.Contains("Lantern.Wick", Components(Parse(await tools.AddComponent(ids[3], "Lantern.Wick"))));
    }

    /// <summary>
    /// Entities are made as the Entity menu makes them, by its path or a name only one item has, at a place given,
    /// numbered beside one of the same name, under a parent placed from it; an empty one where nothing is said.
    /// An unknown kind is answered with every kind, and a name two items have with both.
    /// </summary>
    [Fact]
    public async Task EntitiesAreMadeAsTheEntityMenuMakesThem()
    {
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();

        JsonNode cube = Parse(await tools.CreateEntity(kind: "3D Object/Cube", position: [1, 2, 3]));
        Assert.Equal("Cube", (string?)cube["path"]);
        Assert.Equal("Undo Agent: create Cube", editor.History.UndoName);
        JsonNode placed = Parse(await tools.Inspect((ulong)cube["id"]!))["entity"]!["transform"]!;
        Assert.Equal((1.0, 2.0, 3.0), ((double)placed["translation.x"]!, (double)placed["translation.y"]!, (double)placed["translation.z"]!));

        Assert.Equal("Cube (1)", (string?)Parse(await tools.CreateEntity(kind: "cube"))["path"]);
        JsonNode light = Parse(await tools.CreateEntity(kind: "Light/Point Light", name: "Glow", parent: ids[0], position: [0, 1.5, 0]));
        Assert.Equal("Player/Glow", (string?)light["path"]);
        Assert.Contains("PointLight", Components(light));
        Assert.Equal(1.5, (double)Parse(await tools.Inspect((ulong)light["id"]!))["entity"]!["transform"]!["translation.y"]!, 5);
        Assert.Equal("Entity", (string?)Parse(await tools.CreateEntity())["path"]);

        await Refused("Capsule is 3D Object/Capsule and 2D Object/Capsule: give its path", tools.CreateEntity(kind: "Capsule"));
        McpException unknown = await Assert.ThrowsAsync<McpException>(() => tools.CreateEntity(kind: "Teapot"));
        Assert.StartsWith("there is no kind called Teapot: the kinds are Empty, 3D Object/Cube, 3D Object/Sphere", unknown.Message, StringComparison.Ordinal);
        Assert.Contains("Camera/Third Person Shot", unknown.Message, StringComparison.Ordinal);
        await Refused("give a kind or a prefab, not both", tools.CreateEntity(kind: "Empty", prefab: "assets/prefabs/lamp.prefab"));
        await Refused("a position is three numbers, [x, y, z]", tools.CreateEntity(position: [1, 2]));

        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Equal(["Player", "Player/Camera", "Player/Camera/Lens", "Лампа", "Cube", "Cube (1)"], Paths(Parse(await tools.Hierarchy())));
    }

    /// <summary>
    /// An instance of a prefab is made of its file, given from the game's folder or from its assets, named after it
    /// and holding what the prefab holds; a file that is not a prefab, or not there, is refused.
    /// </summary>
    [Fact]
    public async Task AnInstanceIsMadeOfAPrefab()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "prefabs"));
        File.WriteAllText(Path.Combine(Assets, "prefabs", "lamp.prefab"), """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 11, "name": "Lamp", "transform": {} },
                { "id": 12, "name": "Bulb", "parent": 0, "transform": { "translation.y": 1 } }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(Assets, "prefabs", "notes.txt"), "notes");
        (EditorTools tools, _, _) = Editor();

        JsonNode made = Parse(await tools.CreateEntity(prefab: "assets/prefabs/lamp.prefab", position: [4, 0, 0]));
        Assert.Equal("lamp", (string?)made["path"]);
        JsonNode under = Parse(await tools.Hierarchy(under: (ulong)made["id"]!));
        Assert.Equal(["lamp", "lamp/Bulb"], Paths(under));
        Assert.Equal("lamp (1)", (string?)Parse(await tools.CreateEntity(prefab: "prefabs/lamp.prefab"))["path"]);

        await Refused("prefabs/notes.txt is neither a prefab nor a model", tools.CreateEntity(prefab: "prefabs/notes.txt"));
        await Refused("there is no file at prefabs/none.prefab", tools.CreateEntity(prefab: "prefabs/none.prefab"));
        await Refused("../outside.prefab is not in the game's assets folder", tools.CreateEntity(prefab: "../outside.prefab"));
    }

    /// <summary>
    /// Entities are deleted with what is under them, several as one undo step that puts them all back; what a
    /// prefab put in an instance of it is refused, and with it everything asked to be deleted.
    /// </summary>
    [Fact]
    public async Task EntitiesAreDeletedAsOneUndoStep()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "prefabs"));
        File.WriteAllText(Path.Combine(Assets, "prefabs", "post.prefab"), """
            { "abyssScene": 1, "assets": [], "entities": [ { "id": 21, "name": "Post", "transform": {} }, { "id": 22, "name": "Cap", "parent": 0, "transform": {} } ] }
            """);
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();

        JsonNode deleted = Parse(await tools.DeleteEntities([ids[1], ids[3], ids[2]]));
        Assert.Equal(["Player/Camera", "Лампа"], deleted["deleted"]!.AsArray().Select(path => (string?)path));
        Assert.Equal(["Player"], Paths(Parse(await tools.Hierarchy())));
        Assert.Equal("Undo Agent: delete 2 entities", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(["Player", "Player/Camera", "Player/Camera/Lens", "Лампа"], Paths(Parse(await tools.Hierarchy())));

        JsonNode post = Parse(await tools.CreateEntity(prefab: "prefabs/post.prefab"));
        ulong cap = (ulong)Parse(await tools.Hierarchy(search: "Cap"))["entities"]![0]!["id"]!;
        await Refused("Cap is in an instance of a prefab, post, which keeps its prefab's entities", tools.DeleteEntities([ids[0], cap]));
        Assert.Equal(6, (int?)Parse(await tools.Hierarchy())["total"]);
        Assert.Equal(["post"], (Parse(await tools.DeleteEntities([(ulong)post["id"]!]))["deleted"]!.AsArray().Select(path => (string?)path)));
        await Refused("there is no entity 987654321: it was deleted, or the scene was opened again; ask the hierarchy for its id", tools.DeleteEntities([987654321]));
    }

    /// <summary>
    /// An entity is renamed, or its name taken away, and moved under another, before a sibling or to the top,
    /// keeping where it is in the world; each one undo step. A move under itself or what is under it, or to
    /// another scene, is refused, and one to where it is already changes nothing.
    /// </summary>
    [Fact]
    public async Task EntitiesAreRenamedAndMoved()
    {
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();
        (ulong player, ulong camera, ulong lens, ulong lamp) = (ids[0], ids[1], ids[2], ids[3]);

        Assert.Equal("Lamp", (string?)Parse(await tools.RenameEntity(lamp, " Lamp "))["path"]);
        Assert.Equal("Undo Agent: rename", editor.History.UndoName);

        Assert.Equal("Player/Lamp", (string?)Parse(await tools.MoveEntity(lamp, parent: player, before: camera))["path"]);
        Assert.Equal(["Player", "Player/Lamp", "Player/Camera", "Player/Camera/Lens"], Paths(Parse(await tools.Hierarchy())));
        Assert.Equal("Undo Agent: move", editor.History.UndoName);

        // Where it is already, a move is no step: the undo after it takes back the move before.
        Assert.Equal("Lens", (string?)Parse(await tools.MoveEntity(lens))["path"]);
        int steps = editor.History.Count;
        Assert.Equal("Lens", (string?)Parse(await tools.MoveEntity(lens))["path"]);
        Assert.Equal(steps, editor.History.Count);
        editor.History.Undo.Execute();
        Assert.Equal("Player/Camera/Lens", (string?)Parse(await tools.Inspect(lens))["path"]);

        await Refused("Player cannot go under itself, or under anything under it", tools.MoveEntity(player, parent: camera));
        await Refused("Lens is not beside where Lamp would go: give a sibling under the same parent, in its scene", tools.MoveEntity(lamp, parent: player, before: lens));

        World world = _worlds[^1];
        SceneId other = world.CreateScene("Other", string.Empty);
        ulong stone = SceneFile.Apply(world, SceneJson.Parse("""{ "abyssScene": 1, "assets": [], "entities": [ { "name": "Stone", "transform": {} } ] }"""), other, AssetDatabase.Empty, PrefabSource.None).Entities[0];
        await Refused("Stone is in Other and Player in Level: an entity stays in its scene", tools.MoveEntity(stone, parent: player));

        // An empty name takes its name away, and it is listed by its number.
        Assert.StartsWith("Player/#", (string?)Parse(await tools.RenameEntity(lamp, " "))["path"], StringComparison.Ordinal);
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Equal(["Player", "Player/Camera", "Player/Camera/Lens", "Лампа", "Stone"], Paths(Parse(await tools.Hierarchy())));
        Assert.False(editor.History.CanUndo);
    }

    /// <summary>
    /// What a prefab open on its own holds is all that is listed and edited, and the editor's state says a prefab is
    /// open: what is made goes under its top entity, nothing is moved beside it; and in the open scene, a scene set
    /// aside as a draft is not listed.
    /// </summary>
    [Fact]
    public async Task APrefabOpenOnItsOwnIsWhatIsListedAndEdited()
    {
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();
        World world = _worlds[^1];
        SceneId stage = world.CreateScene("lamp", string.Empty);
        SceneLoad lamp = SceneFile.Apply(world, SceneJson.Parse("""
            { "abyssScene": 1, "assets": [], "entities": [ { "name": "Lamp", "transform": {} }, { "name": "Bulb", "parent": 0, "transform": {} } ] }
            """), stage, AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();

        editor.EnterStage(new DocumentStage("prefabs/lamp.prefab", stage) { Kind = StageKind.Prefab });
        editor.OpenScene = stage;
        editor.Hierarchy.Apply(new WorldInspector().Capture(world));
        Assert.Equal(["Lamp", "Lamp/Bulb"], Paths(Parse(await tools.Hierarchy())));
        Assert.Equal("prefab", (string?)Parse(await tools.EditorState(CancellationToken.None))["scene"]?["kind"]);
        await Refused(
            "there is no entity " + ids[0] + ": it was deleted, or the scene was opened again; ask the hierarchy for its id",
            tools.SetField(ids[0], "Transform", Json("""{ "translation.x": 1 }""")));

        Assert.Equal("Lamp/Entity", (string?)Parse(await tools.CreateEntity())["path"]);
        await Refused("a prefab is one entity and what is under it, so what is in it goes under its top one", tools.MoveEntity(lamp.Entities[1]));

        editor.LeaveStage();
        world.SetSceneDraft(stage, true);
        Assert.Equal(["Player", "Player/Camera", "Player/Camera/Lens", "Лампа"], Paths(Parse(await tools.Hierarchy())));
    }

    /// <summary>
    /// A UI document open on its own, built as the editor builds one, a draft: its elements are all that is listed,
    /// inspected and selected, and the editor's state says it is a UI document that is open; nothing in it is changed,
    /// which is said. Once it is left, its elements are listed nowhere.
    /// </summary>
    [Fact]
    public async Task AUiDocumentOpenOnItsOwnIsListedButNotChanged()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "ui"));
        string file = Path.Combine(Assets, "ui", "menu.ui");
        File.WriteAllText(file, """
            {
              "abyssScene": 1,
              "ui": { "class": "Menu" },
              "assets": [],
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 } } } },
                { "id": 2, "name": "Title", "parent": 0, "components": { "Text": "Lantern" } },
                { "id": 3, "name": "Play", "parent": 0, "components": { "Node": {}, "Button": {} } }
              ]
            }
            """);
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();
        World world = _worlds[^1];

        // As the editor opens one (Documents.Open).
        (SceneId document, string? named) = UiDocumentDraft.Open(world, file, editor.Project.Database, PrefabSource.None);
        world.RunBevyFrame();
        editor.EnterStage(new DocumentStage("ui/menu.ui", document) { Class = named, SetAside = "Level" });
        editor.OpenScene = document;
        editor.Hierarchy.Apply(new WorldInspector().Capture(world));

        JsonNode listed = Parse(await tools.Hierarchy());
        Assert.Equal(["Screen", "Screen/Title", "Screen/Play"], Paths(listed));
        Assert.Equal(Paths(listed), Paths(Parse(await tools.Hierarchy(ui: true))));
        ulong title = (ulong)listed["entities"]![1]!["id"]!;
        Assert.Contains("Text", Components(Parse(await tools.Inspect(title))));
        Assert.Equal("Screen/Title", (string?)Parse(await tools.Select(title))["path"]);

        JsonNode open = Parse(await tools.EditorState(CancellationToken.None))["scene"]!;
        Assert.Equal(("menu.ui", "assets/ui/menu.ui", "ui document"), ((string?)open["name"], (string?)open["path"], (string?)open["kind"]));
        Assert.Equal(title, (ulong?)Parse(await tools.EditorState(CancellationToken.None))["selected"]?["id"]);

        const string Why = "menu.ui, a UI document, is open on its own, and agents edit scenes and prefabs: ask the developer to go back to Level";
        await Refused(Why, tools.CreateEntity());
        await Refused(Why, tools.RenameEntity(title, "Heading"));
        await Refused(Why, tools.DeleteEntities([title]));
        await Refused("there is no entity " + ids[0] + ": it was deleted, or the scene was opened again; ask the hierarchy for its id", tools.Inspect(ids[0]));
        Assert.False(editor.History.CanUndo);

        editor.LeaveStage();
        editor.OpenScene = world.Scenes().First(scene => world.SceneName(scene) == "Level");
        editor.Hierarchy.Apply(new WorldInspector().Capture(world));
        Assert.Equal(["Player", "Player/Camera", "Player/Camera/Lens", "Лампа"], Paths(Parse(await tools.Hierarchy(ui: true))));
        open = Parse(await tools.EditorState(CancellationToken.None))["scene"]!;
        Assert.Equal(("Level", "scene"), ((string?)open["name"], (string?)open["kind"]));
    }

    /// <summary>Nothing is changed while the editor has a model's prefab open on its own, which is said.</summary>
    [Fact]
    public async Task AModelsPrefabOpenOnItsOwnIsNotChanged()
    {
        (EditorTools tools, EditorViewModel editor, _) = Editor();
        World world = _worlds[^1];
        SceneId stage = world.CreateScene("fox", string.Empty);
        SceneFile.Apply(world, SceneJson.Parse("""{ "abyssScene": 1, "assets": [], "entities": [ { "name": "Fox", "transform": {} } ] }"""), stage, AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();

        editor.EnterStage(new DocumentStage("models/fox.glb", stage) { Kind = StageKind.Model });
        Assert.Equal(["Fox"], Paths(Parse(await tools.Hierarchy())));
        await Refused("fox.glb is a model's prefab, which its import makes: change it in its import settings, or in a prefab made of an instance of it", tools.CreateEntity());
        editor.LeaveStage();
        Assert.False(editor.History.CanUndo);
    }

    /// <summary>
    /// The scene is saved and opened through the editor, given a path from the game's folder or from its assets,
    /// and what the editor answers is said, or why it refused; a path that is no scene's, outside the assets, or
    /// of no file is refused before. An editor with no scene to save says so.
    /// </summary>
    [Fact]
    public async Task ScenesAreSavedAndOpenedThroughTheEditor()
    {
        (EditorTools tools, EditorViewModel editor, _) = Editor();
        await Refused("this editor has no scene to save or open", tools.SaveScene());

        List<string?> saved = [];
        editor.SceneFiles.SaveRequested += request =>
        {
            saved.Add(request.Path);
            request.Done($"saved {Path.GetFileName(request.Path ?? "Level.scene")}");
        };
        editor.SceneFiles.OpenRequested += request => request.Refuse("Level has changes not saved: save them first");

        Assert.Equal("saved Level.scene", (string?)Parse(await tools.SaveScene())["done"]);
        Assert.Equal("saved two.scene", (string?)Parse(await tools.SaveScene("assets/scenes/two.scene"))["done"]);
        Assert.Equal("saved two.scene", (string?)Parse(await tools.SaveScene("scenes\\two.scene"))["done"]);
        string two = Path.Combine(Assets, "scenes", "two.scene");
        Assert.Equal([null, two, two], saved);

        await Refused("scenes/two.txt is not a scene file, whose name ends in .scene", tools.SaveScene("scenes/two.txt"));
        await Refused("../two.scene is not in the game's assets folder", tools.SaveScene("../two.scene"));
        await Refused("there is no scene at assets/scenes/none.scene", tools.OpenScene("assets/scenes/none.scene"));

        File.WriteAllText(two, "{}");
        await Refused("Level has changes not saved: save them first", tools.OpenScene("assets/scenes/two.scene"));
        Assert.Equal(3, saved.Count);
    }

    /// <summary>Selecting an entity shows it in the Inspector, as a click on its row does, and changes nothing to undo.</summary>
    [Fact]
    public async Task SelectingAnEntityShowsItInTheInspector()
    {
        (EditorTools tools, EditorViewModel editor, IReadOnlyList<ulong> ids) = Editor();

        Assert.Equal("Player/Camera", (string?)Parse(await tools.Select(ids[1]))["path"]);
        Assert.Equal(ids[1], editor.Inspector.Entity);
        Assert.False(editor.History.CanUndo);
    }

    /// <summary>
    /// An editor over a world of its own, with the game <c>Lantern</c> open and its scene <c>Level</c>: Player, its
    /// child Camera, with a fog volume, and its child Lens; and a lamp, named in Russian. Their ids, in that order.
    /// </summary>
    private (EditorTools Tools, EditorViewModel Editor, IReadOnlyList<ulong> Ids) Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        AssetDatabase database = AssetDatabase.Open(Assets);
        editor.Project.Scan(Assets, database);
        SceneId level = world.CreateScene("Level", string.Empty);

        // Made in what is open: a prefab open on its own, or the scene.
        editor.Maker = (into, document) => SceneFile.Apply(into, document, editor.Stage?.Scene ?? level, database, new PrefabFolder(database)).Entities[0];

        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Player", "transform": {} },
                { "name": "Camera", "parent": 0, "transform": {}, "components": { "FogVolume": { "density_factor": 0.4 } } },
                { "name": "Lens", "parent": 1, "transform": {} },
                { "name": "Лампа", "transform": {} }
              ]
            }
            """), level, database, PrefabSource.None);
        world.RunBevyFrame();
        return (new EditorTools(editor, new Immediately(world)), editor, loaded.Entities);
    }

    private static async Task Refused(string why, Task<string> call) =>
        Assert.Equal(why, (await Assert.ThrowsAsync<McpException>(() => call)).Message);

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static JsonNode Parse(string text) => JsonNode.Parse(text)!;

    private static List<string?> Paths(JsonNode listed) => [.. listed["entities"]!.AsArray().Select(row => (string?)row!["path"])];

    private static List<string?> Components(JsonNode row) => [.. row["components"]!.AsArray().Select(name => (string?)name)];

    /// <summary>A component of the game's, which its build names with the game's namespace.</summary>
    private readonly record struct Wick(float Length);
}
