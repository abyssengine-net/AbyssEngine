using System.Numerics;

namespace Abyss.Core;

/// <summary>
/// What a plugin draws over the editor's Game view with (<see cref="Schedule.GameViewOverlay"/>):
/// rectangles, text and buttons on the game's screen, placed in its logical pixels from its top-left
/// corner, as <see cref="GameDisplay.SafeArea"/> measures; drawn over the game's picture, as a phone
/// draws its own views over a game - an ad, a store's sheet - which the game never draws itself.
/// Called from the overlay's draw, once a frame while the Game view shows the game; the editor
/// supplies it.
/// </summary>
/// <remarks>
/// It is the editor's alone: none of it is in the game's world, its picture, a screenshot or a video,
/// as none of a phone's own views is in what the game draws. What it covers of the game still gets
/// the pointer, but for <see cref="CoverGame"/>.
/// </remarks>
public abstract class GameViewUi
{
    /// <summary>The editor's to make.</summary>
    protected GameViewUi()
    {
    }

    /// <summary>How wide and high the game's screen is, in its logical pixels: what a place on it is measured in.</summary>
    public abstract Vector2 Screen { get; }

    /// <summary>Fills a rectangle, <paramref name="size"/> big at <paramref name="at"/>, with <paramref name="color"/>, in sRGB from 0 to 1 with its alpha.</summary>
    public abstract void Rect(Vector2 at, Vector2 size, Vector4 color);

    /// <summary>
    /// <paramref name="text"/> in the editor's font, of the editor's size, centered in a rectangle
    /// <paramref name="size"/> big at <paramref name="at"/>, and cut at its edges; a line to each
    /// line of the text.
    /// </summary>
    public abstract void Text(Vector2 at, Vector2 size, string text, Vector4 color);

    /// <summary>
    /// A button as the editor draws one, filling a rectangle <paramref name="size"/> big at
    /// <paramref name="at"/>. A label is its identity among the overlay's buttons, as a window's is:
    /// two of one label are told apart by <c>##</c> and a suffix, which is not shown.
    /// </summary>
    /// <returns>Whether it was pressed this frame.</returns>
    public abstract bool Button(Vector2 at, Vector2 size, string label);

    /// <summary>
    /// Covers the whole game this frame, as a phone's own view over all of it does: the game gets no
    /// keyboard, mouse or gamepad from the Game view while it is covered, and the overlay's buttons
    /// are what is pressed.
    /// </summary>
    public abstract void CoverGame();
}

/// <summary>What a plugin draws over the Game view, once a frame while it shows the game; see <see cref="Schedule.GameViewOverlay"/>.</summary>
/// <param name="ui">What it is drawn with.</param>
/// <param name="world">The editor's world, to read as it draws.</param>
public delegate void GameViewDraw(GameViewUi ui, World world);

/// <summary>A drawing a plugin gave the editor's Game view; see <see cref="Schedule.GameViewOverlay"/>.</summary>
/// <param name="Plugin">The plugin that gave it, or null for none.</param>
/// <param name="Draw">What it draws.</param>
public sealed record GameViewOverlayItem(Type? Plugin, GameViewDraw Draw);

/// <remarks>Drawings a plugin gives the editor's Game view; see <see cref="GameViewOverlay"/>.</remarks>
public sealed partial class Schedule
{
    private readonly List<GameViewOverlayItem> _gameViewOverlays = [];

    /// <summary>
    /// Gives the editor's Game view a drawing over the game's picture: <paramref name="draw"/> draws it
    /// once a frame while the Game view shows the game, after the drawings given before it, as a
    /// phone draws its own views over a game: a stand-in for an ad, a store's sheet. For an
    /// <see cref="EditorOnlyAttribute"/> plugin's <see cref="IPlugin.Build"/>; let go of with this
    /// schedule.
    /// </summary>
    /// <remarks>One that throws is said in the logs, once until it draws again.</remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule GameViewOverlay(GameViewDraw draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        Schedule root = _phaseOf ?? this;
        var overlay = new GameViewOverlayItem(root._building, draw);
        root._gameViewOverlays.Add(overlay);
        World.AddGameViewOverlay(overlay);
        return this;
    }

    /// <summary>Takes this schedule's drawings off the Game view, as it goes.</summary>
    private void ForgetGameViewOverlays()
    {
        foreach (GameViewOverlayItem overlay in _gameViewOverlays)
        {
            World.RemoveGameViewOverlay(overlay);
        }

        _gameViewOverlays.Clear();
    }
}

/// <remarks>The drawings plugins give the editor's Game view; see <see cref="Schedule.GameViewOverlay"/>.</remarks>
public sealed partial class World
{
    private readonly List<GameViewOverlayItem> _gameViewOverlays = [];

    /// <summary>The drawings whose last draw threw, said once each until one draws again.</summary>
    private readonly HashSet<GameViewOverlayItem> _overlaysFailing = [];

    /// <summary>The drawings plugins gave the Game view, in the order they were given, which is the order they are drawn in.</summary>
    public IReadOnlyList<GameViewOverlayItem> GameViewOverlays => _gameViewOverlays;

    internal void AddGameViewOverlay(GameViewOverlayItem overlay) => _gameViewOverlays.Add(overlay);

    internal void RemoveGameViewOverlay(GameViewOverlayItem overlay)
    {
        _overlaysFailing.Remove(overlay);
        _gameViewOverlays.Remove(overlay);
    }

    /// <summary>
    /// Draws every drawing plugins gave the Game view with <paramref name="ui"/>, in the order they
    /// were given. One that throws is said in the logs, once until it draws again, and the rest are
    /// drawn. Engine thread, while the editor's panels are drawn.
    /// </summary>
    public void DrawGameViewOverlays(GameViewUi ui)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ThrowIfDisposed();

        // A copy: a drawing's work may give or take away a schedule's.
        foreach (GameViewOverlayItem overlay in _gameViewOverlays.ToArray())
        {
            try
            {
                overlay.Draw(ui, this);
                _overlaysFailing.Remove(overlay);
            }
            catch (Exception failed) when (failed is not OutOfMemoryException)
            {
                if (_overlaysFailing.Add(overlay))
                {
                    string by = overlay.Plugin?.Name ?? "A plugin";
                    Log.Write(LogSeverity.Warning, "editor", $"{by}'s drawing over the Game view could not be drawn: {failed.Message}");
                }
            }
        }
    }
}
