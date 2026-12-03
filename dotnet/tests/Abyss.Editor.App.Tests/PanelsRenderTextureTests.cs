using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A render texture in the Project panel and the Inspector: made by the + button, its settings edited and undone.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The + button's Render Texture makes one in the assets, 512 by 512, its name being typed; picked,
    /// the Inspector shows its Size, Width, Height, HDR, Mipmaps and Filter, and its picture once the
    /// engine shows it; and its Scale in place of its Width and Height once it is sized by the screen,
    /// which is written to its file and undone as one change.
    /// </summary>
    [Fact]
    public void ThePlusButtonMakesARenderTextureTheInspectorEdits()
    {
        using var folder = new Folders("rock.png");
        // Reading the folder, so the engine makes the picture the Inspector shows.
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);

        editor.Project.OpenFolder(editor.Project.Tops[0]);
        Settle(gui, panels);
        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:group:texture");
        ClickOn(gui, panels, "menu:render-texture");
        string made = Path.Combine(folder.Root, "NewRenderTexture.rtex");
        Assert.Equal(new RenderTextureFile().ToJson(), File.ReadAllText(made));
        Assert.Equal("NewRenderTexture.rtex", editor.Project.Renaming?.Name);
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);

        RenderTextureFileViewModel texture = Assert.IsType<RenderTextureFileViewModel>(editor.Inspector.File);
        foreach (string item in new[] { "rt-size", "rt-width", "rt-height", "rt-hdr", "rt-mipmaps", "rt-filter" })
        {
            Assert.NotNull(panels.PlaceOfInspectorItem(item));
        }

        Assert.Null(panels.PlaceOfInspectorItem("rt-scale"));

        // Its picture, once the engine shows it in the texture the Inspector paints.
        Assert.Equal("NewRenderTexture.rtex", panels.RenderTextureView);
        Assert.Null(panels.PlaceOfInspectorItem("rt-preview"));
        Program.ShowRenderTexture(world, panels);
        Assert.Equal(("NewRenderTexture.rtex", true), panels.RenderTextureBound);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("rt-preview"));

        Assert.True(texture.SetSize(RenderTextureSize.Screen));
        Settle(gui, panels);
        Assert.Equal(RenderTextureSize.Screen, RenderTextureFile.Parse(File.ReadAllText(made)).Size);
        Assert.NotNull(panels.PlaceOfInspectorItem("rt-scale"));
        Assert.Null(panels.PlaceOfInspectorItem("rt-width"));
        Assert.Equal("Undo NewRenderTexture size", editor.History.UndoName);

        editor.History.Undo.Execute();
        Settle(gui, panels);
        Assert.Equal(new RenderTextureFile().ToJson(), File.ReadAllText(made));
        Assert.NotNull(panels.PlaceOfInspectorItem("rt-width"));
    }
}
