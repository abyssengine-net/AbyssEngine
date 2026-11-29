using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Loading by address, as the editor shows it: the Addressable row under an asset's header, the
/// slot a field naming a prefab is, and Window > Addressables.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// An asset picked shows its Addressable row: ticked, its address is its path, Simplified to its
    /// name and typed over; and, ticked, its labels - a new one typed into + Label's list, and taken
    /// away by its chip's cross - and the key the game's code loads it by, as its address changes.
    /// </summary>
    [Fact]
    public void AnAssetIsTickedAddressedAndLabelledInItsInspector()
    {
        using var folder = new Folders("prefabs/lamp.prefab");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        AssetDatabase database = editor.Project.Database;

        DoubleClickOn(gui, panels, "assets/prefabs");
        ClickOn(gui, panels, "assets/prefabs/lamp.prefab");
        Assert.NotNull(editor.Inspector.File?.Address);
        Assert.NotNull(panels.PlaceOfInspectorItem("address"));
        Assert.Null(panels.PlaceOfInspectorItem("add-label"));
        Assert.Null(panels.PlaceOfInspectorItem("key"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("addressable"))));
        Assert.Equal("prefabs/lamp.prefab", database.AddressOf("prefabs/lamp.prefab")?.Address);
        Assert.Equal("Addresses.Prefabs.Lamp", editor.Inspector.File?.Address?.Key);
        Assert.NotNull(panels.PlaceOfInspectorItem("key"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("simplify"))));
        Assert.Equal("lamp", database.AddressOf("prefabs/lamp.prefab")?.Address);
        Assert.Equal("Addresses.Lamp", editor.Inspector.File?.Address?.Key);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("address"))));
        Chord(gui, panels, Key.A);
        Type(gui, panels, "street lamp");
        Assert.Equal("lamp", database.AddressOf("prefabs/lamp.prefab")?.Address);
        Press(gui, panels, Key.Enter);
        Assert.Equal("street lamp", database.AddressOf("prefabs/lamp.prefab")?.Address);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("add-label"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("new-label"));
        Type(gui, panels, "lights");
        Press(gui, panels, Key.Enter);
        // Escape lets go of the field, kept ready for another label; a click outside closes the list.
        Press(gui, panels, Key.Escape);
        Assert.NotNull(panels.PlaceOfInspectorItem("new-label"));
        ClickOn(gui, panels, "assets/prefabs/lamp.prefab");
        Assert.Null(panels.PlaceOfInspectorItem("new-label"));
        Assert.Equal(["lights"], database.AddressOf("prefabs/lamp.prefab")?.Labels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("label:lights"))));
        Assert.Empty(database.AddressOf("prefabs/lamp.prefab")!.Labels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("addressable"))));
        Assert.Null(database.AddressOf("prefabs/lamp.prefab"));
        Assert.Null(panels.PlaceOfInspectorItem("key"));
    }

    /// <summary>
    /// A field naming a prefab is a slot: a prefab dropped on it from the Project panel, or a model
    /// picked from its list, is put in it as one change; None empties it.
    /// </summary>
    [Fact]
    public void APrefabDroppedOnAFieldsSlotIsPutInIt()
    {
        using var folder = new Folders("lamp.prefab", "rock.gltf");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        AssetGuid lamp = editor.Project.Database.IdOf("lamp.prefab");
        AssetGuid rock = editor.Project.Database.IdOf("rock.gltf");

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        var spawner = new ComponentSnapshot(
            new ComponentId(9),
            "Spawner",
            24,
            true,
            true,
            [new FieldSnapshot("Every", 0, FieldKind.F32, [2]), new FieldSnapshot("Enemy", 8, FieldKind.U64, [FieldValue.Whole(0UL), FieldValue.Whole(0UL)])],
            Hints: [new FieldHint("Enemy") { Asset = FieldAsset.Prefab }]);
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [spawner], null));
        Settle(gui, panels);

        List<Change> changes = Changes(editor);
        DragTo(gui, panels, Middle(panels, "assets/lamp.prefab"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("prefab-slot"))));
        Assert.Equal(new PrefabRef(lamp), Prefab(Assert.Single(changes)));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("prefab-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("prefab-slot:rock.gltf"))));
        Assert.Equal(new PrefabRef(rock), Prefab(changes[1]));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("prefab-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("prefab-slot:None"))));
        Assert.Equal(PrefabRef.None, Prefab(changes[2]));
        Assert.Equal(3, editor.History.Count);
    }

    /// <summary>
    /// A field naming a sound clip - an Audio Source's clip - is a slot as a prefab field is: a clip
    /// dropped on it from the Project panel, or one picked from its list, which lists the project's
    /// sound clips alone, is put in it as one change; a prefab dropped on it is not; None empties it.
    /// </summary>
    [Fact]
    public void ASoundClipDroppedOnAClipsSlotIsPutInIt()
    {
        using var folder = new Folders("lamp.prefab", "step.wav", "door.ogg");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        AssetGuid step = editor.Project.Database.IdOf("step.wav");
        AssetGuid door = editor.Project.Database.IdOf("door.ogg");

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        var source = new ComponentSnapshot(
            new ComponentId(9),
            "AudioSource",
            24,
            true,
            true,
            [new FieldSnapshot("volume", 0, FieldKind.F32, [1]), new FieldSnapshot("clip", 8, FieldKind.U64, [FieldValue.Whole(0UL), FieldValue.Whole(0UL)])],
            Hints: [new FieldHint("clip") { Asset = FieldAsset.Audio }]);
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [source], null));
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfInspectorItem("prefab-slot"));

        List<Change> changes = Changes(editor);
        DragTo(gui, panels, Middle(panels, "assets/lamp.prefab"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-slot"))));
        Assert.Empty(changes);
        DragTo(gui, panels, Middle(panels, "assets/step.wav"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-slot"))));
        Assert.Equal(new PrefabRef(step), Prefab(Assert.Single(changes)));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-slot:pick"))));
        Assert.Null(panels.PlaceOfInspectorItem("clip-slot:lamp.prefab"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-slot:door.ogg"))));
        Assert.Equal(new PrefabRef(door), Prefab(changes[1]));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-slot:None"))));
        Assert.Equal(PrefabRef.None, Prefab(changes[2]));
        Assert.Equal(3, editor.History.Count);
    }

    /// <summary>
    /// A field naming a scene - a door's next level - is a slot as a prefab field is: a scene dropped
    /// on it from the Project panel, or one picked from its list, which lists the project's scenes
    /// alone, is put in it as one change; a prefab dropped on it is not; None empties it.
    /// </summary>
    [Fact]
    public void ASceneDroppedOnASceneSlotIsPutInIt()
    {
        using var folder = new Folders("lamp.prefab", "hall.scene", "vault.scene");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        AssetGuid hall = editor.Project.Database.IdOf("hall.scene");
        AssetGuid vault = editor.Project.Database.IdOf("vault.scene");

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        var door = new ComponentSnapshot(
            new ComponentId(9),
            "LevelDoor",
            24,
            true,
            true,
            [new FieldSnapshot("Opening", 0, FieldKind.F32, [1]), new FieldSnapshot("Next", 8, FieldKind.U64, [FieldValue.Whole(0UL), FieldValue.Whole(0UL)])],
            Hints: [new FieldHint("Next") { Asset = FieldAsset.Scene }]);
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [door], null));
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfInspectorItem("prefab-slot"));

        List<Change> changes = Changes(editor);
        DragTo(gui, panels, Middle(panels, "assets/lamp.prefab"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("scene-slot"))));
        Assert.Empty(changes);
        DragTo(gui, panels, Middle(panels, "assets/hall.scene"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("scene-slot"))));
        Assert.Equal(new PrefabRef(hall), Prefab(Assert.Single(changes)));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("scene-slot:pick"))));
        Assert.Null(panels.PlaceOfInspectorItem("scene-slot:lamp.prefab"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("scene-slot:vault.scene"))));
        Assert.Equal(new PrefabRef(vault), Prefab(changes[1]));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("scene-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("scene-slot:None"))));
        Assert.Equal(PrefabRef.None, Prefab(changes[2]));
        Assert.Equal(3, editor.History.Count);
    }

    /// <summary>
    /// Window > Addressables lists every addressable file by its address, and a row clicked shows its
    /// file in the Project panel, where its inspector changes it.
    /// </summary>
    [Fact]
    public void TheAddressablesWindowListsAndShowsTheirFiles()
    {
        using var folder = new Folders("lamp.prefab", "textures/glow.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Database.SetAddress("textures/glow.png", new AssetAddress("glow", ["lights"]));
        editor.Project.Database.SetAddress("lamp.prefab", new AssetAddress("lamp", ["lights"]));
        Assert.False(panels.AddressablesShown);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.AddressablesTitle))));
        Assert.True(panels.AddressablesShown);
        Assert.Equal(["glow", "lamp"], editor.Addressables.Rows.Select(row => row.Address));

        Click(gui, panels, Center(panels.AddressablePlaces["row:textures/glow.png"]));
        Assert.Equal("assets/textures/glow.png", Assert.Single(editor.Project.PickedItems).Path);
    }

    /// <summary>
    /// In the window a group is made with New Group and named where its name is; a row dragged onto
    /// it goes into it, and a file dragged from the Project panel onto it is made addressable in it;
    /// its menu makes it an add-on, which the default group never is;
    /// and the group's menu deletes it, what was in it going to the default group.
    /// </summary>
    [Fact]
    public void GroupsAreMadeFilledAndDeletedInTheWindow()
    {
        using var folder = new Folders("lamp.prefab", "rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        AssetDatabase database = editor.Project.Database;
        database.SetAddress("lamp.prefab", new AssetAddress("lamp"));
        panels.OpenAddressables();
        Settle(gui, panels);

        Click(gui, panels, Center(panels.AddressablePlaces["new-group"]));
        Assert.True(panels.AddressablePlaces.ContainsKey("rename:New Group"));
        Type(gui, panels, "Lights");
        Press(gui, panels, Key.Enter);
        Assert.Equal(["Lights"], AddressableSettings.Read(folder.Home).Groups);

        DragTo(gui, panels, Center(panels.AddressablePlaces["row:lamp.prefab"]), Center(panels.AddressablePlaces["group:Lights"]));
        Assert.Equal("Lights", database.AddressOf("lamp.prefab")?.Group);

        DragTo(gui, panels, Middle(panels, "assets/rock.png"), Center(panels.AddressablePlaces["group:Lights"]));
        Assert.Equal(new AssetAddress("rock.png", null, "Lights"), database.AddressOf("rock.png"));

        RightClick(gui, panels, Center(panels.AddressablePlaces["group:Lights"]));
        Click(gui, panels, Center(panels.AddressablePlaces["menu:Add-on"]));
        Assert.Equal(["Lights"], AddressableSettings.Read(folder.Home).AddOns);
        Assert.True(editor.Addressables.Groups.Single(group => group.Name == "Lights").AddOn);

        // The default group's is there and does nothing: its pack is the main one.
        RightClick(gui, panels, Center(panels.AddressablePlaces[$"group:{AssetAddress.DefaultGroup}"]));
        Click(gui, panels, Center(panels.AddressablePlaces["menu:Add-on"]));
        Assert.Equal(["Lights"], AddressableSettings.Read(folder.Home).AddOns);
        Press(gui, panels, Key.Escape);

        RightClick(gui, panels, Center(panels.AddressablePlaces["group:Lights"]));
        Click(gui, panels, Center(panels.AddressablePlaces["menu:Delete"]));
        Assert.Empty(AddressableSettings.Read(folder.Home).Groups);
        Assert.Empty(AddressableSettings.Read(folder.Home).AddOns);
        Assert.True(database.AddressOf("lamp.prefab")?.InDefault);
    }

    /// <summary>
    /// A folder picked is ticked Addressable in its inspector and put in a group from its Group list; a
    /// file inside it shows the row grayed, ticked through the folder, which a click does not change.
    /// </summary>
    [Fact]
    public void AFolderIsTickedAndWhatIsInsideIsGrayed()
    {
        using var folder = new Folders("enemies/grunt.prefab");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var groups = new AddressableSettings();
        groups.Add("Enemies");
        groups.Write(folder.Home);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        AssetDatabase database = editor.Project.Database;

        ClickOn(gui, panels, "assets/enemies");
        Assert.IsType<FolderInspectionViewModel>(editor.Inspector.File);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("addressable"))));
        Assert.Equal("enemies", database.AddressOf("enemies")?.Address);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("group"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("group:Enemies"))));
        Assert.Equal("Enemies", database.AddressOf("enemies/grunt.prefab")?.Group);

        DoubleClickOn(gui, panels, "assets/enemies");
        ClickOn(gui, panels, "assets/enemies/grunt.prefab");
        Assert.Null(panels.PlaceOfInspectorItem("group"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("addressable"))));
        Assert.Equal("enemies/grunt.prefab", database.AddressOf("enemies/grunt.prefab")?.Address);
        Assert.Equal("Enemies", database.AddressOf("enemies")?.Group);
    }

    /// <summary>
    /// The window says what the last build of the packs made; Build Packs there starts every pack
    /// building again beside the game, and the window says how far along it is instead.
    /// </summary>
    [Fact]
    public void BuildPacksIsInTheWindow()
    {
        using var folder = new Folders("lamp.prefab");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        panels.OpenAddressables();
        Settle(gui, panels);
        Assert.False(panels.AddressablePlaces.ContainsKey("built"));

        var written = new PackWritten(9, 2_000_000, 1_000_000);
        string main = Path.Combine(GameBuilder.FolderFor(folder.Home), "game.abypack");
        editor.Pack.Last = new PackBuilt(main, written, []) { Packs = [new PackMade(main, AssetAddress.DefaultGroup, written, 1, 0)] };
        Settle(gui, panels);
        Assert.True(panels.AddressablePlaces.ContainsKey("built"));

        Click(gui, panels, Center(panels.AddressablePlaces["build-packs"]));
        Assert.True(editor.Pack.Busy);
        Assert.Equal("The packs are being built", editor.WhyNotBuildPacks);
        Settle(gui, panels);
        Assert.False(panels.AddressablePlaces.ContainsKey("built"), "how far along it is, in its place");
    }

    /// <summary>Build Settings shows the last build: each pack and what it holds, the copies and what was left out.</summary>
    [Fact]
    public void BuildSettingsShowsTheLastBuild()
    {
        using var folder = new Folders("lamp.prefab");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        var written = new PackWritten(9, 2_000_000, 1_000_000);
        editor.Pack.Last = new PackBuilt(Path.Combine(folder.Home, "game.abypack"), written, [])
        {
            Packs =
            [
                new PackMade(Path.Combine(folder.Home, "game.abypack"), AssetAddress.DefaultGroup, written, 6, 1),
                new PackMade(Path.Combine(folder.Home, "rocks.abypack"), "Rocks", written, 2, 0),
            ],
            Copied = new Dictionary<string, IReadOnlyList<string>> { ["models/pyramid.gltf"] = ["game.abypack", "rocks.abypack"] },
            LeftOut = ["notes.txt"],
            Removed = ["old.abypack"],
        };

        panels.OpenBuildSettings();
        Settle(gui, panels);

        Assert.True(panels.BuildShown);
        Assert.True(panels.BuildPlaces.ContainsKey("pack:game.abypack"));
        Assert.True(panels.BuildPlaces.ContainsKey("pack:rocks.abypack"));
        Assert.True(panels.BuildPlaces.ContainsKey("left-out"));
    }

    /// <summary>The changes the inspector asked for, in order.</summary>
    private static List<Change> Changes(EditorViewModel editor)
    {
        List<Change> changes = [];
        editor.Inspector.Changed += changes.Add;
        return changes;
    }

    /// <summary>The reference a change of both halves of a prefab field puts there.</summary>
    private static PrefabRef Prefab(Change change)
    {
        FieldEdit[] edits = [.. Assert.IsType<ManyChange>(change).Changes.Cast<FieldChange>().Select(field => field.After)];
        Assert.Equal([8, 16], edits.Select(edit => edit.Offset));
        return new PrefabRef(edits[0].Value.ToUInt64(), edits[1].Value.ToUInt64());
    }

    /// <summary>
    /// An add-on group's band names what a build writes of it: its pack, its string tables' strings a
    /// pack for each language beside it, or those alone for a group of tables alone.
    /// </summary>
    [Fact]
    public void AnAddOnGroupsBandNamesItsLanguagesPacks()
    {
        AddressRow Row(string path) => new(path, path, [], false);
        AddressGroup Group(params AddressRow[] rows) => new("Dialogs", "dialogs.abypack", rows) { AddOn = true };
        Assert.Equal("dialogs.abypack", Panels.AddOnFiles(Group(Row("dialogs/a.png"))));
        Assert.Equal("dialogs-{language}.abypack", Panels.AddOnFiles(Group(Row("dialogs/talk.strings"))));
        Assert.Equal("dialogs.abypack, dialogs-{language}.abypack", Panels.AddOnFiles(Group(Row("dialogs/a.png"), new AddressRow("d", "dialogs", [], false) { Folder = true, Inside = [Row("dialogs/talk.strings")] })));
    }
}
