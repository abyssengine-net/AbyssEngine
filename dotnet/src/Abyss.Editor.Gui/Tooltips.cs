using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// A tooltip that stays inside the window it was asked for in.
/// </summary>
/// <remarks>
/// <para>
/// <b>Left to itself the library puts a tooltip wherever the monitor has room</b>, beside the
/// pointer, and with panels as windows of their own (<see cref="GuiOptions.Viewports"/>) one that
/// is not wholly inside the window under the pointer is given a window of its own - an OS window,
/// opened by the engine, every time it appears (<c>imgui.cpp</c> at <c>v1.91.6-docking</c>, lines
/// 7802-7808, the host being the window under the pointer at lines 16117-16120): at the Inspector's
/// right-hand edge, which is the editor's, every tooltip would be one.
/// </para>
/// <para>
/// So a tooltip here is measured first, wrapped to a width the window has room for, and put where
/// the whole of it is inside the window: beside the pointer where there is room, pulled back where
/// there is not, and above the pointer when there is no room below. The library places a tooltip
/// itself only when it was given no position (lines 7799-7800).
/// </para>
/// </remarks>
public static class Tooltips
{
    /// <summary>How far from the pointer a tooltip starts, which is where Dear ImGui starts its own (line 1182).</summary>
    private static readonly Vector2 Offset = new(16f, 10f);

    /// <summary>How far a tooltip stays from the window's edges.</summary>
    /// <remarks>Room for the difference between what is measured here and what the library lays out.</remarks>
    private const float Margin = 8f;

    /// <summary>The gap left above the pointer when a tooltip goes there.</summary>
    private const float Gap = 4f;

    /// <summary>How wide a tooltip's lines get, in multiples of the font's size.</summary>
    private const float Ems = 24f;

    /// <summary>Shows <paramref name="text"/> while the pointer rests on the item just drawn.</summary>
    /// <remarks>
    /// "Rests" is the library's own rule for tooltips - still for a moment, and a short delay -
    /// so one does not flash up under a pointer passing over a row.
    /// </remarks>
    /// <param name="text">The words; nothing is shown for none.</param>
    public static void ForItem(string? text)
    {
        if (string.IsNullOrEmpty(text) || !ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
        {
            return;
        }

        Show(text);
    }

    /// <summary>Shows the words <paramref name="words"/> makes while the pointer rests on the item just drawn, and makes them only then.</summary>
    /// <remarks>
    /// For an item drawn every frame whose words cost something to make: a folder named from a file
    /// the game keeps, read from the disk each time they are made.
    /// </remarks>
    /// <param name="words">Makes the words; nothing is shown for none.</param>
    public static void ForItem(Func<string?> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip) || words() is not { Length: > 0 } text)
        {
            return;
        }

        Show(text);
    }

    /// <summary>Shows <paramref name="text"/> this frame, beside the pointer and inside the window.</summary>
    /// <param name="text">The words.</param>
    public static void Show(string text)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        (Vector2 min, Vector2 max) = Area();

        float font = ImGui.GetFontSize();
        float wrap = MathF.Max(font * 4f, MathF.Min(font * Ems, max.X - min.X - (style.WindowPadding.X * 2f)));

        if (!Begin(ImGui.CalcTextSize(text, wrap)))
        {
            return;
        }

        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    /// <summary>
    /// Opens a tooltip for something other than a line of text, beside the pointer and inside the
    /// window; close it with <see cref="ImGui.EndTooltip"/> when this returns true.
    /// </summary>
    /// <remarks>
    /// The caller measures what it will draw, because the tooltip has to be placed before it is
    /// drawn: the library learns a tooltip's size only by drawing it, a frame too late to keep the
    /// first frame of it inside the window.
    /// </remarks>
    /// <param name="content">How big what will be drawn in it is, without the tooltip's padding.</param>
    public static bool Begin(Vector2 content)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        (Vector2 min, Vector2 max) = Area();
        Vector2 size = Vector2.Max(content + (style.WindowPadding * 2f), style.WindowMinSize);

        ImGui.SetNextWindowPos(Place(ImGui.GetMousePos(), size, min, max));
        return ImGui.BeginTooltip();
    }

    /// <summary>The part of the current window a tooltip may use: all of it but a margin.</summary>
    private static (Vector2 Min, Vector2 Max) Area()
    {
        ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
        return (viewport.WorkPos + new Vector2(Margin), viewport.WorkPos + viewport.WorkSize - new Vector2(Margin));
    }

    /// <summary>Where a tooltip of <paramref name="size"/> goes, for a pointer at <paramref name="pointer"/>.</summary>
    /// <remarks>
    /// Below and to the right of the pointer where it fits; pulled left where it would pass the
    /// right-hand edge; above the pointer where it would pass the bottom; and never before the
    /// top-left corner, which wins over the others in an area too small to hold it.
    /// </remarks>
    /// <param name="pointer">Where the pointer is.</param>
    /// <param name="size">How big the tooltip is.</param>
    /// <param name="min">The top-left corner of the area it must stay in.</param>
    /// <param name="max">The bottom-right corner of that area.</param>
    /// <returns>The tooltip's top-left corner.</returns>
    public static Vector2 Place(Vector2 pointer, Vector2 size, Vector2 min, Vector2 max)
    {
        float x = MathF.Min(pointer.X + Offset.X, max.X - size.X);

        float y = pointer.Y + Offset.Y;
        if (y + size.Y > max.Y)
        {
            y = MathF.Min(pointer.Y - Gap, max.Y) - size.Y;
        }

        return new Vector2(MathF.Max(x, min.X), MathF.Max(y, min.Y));
    }
}
