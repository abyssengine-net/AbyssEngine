using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A noise texture in the Project panel and the Inspector: made by the + button, its own settings above its import settings.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The + button's Noise Texture makes a noise texture anywhere in the assets, its name being
    /// typed; in the shaders it is grayed and makes nothing. Picked, the Inspector shows its Noise
    /// settings above its import settings: its depth only once it is 3D, and never a grid's columns.
    /// </summary>
    [Fact]
    public void ThePlusButtonMakesANoiseTextureInTheAssets()
    {
        using var folder = new Folders("rock.png");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Home, "shaders")).FullName, "glow.wgsl"), "// glow");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";

        editor.Project.OpenFolder(editor.Project.FolderAt("shaders")!);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:group:texture");
        Assert.Null(panels.PlaceOfProjectItem("menu:noise"));
        Assert.Empty(Directory.GetFiles(folder.Home, "NewNoise*", SearchOption.AllDirectories));
        ClickOn(gui, panels, "make");

        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:group:texture");
        ClickOn(gui, panels, "menu:noise");
        Assert.Equal(NoiseFile.New, File.ReadAllText(Path.Combine(folder.Root, "NewNoise.noise")));
        Assert.Equal("NewNoise.noise", editor.Project.Renaming?.Name);
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);

        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Assert.NotNull(import.Noise);
        Assert.NotNull(panels.PlaceOfMaterialItem("noise:Kind"));
        Assert.NotNull(panels.PlaceOfMaterialItem("noise:White Point"));
        Assert.Null(panels.PlaceOfMaterialItem("noise:Depth"));

        import.Shape = ImportShape.Volume;
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("noise:Depth"));
        Assert.Null(panels.PlaceOfMaterialItem("slices:Columns"));
    }
}
