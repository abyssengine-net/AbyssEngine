using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The size the Game panel draws the game at.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The Game panel's row has, at its left end, the size the game is drawn at: Automatic, the
    /// panel's own, until a size of the list is picked, which the game is drawn at and its picture
    /// fitted into the panel with its shape, centered; Rotate turns it; Custom... takes a size typed,
    /// kept under Custom and forgotten by its x. Kept with the layout and read back.
    /// </summary>
    [Fact]
    public void TheGamePanelDrawsTheGameAtASizePickedFittedIntoItself()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            var panels = new Panels(editor);
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                world.SetPaintTexture(Panels.GameTexture, 1, 1, [255, 255, 255, 255]);
                panels.GameCameras = 1;
                panels.GameShown = true;
                panels.Show(Panels.Game);
                Settle(gui, panels);

                // Automatic: the picture is the panel's, and the picker at the row's left end.
                (Vector2 room, Vector2 roomSize) = panels.PlaceOf(Panels.Game)!.Value;
                (Vector2 picker, _) = panels.ToolButtons["GameSize"];
                Assert.True(picker.X < room.X + 20f, "the size is not at the row's left end");
                Assert.Null(panels.GameFixed);
                (_, float x, _, float wide, float tall) = Assert.NotNull(panels.GamePicture);
                Assert.Equal(roomSize.X, wide, 1f);

                // 1920 x 1080 picked from the list, with its ratio and name: drawn at it, fitted.
                Click(gui, panels, Middle(panels.ToolButtons["GameSize"]));
                Settle(gui, panels);
                Assert.Contains("GameSize:1179x2556", panels.ToolButtons.Keys);
                Click(gui, panels, Middle(panels.ToolButtons["GameSize:1920x1080"]));
                Settle(gui, panels);
                Assert.Equal((1920u, 1080u), panels.GameFixed);
                (_, float fx, float fy, float fw, float fh) = Assert.NotNull(panels.GamePicture);
                Assert.Equal(16f / 9f, fw / fh, 0.02f);
                Assert.True(fw <= wide + 0.5f && fh <= tall + 0.5f, "the picture is not fitted into the panel");
                Assert.True(MathF.Abs((fx - x) - (wide - fw - (fx - x))) <= 1f, "the picture is not centered across");
                (Vector2 from, Vector2 to, _) = Assert.NotNull(PaintedImage((nint)Panels.GameTexture));
                Assert.Equal((fx, fy, fw, fh), (from.X, from.Y, to.X - from.X, to.Y - from.Y));

                // Rotate: portrait, taller than it is wide.
                Click(gui, panels, Middle(panels.ToolButtons["GameSize:Rotate"]));
                Settle(gui, panels);
                Assert.Equal((1080u, 1920u), panels.GameFixed);
                (_, _, _, float pw, float ph) = Assert.NotNull(panels.GamePicture);
                Assert.True(ph > pw, "turned, it is not portrait");

                // Custom...: 320 x 200 typed, kept, picked, not turned.
                Click(gui, panels, Middle(panels.ToolButtons["GameSize"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons["GameSize:Custom"]));
                Settle(gui, panels);
                Click(gui, panels, Middle(panels.ToolButtons["GameSize:Width"]));
                Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
                Type(gui, panels, "320");
                Click(gui, panels, Middle(panels.ToolButtons["GameSize:Height"]));
                Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
                Type(gui, panels, "200");
                Click(gui, panels, Middle(panels.ToolButtons["GameSize:Add"]));
                Settle(gui, panels);
                Assert.Equal((320u, 200u), panels.GameFixed);
                Assert.Equal([new ViewSize(320, 200)], editor.CustomSizes.Sizes);

                // Kept under Custom; its x forgets it, and the panel's own size is back.
                Click(gui, panels, Middle(panels.ToolButtons["GameSize"]));
                Settle(gui, panels);
                Assert.Contains("GameSize:320x200", panels.ToolButtons.Keys);
                Click(gui, panels, Middle(panels.ToolButtons["GameSize:Forget:320x200"]));
                Settle(gui, panels);
                Assert.Empty(editor.CustomSizes.Sizes);
                Assert.True(editor.GameSize.Automatic);
                Assert.Null(panels.GameFixed);

                // An iPhone, turned, and a size kept, for the layout.
                editor.CustomSizes.Remember(320, 240);
                editor.GameSize.Size = ViewSizes.Find(1179, 2556);
                editor.GameSize.Rotated = true;
                Settle(gui, panels);
                Assert.Equal((2556u, 1179u), panels.GameFixed);
                panels.Layout.Changed();
            }

            Assert.Superset(
                new HashSet<string> { "GameViewSize=1179x2556", "GameViewRotated", "ViewSizesCustom=320x240" },
                File.ReadAllLines(file).ToHashSet());

            EditorViewModel after = Editor();
            var again = new Panels(after);
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, again))
            {
                Assert.Equal(("iPhone 15", true, (2556u, 1179u)), (after.GameSize.Size?.Name, after.GameSize.Rotated, after.GameSize.Pixels));
                Assert.Equal([new ViewSize(320, 240)], after.CustomSizes.Sizes);
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
