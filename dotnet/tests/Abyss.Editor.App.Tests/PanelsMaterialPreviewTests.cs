using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A material file's picture in the Inspector: under its rows, on the shape picked, with its light's switch.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A material file picked has its picture at the inspector's foot, under its rows, drawn with it:
    /// a button for each shape and one for the light. Another shape clicked is the one every material
    /// is shown on; the light's button switches the light; its caret folds it away to its row and
    /// back; and another file picked lets go of it.
    /// </summary>
    [Fact]
    public void AMaterialFilePickedIsPicturedOnTheShapePicked()
    {
        using var folder = new Folders("rock.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = MaterialProject(gui, folder);
        editor.Preferences = new EditorPreferences(Path.Combine(folder.Home, "editor.json"));

        ClickOn(gui, panels, "assets/Red.mat");
        RedRead(editor);
        Settle(gui, panels);

        (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) pane = Assert.NotNull(panels.PlaceOfMaterialItem("preview-pane"));
        Assert.True(Assert.NotNull(panels.PlaceOfMaterialItem("shader")).Max.Y < pane.Min.Y, "its rows over its picture");
        Assert.All(MaterialPreview.Shapes, shape => Assert.NotNull(panels.PlaceOfMaterialItem($"preview-shape:{shape}")));
        Assert.Equal("Red.mat", editor.MaterialPreview.Shown);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview-shape:Cylinder"))));
        Settle(gui, panels);
        Assert.Equal(PreviewShape.Cylinder, editor.MaterialPreview.Shape);
        Assert.Equal(PreviewShape.Cylinder, editor.Preferences.PreviewShape);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview-light"))));
        Settle(gui, panels);
        Assert.False(editor.MaterialPreview.Stage.Lit);

        // Turned, and reset to where it starts.
        (float Yaw, float Pitch, float Zoom) start = (editor.MaterialPreview.Yaw, editor.MaterialPreview.Pitch, editor.MaterialPreview.Zoom);
        editor.MaterialPreview.Orbit(60f, 10f);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview-reset"))));
        Settle(gui, panels);
        Assert.Equal(start, (editor.MaterialPreview.Yaw, editor.MaterialPreview.Pitch, editor.MaterialPreview.Zoom));

        // Folded away: its row alone, showing nothing, the rows given the room; and back.
        float bottom = Assert.NotNull(panels.PlaceOfMaterialItem("shader")).Max.Y;
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview-fold"))));
        Settle(gui, panels);
        Assert.True(editor.MaterialPreview.Folded);
        Assert.Null(panels.PlaceOfMaterialItem("preview-pane"));
        Assert.Null(panels.PlaceOfMaterialItem("preview-shape:Sphere"));
        Assert.Null(editor.MaterialPreview.Shown);
        Assert.True(Assert.NotNull(panels.PlaceOfMaterialItem("preview-fold")).Min.Y > pane.Min.Y, "its row lower, at the foot");
        Assert.Equal(bottom, Assert.NotNull(panels.PlaceOfMaterialItem("shader")).Max.Y);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview-fold"))));
        Settle(gui, panels);
        Assert.Equal("Red.mat", editor.MaterialPreview.Shown);

        ClickOn(gui, panels, "assets/rock.png");
        Settle(gui, panels);
        Assert.Null(editor.MaterialPreview.Shown);
    }

    /// <summary>
    /// A model's picture folds away as a material's does: its row alone, its settings given the room,
    /// nothing shown; and back. Its reset puts the camera back where it starts.
    /// </summary>
    [Fact]
    public void AModelsPictureFoldsAwayAndItsViewResets()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.Show();
        Settle(gui, panels);

        ClickOn(gui, panels, "assets/models/door.gltf");
        Settle(gui, panels);
        Assert.Equal("models/door.gltf", editor.Preview.Shown);
        float settings = Assert.NotNull(panels.PlaceOfMaterialItem("settings")).Max.Y;

        (float Yaw, float Pitch, float Zoom) start = (editor.Preview.Yaw, editor.Preview.Pitch, editor.Preview.Zoom);
        editor.Preview.Orbit(60f, 10f);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview-reset"))));
        Settle(gui, panels);
        Assert.Equal(start, (editor.Preview.Yaw, editor.Preview.Pitch, editor.Preview.Zoom));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview-fold"))));
        Settle(gui, panels);
        Assert.True(editor.Preview.Folded);
        Assert.Null(panels.PlaceOfMaterialItem("preview-pane"));
        Assert.Null(panels.PlaceOfMaterialItem("preview-reset"));
        Assert.Null(editor.Preview.Shown);
        Assert.True(Assert.NotNull(panels.PlaceOfMaterialItem("settings")).Max.Y > settings + 100f, "its settings given the room");

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("preview-fold"))));
        Settle(gui, panels);
        Assert.False(editor.Preview.Folded);
        Assert.Equal("models/door.gltf", editor.Preview.Shown);
    }
}
