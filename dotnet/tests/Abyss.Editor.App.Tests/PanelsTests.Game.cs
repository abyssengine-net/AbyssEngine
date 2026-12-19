using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Playing: the interface tinted while the game plays, the Game panel's mute and what it says of a
/// 2D camera, and the markers' icons.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// While the game plays, the editor's own colors turn a dark orange: every one the tint takes
    /// is noticeably warmer than it was, the panels' backgrounds read as orange - red over green
    /// over blue - and stay dark, and the text is left as readable as it was.
    /// </summary>
    /// <remarks>
    /// Not a plain darkening, which is easy to miss, as an edit made while the game plays does not
    /// last. Measured against the editor's real palette, which starting the interface applies.
    /// </remarks>
    [Fact]
    public void PlayingTurnsTheInterfaceDarkOrangeAndLeavesItsTextAlone()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        ImGuiStylePtr style = ImGui.GetStyle();

        foreach (ImGuiCol name in Panels.Tinted)
        {
            Vector4 was = style.Colors[(int)name];
            Vector4 now = Panels.PlayTinted(was);

            Assert.Equal(was.W, now.W);
            Assert.True(now.X - now.Z > was.X - was.Z + 0.1f, $"{name} is not much warmer: {was} became {now}");
        }

        ImGuiCol[] backgrounds =
        [
            ImGuiCol.WindowBg, ImGuiCol.PopupBg, ImGuiCol.MenuBarBg, ImGuiCol.TitleBg, ImGuiCol.TitleBgActive,
            ImGuiCol.Tab, ImGuiCol.TabSelected, ImGuiCol.DockingEmptyBg,
        ];
        foreach (ImGuiCol name in backgrounds)
        {
            Vector4 now = Panels.PlayTinted(style.Colors[(int)name]);
            Assert.True(now.X > now.Y + 0.05f && now.Y > now.Z + 0.02f, $"{name} does not read as orange: {now}");
        }

        // Dark: the panels' own background, most of what is on the screen, no brighter in any
        // channel than a fifth of full - the red it replaced was a quarter.
        Vector4 panel = Panels.PlayTinted(style.Colors[(int)ImGuiCol.WindowBg]);
        Assert.True(Math.Max(panel.X, Math.Max(panel.Y, panel.Z)) <= 0.21f, $"the panels' background is not dark: {panel}");

        Assert.DoesNotContain(ImGuiCol.Text, Panels.Tinted);
        Assert.DoesNotContain(ImGuiCol.TextDisabled, Panels.Tinted);
    }

    /// <summary>
    /// Each kind the Scene panel marks with an icon has its icon, one of those drawn big for it: an
    /// Audio Source a speaker, as its Audio menu item has, and a Particle Plane, a Particle Emitter, a
    /// Trail, a Line and a Particle Force Field the rectangle, the sparkle, the shooting star, the line
    /// segments and the hurricane their Effects menu items have, a Point Light 2D the lightbulb and a
    /// Global Light 2D the globe, a Camera Bounds 2D the bounding box its Camera menu item has, and a
    /// Fog Volume the cloud of fog its Effects menu item has, a Camera Shot the film slate its Camera
    /// menu items have, and a Spline the curve its Spline menu items have. A UI Panel, marked by its
    /// rectangle alone, has none.
    /// </summary>
    [Fact]
    public void EachMarkerHasItsIconDrawnBig()
    {
        MarkerKind[] iconed = [.. Enum.GetValues<MarkerKind>().Where(SceneGizmos.HasIcon)];
        Assert.Equal(
            [Icons.Sun, Icons.Lightbulb, Icons.Flashlight, Icons.VideoCamera, Icons.SpeakerHigh, Icons.Rectangle, Icons.Sparkle, Icons.ShootingStar, Icons.LineSegments, Icons.Hurricane, Icons.Lightbulb, Icons.Globe, Icons.BoundingBox, Icons.CloudFog, Icons.FilmSlate, Icons.BezierCurve],
            iconed.Select(Panels.MarkOf));
        Assert.Equal([MarkerKind.UiPanel], Enum.GetValues<MarkerKind>().Except(iconed));
    }

    /// <summary>
    /// The Game panel has a row along its top, as the Scene panel has, with Mute Audio at its right
    /// end: a speaker, which a click turns to a speaker struck through, lit, the game muted; clicked
    /// again, heard. Kept with the layout. The picture is under the row, from its foot to the panel's
    /// and side to side, not clipped a pixel in, where the panel's color framed it.
    /// </summary>
    [Fact]
    public void TheGamePanelsMuteAudioMutesTheGameAndIsKept()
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
                Assert.False(panels.ToolButtons.ContainsKey("MuteAudio"));

                panels.Show(Panels.Game);
                Settle(gui, panels);
                (Vector2 min, Vector2 max) = panels.ToolButtons["MuteAudio"];
                (Vector2 at, Vector2 size) = panels.PlaceOf(Panels.Game)!.Value;
                Assert.True(max.X <= at.X + size.X && max.X > at.X + size.X - 12f, $"Mute Audio is not at the row's right end: {max.X} in {at.X}..{at.X + size.X}");
                Assert.True(min.Y < at.Y + 60f, $"Mute Audio is not along the top: {min.Y} from {at.Y}");
                Assert.Equal(Icons.SpeakerHigh, panels.IconButtons["MuteAudio"].Icon);
                Assert.False(editor.MuteAudio);

                world.SetPaintTexture(Panels.GameTexture, 1, 1, [255, 255, 255, 255]);
                panels.GameCameras = 1;
                panels.GameShown = true;
                Settle(gui, panels);
                (Vector2 from, Vector2 to, Vector4 clip) = Assert.NotNull(PaintedImage((nint)Panels.GameTexture));
                Assert.Equal((at.X, at.X + size.X, at.Y + size.Y), (from.X, to.X, to.Y));
                Assert.InRange(from.Y - max.Y, 0f, 3f);
                Assert.Equal(panels.GameView!.Value.Height, to.Y - from.Y, 0.5f);
                Assert.True(clip.X <= at.X && clip.Z >= at.X + size.X && clip.W >= at.Y + size.Y, $"the picture is clipped to {clip}");

                Click(gui, panels, (min + max) / 2f);
                Settle(gui, panels);
                Assert.True(editor.MuteAudio);
                Assert.Equal(Icons.SpeakerSlash, panels.IconButtons["MuteAudio"].Icon);
                Assert.True(panels.GameView!.Value.Height < size.Y - 50f, "the picture is not under the row");
            }

            Assert.Contains("GameMute", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            var again = new Panels(after);
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, again))
            {
                Assert.True(after.MuteAudio);
                again.Show(Panels.Game);
                Settle(gui, again, restored: true);
                (Vector2 min, Vector2 max) = again.ToolButtons["MuteAudio"];
                Click(gui, again, (min + max) / 2f);
                Settle(gui, again);
                Assert.False(after.MuteAudio);
            }

            Assert.DoesNotContain("GameMute", File.ReadAllLines(file));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// The Game panel says along its top, after the size the game is drawn at, when the game's sprites are not
    /// drawn for want of a 2D camera, while another camera of the game's is drawing; with none
    /// drawing it says that in its middle instead, and with no sprite unseen it says nothing.
    /// </summary>
    [Fact]
    public void TheGamePanelSaysWhenItsSpritesHaveNo2DCamera()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            var panels = new Panels(editor);

            using World world = Painting();
            using GuiRuntime gui = Remembering(world, file, panels);
            Settle(gui, panels);
            panels.Show(Panels.Game);
            panels.GameCameras = 1;
            Settle(gui, panels);
            Assert.Null(panels.GameNotice);
            Assert.True(panels.ToolButtons.ContainsKey("MuteAudio"), "the Game panel is drawn");

            panels.UnseenSprites = 2;
            Settle(gui, panels);
            (string said, Vector2 min, Vector2 max) = Assert.NotNull(panels.GameNotice);
            Assert.Contains("No 2D camera", said, StringComparison.Ordinal);
            Assert.StartsWith(Icons.Warning, said, StringComparison.Ordinal);
            (Vector2 at, _) = panels.PlaceOf(Panels.Game)!.Value;
            (_, Vector2 rotate) = panels.ToolButtons["GameSize:Rotate"];
            (Vector2 maximize, _) = panels.ToolButtons["MaximizeOnPlay"];
            Assert.InRange(min.X - rotate.X, 0f, 12f);
            Assert.True(max.X < maximize.X, "left of the buttons at the right");
            Assert.True(min.Y < at.Y + 60f, $"not along the top: {min.Y} from {at.Y}");

            panels.GameCameras = 0;
            Settle(gui, panels);
            Assert.Null(panels.GameNotice);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// The panels are drawn in the tinted background while the game plays, held included, and in
    /// their own once it stops.
    /// </summary>
    [Fact]
    public void ThePanelsAreDrawnTintedWhileTheGamePlays()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        Settle(gui, panels);

        uint plain = ImGui.ColorConvertFloat4ToU32(ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg]);
        uint tinted = ImGui.ColorConvertFloat4ToU32(Panels.PlayTinted(ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg]));

        Assert.True(Drawn(plain), "the panels were not drawn in their own background while editing");
        Assert.False(Drawn(tinted), "the panels were drawn tinted while editing");

        foreach (PlayState state in new[] { PlayState.Playing, PlayState.Paused })
        {
            editor.Play.Report(state);
            Settle(gui, panels);

            Assert.True(Drawn(tinted), $"the panels were not drawn tinted while {state}");
            Assert.False(Drawn(plain), $"a panel kept its own background while {state}");
        }

        editor.Play.Report(PlayState.Editing);
        Settle(gui, panels);

        Assert.True(Drawn(plain), "the panels did not get their own background back after Stop");
        Assert.False(Drawn(tinted), "the panels stayed tinted after Stop");

        // Whether any vertex of the last frame drawn was in this color.
        static bool Drawn(uint color)
        {
            ImDrawDataPtr data = ImGui.GetDrawData();
            for (int list = 0; list < data.CmdLists.Size; list++)
            {
                ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
                for (int vertex = 0; vertex < vertices.Size; vertex++)
                {
                    if (vertices[vertex].col == color)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>The colors the last frame drew an icon in, one for each time it drew it.</summary>
    private static List<uint> Drawings(string icon) =>
        AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], icon[0])?.Drawings() ?? [];
}
