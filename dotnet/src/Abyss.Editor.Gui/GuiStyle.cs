using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// How the editor looks.
/// </summary>
/// <remarks>
/// Colors are written as sRGB bytes, as read off a design, and the library carries them through to
/// vertex colors, which the engine converts. The shapes suit an editor used all day rather than a
/// debug overlay: nearly square corners, a visible border on panels only, and rows tall enough to hit.
/// </remarks>
internal static class GuiStyle
{
    /// <summary>Applies the editor's look to the current context.</summary>
    /// <param name="scale">
    /// How much to enlarge every measurement. Sizes are in logical pixels like everything else,
    /// so this is only for a display that wants a bigger interface rather than a sharper one.
    /// </param>
    public static void Apply(float scale)
    {
        ImGuiStylePtr style = ImGui.GetStyle();

        style.WindowRounding = 4f;
        style.ChildRounding = 4f;
        style.FrameRounding = 3f;
        style.PopupRounding = 4f;
        style.ScrollbarRounding = 6f;
        style.GrabRounding = 3f;
        style.TabRounding = 4f;

        style.WindowBorderSize = 1f;
        style.ChildBorderSize = 1f;
        style.FrameBorderSize = 0f;
        style.PopupBorderSize = 1f;

        style.WindowPadding = new Vector2(10f, 8f);
        style.FramePadding = new Vector2(8f, 4f);
        style.ItemSpacing = new Vector2(8f, 5f);
        style.ItemInnerSpacing = new Vector2(6f, 4f);
        style.IndentSpacing = 18f;
        style.ScrollbarSize = 12f;
        style.GrabMinSize = 10f;

        // The title of a docked panel reads as a tab, so left-aligning it is what makes a dock
        // look like a dock rather than like a stack of floating windows.
        style.WindowTitleAlign = new Vector2(0.0f, 0.5f);

        // A folded row's arrow a filled triangle, as a hierarchy draws one, rather than the outlined
        // chevron the library draws since 1.93.1, and shaped as the old one was (imgui.h:2489-2490 at
        // v1.93.1-docking): 0.60 of the font size along where it points and 0.69 across, an equilateral
        // triangle. RenderArrowEx takes x as the width across and y as the length along
        // (imgui_draw.cpp:7591-7596); the (0.60, 0.70) its comment gives for the old arrow is the other
        // way round, and stretches every arrow along where it points.
        style.SymbolArrowSizeFactor = new Vector2(0.69f, 0.60f);
        style.SymbolArrowThicknessFactor = 0f;

        // A tab bar's tabs, a dock's among them, shrink to fit it however narrow, their names cut short,
        // where the library shrinks them to eighty pixels and then scrolls them behind arrows, hiding
        // the ones past its edge (imgui.h:1493 and imgui_widgets.cpp:10218 at v1.93.1-docking).
        style.TabMinWidthShrink = 1f;

        Color(ImGuiCol.WindowBg, 0.09f, 0.10f, 0.13f, 1.00f);
        Color(ImGuiCol.ChildBg, 0.09f, 0.10f, 0.13f, 0.00f);
        Color(ImGuiCol.PopupBg, 0.11f, 0.12f, 0.16f, 0.98f);
        Color(ImGuiCol.Border, 0.27f, 0.30f, 0.36f, 0.60f);
        Color(ImGuiCol.BorderShadow, 0.00f, 0.00f, 0.00f, 0.00f);

        Color(ImGuiCol.Text, 0.87f, 0.89f, 0.93f, 1.00f);
        Color(ImGuiCol.TextDisabled, 0.48f, 0.51f, 0.57f, 1.00f);
        Color(ImGuiCol.TextSelectedBg, 0.20f, 0.42f, 0.68f, 0.55f);

        Color(ImGuiCol.FrameBg, 0.17f, 0.19f, 0.24f, 1.00f);
        Color(ImGuiCol.FrameBgHovered, 0.24f, 0.28f, 0.35f, 1.00f);
        Color(ImGuiCol.FrameBgActive, 0.20f, 0.42f, 0.68f, 1.00f);

        Color(ImGuiCol.TitleBg, 0.11f, 0.12f, 0.16f, 1.00f);
        Color(ImGuiCol.TitleBgActive, 0.15f, 0.17f, 0.22f, 1.00f);
        Color(ImGuiCol.TitleBgCollapsed, 0.11f, 0.12f, 0.16f, 1.00f);
        Color(ImGuiCol.MenuBarBg, 0.13f, 0.14f, 0.18f, 1.00f);

        Color(ImGuiCol.ScrollbarBg, 0.09f, 0.10f, 0.13f, 0.60f);
        Color(ImGuiCol.ScrollbarGrab, 0.27f, 0.30f, 0.36f, 1.00f);
        Color(ImGuiCol.ScrollbarGrabHovered, 0.34f, 0.38f, 0.45f, 1.00f);
        Color(ImGuiCol.ScrollbarGrabActive, 0.42f, 0.47f, 0.55f, 1.00f);

        Color(ImGuiCol.CheckMark, 0.55f, 0.86f, 0.58f, 1.00f);
        Color(ImGuiCol.SliderGrab, 0.22f, 0.38f, 0.60f, 1.00f);
        Color(ImGuiCol.SliderGrabActive, 0.30f, 0.52f, 0.80f, 1.00f);

        Color(ImGuiCol.Button, 0.20f, 0.23f, 0.29f, 1.00f);
        Color(ImGuiCol.ButtonHovered, 0.27f, 0.33f, 0.42f, 1.00f);
        Color(ImGuiCol.ButtonActive, 0.20f, 0.42f, 0.68f, 1.00f);

        Color(ImGuiCol.Header, 0.20f, 0.23f, 0.29f, 1.00f);
        Color(ImGuiCol.HeaderHovered, 0.27f, 0.33f, 0.42f, 1.00f);
        Color(ImGuiCol.HeaderActive, 0.20f, 0.42f, 0.68f, 1.00f);

        Color(ImGuiCol.Separator, 0.27f, 0.30f, 0.36f, 1.00f);
        Color(ImGuiCol.SeparatorHovered, 0.34f, 0.38f, 0.45f, 1.00f);
        Color(ImGuiCol.SeparatorActive, 0.48f, 0.73f, 1.00f, 1.00f);

        Color(ImGuiCol.ResizeGrip, 0.27f, 0.30f, 0.36f, 0.50f);
        Color(ImGuiCol.ResizeGripHovered, 0.34f, 0.38f, 0.45f, 0.80f);
        Color(ImGuiCol.ResizeGripActive, 0.48f, 0.73f, 1.00f, 1.00f);

        Color(ImGuiCol.Tab, 0.13f, 0.14f, 0.18f, 1.00f);
        Color(ImGuiCol.TabHovered, 0.27f, 0.33f, 0.42f, 1.00f);
        Color(ImGuiCol.TabSelected, 0.20f, 0.23f, 0.29f, 1.00f);
        Color(ImGuiCol.TabSelectedOverline, 0.48f, 0.73f, 1.00f, 1.00f);
        Color(ImGuiCol.TabDimmed, 0.11f, 0.12f, 0.16f, 1.00f);
        Color(ImGuiCol.TabDimmedSelected, 0.15f, 0.17f, 0.22f, 1.00f);

        Color(ImGuiCol.DockingPreview, 0.48f, 0.73f, 1.00f, 0.40f);

        // What something dragged would be let go of on, lit in the accent the rest of the interface
        // marks things with -- the library's own is yellow, which nothing else here is.
        Color(ImGuiCol.DragDropTarget, 0.48f, 0.73f, 1.00f, 1.00f);
        Color(ImGuiCol.DockingEmptyBg, 0.07f, 0.08f, 0.10f, 1.00f);

        Color(ImGuiCol.TableHeaderBg, 0.15f, 0.17f, 0.22f, 1.00f);
        Color(ImGuiCol.TableBorderStrong, 0.27f, 0.30f, 0.36f, 1.00f);
        Color(ImGuiCol.TableBorderLight, 0.21f, 0.23f, 0.28f, 1.00f);
        Color(ImGuiCol.TableRowBg, 0.00f, 0.00f, 0.00f, 0.00f);
        // The smallest alpha a vertex holds, as paint.rs blends in linear light: there, 1/255 of
        // white already lifts the window's background by six levels of 255, and 0.03 lifted it by 33.
        Color(ImGuiCol.TableRowBgAlt, 1.00f, 1.00f, 1.00f, 1f / 255f);

        // Scaled last, because it multiplies every size set above and would otherwise be undone
        // by them.
        if (scale > 0f && Math.Abs(scale - 1f) > 0.001f)
        {
            style.ScaleAllSizes(scale);
        }
    }

    private static void Color(ImGuiCol target, float r, float g, float b, float a) =>
        ImGui.GetStyle().Colors[(int)target] = new Vector4(r, g, b, a);
}
