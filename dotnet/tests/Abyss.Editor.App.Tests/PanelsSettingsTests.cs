using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.DearImGui;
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
    /// and which layers meet which as a tick for each pair of the named layers - the last first along
    /// the top - a tick taken off written to the file and told to the world, both ways.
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
        Assert.Contains("category:rules", panels.SettingsPlaces.Keys);
        Assert.True(Middle(panels.SettingsPlaces["category:UI"]).Y < Middle(panels.SettingsPlaces["category:rules"]).Y, "after the engine's own");
        Click(gui, panels, Middle(panels.SettingsPlaces["category:rules"]));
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

    /// <summary>
    /// A page under another's is listed under it, its words set in further; every row's words start
    /// a frame's padding in from the row's edge, and a page with pages under it has its arrow at its
    /// right, as far in from that edge. The arrow folds the pages under it away and back, and the
    /// page's name shows it; a page with no fields of its own folds wherever it is clicked.
    /// </summary>
    [Fact]
    public void APageUnderAnothersIsListedUnderItAndFolds()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root);
        editor.Refresh();
        TestStores.Register(world);
        TestGooglePlay.Register(world);
        world.RegisterSettings([new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1)], [], "Tests.Rules", "Rules", "rules", new Rules { Speed = 1f });
        world.RegisterSettings([new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1)], [], "Tests.Pace", "Pace", "rules-pace", new Rules { Speed = 2f }, parent: "rules");
        var panels = new Panels(editor);
        Shown(editor, gui, panels);
        OnEdit(gui, panels, "Edit/Project Settings...");

        (Vector2 Min, Vector2 Max) rules = panels.SettingsPlaces["category:rules"];
        Assert.True(panels.SettingsPlaces["category:rules-pace"].Min.Y > rules.Min.Y, "under its page");
        Assert.True(panels.SettingsPlaces["category:test-stores-google-play"].Min.Y > panels.SettingsPlaces["category:test-stores"].Min.Y, "under its page");

        // Words and arrows kept off the rows' edges; a page under another set in further.
        float padding = ImGui.GetStyle().FramePadding.X;
        foreach (string key in new[] { ProjectSettingsViewModel.PlayerCategory, "rules", "test-stores" })
        {
            Assert.True(panels.SettingsPlaces[$"label:{key}"].Min.X >= panels.SettingsPlaces[$"category:{key}"].Min.X + padding, $"{key}'s words at the row's left edge");
        }

        // The arrow as far in from the list's right edge, where the rows are cut, as the words from its left.
        (Vector2 Min, Vector2 Max) arrow = panels.SettingsPlaces["fold:rules"];
        (Vector2 Min, Vector2 Max) list = panels.SettingsPlaces["categories"];
        Assert.True(arrow.Min.X > Middle(rules).X, "the arrow at the row's left");
        Assert.Equal(panels.SettingsPlaces["label:rules"].Min.X - Math.Max(rules.Min.X, list.Min.X), Math.Min(rules.Max.X, list.Max.X) - arrow.Max.X, 1f);
        Assert.True(arrow.Max.X <= list.Max.X - padding, "the arrow at the list's right edge");
        Assert.True(panels.SettingsPlaces["label:rules"].Max.X < arrow.Min.X, "the words under the arrow");
        Assert.False(panels.SettingsPlaces.ContainsKey("fold:rules-pace"));
        Assert.True(panels.SettingsPlaces["label:rules-pace"].Min.X > panels.SettingsPlaces["label:rules"].Min.X, "not set in under its page");

        // The arrow folds; the page's name shows the page.
        Click(gui, panels, Middle(arrow));
        Settle(gui, panels);
        Assert.DoesNotContain("category:rules-pace", panels.SettingsPlaces.Keys);
        Assert.Equal(ProjectSettingsViewModel.PlayerCategory, editor.ProjectSettings.Category);
        Click(gui, panels, Middle(panels.SettingsPlaces["label:rules"]));
        Settle(gui, panels);
        Assert.Equal("rules", editor.ProjectSettings.Category);
        Click(gui, panels, Middle(panels.SettingsPlaces["fold:rules"]));
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.SettingsPlaces["category:rules-pace"]));
        Settle(gui, panels);
        Assert.Equal("rules-pace", editor.ProjectSettings.Category);

        // A page of nothing but the pages under it folds wherever it is clicked, and is never shown.
        Click(gui, panels, Middle(panels.SettingsPlaces["category:test-stores"]));
        Settle(gui, panels);
        Assert.DoesNotContain("category:test-stores-google-play", panels.SettingsPlaces.Keys);
        Assert.Equal("rules-pace", editor.ProjectSettings.Category);
        Click(gui, panels, Middle(panels.SettingsPlaces["category:test-stores"]));
        Settle(gui, panels);
        Assert.Contains("category:test-stores-google-play", panels.SettingsPlaces.Keys);
    }
}

/// <summary>Settings of nothing but the pages under theirs.</summary>
[ProjectSettings("Test Stores")]
internal sealed partial class TestStores
{
}

/// <summary>Settings under <see cref="TestStores"/>' page.</summary>
[ProjectSettings("Google Play", Parent = typeof(TestStores))]
internal sealed partial class TestGooglePlay
{
    public string Key { get; set; } = string.Empty;
}
