using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A packed texture in the Project panel and the Inspector: made by the + button or of picked images, its channels above its import settings.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The + button's Packed Texture makes one in the assets, its name being typed. Images picked
    /// together have Pack Textures in their menu, which a sound's lacks, making one named after them.
    /// Picked, the Inspector shows its Channels above its import settings: its layout, and for each
    /// channel an image's slot, with which of its channels and Invert where it reads one, and its Value
    /// where it reads none.
    /// </summary>
    [Fact]
    public void PackedTexturesAreMadeAndTheirChannelsShown()
    {
        using var folder = new Folders("Road_Roughness.png", "Road_Metallic.png", "song.wav");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.Tops[0]);
        Settle(gui, panels);

        ClickOn(gui, panels, "make");
        ClickOn(gui, panels, "menu:group:texture");
        ClickOn(gui, panels, "menu:packed-texture");
        Assert.Equal(PackedTextureFile.New, File.ReadAllText(Path.Combine(folder.Root, "NewPackedTexture.texture")));
        Assert.Equal("NewPackedTexture.texture", project.Renaming?.Name);
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, "assets/song.wav"));
        Assert.Null(panels.PlaceOfProjectItem("menu:pack-textures"));
        Press(gui, panels, Key.Escape);

        project.Press(project.Entries.Single(entry => entry.Path == "assets/Road_Roughness.png"));
        project.Press(project.Entries.Single(entry => entry.Path == "assets/Road_Metallic.png"), toggle: true);
        Settle(gui, panels);
        RightClick(gui, panels, Middle(panels, "assets/Road_Metallic.png"));
        ClickOn(gui, panels, "menu:pack-textures");
        Settle(gui, panels);
        PackedTextureFile packed = Assert.IsType<PackedTextureFile>(PackedTextureFile.Read(File.ReadAllText(Path.Combine(folder.Root, "Road_MetallicRoughness.texture"))));
        Assert.Equal(("Road_Roughness.png", "Road_Metallic.png"), (packed.Green.Texture, packed.Blue.Texture));
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);

        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Assert.NotNull(import.Packed);
        Assert.NotNull(panels.PlaceOfMaterialItem("packed:Layout"));
        Assert.NotNull(panels.PlaceOfMaterialItem("packed:Green"));
        Assert.NotNull(panels.PlaceOfMaterialItem("packed:Green:from"));
        Assert.NotNull(panels.PlaceOfMaterialItem("packed:Green:invert"));
        Assert.Null(panels.PlaceOfMaterialItem("packed:Green:value"));
        Assert.NotNull(panels.PlaceOfMaterialItem("packed:Red:value"));
        Assert.Null(panels.PlaceOfMaterialItem("packed:Red:from"));

        // A channel given an image has its channel and Invert in place of its Value.
        Assert.True(import.Packed.Pick(0, "Road_Roughness.png"));
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMaterialItem("packed:Red:from"));
        Assert.True(import.Changed);
    }
}
