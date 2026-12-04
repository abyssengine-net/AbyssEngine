using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>Localized assets in the editor's panels: made from an image's menu, drawn as a turquoise globe, their files given in the Inspector, and asked whether what used the image uses them instead.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// An image's menu offers Create Localized Asset, which makes one beside it drawn as a turquoise
    /// globe and asks nothing where nothing uses the image; picked, the Inspector has its Default, a row
    /// for Russian whose button lists the images, one picked written at once, and Find by Name.
    /// </summary>
    [Fact]
    public void AnImagesMenuMakesALocalizedAssetTheInspectorEdits()
    {
        using var folder = new Folders("flag.png", "flag-ru.png", "song.wav");
        new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" }.Write(folder.Home);
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Localizing(gui, folder, world);
        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, "assets/song.wav"));
        Assert.NotNull(panels.PlaceOfProjectItem("menu:localize"));
        Press(gui, panels, Key.Escape);
        RightClick(gui, panels, Middle(panels, "assets/flag.png"));

        // After Show in Explorer and before Cut, a separator between it and each: a wider gap than
        // between Cut and Copy.
        float reveal = Assert.NotNull(panels.PlaceOfProjectItem("menu:reveal")).Max.Y;
        (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) localize = Assert.NotNull(panels.PlaceOfProjectItem("menu:localize"));
        (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) cut = Assert.NotNull(panels.PlaceOfProjectItem("menu:cut"));
        float plain = Assert.NotNull(panels.PlaceOfProjectItem("menu:copy")).Min.Y - cut.Max.Y;
        Assert.True(localize.Min.Y - reveal > plain && cut.Min.Y - localize.Max.Y > plain, $"{reveal} < {localize.Min.Y}..{localize.Max.Y} < {cut.Min.Y}, {plain} between Cut and Copy");
        ClickOn(gui, panels, "menu:localize");
        Settle(gui, panels);
        Assert.True(File.Exists(Path.Combine(folder.Root, "flag.localized")));
        Assert.Contains(ImGui.GetColorU32(Panels.LocalizedColor), BigDrawings(editor, Icons.Globe));

        editor.Show();
        Settle(gui, panels);
        Assert.Null(editor.LocalizedAsked);
        LocalizedAssetViewModel shown = Assert.IsType<LocalizedAssetViewModel>(editor.Inspector.File);
        Assert.Equal("Localized Image", shown.Kind);
        Assert.NotNull(panels.PlaceOfInspectorItem("default"));
        Assert.NotNull(panels.PlaceOfInspectorItem("localized-find"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("language:ru:pick"))));
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfInspectorItem("language:ru:song.wav"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("language:ru:flag-ru.png"))));
        Settle(gui, panels);
        Assert.Equal("flag-ru.png", LocalizedAsset.Parse(File.ReadAllText(Path.Combine(folder.Root, "flag.localized"))).Languages["ru"].Path);
        Assert.Equal("Undo flag.localized Russian", editor.History.UndoName);

        // The menu of a localized asset makes none of it.
        RightClick(gui, panels, Middle(panels, "assets/flag.localized"));
        Assert.Null(panels.PlaceOfProjectItem("menu:localize"));
        Press(gui, panels, Key.Escape);
    }

    /// <summary>
    /// Made of an image a material names, it asks whether that uses it instead, listing where:
    /// Use flag.localized There rewrites the material as one step of the undo; Escape asks no more and
    /// changes nothing.
    /// </summary>
    [Fact]
    public void TheQuestionAfterCreateUsesTheLocalizedAssetThere()
    {
        using var folder = new Folders("flag.png");
        File.WriteAllText(Path.Combine(folder.Root, "flag.mat"), """{ "abyssMaterial": 1, "textures": { "base_color": "flag.png" } }""");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Localizing(gui, folder, world);
        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, "assets/flag.png"));
        ClickOn(gui, panels, "menu:localize");
        editor.Show();
        Settle(gui, panels);
        Assert.Equal(["flag.mat"], Assert.IsType<LocalizedQuestion>(editor.LocalizedAsked).Everywhere);
        Press(gui, panels, Key.Escape);
        Settle(gui, panels);
        Assert.Null(editor.LocalizedAsked);
        Assert.Contains("\"flag.png\"", File.ReadAllText(Path.Combine(folder.Root, "flag.mat")), StringComparison.Ordinal);

        RightClick(gui, panels, Middle(panels, "assets/flag.png"));
        ClickOn(gui, panels, "menu:localize");
        editor.Show();
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("localized:use"))));
        editor.Show();
        Settle(gui, panels);
        Assert.Null(editor.LocalizedAsked);
        Assert.Equal("""{ "abyssMaterial": 1, "textures": { "base_color": "flag1.localized" } }""", File.ReadAllText(Path.Combine(folder.Root, "flag.mat")));
        Assert.Equal("Undo use flag1.localized", editor.History.UndoName);
    }

    /// <summary>An editor browsing <paramref name="folder"/> whose posts run on <paramref name="world"/> at once, its languages read from the folder's project.</summary>
    private static (EditorViewModel Editor, Panels Panels) Localizing(GuiRuntime gui, Folders folder, World world)
    {
        var editor = new EditorViewModel(new AtOnce(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        Settle(gui, panels);
        return (editor, panels);
    }
}
