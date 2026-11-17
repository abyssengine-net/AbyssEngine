using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Project Settings' pages that code declares: listed among the engine's, drawn with the Inspector's rows, and which layers meet which ticked.</summary>
public sealed partial class PanelsTests
{
    /// <summary>Settings as a game's code would declare them, described by hand where the generator would.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Rules
    {
        public float Speed;
        public LayerMatrix Meets;
    }

    /// <summary>
    /// A page code declares is a category of its own after the engine's: picked, it draws its fields,
    /// and which layers meet which as a tick for each pair of the named layers — the last first along
    /// the top — a tick taken off written to the file and told to the world, both ways.
    /// </summary>
    [Fact]
    public void APageCodeDeclaresIsDrawnAndItsLayersTicked()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root);
        editor.Refresh();
        Assert.True(editor.Layers.Rename(8, "Player"));
        world.RegisterSettings(
            [new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Meets", 4, FieldKind.U32, 32)],
            [new FieldHint("Meets") { LayerMatrix = true }],
            "Tests.Rules",
            "Rules",
            "rules",
            new Rules { Speed = 1f, Meets = LayerMatrix.All });
        var panels = new Panels(editor);
        Shown(editor, gui, panels);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Assert.Contains("category:Rules", panels.SettingsPlaces.Keys);
        Assert.True(Middle(panels.SettingsPlaces["category:UI"]).Y < Middle(panels.SettingsPlaces["category:Rules"]).Y, "after the engine's own");
        Click(gui, panels, Middle(panels.SettingsPlaces["category:Rules"]));
        Settle(gui, panels);

        // Default and Player: Default's row ticks both, Player's its own, Player's column first.
        (Vector2 Min, Vector2 Max) both = Assert.NotNull(panels.PlaceOfInspectorItem("matrix:Meets:0:8"));
        (Vector2 Min, Vector2 Max) own = Assert.NotNull(panels.PlaceOfInspectorItem("matrix:Meets:0:0"));
        Assert.NotNull(panels.PlaceOfInspectorItem("matrix:Meets:8:8"));
        Assert.Null(panels.PlaceOfInspectorItem("matrix:Meets:8:0"));
        Assert.True(both.Min.X < own.Min.X, "the last layer's column first");

        Click(gui, panels, Center(both));
        Settle(gui, panels);
        LayerMatrix now = MemoryMarshal.Read<Rules>(world.SettingsBytes("rules")).Meets;
        Assert.Equal((false, false, true), (now.Meet(0, 8), now.Meet(8, 0), now.Meet(0, 0)));
        Assert.True(File.Exists(Path.Combine(folder.Home, "settings", "rules.json")));
        Assert.Equal("Undo Rules.Meets", editor.History.UndoName);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("matrix:Meets:0:8"))));
        Settle(gui, panels);
        Assert.Equal(LayerMatrix.All, MemoryMarshal.Read<Rules>(world.SettingsBytes("rules")).Meets);
    }
}
