using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>Data assets in the editor's panels: made from Create under their menus, drawn as saffron blueprints, edited in the inspector, and picked for a slot of their kind.</summary>
public sealed partial class PanelsTests
{
    /// <summary>A kind of data asset as the world would describe it: a price, a name typed in, under Create > Treasure.</summary>
    private static DataAssetType GemKind()
    {
        byte[] start = new byte[36];
        BitConverter.TryWriteBytes(start.AsSpan(0, 4), 10);
        return new DataAssetType(
            "Gem",
            "Treasure",
            "Tests.Gem",
            [new ComponentField(default, "Price", 0, FieldKind.I32, 1), new ComponentField(default, "Name", 4, FieldKind.U8, 32)],
            [new FieldHint("Name") { Text = true }],
            start);
    }

    /// <summary>
    /// Create offers a kind under its menu, Treasure > Gem; picked, it makes a gem as its kind starts,
    /// its name being typed, drawn as a saffron blueprint; picked in turn, the inspector heads it with
    /// its kind and its name is typed in and kept, written to its file at once.
    /// </summary>
    [Fact]
    public void CreateMakesADataAssetAndTheInspectorEditsIt()
    {
        using var folder = new Folders("rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        DataAssetType gem = GemKind();
        editor.Project.DataAssetTypes = [gem];
        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);

        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:data-menu:Treasure");
        ClickOn(gui, panels, "menu:data:Treasure/Gem");
        string made = Path.Combine(folder.Root, "NewGem.asset");
        Assert.Equal(DataAssetFile.New(gem), File.ReadAllText(made));
        Assert.Equal("NewGem.asset", editor.Project.Renaming?.Name);
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Contains(ImGui.GetColorU32(Panels.DataAssetColor), BigDrawings(editor, Icons.Blueprint));

        editor.Project.Picked = editor.Project.Entries.Single(entry => entry.Path.EndsWith("NewGem.asset", StringComparison.Ordinal));
        editor.Show();
        Settle(gui, panels);
        DataAssetFileViewModel shown = Assert.IsType<DataAssetFileViewModel>(editor.Inspector.File);
        Assert.Equal("Gem", shown.Kind);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("text:Name"))));
        Type(gui, panels, "Emerald");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Contains("\"Name\": \"Emerald\"", File.ReadAllText(made), StringComparison.Ordinal);
        Assert.Equal("Undo Gem.Name", editor.History.UndoName);
    }

    /// <summary>A component's slot for a kind of data asset says None of its kind, and its picker offers the assets of that kind alone.</summary>
    [Fact]
    public void ADataAssetSlotOffersItsKindAlone()
    {
        using var folder = new Folders("rock.png");
        File.WriteAllText(Path.Combine(folder.Root, "Ruby.asset"), """{"abyssAsset": 1, "type": "Tests.Gem", "fields": {}}""");
        File.WriteAllText(Path.Combine(folder.Root, "Loot.asset"), """{"abyssAsset": 1, "type": "Tests.Loot", "fields": {}}""");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.DataAssetTypes = [GemKind()];

        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Holder")],
            [
                new ComponentSnapshot(
                    new ComponentId(9),
                    "Holder",
                    16,
                    true,
                    true,
                    [new FieldSnapshot("Held", 0, FieldKind.U64, [0, 0])],
                    Hints: [new FieldHint("Held") { Asset = FieldAsset.Data, DataType = "Tests.Gem" }]),
            ],
            null,
            "Holder"));
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfInspectorItem("data-slot"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("data-slot:pick"))));
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("data-slot:Ruby.asset"));
        Assert.Null(panels.PlaceOfInspectorItem("data-slot:Loot.asset"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("data-slot:Ruby.asset"))));
        Settle(gui, panels);
        Assert.Equal(editor.Project.Database.IdOf("Ruby.asset"), editor.Inspector.Components[0].Fields.Single().Referenced);
    }
}
