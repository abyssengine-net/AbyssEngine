using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// A panel in its own window is resized only by that window's system frame, not by the library's
/// controls as well.
/// </summary>
/// <remarks>
/// <para>
/// The library resizes a floating window from its edges and bottom-right corner, which in a system
/// window sit just inside the system's own; resized that way, the window is asked for each new size
/// a frame at a time and the panel drawn a frame behind, where the system frame resizes the window
/// directly.
/// </para>
/// <para>
/// The edges are turned off for every window when panels can have their own windows
/// (<c>ConfigWindowsResizeFromEdges</c>; see <see cref="GuiRuntime"/>), since every floating panel is
/// then in a system window.
/// </para>
/// <para>
/// The corner cannot be turned off. A lone panel is in its own dock node, hosted in a window the
/// library begins itself with flags nobody can add to (Dear ImGui <c>v1.93.1-docking</c>,
/// <c>imgui.cpp:19611-19614</c>), and every floating window has a grip there (<c>:8576-8579</c>), which a
/// drag still takes through the panel over it (<c>:7501</c>, <c>ImGuiButtonFlags_FlattenChildren</c>).
/// So the corner becomes a hole the pointer passes through, in the host window and the panel over it,
/// as the library's docking does where a dock space shows what is behind it (<c>:19677-19692</c>),
/// using the internal <c>SetWindowHitTestHole</c> and <c>FindWindowByID</c> (<c>imgui_internal.h</c>,
/// lines 3668 and 3681; see <see cref="DockLayout"/> on depending on them). A hole lasts until its
/// window is begun again, so it is made every frame, after it; the library finds what is under the
/// pointer before it begins the host (<c>:8867</c>, and <c>NewFrame</c>'s order).
/// </para>
/// </remarks>
public static unsafe class PlatformFrames
{
    /// <summary>The frame the hosts below were given their holes in.</summary>
    private static int s_frame = -1;

    /// <summary>The viewports whose host window has its hole this frame: one each, as the library takes one.</summary>
    private static readonly HashSet<uint> Holed = [];

    /// <summary>Where the last panel's hole was made, from the desktop's corner; none if it was given none. For the tests.</summary>
    internal static (Vector2 At, Vector2 Size)? LastHole { get; private set; }

    /// <summary>
    /// Leaves sizing the window begun last to its platform frame, where it is a panel in a window of
    /// its own that has one. Right after <c>Begin</c>, and only while the window is visible.
    /// </summary>
    public static void LeaveSizingToThePlatform()
    {
        LastHole = null;
        if (!ImGui.IsWindowDocked())
        {
            return;
        }

        ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
        if (viewport.ID == ImGui.GetMainViewport().ID || (viewport.Flags & ImGuiViewportFlags.NoDecoration) != 0)
        {
            return;
        }

        float side = Grip();
        var size = new Vector2(side);
        Vector2 at = viewport.Pos + viewport.Size - size;

        int frame = ImGui.GetFrameCount();
        if (frame != s_frame)
        {
            s_frame = frame;
            Holed.Clear();
        }

        // The window the panel's dock node is hosted in owns the viewport, which is named after it.
        if (Holed.Add(viewport.ID) && ImGuiInternal.FindWindowByID(viewport.ID) is var host && host.NativePtr != null)
        {
            ImGuiInternal.SetWindowHitTestHole(host, at, size);
        }

        // And the panel, where it reaches that corner: the one of several side by side that does.
        Vector2 far = ImGui.GetWindowPos() + ImGui.GetWindowSize();
        if (far.X >= at.X && far.Y >= at.Y)
        {
            ImGuiInternal.SetWindowHitTestHole(ImGuiInternal.GetCurrentWindow(), at, size);
            LastHole = (at, size);
        }
    }

    /// <summary>
    /// How large the library makes a window's corner grip, which the hole covers: the larger of the
    /// font's height and a third more, or the window's rounding and a little (<c>imgui.cpp:7462</c>).
    /// </summary>
    private static float Grip()
    {
        float font = ImGui.GetFontSize();
        return MathF.Floor(MathF.Max(font * 1.35f, ImGui.GetStyle().WindowRounding + 1f + (font * 0.2f)));
    }

}
