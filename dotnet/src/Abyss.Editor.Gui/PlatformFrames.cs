using System.Numerics;
using System.Runtime.InteropServices;
using ImGuiNET;

namespace Abyss.Editor.Gui;

/// <summary>
/// A panel in a window of its own is sized by that window's frame, the platform's, and by nothing of
/// the library's beside it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two of everything, and the library's lags.</b> The library sizes a floating window from its
/// edges and its bottom right corner, which in a window of the platform's are just inside the
/// platform's own; sized so, the window is asked for each new size a frame at a time and the panel
/// drawn a frame behind it, where the platform's frame sizes the window itself.
/// </para>
/// <para>
/// <b>The edges</b> are off for every window where panels have windows of their own
/// (<c>ConfigWindowsResizeFromEdges</c>; see <see cref="GuiRuntime"/>), as every floating panel is
/// then in a window of the platform's.
/// </para>
/// <para>
/// <b>The corner</b> the library keeps whatever it is told. A panel on its own is in a dock node of
/// its own, hosted in a window the library begins itself, with flags nobody else can add to (Dear
/// ImGui at <c>v1.91.6-docking</c>, <c>imgui.cpp:18002-18005</c>), and every floating window has a
/// grip there (<c>:7895</c>). Hidden under the panel, it is still taken by a drag, the library
/// hovering it through the panel over it (<c>:6822</c>, <c>ImGuiButtonFlags_FlattenChildren</c>).
/// So the corner is made a hole the pointer passes through, in the host window and in the panel over
/// it, as the library's docking makes one where a dock space's middle shows what is behind it
/// (<c>:18068-18083</c>): its <c>SetWindowHitTestHole</c> and <c>FindWindowByID</c>, internal API
/// that <c>cimgui.dll</c> exports (<c>imgui_internal.h</c>, lines 3199 and 3211); see <see cref="DockLayout"/>
/// for what depending on that means here. A hole lasts until its window is begun again, so it is
/// made every frame, after it — and the library looks for what is under the pointer before it
/// begins the host (<c>:8160</c>, and <c>NewFrame</c>'s order).
/// </para>
/// </remarks>
public static partial class PlatformFrames
{
    private const string Library = "cimgui";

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
        if (Holed.Add(viewport.ID) && igFindWindowByID(viewport.ID) is var host && host != 0)
        {
            igSetWindowHitTestHole(host, at, size);
        }

        // And the panel, where it reaches that corner: the one of several side by side that does.
        Vector2 far = ImGui.GetWindowPos() + ImGui.GetWindowSize();
        if (far.X >= at.X && far.Y >= at.Y)
        {
            igSetWindowHitTestHole(igGetCurrentWindow(), at, size);
            LastHole = (at, size);
        }
    }

    /// <summary>
    /// How large the library makes a window's corner grip, which the hole covers: the larger of the
    /// font's height and a third more, or the window's rounding and a little (<c>imgui.cpp:6783</c>).
    /// </summary>
    private static float Grip()
    {
        float font = ImGui.GetFontSize();
        return MathF.Floor(MathF.Max(font * 1.35f, ImGui.GetStyle().WindowRounding + 1f + (font * 0.2f)));
    }

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial nint igFindWindowByID(uint id);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial nint igGetCurrentWindow();

    /// <summary>A <c>DllImport</c>, as two <c>ImVec2</c> are passed by value; see <see cref="DockLayout"/>.</summary>
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void igSetWindowHitTestHole(nint window, Vector2 pos, Vector2 size);
}
