using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Sculpting a Terrain in the Scene panel, with the brushes in its Inspector.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A Terrain picked has its brushes in its Inspector, and its Data a slot of its file, not that
    /// file's identity as two numbers; Raise chosen there shows its settings and
    /// takes the handle away. A press over the ground raises it, one step of the undo that gives the
    /// Terrain its file; a drag with Shift lowers it; Escape gives a stroke up; and W gives the handle
    /// back with no brush chosen.
    /// </summary>
    [Fact]
    public void ATerrainIsSculptedInTheScenePanel()
    {
        using var folder = new Folders("scenes/");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        AssetDatabase database = AssetDatabase.Open(folder.Root);
        world.SceneLoader.Database = database;
        world.UseAssetIndex(database);
        using GuiRuntime gui = Start(world);
        ulong ground = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Ground", "transform": {}, "components": { "Terrain": {} } }
              ]
            }
            """), world.CreateScene("Level", "scenes/Level.scene"), database, PrefabSource.None).Entities[0];
        var editor = new EditorViewModel(new Immediately(world));
        editor.Refresh();
        editor.Show();
        editor.Select(ground);
        editor.Refresh();
        editor.Show();
        editor.Scene.Camera.Place(new Vector3(0f, 200f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f));

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        Assert.NotNull(panels.HandleDrawn);
        Assert.Null(panels.PlaceOfInspectorItem("terrain:brush:size"));
        (Vector2 Min, Vector2 Max) raise = Assert.IsType<(Vector2, Vector2)>(panels.PlaceOfInspectorItem("terrain:brush:Raise"));
        Assert.NotNull(panels.PlaceOfInspectorItem("terrain:brush:Paint"));
        Assert.NotNull(panels.PlaceOfInspectorItem("file-slot:pick"));

        Click(gui, panels, (raise.Min + raise.Max) / 2f);
        TerrainPainting painting = editor.TerrainPainting;
        Assert.Equal(TerrainTool.Raise, painting.Tool);
        Assert.NotNull(panels.PlaceOfInspectorItem("terrain:brush:size"));
        Assert.Null(panels.PlaceOfInspectorItem("terrain:brush:height"));
        Assert.Null(panels.HandleDrawn);

        // A press in the middle of the view, over the ground under the camera: raised there, one step of the undo.
        Vector2 middle = View(panels).Middle;
        int count = editor.History.Count;
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y));
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y));
        Assert.True(painting.OverGround);
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Assert.True(painting.Painting);
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();
        Assert.False(painting.Painting);
        float raised = world.Terrains.HeightAt(ground, Vector3.Zero);
        Assert.True(raised > 0f, $"raised to {raised}");
        Assert.True(File.Exists(Path.Combine(folder.Root, "scenes", "Level", "Ground.abyterrain")));
        Assert.Equal(count + 1, editor.History.Count);
        Assert.Equal("Undo Raise Terrain", editor.History.UndoName);
        Assert.Equal([ground], editor.Hierarchy.PickedIds);

        // Shift held through a drag lowers the ground.
        DragView(gui, panels, middle, middle + new Vector2(4f, 0f), MouseButtons.Left, Key.ShiftLeft);
        editor.Show();
        Assert.True(world.Terrains.HeightAt(ground, Vector3.Zero) < raised);
        Assert.Equal(count + 2, editor.History.Count);
        Assert.Equal("Undo Lower Terrain", editor.History.UndoName);

        // Escape in the middle of a stroke gives it up, the ground as it was.
        float lowered = world.Terrains.HeightAt(ground, Vector3.Zero);
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Assert.True(painting.Painting);
        Assert.NotEqual(lowered, world.Terrains.HeightAt(ground, Vector3.Zero));
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), [new KeyEvent(Key.Escape, false)]);
        Settle(gui, panels);
        editor.Show();
        Assert.False(painting.Painting);
        Assert.Equal(lowered, world.Terrains.HeightAt(ground, Vector3.Zero));
        Assert.Equal(count + 2, editor.History.Count);
        Assert.Equal([ground], editor.Hierarchy.PickedIds);

        // W gives the transform tools back, and the handle with them.
        Press(gui, panels, Key.W);
        Settle(gui, panels);
        Assert.Equal(TerrainTool.None, painting.Tool);
        Assert.NotNull(panels.HandleDrawn);
    }
}
