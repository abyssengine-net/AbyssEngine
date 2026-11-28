using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>A slice's tile shape, in the Sprite Editor's Shape mode.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The Sprite Editor's list at its top left makes its canvas edit a slice's tile shape: a click
    /// picks a slice and a drag does not move it; Drawn from the side's list starts round its art,
    /// a corner dragged moves snapped to its pixels, the cursor a hand over it, and Escape puts it
    /// back; a double-click takes a corner out and on a line adds one; Delete leaves the slice be;
    /// Ctrl+Z takes back the last edit, and Trace and Box draw it again from the art.
    /// </summary>
    [Fact]
    public void ASlicesTileShapeIsDrawnInTheSpriteEditor()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = CoinsProject(gui, folder);
        SpriteEditorViewModel sheet = editor.SpriteEditor;
        Assert.True(editor.OpenSpriteEditor("sprites/coins.tga"));
        sheet.CellSize = new Vector2(32, 32);
        sheet.Slice();
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("mode"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("mode:Tile Shape"))));
        Settle(gui, panels);
        Assert.Equal(SpriteEditorMode.Shape, sheet.Mode);

        // A click picks; a drag moves nothing.
        DragTo(gui, panels, OnSheet(panels, 16, 16), OnSheet(panels, 50, 16));
        SpriteSlice coin = Assert.NotNull(sheet.Picked);
        Assert.Equal((0, 0), (coin.X, coin.Y));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("field:shape"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("shape:Drawn"))));
        Settle(gui, panels);
        Assert.Equal(TileShape.Drawn([[new(6, 26), new(26, 26), new(26, 6), new(6, 6)]]), sheet.Picked!.Value.Shape);

        // Its first corner, a hand over it, dragged to a whole pixel.
        Vector2 corner = OnSheet(panels, 6, 26);
        Frame(gui, panels, GuiInputProbe.At(corner.X, corner.Y));
        Frame(gui, panels, GuiInputProbe.At(corner.X, corner.Y));
        Assert.Equal(ImGuiMouseCursor.Hand, ImGui.GetMouseCursor());
        DragTo(gui, panels, corner, OnSheet(panels, 2.2f, 29.8f));
        Assert.Equal(new Vector2(2, 30), sheet.Picked!.Value.Shape.Shapes[0][0]);
        Assert.Equal((0, 0), (sheet.Picked!.Value.X, sheet.Picked!.Value.Y));

        // Escape while it is held puts it back.
        Vector2 moved = OnSheet(panels, 2, 30);
        Vector2 further = OnSheet(panels, 10, 20);
        Frame(gui, panels, GuiInputProbe.At(moved.X, moved.Y));
        Frame(gui, panels, GuiInputProbe.At(moved.X, moved.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Assert.Equal(new Vector2(10, 20), sheet.Picked!.Value.Shape.Shapes[0][0]);
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), [new KeyEvent(Key.Escape, false)]);
        Settle(gui, panels);
        Assert.Equal(new Vector2(2, 30), sheet.Picked!.Value.Shape.Shapes[0][0]);

        // A double-click on a line adds a corner there, and on a corner takes it out.
        DoubleClickAt(gui, panels, OnSheet(panels, 16, 6));
        Assert.Equal(5, sheet.Picked!.Value.Shape.Shapes[0].Count);
        Assert.Contains(new Vector2(16, 6), sheet.Picked!.Value.Shape.Shapes[0]);
        DoubleClickAt(gui, panels, OnSheet(panels, 16, 6));
        Assert.Equal(4, sheet.Picked!.Value.Shape.Shapes[0].Count);

        Press(gui, panels, Key.Delete);
        Assert.Equal(6, sheet.Slices.Count);

        Chord(gui, panels, Key.Z);
        Assert.Equal(5, sheet.Picked!.Value.Shape.Shapes[0].Count);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("shape:box"))));
        Settle(gui, panels);
        Assert.Equal(TileShape.Drawn([[new(6, 6), new(26, 6), new(26, 26), new(6, 26)]]), sheet.Picked!.Value.Shape);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("shape:trace"))));
        Settle(gui, panels);
        Assert.Equal(TileShape.Drawn([[new(6, 26), new(26, 26), new(26, 6), new(6, 6)]]), sheet.Picked!.Value.Shape);

        // Slices again: a drag moves the slice.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("mode"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("mode:Slices"))));
        Settle(gui, panels);
        Assert.Equal(SpriteEditorMode.Slices, sheet.Mode);
    }
}
