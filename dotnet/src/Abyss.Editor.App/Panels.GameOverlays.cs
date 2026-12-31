using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;
using Abyss.Editor.Gui;

namespace Abyss.Editor.App;

/// <summary>
/// What the game's plugins and its packages' draw over the Game panel's picture
/// (<see cref="Schedule.GameViewOverlay"/>): stand-ins for what a phone draws over a game, placed in
/// the game's logical pixels and scaled with its picture.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>Where each button drawn over the Game panel's picture was drawn last, by its label, for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _gameOverlayItems = [];

    /// <summary>Where the button labelled <paramref name="label"/> was drawn over the Game panel's picture last, or null.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfGameOverlayItem(string label) =>
        _gameOverlayItems.TryGetValue(label, out (Vector2 Min, Vector2 Max) place) ? place : null;

    /// <summary>
    /// Draws the plugins' drawings over the game's picture, <paramref name="shown"/> big at
    /// <paramref name="picture"/>, the game's screen scaled to it; and takes note of whether one
    /// covers the whole game.
    /// </summary>
    private void DrawGameOverlays(Vector2 picture, Vector2 shown)
    {
        _gameOverlayItems.Clear();
        if (World is not { } world || world.GameViewOverlays.Count == 0 || GamePixels is not { } pixels)
        {
            return;
        }

        // The game's screen in its logical pixels, as it was last drawn: its pixels at the scale it is drawn at.
        float scale = GameScale > 0f ? GameScale : 1f;
        var screen = new Vector2(pixels.Width / scale, pixels.Height / scale);
        if (screen.X < 1f || screen.Y < 1f || shown.X < 1f || shown.Y < 1f)
        {
            return;
        }

        var ui = new OverlayUi(picture, shown / screen, screen, ImGui.GetWindowDrawList(), _gameOverlayItems);
        ImGui.PushClipRect(picture, picture + shown, true);
        ImGui.PushID("game-overlays");
        world.DrawGameViewOverlays(ui);
        ImGui.PopID();
        ImGui.PopClipRect();
        GameCovered = ui.Covered;
    }

    /// <summary>
    /// What a drawing over the Game panel's picture is drawn with: the game's logical pixels scaled by
    /// <paramref name="scale"/> to the panel's, from the picture's corner at <paramref name="origin"/>.
    /// Made for one frame's drawing.
    /// </summary>
    private sealed class OverlayUi(
        Vector2 origin,
        Vector2 scale,
        Vector2 screen,
        ImDrawListPtr draw,
        Dictionary<string, (Vector2 Min, Vector2 Max)> placed) : GameViewUi
    {
        /// <summary>Whether a drawing covered the whole game this frame.</summary>
        public bool Covered { get; private set; }

        public override Vector2 Screen => screen;

        public override void Rect(Vector2 at, Vector2 size, Abyss.Core.Color color) =>
            draw.AddRectFilled(Panel(at), Panel(at + size), ImGui.GetColorU32(new Vector4(color.R, color.G, color.B, color.A)));

        public override void Text(Vector2 at, Vector2 size, string text, Abyss.Core.Color color)
        {
            ArgumentNullException.ThrowIfNull(text);
            (Vector2 from, Vector2 to) = (Panel(at), Panel(at + size));
            uint packed = ImGui.GetColorU32(new Vector4(color.R, color.G, color.B, color.A));
            string[] lines = text.Split('\n');
            float line = ImGui.GetTextLineHeight();
            float y = (from.Y + to.Y - (lines.Length * line)) / 2f;
            ImGui.PushClipRect(from, to, true);
            foreach (string each in lines)
            {
                float wide = ImGui.CalcTextSize(each).X;
                draw.AddText(new Vector2(MathF.Floor((from.X + to.X - wide) / 2f), MathF.Floor(y)), packed, each);
                y += line;
            }

            ImGui.PopClipRect();
        }

        public override bool Button(Vector2 at, Vector2 size, string label)
        {
            ArgumentException.ThrowIfNullOrEmpty(label);
            (Vector2 from, Vector2 to) = (Panel(at), Panel(at + size));
            ImGui.SetCursorScreenPos(from);
            bool pressed = Buttons.Text(label, to - from);
            placed[label] = (from, to);
            return pressed;
        }

        public override void CoverGame() => Covered = true;

        /// <summary>A place on the game's screen, where it is on the panel.</summary>
        private Vector2 Panel(Vector2 at) => origin + (at * scale);
    }
}
