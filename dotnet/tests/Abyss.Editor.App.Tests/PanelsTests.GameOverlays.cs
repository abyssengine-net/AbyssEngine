using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;

namespace Abyss.Editor.App.Tests;

/// <summary>What plugins draw over the Game panel's picture.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A plugin's drawing over the Game view is placed in the game's logical pixels, scaled with its picture: a button
    /// a quarter of the game's screen at its middle is a quarter of the picture at its middle, and a click on it presses
    /// it. While a drawing covers the game, the panel says so; let go of with its schedule, nothing is drawn.
    /// </summary>
    [Fact]
    public void APluginsDrawingIsPlacedOverTheGamesPicture()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        int pressed = 0;
        bool covering = true;
        var schedule = new Schedule(world);
        schedule.GameViewOverlay((ui, _) =>
        {
            if (covering)
            {
                ui.CoverGame();
            }

            Vector2 size = ui.Screen / 4f;
            if (ui.Button((ui.Screen - size) / 2f, size, "Watched##test"))
            {
                pressed++;
            }
        });
        var panels = new Panels(Editor()) { World = world, GamePixels = (800u, 600u), GameScale = 2f };
        Settle(gui, panels);
        world.SetPaintTexture(Panels.GameTexture, 1, 1, [255, 255, 255, 255]);
        panels.GameCameras = 1;
        panels.GameShown = true;
        panels.Show(Panels.Game);
        Settle(gui, panels);

        (_, float x, float y, float wide, float tall) = Assert.NotNull(panels.GamePicture);
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfGameOverlayItem("Watched##test"));
        Assert.Equal(x + (wide * 3f / 8f), min.X, 1f);
        Assert.Equal(y + (tall * 3f / 8f), min.Y, 1f);
        Assert.Equal(wide / 4f, max.X - min.X, 1f);
        Assert.Equal(tall / 4f, max.Y - min.Y, 1f);
        Assert.True(panels.GameCovered);

        Click(gui, panels, (min + max) / 2f);
        Assert.Equal(1, pressed);

        covering = false;
        Settle(gui, panels);
        Assert.False(panels.GameCovered);
        Assert.NotNull(panels.PlaceOfGameOverlayItem("Watched##test"));

        schedule.Dispose();
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfGameOverlayItem("Watched##test"));
    }
}
