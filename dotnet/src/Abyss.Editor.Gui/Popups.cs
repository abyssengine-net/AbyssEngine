using System.Runtime.InteropServices;
using ImGuiNET;

namespace Abyss.Editor.Gui;

/// <summary>
/// Escape goes to the popup on top first: it closes a menu, a context menu or a list, as clicking
/// outside one does, and only with none open does what is under it hear it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not the library's own.</b> Dear ImGui closes a popup on Escape only while keyboard navigation
/// is on (<c>imgui.cpp:14002-14004</c> and <c>:14027-14031</c> at <c>v1.91.6-docking</c>), which the
/// editor leaves off, as it would also move between every panel's items by the arrow keys and Tab.
/// </para>
/// <para>
/// <b>A modal stays</b>: what closes on Escape is every popup above the topmost modal
/// (<c>ClosePopupsExceptModals</c>, internal, which the native library exports), and a modal hears
/// Escape itself through <see cref="Escaped"/> once nothing is open on top of it. Nothing closes
/// while a field or a drag is held, which Escape is for.
/// </para>
/// </remarks>
public static partial class Popups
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
            igClosePopupsExceptModals();
        }
    }

    [LibraryImport("cimgui")]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igClosePopupsExceptModals();
}
