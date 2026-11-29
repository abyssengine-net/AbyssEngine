using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Painting a Tilemap in the Scene panel, from its tools in the panel's row.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A Tilemap picked has its tools in the Scene panel's row after the transform tools, before the
    /// line; B chooses Paint, which shows the Tile Palette and takes the handle away. A click lays the
    /// brush in the cell under the pointer and a drag all the way, each one step of the undo; a
    /// right-click picks the tile under the pointer; and W gives the handle back.
    /// </summary>
    [Fact]
    public void ATilemapIsPaintedInTheScenePanel()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong made = 0;
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => made = SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Refresh();
        editor.Show();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Tilemap, null));
        ulong map = made;
        editor.Hierarchy.Edits.EndRename(true);
        world.WriteTransform(map, Transform.Identity with { TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Select(map);
        editor.Refresh();
        editor.Show();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world), Tiles = new WorldTileSurface(world) };
        Settle(gui, panels);
        Assert.NotNull(panels.HandleDrawn);
        Assert.True(panels.ToolButtons["TilePaint"].Min.X > panels.ToolButtons["Rect"].Max.X, "after the transform tools");
        Assert.True(panels.ToolButtons["TilePick"].Min.X > panels.ToolButtons["TileErase"].Max.X);
        Assert.True(panels.ToolButtons["Pivot"].Min.X > panels.ToolButtons["TilePick"].Max.X, "before the line");

        TilePainting painting = editor.TilePainting;
        painting.SetBrush(TileBrush.Of(new Tile(0x11)));
        Press(gui, panels, Key.B);
        Assert.Equal(TileTool.Paint, painting.Tool);
        Settle(gui, panels);
        Assert.Null(panels.HandleDrawn);
        Assert.Contains("Panel", panels.PalettePlaces.Keys);

        // A click in the middle of the cell one along: the brush there, one step of the undo.
        (_, Vector2 corner, Vector2 size) = View(panels);
        FlyCamera camera = editor.Scene.Camera;
        Vector2 Cell(int x, int y) => corner + SceneLens.ToScreen(camera, new Vector3(x + 0.5f, y + 0.5f, -5f), size)!.Value;
        int count = editor.History.Count;
        Vector2 at = Cell(1, 0);
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        Assert.Equal((1, 0), painting.Hover);
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(new Tile(0x11), world.Tilemaps.TileAt(map, 1, 0));
        Assert.Equal(count + 1, editor.History.Count);
        Assert.Equal("Undo paint tiles", editor.History.UndoName);
        Assert.Equal([map], editor.Hierarchy.PickedIds);

        // A drag lays it all the way; undone, the row is gone and the first cell stays.
        DragView(gui, panels, Cell(0, 2), Cell(4, 2), MouseButtons.Left);
        Assert.All(Enumerable.Range(0, 5), x => Assert.Equal(new Tile(0x11), world.Tilemaps.TileAt(map, x, 2)));
        Assert.Equal(count + 2, editor.History.Count);
        editor.History.Undo.Execute();
        Assert.True(world.Tilemaps.TileAt(map, 2, 2).IsNone);
        Assert.Equal(new Tile(0x11), world.Tilemaps.TileAt(map, 1, 0));

        // A right-click picks the tile under the pointer as the brush, changing no tile.
        world.Tilemaps.SetTile(map, 3, 3, new Tile(0x22, FlipX: true));
        count = editor.History.Count;
        at = Cell(3, 3);
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Right, MouseButtons.Right, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Right));
        Settle(gui, panels);
        Assert.Equal(new Tile(0x22, FlipX: true), painting.Brush.First);
        Assert.Equal(count, editor.History.Count);

        // W gives the transform tools back, and the handle with them.
        Press(gui, panels, Key.W);
        Settle(gui, panels);
        Assert.Equal(TileTool.None, painting.Tool);
        Assert.NotNull(panels.HandleDrawn);
    }
}
