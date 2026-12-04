using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Escape goes to the topmost popup first: it closes a menu, context menu or list, as clicking outside
/// does, and only with none open does what is under it receive it.
/// </summary>
/// <remarks>
/// The library closes popups on Escape only with keyboard navigation on
/// (<c>imgui.cpp:15344-15346</c> and <c>:15369-15373</c> at <c>v1.93.1-docking</c>), which the editor
/// leaves off, since it would also move through every panel's items with the arrow keys and Tab. A
/// modal stays: Escape closes every popup above the topmost modal (<c>ClosePopupsExceptModals</c>, from
/// the internal header), and a modal gets Escape itself through <see cref="Escaped"/> once nothing is
/// open over it. Nothing closes while a field or drag is held, since Escape belongs to it.
/// </remarks>
public static class Popups
{
    /// <summary>Whether a field or a drag was held as the frame began, which an Escape this frame is for.</summary>
    private static bool s_heldAtStart;

    /// <summary>
    /// Whether Escape was pressed this frame for what is being drawn: not while a popup is open above
    /// it, which Escape closes first. In a popup's own scope, whether none is open above that one.
    /// </summary>
    /// <param name="repeat">Whether a held Escape counts again as it repeats.</param>
    public static bool Escaped(bool repeat = false) =>
        ImGui.IsKeyPressed(ImGuiKey.Escape, repeat) && !ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopupId);

    /// <summary>Notes, as the frame begins, whether a field or a drag is held: a field lets go of itself on Escape before the frame ends.</summary>
    internal static void FrameBegun() => s_heldAtStart = ImGui.IsAnyItemActive();

    /// <summary>
    /// Closes the popups above the topmost modal where Escape was pressed this frame and nothing was
    /// held; called as the frame ends, after everything has had its chance to hear Escape itself.
    /// </summary>
    internal static void CloseOnEscape()
    {
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false)
            && !s_heldAtStart
            && !ImGui.IsAnyItemActive()
            && ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel))
        {
            ImGuiInternal.ClosePopupsExceptModals();
        }
    }
}
