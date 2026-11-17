using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The Game panel's Maximize on Play.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The Game panel's Maximize on Play, before the screenshot camera in its row: off, Play leaves
    /// the panels as they are; on, Play fills the editor with the Game panel, from the menu down to
    /// the status line and side to side, its picture as large and the keyboard the game's, and no
    /// other panel drawn, the Scene panel's camera off. Clicked while the game plays, the panels come
    /// back at once, and again fill it; Stop puts the panels back where they were. Kept with the
    /// layout.
    /// </summary>
    [Fact]
    public void MaximizeOnPlayFillsTheEditorWithTheGameWhileItPlays()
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

                // The Sprite Editor among the Scene panel's tabs, as a person working with sprites has it.
                panels.Show(Panels.SpriteEditorPanel);
                Settle(gui, panels);
                panels.Show(Panels.Game);
                Settle(gui, panels);

                (Vector2 toggle, Vector2 toggleEnd) = panels.ToolButtons["MaximizeOnPlay"];
                Assert.True(toggleEnd.X <= panels.ToolButtons["Screenshot"].Min.X, "Maximize on Play is not before the camera");
                Assert.Equal(Icons.CornersOut, panels.IconButtons["MaximizeOnPlay"].Icon);
                (Vector2 docked, Vector2 dockedSize) = panels.PlaceOf(Panels.Game)!.Value;

                // Off: Play leaves the panels as they are.
                editor.Play.Report(PlayState.Playing);
                Settle(gui, panels);
                Assert.False(panels.GameMaximized);
                Assert.NotNull(panels.PlaceOf(Panels.Hierarchy));
                editor.Play.Report(PlayState.Editing);
                Settle(gui, panels);

                // On: nothing while the game is edited; Play fills the editor with it.
                Click(gui, panels, (toggle + toggleEnd) / 2f);
                Settle(gui, panels);
                Assert.True(panels.MaximizeOnPlay);
                Assert.False(panels.GameMaximized, "maximized while the game is edited");

                editor.Play.Report(PlayState.Playing);
                Settle(gui, panels);
                Assert.True(panels.GameMaximized);
                (Vector2 at, Vector2 size) = panels.PlaceOf(Panels.Game)!.Value;
                Assert.Equal(0f, at.X);
                Assert.True(at.Y <= docked.Y && size.X > dockedSize.X && size.Y > dockedSize.Y, $"the Game panel at {at} {size} does not fill the editor around {docked} {dockedSize}");
                Assert.True(panels.GameFocused, "the game has the keyboard");
                (_, _, _, float wide, float tall) = Assert.NotNull(panels.GamePicture);
                Assert.Equal(size.X, wide, 1f);
                Assert.True(tall > dockedSize.Y, "the picture is not as large");
                Assert.Null(panels.PlaceOf(Panels.Hierarchy));
                Assert.Null(panels.PlaceOf(Panels.Inspector));
                Assert.Null(panels.Scene);

                // Clicked while it plays: the panels back at once; clicked again, filled again.
                Click(gui, panels, Middle(panels.ToolButtons["MaximizeOnPlay"]));
                Settle(gui, panels);
                Assert.False(panels.GameMaximized);
                Assert.NotNull(panels.PlaceOf(Panels.Hierarchy));
                Assert.Equal(dockedSize, panels.PlaceOf(Panels.Game)!.Value.Size);
                Assert.True(panels.IsShowing(Panels.Game), "another of its dock's tabs is in front: " + string.Join(", ", new[] { Panels.Viewport, Panels.Game, Panels.SpriteEditorPanel, Panels.Hierarchy }.Where(panels.IsShowing)));
                Click(gui, panels, Middle(panels.ToolButtons["MaximizeOnPlay"]));
                Settle(gui, panels);
                Assert.True(panels.GameMaximized);

                // Stop: every panel back where it was.
                editor.Play.Report(PlayState.Editing);
                Settle(gui, panels);
                Assert.False(panels.GameMaximized);
                Assert.True(panels.MaximizeOnPlay);
                Assert.NotNull(panels.PlaceOf(Panels.Hierarchy));
                Assert.Equal((docked, dockedSize), panels.PlaceOf(Panels.Game)!.Value);
                Assert.True(panels.IsShowing(Panels.Game), "another of its dock's tabs is in front: " + string.Join(", ", new[] { Panels.Viewport, Panels.Game, Panels.SpriteEditorPanel, Panels.Hierarchy }.Where(panels.IsShowing)));
            }

            Assert.Contains("GameMaximizeOnPlay", File.ReadAllLines(file));
            var again = new Panels(Editor());
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, again))
            {
                Assert.True(again.MaximizeOnPlay);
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
