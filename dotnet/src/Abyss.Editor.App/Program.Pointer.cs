using Abyss.Core;
using Abyss.Editor.Gui;

namespace Abyss.Editor.App;

/// <summary>Where the game's input goes while it plays, and the pointer it hides or holds.</summary>
internal static partial class Program
{
    /// <summary>
    /// Puts the scene, through the editor's camera, inside the Scene panel, in whichever window that
    /// panel is in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The interface lays out in logical pixels and a window's surface is in physical ones, so the scale
    /// is applied exactly once, here, by the side that laid it out; applying it twice gives an editor
    /// that is right on only one display. The window comes before the rectangle: a Scene panel dragged
    /// to another monitor is in its own window, where the main window's rectangle means nothing, so the
    /// camera moves first, only when the panel has moved, and is then confined.
    /// </para>
    /// <para>
    /// With the Scene panel closed or behind another tab (the Game panel's, during play), nothing shows
    /// the scene, so the editor's camera is switched off instead of drawing under the interface. It keeps
    /// its view, so the scene is back as it was the frame the panel returns. The game's own cameras
    /// belong to the Game panel; see <see cref="ShowGame"/>.
    /// </para>
    /// </remarks>
    private static void Confine(
        World world,
        GuiRuntime gui,
        Panels panels,
        float scale,
        ref WindowId current)
    {
        if (panels.Scene is not { } rect)
        {
            world.SetCameraActive(false);
            return;
        }

        world.SetCameraActive(true);

        // A viewport with no window yet is a panel in the very frame it was torn off. It gets its
        // window before the next one; until then the scene stays where it was drawing.
        if (gui.WindowOf(rect.Viewport) is not { } window)
        {
            return;
        }

        Aim(world, window, ref current);

        uint x = (uint)MathF.Max(rect.X * scale, 0f);
        uint y = (uint)MathF.Max(rect.Y * scale, 0f);
        uint wide = (uint)MathF.Max(rect.Width * scale, 1f);
        uint tall = (uint)MathF.Max(rect.Height * scale, 1f);

        world.SetCameraViewport((x, y, wide, tall));
    }

    /// <summary>
    /// Says what of the devices the playing game has - the keyboard and mouse while the Game panel
    /// has focus, gamepads while it plays at all, nothing while it is edited or a plugin covers it
    /// whole (<see cref="Panels.GameCovered"/>) - and where its picture is, which its cursor is
    /// measured in; only as that changes.
    /// </summary>
    /// <returns>The window the Game panel's picture is in, or null while nothing shows it.</returns>
    /// <remarks>
    /// The editor holds the game's cursor itself, in the Game panel, so the engine is told not to put
    /// it on the main window.
    /// </remarks>
    private static WindowId? GiveGameInput(World world, GuiRuntime gui, Panels panels, bool playing, ref GameInput? said)
    {
        WindowId? window = panels.GamePicture is { } picture ? gui.WindowOf(picture.Viewport) : null;
        GamePictureArea? area = window is { } shown && panels.GamePicture is { } at
            ? new GamePictureArea(shown, at.X, at.Y, at.Width, at.Height, panels.GameFixed?.Width ?? 0, panels.GameFixed?.Height ?? 0)
            : null;
        bool covered = panels.GameCovered;
        var wanted = new GameInput(playing && panels.GameFocused && !covered, playing && !covered, PutsCursor: false, area);
        if (said != wanted)
        {
            world.SetGameInput(wanted);
            said = wanted;
        }

        return window;
    }

    /// <summary>Hides the pointer over one window, or none, showing it again over any other: a game's hidden cursor, over its picture.</summary>
    private static void HidePointer(World world, WindowId? wanted, ref WindowId? hidden)
    {
        if (hidden == wanted)
        {
            return;
        }

        if (hidden is { } was)
        {
            world.ShowCursor(was, true);
        }

        if (wanted is { } now)
        {
            world.ShowCursor(now, false);
        }

        hidden = wanted;
    }

    /// <summary>Holds the pointer over one window, or none, letting go of it over any other.</summary>
    /// <param name="world">The world whose windows these are.</param>
    /// <param name="wanted">The window to hold it over, or null to hold it over none.</param>
    /// <param name="held">The window holding it now, kept from one frame to the next.</param>
    /// <remarks>
    /// Hidden while the right button flies the camera, so it does not sweep across the screen as the
    /// view turns, and held where it was and put back there after; see
    /// <see cref="World.CaptureCursor"/>. Only a change is said, so a pointer taken is put back where
    /// it was taken.
    /// </remarks>
    private static void HoldPointer(World world, WindowId? wanted, ref WindowId? held)
    {
        if (held == wanted)
        {
            return;
        }

        if (held is { } was)
        {
            world.CaptureCursor(was, false);
        }

        if (wanted is { } now)
        {
            world.CaptureCursor(now, true);
        }

        held = wanted;
    }
}
