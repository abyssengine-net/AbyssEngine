using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Which control a person is holding: the one pressed and not released, or being typed into.
/// </summary>
/// <remarks>
/// Dear ImGui keeps the held control as its context's <c>ActiveId</c>, read with <c>GetActiveID</c>
/// (<c>imgui_internal.h</c> at <c>v1.91.6-docking</c>, lines 2289 and 3300), from the internal header the
/// binding exposes as <see cref="ImGuiInternal"/> (see <see cref="DockLayout"/> on depending on it). A
/// control's id is stable across frames and unique, so a caller can tell one drag from the next: the
/// id is zero in the frame between them. <c>IsItemActive</c> answers for one control right after it is
/// drawn; this answers for the whole frame, once everything is drawn.
/// </remarks>
public static class HeldControl
{
    /// <summary>The held control's id, or zero when nothing is held. Inside a frame.</summary>
    public static uint Id => ImGuiInternal.GetActiveID();

    /// <summary>
    /// Lets go of the held control, as a box being typed into gives up the keyboard while the window
    /// it is in keeps it: the library's <c>ClearActiveID</c> (<c>imgui_internal.h</c> at
    /// <c>v1.91.6-docking</c>, line 3304). Inside a frame.
    /// </summary>
    public static void LetGo() => ImGuiInternal.ClearActiveID();

    /// <summary>
    /// Holds what is pressed in the window being drawn as a control known by <paramref name="id"/>,
    /// though no control is drawn there: a rectangle dragged out over a panel's empty space. Held,
    /// nothing else is hovered or pressed, and a press on a window's empty space moves no window,
    /// which it would otherwise (<c>imgui.cpp</c> at <c>v1.91.6-docking</c>, lines 5094-5112): the
    /// library's <c>SetActiveID</c> with the window being drawn, <c>GetCurrentWindow</c>
    /// (<c>imgui_internal.h</c>, lines 3302 and 3198). Kept held with <see cref="KeepHolding"/>
    /// every frame after, and let go of with <see cref="LetGo"/>. Inside a frame.
    /// </summary>
    public static void Hold(uint id) => ImGuiInternal.SetActiveID(id, ImGuiInternal.GetCurrentWindow());

    /// <summary>
    /// Keeps holding what <see cref="Hold"/> held, for one more frame: the library lets go of a held
    /// control no frame has said is still there (<c>imgui.cpp</c> at <c>v1.91.6-docking</c>, lines
    /// 5361-5368), which drawing a control says, and this, <c>KeepAliveID</c>
    /// (<c>imgui_internal.h</c>, line 3307), says for one that is not drawn. Inside a frame.
    /// </summary>
    public static void KeepHolding(uint id) => ImGuiInternal.KeepAliveID(id);
}

