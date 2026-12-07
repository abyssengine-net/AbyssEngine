using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Prefabs made and instanced by dragging: an entity from the Hierarchy onto a folder of the Project
/// panel, and a prefab from the Project panel onto a row of the Hierarchy.
/// </summary>
public sealed partial class PanelsTests
{
    private const string CratePrefab = """
        {
          "abyssScene": 1,
          "assets": [],
          "entities": [ { "id": 21, "name": "Crate", "transform": {} } ]
        }
        """;

    /// <summary>
    /// A barrel dragged from the Hierarchy onto the prefabs folder is written there as Barrel.prefab,
    /// an instance of it in its place; the crate dragged from that folder onto the table's row is an
    /// instance under the table. Each is one change to take back.
    /// </summary>
    [Fact]
    public void APrefabIsMadeAndInstancedByDragging()
    {
        using var folder = new Folders("prefabs/");
        File.WriteAllText(Path.Combine(folder.Root, "prefabs", "crate.prefab"), CratePrefab);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        AssetDatabase database = AssetDatabase.Open(folder.Root);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, scene, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        ulong table = editor.Maker(world, NewEntity.Cube.Document("Table", atTop: true));
        ulong barrel = editor.Maker(world, NewEntity.Cube.Document("Barrel", atTop: true));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);

        DragTo(gui, panels, Center(Assert.NotNull(panels.PlaceOfEntity(barrel))), Middle(panels, "assets/prefabs"));
        Shown(editor, gui, panels);

        Assert.True(File.Exists(Path.Combine(folder.Root, "prefabs", "Barrel.prefab")));
        EntityViewModel instance = editor.Hierarchy.Entities.Single(row => row.Label == "Barrel");
        Assert.NotEqual(barrel, instance.Id);
        Assert.True(instance.IsInPrefab);
        Assert.Equal(("Undo make Barrel a prefab", 1), (editor.History.UndoName, editor.History.Count));

        editor.Project.Activate(editor.Project.Tops[0].Folders.Single(inner => inner.Name == "prefabs"));
        Settle(gui, panels);
        DragTo(gui, panels, Middle(panels, "assets/prefabs/crate.prefab"), Center(Assert.NotNull(panels.PlaceOfEntity(table))));
        Shown(editor, gui, panels);

        EntityViewModel crate = Assert.Single(editor.Hierarchy.ChildrenOf(table));
        Assert.Equal(("crate", true), (crate.Label, crate.IsInPrefab));
        Assert.Equal(("Undo create crate", 2), (editor.History.UndoName, editor.History.Count));
    }

    /// <summary>
    /// Two rows picked and dragged onto the prefabs folder together are each made a prefab, an
    /// instance of each in its place, as one change; one of them picked, the Inspector's Prefab row
    /// opens its prefab on its own, and its row's menu's Prefab > Open Prefab does the same. With
    /// both picked, the Inspector has no Prefab row.
    /// </summary>
    [Fact]
    public void SeveralAreMadePrefabsTogether_AndTheInspectorOpensAnInstancesPrefab()
    {
        using var folder = new Folders("prefabs/");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        AssetDatabase database = AssetDatabase.Open(folder.Root);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, scene, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        ulong table = editor.Maker(world, NewEntity.Cube.Document("Table", atTop: true));
        ulong barrel = editor.Maker(world, NewEntity.Cube.Document("Barrel", atTop: true));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        List<string> requested = [];
        editor.Project.PrefabRequested += (path, _) => requested.Add(path);
        Shown(editor, gui, panels);

        // Both picked, the second with Ctrl, and dragged by the second.
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == table));
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == barrel), toggle: true);
        Shown(editor, gui, panels);
        DragTo(gui, panels, Center(Assert.NotNull(panels.PlaceOfEntity(barrel))), Middle(panels, "assets/prefabs"));
        Shown(editor, gui, panels);

        Assert.True(File.Exists(Path.Combine(folder.Root, "prefabs", "Table.prefab")));
        Assert.True(File.Exists(Path.Combine(folder.Root, "prefabs", "Barrel.prefab")));
        Assert.All(editor.Hierarchy.Entities, row => Assert.Same(row, editor.Hierarchy.Edits.InstanceOf(row)));
        Assert.Equal(("Undo make 2 prefabs", 1), (editor.History.UndoName, editor.History.Count));

        // Both picked again, the Inspector has no Prefab row; the barrel alone, it has.
        foreach (EntityViewModel made in editor.Hierarchy.Entities)
        {
            editor.Hierarchy.Click(made, toggle: !ReferenceEquals(made, editor.Hierarchy.Entities[0]));
        }

        Shown(editor, gui, panels);
        Assert.Equal(2, editor.Hierarchy.PickedIds.Count);
        Assert.Null(panels.PlaceOfInspectorItem("open-prefab"));

        EntityViewModel madeBarrel = editor.Hierarchy.Entities.Single(row => row.Label == "Barrel");
        editor.Hierarchy.Click(madeBarrel);
        Shown(editor, gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("open-prefab"))));
        Shown(editor, gui, panels);
        Assert.Equal(["prefabs/Barrel.prefab"], requested);
        Assert.Equal(1, editor.History.Count);

        EntityViewModel madeTable = editor.Hierarchy.Entities.Single(row => row.Label == "Table");
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfEntity(madeTable.Id))));
        HoverOnCreate(gui, panels, "Prefab");
        ClickOnCreate(gui, panels, "Open Prefab");
        Shown(editor, gui, panels);
        Assert.Equal(["prefabs/Barrel.prefab", "prefabs/Table.prefab"], requested);
    }

    /// <summary>
    /// A chest's lid raised in the scene: picked, its Position row is marked teal, and its Scale row
    /// not, nor its Rotation row until it is turned too, nor its squeak's Loudness until it is louder; the mark clicked offers Revert to chest, which puts the lid where the chest has it and
    /// takes the mark away. Undone, the mark is back, and Revert on the row's own menu does the same.
    /// </summary>
    [Fact]
    public void AChangedRowIsMarked_AndRevertedFromItsMarkOrItsMenu()
    {
        using var folder = new Folders("prefabs/");
        File.WriteAllText(Path.Combine(folder.Root, "prefabs", "chest.prefab"), """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 31, "name": "Chest", "transform": {} },
                { "id": 32, "name": "Lid", "parent": 0, "transform": { "translation.y": 1 }, "components": { "Squeak": { "Loudness": 1 } } }
              ]
            }
            """);
        using World world = Painting();
        ComponentType<Squeak> squeak = world.RegisterComponent<Squeak>([new ComponentFieldSpec("Loudness", 0, FieldKind.F32, 1)], "Squeak");
        using GuiRuntime gui = Start(world);
        AssetDatabase database = AssetDatabase.Open(folder.Root);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [ { "name": "chest", "kind": "prefab", "path": "prefabs/chest.prefab", "guid": "{{database.IdOf("prefabs/chest.prefab")}}" } ],
              "entities": [ { "id": 5, "name": "Chest", "prefab": "chest" } ]
            }
            """), scene, database, new PrefabFolder(database));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        EntityViewModel Lid() => editor.Hierarchy.Entities.Single(row => row.Label == "Lid");
        float Height() => world.ReadTransform(Lid().Id)!.Value.TranslationY;

        Transform raised = world.ReadTransform(Lid().Id)!.Value;
        raised.TranslationY = 5f;
        world.WriteTransform(Lid().Id, raised);
        editor.Hierarchy.Click(Lid());
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);

        var mark = Assert.NotNull(panels.PlaceOfInspectorItem("changed:Transform/translation"));
        Assert.True(Teal(mark.Min, mark.Max) > 0, "a teal dot at the end of Position's name");
        Assert.Null(panels.PlaceOfInspectorItem("changed:Transform/scale"));
        Assert.Null(panels.PlaceOfInspectorItem("changed:Transform/rotation"));
        Assert.Null(panels.PlaceOfInspectorItem("changed:Squeak/Loudness"));

        // A field of a component the Inspector lists as its fields, louder: marked too, and put back.
        world.WriteComponent(Lid().Id, squeak.Id, 0, BitConverter.GetBytes(3f));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("changed:Squeak/Loudness"));
        world.WriteComponent(Lid().Id, squeak.Id, 0, BitConverter.GetBytes(1f));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Null(panels.PlaceOfInspectorItem("changed:Squeak/Loudness"));

        // Turned too, its Rotation row is marked as well.
        world.WriteTransform(Lid().Id, raised with { RotationY = 0.6f, RotationW = 0.8f });
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("changed:Transform/rotation"));
        world.WriteTransform(Lid().Id, raised);
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        mark = Assert.NotNull(panels.PlaceOfInspectorItem("changed:Transform/translation"));
        Click(gui, panels, Center(mark));
        Shown(editor, gui, panels);
        Assert.Equal("chest", Panels.RevertsTo);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("changed:revert"))));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal(1f, Height(), 3);
        Assert.Null(panels.PlaceOfInspectorItem("changed:Transform/translation"));
        Assert.Equal("Undo revert Position", editor.History.UndoName);

        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal(5f, Height(), 3);
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("changed:Transform/translation"))));
        Click(gui, panels, Center(Assert.NotNull(Panels.PlaceOfCopyItem("Revert"))));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal(1f, Height(), 3);
    }

    /// <summary>
    /// A chest's lid raised: the Prefab row's Overrides, clicked at its left, lists the lid's Transform
    /// under the button, the list's right edge at the button's; pointed at, its line shows Apply, which
    /// writes the chest with the lid raised, one change taken back. Apply to chest on the mark's menu
    /// does the same; and Revert All, at the list's foot, puts the lid back.
    /// </summary>
    [Fact]
    public void TheOverridesListAppliesAndRevertsAndSoDoesAMarksMenu()
    {
        using var folder = new Folders("prefabs/");
        string file = Path.Combine(folder.Root, "prefabs", "chest.prefab");
        File.WriteAllText(file, """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 31, "name": "Chest", "transform": {} },
                { "id": 32, "name": "Lid", "parent": 0, "transform": { "translation.y": 1 } }
              ]
            }
            """);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        AssetDatabase database = AssetDatabase.Open(folder.Root);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [ { "name": "chest", "kind": "prefab", "path": "prefabs/chest.prefab", "guid": "{{database.IdOf("prefabs/chest.prefab")}}" } ],
              "entities": [ { "id": 5, "name": "Chest", "prefab": "chest" } ]
            }
            """), scene, database, new PrefabFolder(database));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        EntityViewModel Lid() => editor.Hierarchy.Entities.Single(row => row.Label == "Lid");
        string was = File.ReadAllText(file);
        double Written() => SceneJson.Parse(File.ReadAllText(file)).Entities.Single(entity => entity.Id == 32).Components[0].Fields.Single(field => field.Name == "translation.y").Values[0].Number;

        Transform raised = world.ReadTransform(Lid().Id)!.Value;
        raised.TranslationY = 5f;
        world.WriteTransform(Lid().Id, raised);
        editor.Hierarchy.Click(Lid());
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);

        var button = Assert.NotNull(panels.PlaceOfInspectorItem("overrides"));
        Click(gui, panels, button.Min.X + 3f, (button.Min.Y + button.Max.Y) / 2f);
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        var list = Assert.NotNull(panels.PlaceOfOverride("list"));
        Assert.Equal(button.Max.X, list.Max.X, 1);
        Assert.Equal(button.Max.Y, list.Min.Y, 1);
        var line = Assert.NotNull(panels.PlaceOfOverride("line:Changed:Lid:Transform"));
        Assert.Null(panels.PlaceOfOverride("apply:Changed:Lid:Transform"));
        Idle(gui, panels, line.Min.X + 4f, (line.Min.Y + line.Max.Y) / 2f);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfOverride("apply:Changed:Lid:Transform"))));
        Shown(editor, gui, panels);
        Assert.Equal(5, Written(), 3);
        Assert.Equal("Undo apply Lid's Transform to chest", editor.History.UndoName);

        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal(was, File.ReadAllText(file));
        Assert.Equal(5f, world.ReadTransform(Lid().Id)!.Value.TranslationY, 3);

        // The mark's menu: Apply to chest.
        ClickOn(gui, panels, "assets/prefabs");
        editor.Hierarchy.Click(Lid());
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("changed:Transform/translation"))));
        Shown(editor, gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("changed:apply:chest"))));
        Shown(editor, gui, panels);
        Assert.Equal(5, Written(), 3);
        Assert.Equal("Undo apply Position to chest", editor.History.UndoName);
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);

        // Revert All, at the list's foot.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("overrides"))));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfOverride("revert-all"))));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal(1f, world.ReadTransform(Lid().Id)!.Value.TranslationY, 3);
        Assert.Equal("Undo revert all of Chest", editor.History.UndoName);
        Assert.Equal(was, File.ReadAllText(file));
    }

    /// <summary>
    /// A chest's lid raised and given a squeak in the scene, and a coin with a shine under it put on
    /// it: the squeak's header has a teal + before its name, the lid's Transform's none; its menu's
    /// Apply to chest writes the chest's lid with a squeak and not raised, one change taken back, and
    /// its Revert takes the squeak off. The shine's Prefab row says it is in the coin, added to the
    /// chest, and the coin's that it was added to the chest; Revert takes the coin out with its shine,
    /// the lid still raised, and Apply puts it in the chest's file.
    /// </summary>
    [Fact]
    public void AnAddedComponentAndAnAddedEntityAreMarked_RevertedAndApplied()
    {
        using var folder = new Folders("prefabs/");
        string file = Path.Combine(folder.Root, "prefabs", "chest.prefab");
        File.WriteAllText(file, """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 31, "name": "Chest", "transform": {} },
                { "id": 32, "name": "Lid", "parent": 0, "transform": { "translation.y": 1 } }
              ]
            }
            """);
        using World world = Painting();
        ComponentType<Squeak> squeak = world.RegisterComponent<Squeak>([new ComponentFieldSpec("Loudness", 0, FieldKind.F32, 1)], "Squeak");
        using GuiRuntime gui = Start(world);
        AssetDatabase database = AssetDatabase.Open(folder.Root);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [ { "name": "chest", "kind": "prefab", "path": "prefabs/chest.prefab", "guid": "{{database.IdOf("prefabs/chest.prefab")}}" } ],
              "entities": [
                {
                  "id": 5, "name": "Chest", "prefab": "chest",
                  "overrides": [
                    { "id": 32, "transform": { "translation.y": 5 }, "components": { "Squeak": { "Loudness": 2 } } },
                    { "id": 88, "parent": 32, "name": "Coin", "transform": { "translation.y": 3 } },
                    { "id": 89, "parent": 88, "name": "Shine", "transform": {} }
                  ]
                }
              ]
            }
            """), scene, database, new PrefabFolder(database));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        EntityViewModel Row(string name) => editor.Hierarchy.Entities.Single(row => row.Label == name);
        string was = File.ReadAllText(file);
        SceneEntity Written(ulong id) => SceneJson.Parse(File.ReadAllText(file)).Entities.Single(entity => entity.Id == id);

        void Pick(string name)
        {
            editor.Hierarchy.Click(Row(name));
            Shown(editor, gui, panels);
            Shown(editor, gui, panels);
        }

        // The squeak the scene put on the lid: a teal + before its header's name.
        Pick("Lid");
        Assert.Equal("chest", panels.PrefabRowSaid);
        Assert.Null(panels.PlaceOfInspectorItem("added-revert"));
        var plus = Assert.NotNull(panels.PlaceOfInspectorItem("added:Squeak"));
        Assert.True(Teal(plus.Min, plus.Max) > 0, "a teal + before Squeak's name");
        var squeaking = Assert.NotNull(panels.PlaceOfSection("Squeak"));
        Assert.True(Leftmost(Abyss.DearImGui.ImGuiCol.Text, new System.Numerics.Vector2(plus.Min.X, squeaking.Min.Y), squeaking.Max) >= plus.Max.X - 1f, "Squeak's name after the +");
        Assert.Null(panels.PlaceOfInspectorItem("added:Transform"));

        // Applied to the chest from the header's menu, and taken back. The menu opens with Edit Script,
        // as a script declares the squeak, and ends with Remove Component.
        editor.Inspector.Declared = name => name == "Squeak";
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfSection("Squeak"))));
        var edit = Assert.NotNull(panels.PlaceOfInspectorItem("section:edit-script"));
        var revert = Assert.NotNull(panels.PlaceOfInspectorItem("section:revert"));
        var remove = Assert.NotNull(panels.PlaceOfInspectorItem("section:remove"));
        Assert.True(edit.Max.Y <= revert.Min.Y && revert.Max.Y <= remove.Min.Y, $"Edit Script {edit.Min.Y}, Revert {revert.Min.Y}, Remove Component {remove.Min.Y}");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("section:apply:chest"))));
        Shown(editor, gui, panels);
        editor.Inspector.Declared = null;
        Assert.Contains(Written(32).Components, component => component.Name == "Squeak");
        Assert.Equal(1, Written(32).Components.Single(component => component.Name == "Transform").Fields.Single(field => field.Name == "translation.y").Values[0].Number, 3);
        Assert.Equal("Undo apply Lid's Squeak to chest", editor.History.UndoName);
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal(was, File.ReadAllText(file));

        // Reverted from the header's menu: the squeak is off the lid.
        Pick("Lid");
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfSection("Squeak"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("section:revert"))));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.DoesNotContain(squeak.Id, world.ComponentsOf(Row("Lid").Id));
        Assert.Equal("Undo revert Lid's Squeak", editor.History.UndoName);
        Assert.Null(panels.PlaceOfInspectorItem("added:Squeak"));

        // The coin and its shine, which the scene added: said on their Prefab rows.
        Pick("Shine");
        Assert.Equal("in Coin, added to Chest", panels.PrefabRowSaid);
        Pick("Coin");
        Assert.Equal("added to Chest", panels.PrefabRowSaid);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("added-revert"))));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.DoesNotContain(editor.Hierarchy.Entities, row => row.Label is "Coin" or "Shine");
        Assert.Equal(5f, world.ReadTransform(Row("Lid").Id)!.Value.TranslationY, 3);
        Assert.Equal("Undo revert Coin", editor.History.UndoName);
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);

        Pick("Coin");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("added-apply"))));
        Shown(editor, gui, panels);
        Assert.Contains(SceneJson.Parse(File.ReadAllText(file)).Entities, entity => entity.Name == "Coin");
        Assert.Contains(SceneJson.Parse(File.ReadAllText(file)).Entities, entity => entity.Name == "Shine");
        Assert.Equal("Undo apply Coin to chest", editor.History.UndoName);
    }

    /// <summary>
    /// A chest's lid raised and its squeak taken off in the scene: its header comes after the lid's
    /// own sections - after its bark, a component made after the squeak - struck through after a teal
    /// minus, and the Overrides list has a line of it. Its menu's Apply to chest writes the chest's lid
    /// without a squeak and not raised, one change taken back; its Revert puts the squeak back, the
    /// lid still raised.
    /// </summary>
    [Fact]
    public void ATakenOffComponentIsStruckThrough_AppliedAndPutBack()
    {
        using var folder = new Folders("prefabs/");
        string file = Path.Combine(folder.Root, "prefabs", "chest.prefab");
        File.WriteAllText(file, """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 31, "name": "Chest", "transform": {} },
                { "id": 32, "name": "Lid", "parent": 0, "transform": { "translation.y": 1 }, "components": { "Squeak": { "Loudness": 1 }, "Bark": { "Pitch": 2 } } }
              ]
            }
            """);
        using World world = Painting();
        ComponentType<Squeak> squeak = world.RegisterComponent<Squeak>([new ComponentFieldSpec("Loudness", 0, FieldKind.F32, 1)], "Squeak");
        world.RegisterComponent<Bark>([new ComponentFieldSpec("Pitch", 0, FieldKind.F32, 1)], "Bark");
        using GuiRuntime gui = Start(world);
        AssetDatabase database = AssetDatabase.Open(folder.Root);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [ { "name": "chest", "kind": "prefab", "path": "prefabs/chest.prefab", "guid": "{{database.IdOf("prefabs/chest.prefab")}}" } ],
              "entities": [ { "id": 5, "name": "Chest", "prefab": "chest" } ]
            }
            """), scene, database, new PrefabFolder(database));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        EntityViewModel Lid() => editor.Hierarchy.Entities.Single(row => row.Label == "Lid");
        string was = File.ReadAllText(file);
        bool Squeaks() => SceneJson.Parse(File.ReadAllText(file)).Entities.Single(entity => entity.Id == 32).Components.Exists(component => component.Name == "Squeak");

        void PickLid()
        {
            editor.Hierarchy.Click(Lid());
            Shown(editor, gui, panels);
            Shown(editor, gui, panels);
        }

        Assert.True(world.RemoveComponent(Lid().Id, squeak.Id));
        Transform raised = world.ReadTransform(Lid().Id)!.Value;
        raised.TranslationY = 5f;
        world.WriteTransform(Lid().Id, raised);
        PickLid();
        Assert.Null(panels.PlaceOfSection("Squeak"));
        Assert.NotNull(panels.PlaceOfInspectorItem("removed:Squeak"));
        var minus = Assert.NotNull(panels.PlaceOfInspectorItem("removed-mark:Squeak"));
        Assert.True(Teal(minus.Min, minus.Max) > 0, "a teal minus before Squeak's name");
        var struck = Assert.NotNull(panels.PlaceOfInspectorItem("removed:Squeak"));
        Assert.True(struck.Min.Y >= Assert.NotNull(panels.PlaceOfSection("Bark")).Max.Y, "Squeak, taken off, after the lid's bark");
        Assert.True(Leftmost(Abyss.DearImGui.ImGuiCol.TextDisabled, new System.Numerics.Vector2(minus.Min.X, struck.Min.Y), struck.Max) >= minus.Max.X - 1f, "Squeak's name, struck through, after the minus");

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("overrides"))));
        Shown(editor, gui, panels);
        Assert.NotNull(panels.PlaceOfOverride("line:RemovedComponent:Lid:Squeak"));
        ClickOn(gui, panels, "assets/prefabs");

        PickLid();
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("removed:Squeak"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("removed:apply:chest"))));
        Shown(editor, gui, panels);
        Assert.False(Squeaks());
        Assert.Equal(1, SceneJson.Parse(File.ReadAllText(file)).Entities.Single(entity => entity.Id == 32).Components.Single(component => component.Name == "Transform").Fields.Single(field => field.Name == "translation.y").Values[0].Number, 3);
        Assert.Equal("Undo apply Lid's Squeak to chest", editor.History.UndoName);
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal(was, File.ReadAllText(file));

        PickLid();
        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("removed:Squeak"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("removed:revert"))));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Contains(squeak.Id, world.ComponentsOf(Lid().Id));
        Assert.Equal(5f, world.ReadTransform(Lid().Id)!.Value.TranslationY, 3);
        Assert.Equal("Undo revert Lid's Squeak", editor.History.UndoName);
        Assert.Null(panels.PlaceOfInspectorItem("removed:Squeak"));
    }

    /// <summary>A bark, as a game declares one, registered after a squeak.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Bark
    {
        public float Pitch;
    }

    /// <summary>A squeak, as a game declares one, registered by hand with the table the generator would measure.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Squeak
    {
        public float Loudness;
    }

    /// <summary>Where the leftmost of the last frame's vertices in the style's <paramref name="color"/> is in the box from <paramref name="min"/> to <paramref name="max"/>; infinity for none.</summary>
    private static float Leftmost(Abyss.DearImGui.ImGuiCol color, System.Numerics.Vector2 min, System.Numerics.Vector2 max)
    {
        uint wanted = Abyss.DearImGui.ImGui.GetColorU32(color);
        Abyss.DearImGui.ImDrawDataPtr data = Abyss.DearImGui.ImGui.GetDrawData();
        float leftmost = float.PositiveInfinity;
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            Abyss.DearImGui.ImPtrVector<Abyss.DearImGui.ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int at = 0; at < vertices.Size; at++)
            {
                System.Numerics.Vector2 point = vertices[at].pos;
                if (vertices[at].col == wanted && point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y)
                {
                    leftmost = MathF.Min(leftmost, point.X);
                }
            }
        }

        return leftmost;
    }

    /// <summary>How many of the last frame's vertices in the prefab's teal are in the box from <paramref name="min"/> to <paramref name="max"/>.</summary>
    private static int Teal(System.Numerics.Vector2 min, System.Numerics.Vector2 max)
    {
        uint teal = Abyss.DearImGui.ImGui.ColorConvertFloat4ToU32(Panels.PrefabColor);
        Abyss.DearImGui.ImDrawDataPtr data = Abyss.DearImGui.ImGui.GetDrawData();
        int count = 0;
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            Abyss.DearImGui.ImPtrVector<Abyss.DearImGui.ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int at = 0; at < vertices.Size; at++)
            {
                System.Numerics.Vector2 point = vertices[at].pos;
                if (vertices[at].col == teal && point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// A crate's instance dragged onto the prefabs folder asks what to make: Escape makes nothing;
    /// Variant makes one, an instance of it in the crate's place, which picked the Inspector's Prefab
    /// row names with the crate after it; and that instance dragged again and Enter pressed, a variant
    /// of the variant. In the Project panel each variant is a Cube Focus, and New Prefab Variant on the
    /// crate's menu makes another beside it, being named; and a variant open on its own is headed by one.
    /// </summary>
    [Fact]
    public void AnInstanceDroppedIsAsked_AndItsVariantIsNamedAndDrawnAsOne()
    {
        using var folder = new Folders("prefabs/");
        File.WriteAllText(Path.Combine(folder.Root, "prefabs", "crate.prefab"), CratePrefab);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        AssetDatabase database = AssetDatabase.Open(folder.Root);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (made, document) => SceneFile.Apply(made, document, scene, database, new PrefabFolder(database)).Entities[0],
        };
        editor.Project.Scan(folder.Root, database, ["scripts"]);
        AssetGuid crates = database.IdOf("prefabs/crate.prefab");
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [ { "name": "crate", "kind": "prefab", "path": "prefabs/crate.prefab", "guid": "{{crates}}" } ],
              "entities": [ { "id": 5, "name": "Crate", "prefab": "crate" } ]
            }
            """), scene, database, new PrefabFolder(database));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);

        ulong crate = editor.Hierarchy.Entities.Single(row => row.Label == "Crate").Id;
        string[] Files() => [.. Directory.GetFiles(Path.Combine(folder.Root, "prefabs"), "*.prefab").Select(Path.GetFileName).Order().OfType<string>()];
        string[] before = Files();

        // Escape makes nothing.
        DragTo(gui, panels, Center(Assert.NotNull(panels.PlaceOfEntity(crate))), Middle(panels, "assets/prefabs"));
        Shown(editor, gui, panels);
        Assert.True(panels.PrefabQuestionShown);
        Press(gui, panels, Key.Escape);
        Shown(editor, gui, panels);
        Assert.False(panels.PrefabQuestionShown);
        Assert.Equal(before, Files());
        Assert.Equal(0, editor.History.Count);

        DragTo(gui, panels, Center(Assert.NotNull(panels.PlaceOfEntity(crate))), Middle(panels, "assets/prefabs"));
        Shown(editor, gui, panels);
        Assert.True(panels.PrefabQuestionShown);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfPrefabQuestionButton("variant"))));
        Shown(editor, gui, panels);

        Assert.False(panels.PrefabQuestionShown);
        string variant = Path.Combine(folder.Root, "prefabs", "Crate1.prefab");
        Assert.Equal(crates, PrefabMaking.BaseOf(SceneJson.Parse(File.ReadAllText(variant))));
        Assert.Equal(("Undo make Crate a prefab variant", 1), (editor.History.UndoName, editor.History.Count));

        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Label == "Crate1"));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal("Crate1, a variant of crate", panels.PrefabRowSaid);

        // Enter makes a variant too: of the variant, this time.
        before = Files();
        DragTo(gui, panels, Center(Assert.NotNull(panels.PlaceOfEntity(editor.Hierarchy.Entities.Single(row => row.Label == "Crate1").Id))), Middle(panels, "assets/prefabs"));
        Shown(editor, gui, panels);
        Press(gui, panels, Key.Enter);
        Shown(editor, gui, panels);
        string chained = Assert.Single(Files().Except(before));
        Assert.Equal(database.IdOf("prefabs/Crate1.prefab"), PrefabMaking.BaseOf(SceneJson.Parse(File.ReadAllText(Path.Combine(folder.Root, "prefabs", chained)))));
        Assert.Equal(2, editor.History.Count);

        editor.Project.Activate(editor.Project.Tops[0].Folders.Single(inner => inner.Name == "prefabs"));
        Settle(gui, panels);
        Assert.Equal(2, BigDrawings(editor, Icons.CubeFocus).Count);
        RightClick(gui, panels, Middle(panels, "assets/prefabs/crate.prefab"));
        ClickOn(gui, panels, "menu:new-variant");
        Assert.Equal(crates, PrefabMaking.BaseOf(SceneJson.Parse(File.ReadAllText(Path.Combine(folder.Root, "prefabs", "crate Variant.prefab")))));
        Assert.Equal("crate Variant.prefab", editor.Project.Renaming?.Name);

        // Open on its own, a variant is headed by its Cube Focus.
        Shown(editor, gui, panels);
        int drawn = Drawings(Icons.CubeFocus).Count;
        editor.EnterStage(new DocumentStage("prefabs/Crate1.prefab", world.CreateScene()) { Kind = StageKind.Prefab });
        Shown(editor, gui, panels);
        Assert.Equal(drawn + 1, Drawings(Icons.CubeFocus).Count);
    }
}
