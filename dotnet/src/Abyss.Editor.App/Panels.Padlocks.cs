using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>The padlocks of the Inspector and the Project panel, at the right end of each one's tab strip.</summary>
internal sealed partial class Panels
{
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _padlocks = new(StringComparer.Ordinal);

    /// <summary>Where a panel's padlock was during the last frame drawn, or null if it was not.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfPadlock(string panel) =>
        _padlocks.TryGetValue(panel, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// A padlock at the right end of the current panel's tab strip, where an editor of Unity's kind keeps it: open and
    /// dim, or shut and lit while <paramref name="locked"/>; whether it was clicked.
    /// </summary>
    /// <remarks>
    /// The strip is Dear ImGui's dock node's, drawn in the window that hosts the dock, which no panel can put an item
    /// in; a panel's window starts at the strip's top, its content below it. So the padlock is drawn on the panel's
    /// own list over the strip's empty end, and its click taken from the mouse there, no popup or window being over it.
    /// </remarks>
    private bool Padlock(string panel, bool locked)
    {
        // Left of the dock's close button, which Dear ImGui puts at the strip's right end, a font's height square past
        // the frame's padding (imgui.cpp, DockNodeUpdateTabBar).
        ImGuiStylePtr style = ImGui.GetStyle();
        float side = ImGui.GetFrameHeight();
        Vector2 window = ImGui.GetWindowPos();
        float close = style.FramePadding.X + ImGui.GetFontSize() + style.ItemInnerSpacing.X;
        var min = new Vector2(window.X + ImGui.GetWindowWidth() - close - side, window.Y);
        var max = min + new Vector2(side);
        _padlocks[panel] = (min, max);

        // Not asked whether an item is active: a press on the strip's empty end is the dock's, which takes it as the
        // start of a drag of the panel before the panel is drawn.
        bool hovered = ImGui.IsMouseHoveringRect(min, max, false)
            && !ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);
        uint color = ImGui.GetColorU32(locked ? ImGuiCol.CheckMark : hovered ? ImGuiCol.Text : ImGuiCol.TextDisabled);

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, max, false);
        if (hovered)
        {
            draw.AddRectFilled(min, max, ImGui.GetColorU32(ImGuiCol.ButtonHovered), ImGui.GetStyle().FrameRounding);
        }

        // At the font's own size: drawn at another, a glyph is scaled from the atlas and blurs.
        string icon = locked ? Icons.LockSimple : Icons.LockSimpleOpen;
        Vector2 glyph = ImGui.CalcTextSize(icon);
        draw.AddText(min + ((max - min - glyph) * 0.5f), color, icon);
        draw.PopClipRect();

        if (hovered)
        {
            Tooltips.Show(locked ? "Unlock" : "Lock");
        }

        return hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left);
    }
}
