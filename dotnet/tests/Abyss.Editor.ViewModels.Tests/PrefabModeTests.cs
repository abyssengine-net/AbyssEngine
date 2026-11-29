using System.Numerics;
using System.Runtime.Intrinsics;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A prefab open on its own: what is instanced in it goes under its top entity, never itself or what
/// holds it; its top kept where each instance puts it; framed as it opens, the scene looked at again as
/// it is left. A model's prefab, looked at and never changed. And an entity dragged onto a folder made
/// a prefab there, an instance of it in its place, as one change.
/// </summary>
public sealed class PrefabModeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-prefab-mode-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public PrefabModeTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prefabs"));
        Directory.CreateDirectory(Path.Combine(_root, "scripts"));
        Write("lamp.prefab", "11111111111111111111111111111111", """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 1, "name": "Lamp", "transform": {} },
                { "id": 2, "name": "Bulb", "parent": 0, "transform": { "translation.y": 1 } }
              ]
            }
            """);
        Write("post.prefab", "22222222222222222222222222222222", """
            {
              "abyssScene": 1,
              "assets": [ { "name": "lamp", "kind": "prefab", "path": "prefabs/lamp.prefab", "guid": "11111111111111111111111111111111" } ],
              "entities": [
                { "id": 11, "name": "Post", "transform": {} },
                { "id": 12, "name": "Lamp", "parent": 0, "prefab": "lamp" }
              ]
            }
            """);
        Write("crate.prefab", "33333333333333333333333333333333", """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [ { "id": 21, "name": "Crate", "transform": {} } ]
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
    /// In the lamp open on its own, a crate instanced goes under the lamp's top entity, named after its
    /// file and picked, and an undo takes it back; the lamp itself, and the post holding it, are
    /// refused, as is anything in a UI document or a model's prefab. In the scene, anything is taken.
    /// </summary>
    [Fact]
    public void WhatIsInstancedInAPrefabGoesUnderItsTop_UnlessItWouldHoldItself()
    {
        (World world, AssetDatabase database, EditorViewModel editor, SceneId stage) = Opened("lamp.prefab");
        Assert.Null(editor.Prefabs.WhyNotInstanced("prefabs/lamp.prefab"));

        editor.EnterStage(new DocumentStage("prefabs/lamp.prefab", stage) { Kind = StageKind.Prefab });
        Show(editor);
        Assert.Equal("lamp is the prefab open, which cannot hold itself", editor.Prefabs.WhyNotInstanced("prefabs/lamp.prefab"));
        Assert.Equal("post holds lamp, which would then hold itself", editor.Prefabs.WhyNotInstanced("prefabs/post.prefab"));
        Assert.Null(editor.Prefabs.WhyNotInstanced("prefabs/crate.prefab"));

        List<string> said = [];
        editor.Said += said.Add;
        Assert.False(editor.Prefabs.Instance("prefabs/post.prefab", null));
        Assert.Equal(["post holds lamp, which would then hold itself"], said);

        Assert.True(editor.Prefabs.Instance("prefabs/crate.prefab", null));
        Show(editor);
        EntityViewModel top = editor.Hierarchy.Entities.Single(row => row.Label == "Lamp");
        EntityViewModel crate = editor.Hierarchy.ChildrenOf(top.Id).Single(row => row.Label == "crate");
        Assert.True(crate.IsInPrefab);
        Assert.Equal(crate.Id, editor.Hierarchy.SelectedId);

        editor.History.Undo.Execute();
        Show(editor);
        Assert.DoesNotContain(editor.Hierarchy.Entities, row => row.Label == "crate");
        _ = (world, database);

        editor.LeaveStage();
        editor.EnterStage(new DocumentStage("ui/menu.ui", stage));
        Assert.Equal("menu.ui is open: a prefab is put in a scene or in a prefab, so go back to Untitled first", editor.Prefabs.WhyNotInstanced("prefabs/crate.prefab"));
        editor.LeaveStage();
        editor.EnterStage(new DocumentStage("models/lamp.glb", stage) { Kind = StageKind.Model });
        Assert.Equal("lamp.glb is a model's prefab, which is looked at and never changed", editor.Prefabs.WhyNotInstanced("prefabs/crate.prefab"));
    }

    /// <summary>Each document opened on its own is told, for its panels to come forward; leaving it is not.</summary>
    [Fact]
    public void ADocumentOpenedOnItsOwnIsTold()
    {
        (World world, AssetDatabase database, EditorViewModel editor, SceneId stage) = Opened("lamp.prefab");
        List<string> opened = [];
        editor.StageOpened += shown => opened.Add(shown.Path);

        editor.EnterStage(new DocumentStage("prefabs/lamp.prefab", stage) { Kind = StageKind.Prefab });
        editor.LeaveStage();
        editor.EnterStage(new DocumentStage("ui/menu.ui", stage));
        Assert.Equal(["prefabs/lamp.prefab", "ui/menu.ui"], opened);
        _ = (world, database);
    }

    /// <summary>
    /// A prefab's top entity is where each instance puts it, so it has no handle and its Transform is
    /// kept; what is under it is moved as anything is. In a model's prefab nothing is: nothing made,
    /// and every change refused, which is said.
    /// </summary>
    [Fact]
    public void APrefabsTopIsKept_AndAModelsPrefabIsLookedAt()
    {
        (_, _, EditorViewModel editor, SceneId stage) = Opened("lamp.prefab");
        editor.EnterStage(new DocumentStage("prefabs/lamp.prefab", stage) { Kind = StageKind.Prefab });
        Show(editor);

        EntityViewModel top = editor.Hierarchy.Entities.Single(row => row.Label == "Lamp");
        EntityViewModel bulb = editor.Hierarchy.Entities.Single(row => row.Label == "Bulb");
        Assert.Equal(top.Id, editor.Hierarchy.SelectedId);
        Assert.Equal("Lamp is the top of lamp.prefab, which each instance puts where the instance is", editor.WhyNotTransformed);
        editor.Hierarchy.Reveal(bulb.Id);
        Assert.Null(editor.WhyNotTransformed);
        Assert.False(editor.Hierarchy.ReadOnly);

        editor.LeaveStage();
        Assert.Null(editor.WhyNotTransformed);

        editor.EnterStage(new DocumentStage("models/lamp.glb", stage) { Kind = StageKind.Model });
        Show(editor);
        Assert.True(editor.Hierarchy.ReadOnly);
        Assert.Equal("lamp.glb is a model, whose prefab is looked at and never changed", editor.WhyNotTransformed);
        Assert.False(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));

        List<string> said = [];
        editor.Said += said.Add;
        editor.Hierarchy.Reveal(bulb.Id);
        editor.Hierarchy.Edits.Delete();
        Show(editor);
        Assert.Contains(editor.Hierarchy.Entities, row => row.Label == "Bulb");
        Assert.Equal(["lamp.glb is a model's prefab, which its import makes: change it in its import settings, or in a prefab made of an instance of it"], said);
    }

    /// <summary>
    /// A prefab opened on its own has its top entity picked and framed once it is listed; left, the
    /// scene is looked at again as it was. A UI document, drawn on its canvas, is neither.
    /// </summary>
    [Fact]
    public void APrefabIsFramedAsItOpens_AndTheSceneLookedAtAgainAsItIsLeft()
    {
        (_, _, EditorViewModel editor, SceneId stage) = Opened("lamp.prefab");
        FlyCamera camera = editor.Scene.Camera;
        camera.LookAt(new Vector3(40f, 2f, -7f), FlyCamera.FromFrontRight, 12f, instant: true);

        editor.EnterStage(new DocumentStage("prefabs/lamp.prefab", stage) { Kind = StageKind.Prefab });
        Assert.False(editor.FrameWanted);
        Show(editor);
        Assert.True(editor.FrameWanted);
        Assert.Equal("Lamp", editor.Hierarchy.Entities.Single(row => row.Id == editor.Hierarchy.SelectedId).Label);

        camera.LookAt(Vector3.Zero, Quaternion.Identity, 3f, instant: true);
        editor.LeaveStage();
        Assert.False(editor.FrameWanted);
        Assert.Equal(new Vector3(40f, 2f, -7f), camera.TargetPivot);
        Assert.Equal(12f, camera.TargetSize);

        editor.EnterStage(new DocumentStage("ui/menu.ui", stage));
        Show(editor);
        Assert.False(editor.FrameWanted);
        camera.LookAt(Vector3.One, Quaternion.Identity, 5f, instant: true);
        editor.LeaveStage();
        Assert.Equal(Vector3.One, camera.TargetPivot);
    }

    /// <summary>
    /// A chest dragged onto the prefabs folder is written there as chest.prefab, its top at the origin
    /// and its lid under it, and an instance of it takes its place, where it was, turned and sized as
    /// it was; one Ctrl+Z puts the chest back, the file staying. Several dragged together are taken;
    /// while a file is open on its own, none is.
    /// </summary>
    [Fact]
    public void AnEntityDraggedOntoAFolderIsMadeAPrefab_AnInstanceInItsPlace()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        Quaternion turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f);
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 5, "name": "Chest", "transform": {
                  "translation.x": 3, "translation.z": -2,
                  "rotation.y": {{turned.Y}}, "rotation.w": {{turned.W}},
                  "scale.x": 2, "scale.y": 2, "scale.z": 2 } },
                { "id": 6, "name": "Lid", "parent": 0, "transform": { "translation.y": 0.5 } },
                { "id": 7, "name": "Barrel", "transform": {} }
              ]
            }
            """), scene, database, PrefabSource.None);
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, scene, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);

        FolderViewModel prefabs = editor.Project.Tops[0].Folders.Single(folder => folder.Name == "prefabs");
        EntityViewModel chest = editor.Hierarchy.Entities.Single(row => row.Label == "Chest");
        EntityViewModel barrel = editor.Hierarchy.Entities.Single(row => row.Label == "Barrel");
        Assert.Null(editor.Prefabs.WhyNotMadePrefab([chest, barrel], prefabs));
        Assert.Equal("Nothing is dragged to make a prefab of", editor.Prefabs.WhyNotMadePrefab([], prefabs));
        Assert.Null(editor.Prefabs.WhyNotMadePrefab([chest], prefabs));

        List<string> said = [];
        editor.Said += said.Add;
        Assert.True(editor.Prefabs.MakePrefab(chest, prefabs));
        Show(editor);
        Show(editor);

        SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "prefabs", "Chest.prefab")));
        Assert.Equal(["Chest", "Lid"], written.Entities.Select(entity => entity.Name));
        Assert.DoesNotContain(
            written.Entities[0].Components.SelectMany(component => component.Fields),
            field => field.Name.StartsWith("translation.", StringComparison.Ordinal) || field.Name.StartsWith("scale.", StringComparison.Ordinal) || field.Name.StartsWith("rotation.", StringComparison.Ordinal));
        Assert.Equal(["made Chest.prefab of Chest, an instance of it in its place"], said);
        Assert.Equal("Undo make Chest a prefab", editor.History.UndoName);

        EntityViewModel instance = editor.Hierarchy.Entities.Single(row => row.Label == "Chest");
        Assert.NotEqual(chest.Id, instance.Id);
        Assert.True(instance.IsInPrefab);
        Assert.Equal(["Lid"], editor.Hierarchy.ChildrenOf(instance.Id).Select(row => row.Label));
        Assert.Equal(["Chest", "Barrel"], editor.Hierarchy.Entities.Where(row => row.Parent == 0).Select(row => row.Label));
        Transform placed = world.ReadTransform(instance.Id)!.Value;
        Assert.Equal((3f, 0f, -2f), (placed.TranslationX, placed.TranslationY, placed.TranslationZ));
        Assert.Equal((2f, 2f, 2f), (placed.ScaleX, placed.ScaleY, placed.ScaleZ));
        Assert.Equal(turned.Y, placed.RotationY, 4);
        Assert.Equal(turned.W, placed.RotationW, 4);

        editor.History.Undo.Execute();
        Show(editor);
        EntityViewModel back = editor.Hierarchy.Entities.Single(row => row.Label == "Chest");
        Assert.False(back.IsInPrefab);
        Assert.Equal(["Lid"], editor.Hierarchy.ChildrenOf(back.Id).Select(row => row.Label));
        Assert.True(File.Exists(Path.Combine(_root, "prefabs", "Chest.prefab")));

        SceneId other = world.CreateScene();
        editor.EnterStage(new DocumentStage("prefabs/lamp.prefab", other) { Kind = StageKind.Prefab });
        Assert.Equal("lamp.prefab is open: a prefab is made of the scene's entities, so go back to Untitled first", editor.Prefabs.WhyNotMadePrefab([back], prefabs));
    }

    /// <summary>
    /// Several dragged onto a folder together are each made a prefab of its own, a number after a name
    /// a file has already, an instance of each in its place, named after its file: one change, which one Ctrl+Z takes back,
    /// the files staying.
    /// </summary>
    [Fact]
    public void SeveralDraggedTogetherAreEachMadeAPrefab_OneChangeForAll()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 5, "name": "Chest", "transform": { "translation.x": 1 } },
                { "id": 6, "name": "Lid", "parent": 0, "transform": {} },
                { "id": 7, "name": "Barrel", "transform": { "translation.x": 2 } },
                { "id": 8, "name": "Chest", "transform": { "translation.x": 3 } }
              ]
            }
            """), scene, database, PrefabSource.None);
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, scene, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);

        FolderViewModel prefabs = editor.Project.Tops[0].Folders.Single(folder => folder.Name == "prefabs");
        EntityViewModel[] dragged = [.. editor.Hierarchy.Entities.Where(row => row.Parent == 0)];
        Assert.Equal(["Chest", "Barrel", "Chest"], dragged.Select(row => row.Label));
        int made = editor.History.Count;
        List<string> said = [];
        editor.Said += said.Add;

        Assert.True(editor.Prefabs.MakePrefabs(dragged, prefabs));
        Show(editor);
        Show(editor);

        Assert.Equal(["made Chest.prefab, Barrel.prefab and Chest1.prefab, an instance of each in its place"], said);
        foreach (string file in (string[])["Chest.prefab", "Barrel.prefab", "Chest1.prefab"])
        {
            Assert.True(File.Exists(Path.Combine(_root, "prefabs", file)), file);
        }

        EntityViewModel[] tops = [.. editor.Hierarchy.Entities.Where(row => row.Parent == 0)];
        Assert.Equal(["Chest", "Barrel", "Chest1"], tops.Select(row => row.Label));
        Assert.All(tops, top => Assert.Same(top, editor.Hierarchy.Edits.InstanceOf(top)));
        Assert.Equal(["Lid"], editor.Hierarchy.ChildrenOf(tops[0].Id).Select(row => row.Label));
        Assert.Equal([1f, 2f, 3f], tops.Select(top => world.ReadTransform(top.Id)!.Value.TranslationX));
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo make 3 prefabs", editor.History.UndoName);

        editor.History.Undo.Execute();
        Show(editor);
        EntityViewModel[] back = [.. editor.Hierarchy.Entities.Where(row => row.Parent == 0)];
        Assert.Equal(["Chest", "Barrel", "Chest"], back.Select(row => row.Label));
        Assert.All(back, row => Assert.False(row.IsInPrefab, row.Label));
        Assert.True(File.Exists(Path.Combine(_root, "prefabs", "Chest1.prefab")));
    }

    /// <summary>
    /// Of several dragged together, one the engine cannot read - gone behind the editor's back - is
    /// said and left, and the rest after it are made.
    /// </summary>
    [Fact]
    public void OneOfSeveralNotRead_IsSaid_AndTheRestAreMade()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 4, "name": "Gone", "transform": {} },
                { "id": 5, "name": "Chest", "transform": {} },
                { "id": 7, "name": "Barrel", "transform": {} }
              ]
            }
            """), scene, database, PrefabSource.None);
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, scene, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);

        FolderViewModel prefabs = editor.Project.Tops[0].Folders.Single(folder => folder.Name == "prefabs");
        EntityViewModel[] dragged = [.. editor.Hierarchy.Entities.Where(row => row.Parent == 0)];
        Assert.Equal(["Gone", "Chest", "Barrel"], dragged.Select(row => row.Label));
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn([dragged[0].Id]);
        world.Apply(commands);
        List<string> said = [];
        editor.Said += said.Add;

        Assert.True(editor.Prefabs.MakePrefabs(dragged, prefabs));
        Show(editor);
        Show(editor);

        Assert.Equal(2, said.Count);
        Assert.StartsWith("Gone was not made a prefab: ", said[0], StringComparison.Ordinal);
        Assert.Equal("made Chest.prefab and Barrel.prefab, an instance of each in its place", said[1]);
        Assert.False(File.Exists(Path.Combine(_root, "prefabs", "Gone.prefab")));
        Assert.Equal(["Chest", "Barrel"], editor.Hierarchy.Entities.Where(row => row.Parent == 0 && row.IsInPrefab).Select(row => row.Label));
    }

    /// <summary>
    /// Several dragged to be made prefabs, one of them in an instance, are refused, saying why of that
    /// one, and none is put in its place.
    /// </summary>
    [Fact]
    public void SeveralAreRefused_WhereOneIsInAnInstance()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [ { "name": "post", "kind": "prefab", "path": "prefabs/post.prefab", "guid": "22222222222222222222222222222222" } ],
              "entities": [
                { "id": 1, "name": "Post", "prefab": "post" },
                { "id": 2, "name": "Rock", "transform": {} }
              ]
            }
            """), scene, database, new PrefabFolder(database));
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);
        EntityViewModel Row(string label) => editor.Hierarchy.Entities.Single(row => row.Label == label);

        FolderViewModel prefabs = editor.Project.Tops[0].Folders.Single(folder => folder.Name == "prefabs");
        Assert.Equal(
            "Bulb is in an instance of a prefab, Post, which keeps its prefab's entities: unpack it first",
            editor.Prefabs.WhyNotMadePrefab([Row("Rock"), Row("Bulb")], prefabs));
        int changes = editor.History.Count;
        Assert.False(editor.Hierarchy.Edits.Replace([(Row("Rock"), NewEntity.Cube), (Row("Bulb"), NewEntity.Cube)], "replace two"));
        Assert.Equal(changes, editor.History.Count);
    }

    /// <summary>
    /// A plain entity dropped on a folder is made an original, unasked; an instance asks, once at a
    /// time. Cancel makes nothing; Variant makes a prefab whose top is an instance of the post, an
    /// instance of it in the post's place, named on its Prefab row with the post after it. A pebble
    /// dropped with that instance and answered Variant is made an original, and the instance a variant
    /// of the variant; an original made of that follows nothing, the lamp the post held still an
    /// instance. A row's names are read again after the project is scanned.
    /// </summary>
    [Fact]
    public void AnInstanceDroppedOnAFolderAsks_AndIsMadeAVariantOrAnOriginal()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [ { "name": "post", "kind": "prefab", "path": "prefabs/post.prefab", "guid": "22222222222222222222222222222222" } ],
              "entities": [
                { "id": 1, "name": "Post", "prefab": "post" },
                { "id": 2, "name": "Rock", "transform": {} },
                { "id": 3, "name": "Pebble", "transform": {} }
              ]
            }
            """), scene, database, new PrefabFolder(database));
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, scene, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);
        EntityViewModel Row(string label) => editor.Hierarchy.Entities.Single(row => row.Label == label && row.Parent == 0);
        FolderViewModel prefabs = editor.Project.Tops[0].Folders.Single(folder => folder.Name == "prefabs");
        string[] Files() => [.. Directory.GetFiles(Path.Combine(_root, "prefabs"), "*.prefab").Select(Path.GetFileName).Order().OfType<string>()];
        List<string> said = [];
        editor.Said += said.Add;
        var post = new AssetGuid(Guid.Parse("22222222222222222222222222222222"));

        Assert.True(editor.Prefabs.DropForPrefabs([Row("Rock")], prefabs));
        Assert.Null(editor.Prefabs.PrefabQuestion);
        Show(editor);
        Assert.Contains("Rock.prefab", Files());

        int changes = editor.History.Count;
        string[] before = Files();
        Assert.True(editor.Prefabs.DropForPrefabs([Row("Post")], prefabs));
        PrefabQuestion asked = Assert.IsType<PrefabQuestion>(editor.Prefabs.PrefabQuestion);
        Assert.Equal(
            ("Make a Prefab", "Post is an instance of a prefab.", "A variant follows that prefab and keeps what Post changed. An original is a prefab on its own."),
            (asked.Title, asked.Question, asked.Detail));
        Assert.False(editor.Prefabs.DropForPrefabs([Row("Post")], prefabs));
        asked.Answer(null);
        asked.Answer(PrefabKind.Variant);
        Show(editor);
        Assert.Null(editor.Prefabs.PrefabQuestion);
        Assert.Equal(changes, editor.History.Count);
        Assert.Equal(before, Files());

        Assert.True(editor.Prefabs.DropForPrefabs([Row("Pebble"), Row("Post")], prefabs));
        Assert.Equal("One of the 2 dragged is an instance of a prefab.", editor.Prefabs.PrefabQuestion!.Question);
        editor.Prefabs.PrefabQuestion.Answer(null);
        Assert.True(editor.Prefabs.DropForPrefabs([Row("Post")], prefabs));
        editor.Prefabs.PrefabQuestion!.Answer(PrefabKind.Variant);
        Show(editor);

        string variant = Assert.Single(Files().Except(before));
        Assert.Equal(post, PrefabMaking.BaseOf(SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "prefabs", variant)))));
        Assert.Equal($"made {variant} of Post, a variant of post.prefab, an instance of it in its place", said[^1]);
        Assert.Equal("Undo make Post a prefab variant", editor.History.UndoName);
        EntityViewModel made = Row(Path.GetFileNameWithoutExtension(variant));
        Assert.Same(made, editor.Hierarchy.Edits.InstanceOf(made));
        Assert.Null(editor.Prefabs.PrefabNamed(made));
        Assert.Equal(new PrefabNames(Path.GetFileNameWithoutExtension(variant), "post"), editor.Prefabs.PrefabNamed(made));
        Assert.True(editor.Project.Entries.Single(entry => entry.Name == variant).IsVariant);
        Assert.False(editor.Project.Entries.Single(entry => entry.Name == "post.prefab").IsVariant);

        // The pebble and the variant's instance together, answered Variant: the pebble an original,
        // the instance a variant of the variant.
        before = Files();
        Assert.True(editor.Prefabs.DropForPrefabs([Row("Pebble"), made], prefabs));
        editor.Prefabs.PrefabQuestion!.Answer(PrefabKind.Variant);
        Show(editor);
        string[] two = [.. Files().Except(before)];
        Assert.Equal(2, two.Length);
        Assert.Contains("Pebble.prefab", two);
        Assert.Null(PrefabMaking.BaseOf(SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "prefabs", "Pebble.prefab")))));
        string again = two.Single(file => file != "Pebble.prefab");
        Assert.Equal(database.IdOf($"prefabs/{variant}"), PrefabMaking.BaseOf(SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "prefabs", again)))));
        Assert.Equal("Undo make 2 prefabs", editor.History.UndoName);

        before = Files();
        EntityViewModel chained = Row(Path.GetFileNameWithoutExtension(again));
        Assert.True(editor.Prefabs.DropForPrefabs([chained], prefabs));
        editor.Prefabs.PrefabQuestion!.Answer(PrefabKind.Original);
        Show(editor);
        string original = Assert.Single(Files().Except(before));
        SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "prefabs", original)));
        Assert.Null(PrefabMaking.BaseOf(written));
        Assert.Equal(["lamp"], written.Entities.Where(entity => entity.Prefab is not null).Select(entity => written.Assets.Single(asset => asset.Name == entity.Prefab).Path).Select(Path.GetFileNameWithoutExtension));
        Assert.False(editor.Project.Entries.Single(entry => entry.Name == original).IsVariant);

        // The original's file written as a variant of the crate: its row's names read again after a scan.
        string named = Path.GetFileNameWithoutExtension(original);
        EntityViewModel last = Row(named);
        Assert.Null(editor.Prefabs.PrefabNamed(last));
        Assert.Equal(new PrefabNames(named, null), editor.Prefabs.PrefabNamed(last));
        File.WriteAllText(Path.Combine(_root, "prefabs", original), SceneJson.ToJson(PrefabMaking.NewVariant(database.IdOf("prefabs/crate.prefab"), "prefabs/crate.prefab")));
        Assert.Equal(new PrefabNames(named, null), editor.Prefabs.PrefabNamed(last));
        editor.Project.Scan(_root, database, ["scripts"]);
        Assert.Null(editor.Prefabs.PrefabNamed(last));
        Assert.Equal(new PrefabNames(named, "crate"), editor.Prefabs.PrefabNamed(last));
    }

    /// <summary>
    /// A glow the scene put on a post: picked, the Inspector says the post's instance added it, and not
    /// its Transform, which the post has; not with the bulb picked too, the post last. Reverted, the
    /// glow is off and said no more.
    /// </summary>
    [Fact]
    public void AComponentAnInstanceAddedIsSaid_AndTakenOff()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        ComponentType<Glow> glow = world.RegisterComponent<Glow>([new ComponentFieldSpec("Strength", 0, FieldKind.F32, 1)], "Glow");
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [ { "name": "post", "kind": "prefab", "path": "prefabs/post.prefab", "guid": "22222222222222222222222222222222" } ],
              "entities": [ { "id": 1, "name": "Post", "prefab": "post", "components": { "Glow": { "Strength": 2 } } } ]
            }
            """), world.CreateScene(), database, new PrefabFolder(database));
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);
        EntityViewModel Row(string label) => editor.Hierarchy.Entities.Single(row => row.Label == label);

        editor.Hierarchy.Click(Row("Post"));
        Show(editor);
        Show(editor);
        Assert.True(editor.Inspector.AddsToPrefab("Glow"));
        Assert.False(editor.Inspector.AddsToPrefab("Transform"));

        editor.Hierarchy.Click(Row("Bulb"));
        editor.Hierarchy.Click(Row("Post"), toggle: true);
        Show(editor);
        Show(editor);
        Assert.Equal(Row("Post").Id, editor.Inspector.Entity);
        Assert.False(editor.Inspector.AddsToPrefab("Glow"));

        editor.Hierarchy.Click(Row("Post"));
        Show(editor);
        Show(editor);
        Assert.True(editor.Prefabs.RevertOverride(Row("Post"), new PrefabOverride(OverrideKind.AddedComponent, Row("Post").Id, "Post", "Glow"), "Post's Glow"));
        Show(editor);
        Show(editor);
        Assert.DoesNotContain(glow.Id, world.ComponentsOf(Row("Post").Id));
        Assert.False(editor.Inspector.AddsToPrefab("Glow"));
        Assert.Equal("Undo revert Post's Glow", editor.History.UndoName);
    }

    /// <summary>
    /// A beacon whose prefab gives it a glow, the glow taken off in the scene: picked, the Inspector
    /// has a section of it taken off, headed Glow; none with the bulb picked too, the beacon last. Put
    /// back, the glow is on again and nothing is taken off, one change.
    /// </summary>
    [Fact]
    public void AComponentAnInstanceTookOffIsSaid_AndPutBack()
    {
        Write("beacon.prefab", "44444444444444444444444444444444", """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 31, "name": "Beacon", "transform": {}, "components": { "Glow": { "Strength": 3 } } },
                { "id": 32, "name": "Bulb", "parent": 0, "transform": {} }
              ]
            }
            """);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        ComponentType<Glow> glow = world.RegisterComponent<Glow>([new ComponentFieldSpec("Strength", 0, FieldKind.F32, 1)], "Glow");
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [ { "name": "beacon", "kind": "prefab", "path": "prefabs/beacon.prefab", "guid": "44444444444444444444444444444444" } ],
              "entities": [ { "id": 1, "name": "Beacon", "prefab": "beacon" } ]
            }
            """), world.CreateScene(), database, new PrefabFolder(database));
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);
        EntityViewModel Row(string label) => editor.Hierarchy.Entities.Single(row => row.Label == label);
        Assert.True(world.RemoveComponent(Row("Beacon").Id, glow.Id));

        editor.Hierarchy.Click(Row("Beacon"));
        Show(editor);
        Show(editor);
        RemovedSection taken = Assert.Single(editor.Inspector.PrefabRemoved);
        Assert.Equal("Glow", taken.Header);
        Assert.Equal(["Glow"], taken.Names);
        Assert.Equal(("Mesh 3D", "Mesh Material 3D"), (editor.Inspector.HeaderOfRemoved("Mesh3d"), editor.Inspector.HeaderOfRemoved("MeshMaterial3d")));

        editor.Hierarchy.Click(Row("Bulb"));
        editor.Hierarchy.Click(Row("Beacon"), toggle: true);
        Show(editor);
        Show(editor);
        Assert.Equal(Row("Beacon").Id, editor.Inspector.Entity);
        Assert.Empty(editor.Inspector.PrefabRemoved);

        editor.Hierarchy.Click(Row("Beacon"));
        Show(editor);
        Show(editor);
        Assert.True(editor.Prefabs.RevertOverride(Row("Beacon"), new PrefabOverride(OverrideKind.RemovedComponent, Row("Beacon").Id, "Beacon", "Glow"), "Beacon's Glow"));
        Show(editor);
        Show(editor);
        Assert.Contains(glow.Id, world.ComponentsOf(Row("Beacon").Id));
        Assert.Empty(editor.Inspector.PrefabRemoved);
        Assert.Equal("Undo revert Beacon's Glow", editor.History.UndoName);
    }

    /// <summary>A glow, as a game declares one, registered by hand.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Glow
    {
        public float Strength;
    }

    /// <summary>
    /// The bulb of the lamp a post holds raised in the scene: picked, the Inspector says its position
    /// is a change of the prefab's - not with the post picked too, and read again as it is put back by
    /// hand and raised again - and the post's top, where it was put, none. Reverted, the post is
    /// built again with the bulb where the lamp has it, still picked, one change named after the row -
    /// not while the game plays; undone, raised again; done again, back.
    /// </summary>
    [Fact]
    public void AChangeOfThePrefabsIsMarked_AndRevertedAsOneChange()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [ { "name": "post", "kind": "prefab", "path": "prefabs/post.prefab", "guid": "22222222222222222222222222222222" } ],
              "entities": [ { "id": 1, "name": "Post", "prefab": "post", "transform": { "translation.x": 3 } } ]
            }
            """), scene, database, new PrefabFolder(database));
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);
        EntityViewModel Row(string label) => editor.Hierarchy.Entities.Single(row => row.Label == label);
        float Height() => world.ReadTransform(Row("Bulb").Id)!.Value.TranslationY;

        Transform raised = world.ReadTransform(Row("Bulb").Id)!.Value;
        raised.TranslationY = 5f;
        world.WriteTransform(Row("Bulb").Id, raised);

        editor.Hierarchy.Click(Row("Post"));
        Show(editor);
        Show(editor);
        Assert.False(editor.Inspector.ChangesPrefab("Transform", "translation"));

        editor.Hierarchy.Click(Row("Bulb"));
        Show(editor);
        Show(editor);
        Assert.True(editor.Inspector.ChangesPrefab("Transform", "translation"));
        Assert.False(editor.Inspector.ChangesPrefab("Transform", "scale"));
        Assert.False(editor.Inspector.ChangesPrefab("Transform", "translation.y.z"));
        Assert.False(editor.Inspector.ChangesPrefab("Transform", "trans"));

        // Not with the post picked too, the bulb last: the rows show the bulb, and the post's dashes.
        editor.Hierarchy.Click(Row("Post"));
        editor.Hierarchy.Click(Row("Bulb"), toggle: true);
        Show(editor);
        Show(editor);
        Assert.Equal(Row("Bulb").Id, editor.Inspector.Entity);
        Assert.False(editor.Inspector.ChangesPrefab("Transform", "translation"));
        editor.Hierarchy.Click(Row("Bulb"));
        Show(editor);
        Show(editor);

        // Put back by hand, and raised again: read again as the values change.
        world.WriteTransform(Row("Bulb").Id, raised with { TranslationY = 1f });
        Show(editor);
        Show(editor);
        Assert.False(editor.Inspector.ChangesPrefab("Transform", "translation"));
        world.WriteTransform(Row("Bulb").Id, raised);
        Show(editor);
        Show(editor);
        Assert.True(editor.Inspector.ChangesPrefab("Transform", "translation"));

        int changes = editor.History.Count;
        List<string> said = [];
        editor.Said += said.Add;
        editor.Play.Report(PlayState.Playing);
        Assert.False(editor.Prefabs.RevertToPrefab("Transform", "translation", "Position"));
        Assert.Equal(["Stop the game first: a change of an instance is taken back while the game is not playing"], said);
        editor.Play.Report(PlayState.Editing);
        Assert.Equal(changes, editor.History.Count);
        Assert.True(editor.Prefabs.RevertToPrefab("Transform", "translation", "Position"));
        Show(editor);
        Show(editor);
        Assert.Equal(1f, Height(), 3);
        Assert.Equal(("Undo revert Position", changes + 1), (editor.History.UndoName, editor.History.Count));
        Assert.Equal([Row("Bulb").Id], editor.Hierarchy.PickedIds);
        Assert.False(editor.Inspector.ChangesPrefab("Transform", "translation"));
        Assert.Equal(3f, world.ReadTransform(Row("Post").Id)!.Value.TranslationX, 3);

        editor.History.Undo.Execute();
        Show(editor);
        Show(editor);
        Assert.Equal(5f, Height(), 3);
        Assert.True(editor.Inspector.ChangesPrefab("Transform", "translation"));

        editor.History.Redo.Execute();
        Show(editor);
        Show(editor);
        Assert.Equal(1f, Height(), 3);
    }

    /// <summary>
    /// The bulb of a post's lamp raised: the post's Overrides list says the bulb's Transform changed,
    /// applicable to the post alone. Applied, the post's file has its lamp's bulb raised, the scene told
    /// to bring its instances up to date, the bulb no change now; undone, the file as it was and the bulb
    /// raised in the instance again; done again, applied. Reverted from the list, and all of it, the bulb
    /// where the lamp has it; neither while the game plays.
    /// </summary>
    [Fact]
    public void WhatAnInstanceDidIsListed_AppliedToItsPrefab_AndTakenBack()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [ { "name": "post", "kind": "prefab", "path": "prefabs/post.prefab", "guid": "22222222222222222222222222222222" } ],
              "entities": [ { "id": 1, "name": "Post", "prefab": "post" } ]
            }
            """), scene, database, new PrefabFolder(database));
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);
        EntityViewModel Row(string label) => editor.Hierarchy.Entities.Single(row => row.Label == label);
        float Height() => world.ReadTransform(Row("Bulb").Id)!.Value.TranslationY;
        string file = Path.Combine(_root, "prefabs", "post.prefab");
        string was = File.ReadAllText(file);
        int written = 0;
        editor.Prefabs.PrefabsWritten += () => written++;

        Transform raised = world.ReadTransform(Row("Bulb").Id)!.Value;
        raised.TranslationY = 5f;
        world.WriteTransform(Row("Bulb").Id, raised);

        editor.Prefabs.ReadOverrides(Row("Post"));
        Show(editor);
        PrefabOverride bulb = Assert.Single(editor.Prefabs.Overrides!.Items);
        Assert.Equal((OverrideKind.Changed, "Bulb", "Transform"), (bulb.Kind, bulb.Name, bulb.Component));
        PrefabTarget post = Assert.Single(editor.Prefabs.ApplyTargetsOf(Row("Post"))!);
        Assert.Equal("post", post.Name);

        Assert.True(editor.Prefabs.ApplyOverride(Row("Post"), bulb, post, "Bulb's Transform"));
        Show(editor);
        Assert.Equal(1, written);
        Assert.Equal("Undo apply Bulb's Transform to post", editor.History.UndoName);
        SceneEntity lamp = SceneJson.Parse(File.ReadAllText(file)).Entities.Single(entity => entity.Name == "Lamp");
        Assert.Equal(5, Assert.Single(lamp.Overrides).Components[0].Fields.Single(field => field.Name == "translation.y").Values[0].Number, 3);
        editor.Prefabs.ReadOverrides(Row("Post"));
        Show(editor);
        Assert.Empty(editor.Prefabs.Overrides!.Items);

        editor.History.Undo.Execute();
        Show(editor);
        Show(editor);
        Assert.Equal((2, was), (written, File.ReadAllText(file)));
        Assert.Equal(5f, Height(), 3);
        editor.Prefabs.ReadOverrides(Row("Post"));
        Show(editor);
        Assert.Single(editor.Prefabs.Overrides!.Items);

        editor.History.Redo.Execute();
        Show(editor);
        Assert.NotEqual(was, File.ReadAllText(file));
        editor.History.Undo.Execute();
        Show(editor);
        Show(editor);

        editor.Play.Report(PlayState.Playing);
        Assert.False(editor.Prefabs.RevertOverride(Row("Post"), bulb with { Entity = Row("Bulb").Id }, "Bulb's Transform"));
        Assert.False(editor.Prefabs.ApplyOverride(Row("Post"), null, post, "all of Post"));
        editor.Play.Report(PlayState.Editing);

        Assert.True(editor.Prefabs.RevertOverride(Row("Post"), bulb with { Entity = Row("Bulb").Id }, "Bulb's Transform"));
        Show(editor);
        Show(editor);
        Assert.Equal(1f, Height(), 3);
        Assert.Equal("Undo revert Bulb's Transform", editor.History.UndoName);
        editor.History.Undo.Execute();
        Show(editor);
        Show(editor);
        Assert.Equal(5f, Height(), 3);
        Assert.True(editor.Prefabs.RevertOverride(Row("Post"), null, "all of Post"));
        Show(editor);
        Show(editor);
        Assert.Equal(1f, Height(), 3);
        Assert.Equal(was, File.ReadAllText(file));
    }

    /// <summary>
    /// New Prefab Variant on the post's menu makes <c>post Variant.prefab</c> beside it, an instance
    /// of the post that changes nothing, picked and being named; a file that is no prefab has none,
    /// nor a prefab with no identity yet.
    /// </summary>
    [Fact]
    public void ANewVariantIsMadeBesideItsPrefab()
    {
        File.WriteAllText(Path.Combine(_root, "prefabs", "notes.txt"), "a chest, a post");
        AssetDatabase database = AssetDatabase.Open(_root);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(_root, database, ["scripts"]);
        AssetEntryViewModel post = editor.Project.Entries.Single(entry => entry.Name == "post.prefab");
        AssetEntryViewModel notes = editor.Project.Entries.Single(entry => entry.Name == "notes.txt");

        Assert.Equal("notes.txt is not a prefab or a model, which a variant is made of", editor.Project.Making.WhyNoVariant(notes));
        Assert.Null(editor.Project.Making.NewVariant(notes));
        Assert.Null(editor.Project.Making.WhyNoVariant(post));
        Assert.True(editor.Project.Making.NewVariant(post)?.Done);

        SceneDocument made = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "prefabs", "post Variant.prefab")));
        Assert.Equal(new AssetGuid(Guid.Parse("22222222222222222222222222222222")), PrefabMaking.BaseOf(made));
        Assert.Equal("prefabs/post.prefab", Assert.Single(made.Assets).Path);
        Assert.Equal("post Variant.prefab", editor.Project.Renaming?.Name);
        Assert.True(editor.Project.Entries.Single(entry => entry.Name == "post Variant.prefab").IsVariant);

        // A project whose files have no identities yet has nothing a variant could name.
        var unknown = new EditorViewModel(new Immediately(world));
        unknown.Project.Scan(_root, AssetDatabase.Empty, ["scripts"]);
        Assert.Equal(
            "post.prefab has no identity yet for a variant to name it by",
            unknown.Project.Making.WhyNoVariant(unknown.Project.Entries.Single(entry => entry.Name == "post.prefab")));
    }

    /// <summary>
    /// An instance's prefab opens on its own from its row, as a double-click on its file opens it: the
    /// instance's own, and for a row inside one, the instance it is in, as Unpack takes it - a bulb
    /// in the lamp a post holds, the post, in which the lamp is an instance of its own to open; a
    /// model's, the model, to be looked at. A row in none is not, nor any while the game plays, nor
    /// one whose prefab's file the project has not, saying why.
    /// </summary>
    [Fact]
    public void AnInstancesPrefabOpensFromItsRow()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId scene = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [ { "name": "post", "kind": "prefab", "path": "prefabs/post.prefab", "guid": "22222222222222222222222222222222" } ],
              "entities": [
                { "id": 1, "name": "Post", "prefab": "post" },
                { "id": 2, "name": "Rock", "transform": {} }
              ]
            }
            """), scene, database, new PrefabFolder(database));
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(_root, database, ["scripts"]);
        Show(editor);
        List<(string Path, bool Model)> requested = [];
        editor.Project.PrefabRequested += (path, model) => requested.Add((path, model));
        List<string> said = [];
        editor.Said += said.Add;

        EntityViewModel Row(string label) => editor.Hierarchy.Entities.Single(row => row.Label == label);
        string? Instance(string label) => editor.Hierarchy.Edits.InstanceOf(Row(label))?.Label;
        Assert.Equal(("Post", "Post", "Post", (string?)null), (Instance("Post"), Instance("Lamp"), Instance("Bulb"), Instance("Rock")));

        Assert.True(editor.Prefabs.OpenPrefab(Row("Post")));
        Show(editor);
        Assert.True(editor.Prefabs.OpenPrefab(Row("Bulb")));
        Show(editor);
        Assert.Equal([("prefabs/post.prefab", false), ("prefabs/post.prefab", false)], requested);

        Assert.Equal("Rock is not an instance of a prefab, nor in one", editor.Prefabs.WhyNotPrefabOpened(Row("Rock")));
        Assert.False(editor.Prefabs.OpenPrefab(Row("Rock")));
        Assert.Equal(["Rock is not an instance of a prefab, nor in one"], said);
        Assert.Equal("Nothing is picked", editor.Prefabs.WhyNotPrefabOpened(null));
        Assert.Equal(2, requested.Count);

        // Not while the game plays.
        editor.Play.Report(PlayState.Playing);
        Assert.Equal("Stop the game first: a prefab is opened on its own, the scene set aside, while the game is not playing", editor.Prefabs.WhyNotPrefabOpened(Row("Post")));
        editor.Play.Report(PlayState.Editing);

        // A model's instance opens the model, to be looked at.
        editor.Project.OpenPrefab("models/rock.glb");
        Assert.Equal(("models/rock.glb", true), requested[^1]);

        // Where the project has no file of the prefab, it is not opened, saying why.
        string elsewhere = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        var stranger = new EditorViewModel(new Immediately(world));
        stranger.Project.Scan(elsewhere, AssetDatabase.Open(elsewhere), ["scripts"]);
        Show(stranger);
        List<string> strangerSaid = [];
        stranger.Said += strangerSaid.Add;
        Assert.True(stranger.Prefabs.OpenPrefab(stranger.Hierarchy.Entities.Single(row => row.Label == "Post")));
        Show(stranger);
        Assert.Equal(["Post's prefab was not opened: its prefab's file is not in the project"], strangerSaid);

        // The post open on its own: the lamp it holds is an instance of its own, whose prefab opens.
        (_, _, EditorViewModel inPost, _) = Opened("post.prefab");
        Show(inPost);
        List<string> fromPost = [];
        inPost.Project.PrefabRequested += (path, _) => fromPost.Add(path);
        EntityViewModel lamp = inPost.Hierarchy.Entities.Single(row => row.Label == "Lamp");
        Assert.Same(lamp, inPost.Hierarchy.Edits.InstanceOf(lamp));
        Assert.True(inPost.Prefabs.OpenPrefab(lamp));
        Show(inPost);
        Assert.Equal(["prefabs/lamp.prefab"], fromPost);
    }

    /// <summary>The prefab named built into a scene of its own, with an editor whose hierarchy makes things in it.</summary>
    private (World World, AssetDatabase Database, EditorViewModel Editor, SceneId Stage) Opened(string prefab)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId stage = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "prefabs", prefab))), stage, database, new PrefabFolder(database));
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, stage, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(_root, database, ["scripts"]);
        return (world, database, editor, stage);
    }

    private void Write(string name, string guid, string text)
    {
        File.WriteAllText(Path.Combine(_root, "prefabs", name), text);
        File.WriteAllText(Path.Combine(_root, "prefabs", name + ".abyss"), $$"""{ "version": 1, "guid": "{{guid}}" }""");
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
